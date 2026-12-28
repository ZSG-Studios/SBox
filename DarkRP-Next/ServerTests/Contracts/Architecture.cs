using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Source contracts for the Roleplay tree. Integrated assembly inspection stays in Tools.
public static class Architecture
{
    public static void Check(string root)
    {
        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetRelativePath(root,p).Replace('\\','/'), File.ReadAllText);
        foreach (var path in files.Keys)
            if (path.Contains("/Server/") && !path.EndsWith(".Server.cs"))
                throw new Exception($"Server file without engine suffix: {path}");

        SyntaxTree[] View(bool server)
        {
            var options = new CSharpParseOptions(LanguageVersion.Preview, preprocessorSymbols:server ? ["SERVER"] : []);
            return files.Where(p => server || !p.Key.EndsWith(".Server.cs"))
                .Select(p => CSharpSyntaxTree.ParseText(p.Value,options,p.Key)).ToArray();
        }
        var host = View(true);
        // The dedicated runtime rejects the enum and the options setter, even with a default value.
        foreach (var tree in host)
        foreach (var name in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            var identifier = name.Identifier;
            if (identifier.ValueText == "JsonUnmappedMemberHandling" ||
                (identifier.ValueText == "UnmappedMemberHandling" && identifier.GetNextToken().IsKind(SyntaxKind.EqualsToken)))
                throw new Exception($"Dedicated-incompatible JSON API {name} in {tree.FilePath}:{name.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
        }
        var client = View(false);
        CheckDedicatedGeneration(root, host, client);
        var commands = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var dispatch = 0;
        var clientHandlers = new List<string>();
        foreach (var tree in host.Concat(client))
        foreach (var attr in tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>())
        {
            var name = attr.Name.ToString().Split('.').Last();
            if (name is "ConCmd" or "ConCmdAttribute")
            {
                var literal = attr.ArgumentList?.Arguments.FirstOrDefault()?.Expression as LiteralExpressionSyntax;
                var command = literal?.Token.ValueText;
                var location = $"{tree.FilePath}:{attr.SpanStart}";
                if (command == null || !Regex.IsMatch(command, @"^rp(?:_[a-z0-9]+)*$"))
                    throw new Exception($"Expected a literal lowercase rp command in {location}");
                if (commands.TryGetValue(command,out var prior) && prior != location)
                    throw new Exception($"Duplicate {command} in {prior} and {location}");
                commands[command] = location;
            }
            if (attr.Name.ToString() == "Rpc.Host" && client.Contains(tree))
            {
                var method = (MethodDeclarationSyntax)attr.Parent.Parent;
                // The editor dev session (4e6b0a4, 979e858) may forward to Dev* methods implemented in GameManager.DevSession*.cs or *.Dev.cs,
                // inert unless DrnDevSession.Active; besides those, only the shared ID validator and ToString may run, and nothing is assigned.
                var calls = method.Body?.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray() ?? [];
                bool Pure(InvocationExpressionSyntax call) => call.Expression.ToString() is "AddonMetadata.ValidId" or "DarkRPNext.AddonMetadata.ValidId"
                    || call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToString" };
                var devHook = calls.Any(call => !Pure(call)) && !method.Body.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any()
                    && calls.Where(call => !Pure(call)).All(call => call.Expression is IdentifierNameSyntax hook && Regex.IsMatch(hook.Identifier.ValueText, @"^Dev[A-Z]\w*$")
                        && client.Any(t => t.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Any(d => d.Identifier.ValueText == hook.Identifier.ValueText
                            && (d.Body != null || d.ExpressionBody != null) && (t.FilePath.Contains("/GameManager.DevSession") || t.FilePath.EndsWith(".Dev.cs")))));
                if ((method.Body?.Statements.Count != 0 && !devHook) || method.ExpressionBody != null)
                    clientHandlers.Add($"Host handler executes on client: {tree.FilePath} {method.Identifier}");
                dispatch++;
            }
        }
        if (clientHandlers.Count != 0) throw new Exception(string.Join(Environment.NewLine, clientHandlers));
        if (!commands.ContainsKey("rp") || dispatch == 0) throw new Exception("Missing Roleplay command or RPC sources");
        Console.WriteLine($"PASS {commands.Count} distinct commands and {dispatch} empty client host-RPC bodies");

        var extensions = host.Where(t => t.FilePath.StartsWith("Extensions/")).ToArray();
        foreach (var tree in extensions)
        {
            var nodes = tree.GetRoot().DescendantNodes();
            if (tree.FilePath.EndsWith("Catalog.cs") && !nodes.OfType<InvocationExpressionSyntax>()
                .Any(call => call.Expression.ToString() == "AddonMetadata.ValidId"))
                throw new Exception($"Catalog bypasses shared ID grammar: {tree.FilePath}");
            if (tree.FilePath != "Extensions/AddonMetadata.cs" && nodes.OfType<MethodDeclarationSyntax>()
                .Any(m => m.Identifier.ValueText == "ValidId" || (m.ToString().Contains(".Split( '.' )") &&
                    m.DescendantTokens().Any(t => t.ValueText == "32"))))
                throw new Exception($"Duplicate addon ID validator: {tree.FilePath}");
        }
        Console.WriteLine("PASS addon catalogs use shared ID validation");
        CheckDependencies(host);
    }

