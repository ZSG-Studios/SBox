using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// U6-29 / D-55 (Docs/Team/SandboxUpdate.md, patch 0001 "Routes"): every Sandbox host RPC that acts on an object a player
// names either refuses on ownership only through OwnableExtensions.HasAccess (so patch 0001's hook can grant after
// Sandbox refused), or has no ownership check upstream at all (physgun, carry, use, driving, dupe copy: our own
// components veto those). A new such RPC, a guard that disappears, or an ownership check that appears anywhere but
// HasAccess fails here, so an upstream update is reviewed before Protection's sharing silently misses a path.
static class AccessRoutes
{
	// The guard each RPC must call. "-" means upstream has no ownership refusal there (and must not grow one).
	static readonly Dictionary<string, string> Routes = new()
	{
		["Code/GameLoop/GameManager.ContextMenu.cs::BreakInspectedProp"] = "HasAccess",
		["Code/GameLoop/GameManager.ContextMenu.cs::DeleteInspectedObject"] = "HasAccess",
		["Code/GameLoop/GameManager.ContextMenu.cs::ExtinguishInspectedObject"] = "HasAccess",
		["Code/GameLoop/GameManager.ContextMenu.cs::IgniteInspectedObject"] = "HasAccess",
		["Code/GameLoop/GameManager.ContextMenu.cs::SetAxisLocks"] = "HasAccess",
		["Code/GameLoop/GameManager.ContextMenu.cs::SetCollisions"] = "HasAccess",
		["Code/GameLoop/GameManager.ContextMenu.cs::SetPropBreakable"] = "HasAccess",
		["Code/GameLoop/GameManager.cs::ChangeBodyGroup"] = "HasAccess",
		["Code/GameLoop/GameManager.cs::ChangeMaterialGroup"] = "HasAccess",
		["Code/GameLoop/GameManager.cs::ChangeMaterialOverride"] = "HasAccess",
		["Code/GameLoop/GameManager.cs::ChangeWholeMaterialOverride"] = "HasAccess",
		["Code/GameLoop/GameManager.cs::ChangeProperty"] = "CanEditComponent",
		["Code/GameLoop/GameManager.cs::TogglePipProperty"] = "CanEditComponent",
		["Code/Signals/SignalSystem.Wiring.cs::ClearPort"] = "HasAccess",
		["Code/Signals/SignalSystem.Wiring.cs::CreateLinkRpc"] = "HasAccess",
		["Code/Signals/SignalSystem.Wiring.cs::SetConnectionRpc"] = "HasAccess",
		["Code/Weapons/ToolGun/Modes/FacePoser.cs::ApplyPose"] = "HasAccess",
		["Code/Weapons/ToolGun/Modes/BaseConstraintToolMode.cs::Create"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/BaseConstraintToolMode.cs::RemoveConstraints"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/ColourTool.cs::SetColour"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/Hoverball/HoverballTool.cs::Spawn"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/MaterialTool.cs::SetMaterial"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/RemoverTool.cs::Remove"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/TrailTool.cs::AddTrail"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/TrailTool.cs::RemoveTrail"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/WeldTool.cs::CreateRotatedWeld"] = "CanTarget",
		["Code/Weapons/ToolGun/Modes/Balloon/BalloonTool.cs::Spawn"] = "ShouldPlace",
		["Code/Weapons/ToolGun/Modes/Button/ButtonTool.cs::Spawn"] = "ShouldPlace",
		["Code/Weapons/ToolGun/Modes/Emitter/EmitterTool.cs::Spawn"] = "ShouldPlace",
		["Code/Weapons/ToolGun/Modes/Light/LightTool.cs::PlaceOrUpdate"] = "ShouldPlace",
		["Code/Weapons/ToolGun/Modes/Thruster/ThrusterTool.cs::Spawn"] = "ShouldPlace",
		["Code/Weapons/ToolGun/Modes/Wheel/WheelTool.cs::SpawnWheel"] = "ShouldPlace",
		["Code/Weapons/ToolGun/Modes/Builder/BuilderTool.cs::Place"] = "CanWeld",
		// No ownership refusal upstream: physgun grabs ask IPhysgunEvent, carry asks ICarryEvent, use and driving ask
		// nothing about owners, and the duplicator copies whatever it is pointed at.
		["Code/Weapons/PhysGun/Physgun.cs::Freeze"] = "-",
		["Code/Weapons/PhysGun/Physgun.cs::Launch"] = "-",
		["Code/Weapons/PhysGun/Physgun.cs::TryUnfreezeAll"] = "-",
		["Code/Player/PlayerCarry.cs::ThrowBody"] = "-",
		["Code/Player/Player.Drive.cs::StartDriving"] = "-",
		["Code/Npcs/Combat/CombatNpc.cs::ToggleFollow"] = "-",
		["Code/Npcs/Scientist/ScientistNpc.cs::ToggleFollow"] = "-",
		["Code/Weapons/ToolGun/Modes/Button/ButtonEntity.cs::PressFromWorld"] = "-",
		["Code/Weapons/ToolGun/Modes/Button/ButtonEntity.cs::ReleaseFromWorld"] = "-",
		["Code/Weapons/ToolGun/Modes/Duplicator/DuplicatorTool.cs::MakeCopy"] = "-",
	};