    // INT-413. Native generation exposed directives inside Razor @code and
    // emitted invalid attributes for these primary-parameter initializers.
    private static void CheckDedicatedGeneration(string root, SyntaxTree[] host, SyntaxTree[] client)
    {
        var failures = new List<string>();
        foreach (var (file, type) in new[] {
            ("Profiles", "PropertyBlock"), ("BuildingBurstBudget", "Claim"),
            ("PropertyAccess", "PropertyTitle"), ("GameManager.Reports", "QueueAlert"),
            ("PropertyAcquisition", "Generation"), ("PropertyFundsJournal", "Generation"),
            ("PropertyIntentJournal", "Generation") })
        {
            var tree = host.Single(t => Path.GetFileName(t.FilePath) == file + ".Server.cs");
            var declaration = tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
                .Single(t => t.Identifier.ValueText == type);
            if (declaration.ParameterList is not { } parameters) continue;
            var names = parameters.Parameters.Select(p => p.Identifier.ValueText).ToHashSet();
            foreach (var prop in declaration.Members.OfType<PropertyDeclarationSyntax>())
                if (prop.Identifier.ValueText is "Restored" or "LogicalCount" or "IsWorld" or "Roots" or "French" &&
                    prop.Initializer?.Value is IdentifierNameSyntax id && names.Contains(id.Identifier.ValueText))
                    failures.Add($"{tree.FilePath} {type}.{prop.Identifier} uses primary parameter {id} in a property initializer");
        }

        // JobPicker, PaymentForm and ReportDesk are deleted (cb41460, 93261a9, 6a5fe4a). DrnMenuShell's witness is any client-only reference, so it
        // survives the AppearanceEditor retirement (c880043: DrnAppearanceCard replaces it).
        foreach (var (panel, witness) in new[] {
            ("Client/DrnMenuShell", (string)null) })
        {
            var markup = File.ReadAllText(Path.Combine(root, panel + ".razor"));
            if (Regex.IsMatch(markup, @"@(?:code|functions)\s*\{"))
                failures.Add($"{panel} embeds callbacks in Razor instead of the preprocessed partial");
            var path = panel + ".Callbacks.cs";
            var serverTree = host.SingleOrDefault(t => t.FilePath == path);
            var clientTree = client.SingleOrDefault(t => t.FilePath == path);
            if (serverTree == null || clientTree == null)
            {
                failures.Add($"Missing paired callback source {path}");
                continue;
            }
            var refs = serverTree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>()
                .Select(n => n.Identifier.ValueText).Where(n => n == "DrnAppearanceCard" ||
                    n == "CityGuide" || n == "InventoryDiscardPending" ||
                    Regex.IsMatch(n, @"^(?:Civic|Garage|Inventory|Job|Needs|Report|Shop|Social|Vehicle)Actions$"));
            var events = serverTree.GetRoot().DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                .Where(m => m.Expression.ToString() == "GameManager" &&
                    Regex.IsMatch(m.Name.Identifier.ValueText, @"(?:Reply|Result|Invalidated)$"))
                .Select(m => m.Name.Identifier.ValueText);
            foreach (var name in refs.Concat(events).Distinct())
                failures.Add($"{path} exposes client dependency {name} on SERVER");
            var clientNames = clientTree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>().Select(n => n.Identifier.ValueText).ToArray();
            if (witness != null ? !clientNames.Contains(witness) : !clientNames.Any(n => n is "DrnAppearanceCard" or "CityGuide" ||
                    Regex.IsMatch(n, @"^(?:Civic|Garage|Inventory|Job|Needs|Report|Shop|Social|Vehicle)Actions$")))
                failures.Add($"{path} lost its client-only references{(witness != null ? " (" + witness + ")" : "")}");
        }
        // c880043: the Appearance card opens the menu, so its opener exists only in the client view.
        foreach (var tree in host.Where(t => t.FilePath.EndsWith("/DrnAppearanceCard.Open.cs")))
            if (tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == "TryOpen"))
                failures.Add($"{tree.FilePath} exposes DrnAppearanceCard.TryOpen on SERVER");
        if (!client.Any(t => t.FilePath.EndsWith("/DrnAppearanceCard.Open.cs") && t.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Any(m => m.Identifier.ValueText == "TryOpen")))
            failures.Add("DrnAppearanceCard.TryOpen is missing from the client view");
        if (failures.Count != 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS dedicated initializer and panel callback boundaries");
    }

    // Resolve module-owned types, including generic arguments. GameManager and Rp are
    // intentionally split across owners, so their partial adapters are not type edges.
    private static void CheckDependencies(SyntaxTree[] trees)
    {
        var compilation = CSharpCompilation.Create("ModuleGraph",trees,
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        // The admission aggregate has module partials. Only its exact symbol belongs to Core.
        // Walk every partial as before so field types and generic arguments keep their own edges.
        var session = compilation.GetTypeByMetadataName("GameManager+Session");
        if (session == null || !session.DeclaringSyntaxReferences.Any(d =>
            d.SyntaxTree.FilePath == "Core/Server/GameManager.Roleplay.Server.cs"))
            throw new Exception("Missing Core GameManager.Session declaration");
        string Owner(SyntaxTree tree) => tree.FilePath.StartsWith("Modules/") ? tree.FilePath.Split('/')[1]
            : tree.FilePath.StartsWith("Core/Server/Accounts/") ? "Accounts" : null;
        var edges = trees.Select(Owner).Where(m => m != null).Distinct().ToDictionary(m => m,_ => new HashSet<string>());
        edges.Add("Core",new HashSet<string>());
        // The first file and type behind each edge, so a cycle names what to move.
        var why = new Dictionary<(string,string),string>();
        foreach (var tree in trees.Where(t => Owner(t) != null))
        {
            var from = Owner(tree);
            var model = compilation.GetSemanticModel(tree);
            foreach (var name in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (model.GetSymbolInfo(name).Symbol is not INamedTypeSymbol type || type.Name is "GameManager" or "Rp" or "RpConfig" or "PlayerData") continue; // shared partial aggregates (PlayerData is Sandbox's)
                if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition,session))
                {
                    if (from == "Accounts") throw new Exception($"Accounts imports Core.GameManager.Session in {tree.FilePath}");
                    edges[from].Add("Core");
                    continue;
                }
                foreach (var decl in type.OriginalDefinition.DeclaringSyntaxReferences)
                {
                    var to = Owner(decl.SyntaxTree);
                    if (to == null || to == from) continue;
                    if (from == "Accounts") throw new Exception($"Accounts imports {to}.{type.Name} in {tree.FilePath}");
                    if (edges[from].Add(to)) why[(from,to)] = $"{tree.FilePath} uses {to}.{type.Name}";
                }
            }
        }
        var done = new HashSet<string>();
        var path = new List<string>();
        void Visit(string node)
        {
            if (done.Contains(node)) return;
            if (path.Contains(node)) {
                var cycle = path.Skip(path.IndexOf(node)).Append(node).ToArray();
                throw new Exception("Type dependency cycle: " + string.Join(" -> ",path.Append(node)) + Environment.NewLine + string.Join(Environment.NewLine,
                    cycle.Zip(cycle.Skip(1)).Select(e => $"  {e.First} -> {e.Second}: {why.GetValueOrDefault(e)}")));
            }
            path.Add(node);
            foreach (var next in edges[node]) Visit(next);
            path.RemoveAt(path.Count-1);
            done.Add(node);
        }
        foreach (var owner in edges.Keys) Visit(owner);
        if (!edges["Characters"].Contains("Accounts") || !edges["Economy"].Contains("Accounts"))
            throw new Exception("Missing account contract dependencies");
        Console.WriteLine($"PASS {edges.Count} module/account type owners, no cycles");
    }
}