	// Helpers the guards above resolve to: each must itself reach HasAccess.
	static readonly (string File, string Method, string Calls)[] Helpers =
	{
		("Code/Weapons/ToolGun/ToolMode.cs", "CanTarget", "HasAccess"),
		("Code/Weapons/ToolGun/EntityPlacementTool.cs", "ShouldPlace", "CanTarget"),
		("Code/Weapons/ToolGun/Modes/Builder/BuilderTool.cs", "CanWeld", "CanTarget"),
		("Code/GameLoop/GameManager.cs", "CanEditComponent", "HasAccess"),
		("Code/Components/Ownable.cs", "HasAccess", "CallerHasAccess"),
	};

	static readonly HashSet<string> ObjectTypes = ["GameObject", "SelectionPoint", "Component", "Rigidbody", "ModelRenderer", "SkinnedModelRenderer", "Prop", "ModelPhysics"];

	// Ownership words a path would use to refuse on its own instead of through HasAccess.
	static readonly HashSet<string> OwnershipWords = ["Ownable", "OwnedBy", "OwnershipChecks", "CallerHasAccess"];

	/// <summary>Problems found in the Sandbox sources (relative path → text); empty when every route holds.</summary>
	internal static List<string> Problems( IReadOnlyDictionary<string, string> sources )
	{
		var problems = new List<string>();
		var trees = sources.ToDictionary( s => s.Key, s => CSharpSyntaxTree.ParseText( s.Value, new CSharpParseOptions( LanguageVersion.Preview ) ).GetRoot() );
		// Identifiers a method uses; Ownable.Set (giving an owner, never refusing) is not an ownership check.
		static HashSet<string> Names( SyntaxNode node ) =>
			node.DescendantNodes().OfType<SimpleNameSyntax>()
				.Where( n => !(n.Identifier.Text == "Ownable" && n.Parent is MemberAccessExpressionSyntax { Name.Identifier.Text: "Set" } access && access.Expression == n) )
				.Select( n => n.Identifier.Text ).ToHashSet();

		var seen = new HashSet<string>();
		foreach ( var (path, root) in trees )
		{
			foreach ( var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>() )
			{
				var names = Names( method );
				if ( path != "Code/Components/Ownable.cs" && names.Contains( "CallerHasAccess" ) )
					problems.Add( $"{path}::{method.Identifier.Text} calls Ownable.CallerHasAccess directly; only HasAccess may" );
				if ( method.Identifier.Text == "HasAccess" && path != "Code/Components/Ownable.cs" )
					problems.Add( $"{path} declares another HasAccess" );

				if ( !method.AttributeLists.SelectMany( a => a.Attributes ).Any( a => a.Name.ToString() == "Rpc.Host" ) ) continue;
				var named = method.ParameterList.Parameters.Any( p => p.Type is { } t && t.ToString().TrimEnd( '?' ) is var n
					&& (ObjectTypes.Contains( n ) || n.EndsWith( "Entity", StringComparison.Ordinal ) || n.EndsWith( "Component", StringComparison.Ordinal )) );
				if ( !named ) continue;

				var key = $"{path}::{method.Identifier.Text}";
				seen.Add( key );
				if ( !Routes.TryGetValue( key, out var guard ) )
					problems.Add( $"{key} is a new host RPC on a named object: check it refuses only through HasAccess and add it to AccessRoutes" );
				else if ( guard == "-" )
				{
					if ( names.Overlaps( OwnershipWords ) || names.Contains( "HasAccess" ) || names.Contains( "CanTarget" ) )
						problems.Add( $"{key} now checks ownership upstream: check it goes through HasAccess, then reclassify it" );
				}
				else if ( !names.Contains( guard ) )
					problems.Add( $"{key} no longer calls {guard}" );

				if ( guard != "-" && names.Overlaps( OwnershipWords ) )
					problems.Add( $"{key} reads ownership itself as well as through {guard}: check that refusal reaches the hook" );
			}
		}

		foreach ( var key in Routes.Keys.Where( k => !seen.Contains( k ) ) )
			problems.Add( $"{key} is gone or changed shape upstream: re-check the route and update AccessRoutes" );

		foreach ( var (file, name, calls) in Helpers )
		{
			var method = trees.TryGetValue( file, out var root )
				? root.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault( m => m.Identifier.Text == name )
				: null;
			if ( method is null ) problems.Add( $"{file}::{name} is missing" );
			else if ( !Names( method ).Contains( calls ) ) problems.Add( $"{file}::{name} no longer calls {calls}" );
		}

		return problems;
	}

	/// <summary>The Sandbox code area: every .cs under Code/ outside Code/Roleplay.</summary>
	internal static Dictionary<string, string> Load( string root )
	{
		var code = Path.Combine( root, "Code" );
		return Directory.EnumerateFiles( code, "*.cs", SearchOption.AllDirectories )
			.Select( f => (Full: f, Rel: Path.GetRelativePath( root, f ).Replace( '\\', '/' )) )
			.Where( f => !f.Rel.StartsWith( "Code/Roleplay/", StringComparison.Ordinal ) && !f.Rel.Contains( "/obj/" ) && !f.Rel.Contains( "/bin/" ) )
			.ToDictionary( f => f.Rel, f => File.ReadAllText( f.Full ) );
	}

	/// <summary>Breaks one route in a copy of the sources; the anchor must be there exactly once.</summary>
	internal static Dictionary<string, string> Mutate( IReadOnlyDictionary<string, string> sources, string file, string from, string to )
	{
		var text = sources[file];
		var at = text.IndexOf( from, StringComparison.Ordinal );
		if ( at < 0 || text.IndexOf( from, at + 1, StringComparison.Ordinal ) >= 0 )
			throw new Exception( $"route mutant anchor not found exactly once in {file}: {from}" );
		return new Dictionary<string, string>( sources ) { [file] = text[..at] + to + text[(at + from.Length)..] };
	}
}
