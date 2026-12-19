using System.Text.Json;

namespace Sandbox
{
    public sealed record Model(string ResourcePath, bool IsValid = true, bool IsError = false);
}

public sealed partial class GameManager
{
    private sealed record FleetAsset(string VehicleId, string DisplayName, string Model)
    {
        internal VehicleModelResource Mount() => new()
        {
            VehicleId = VehicleId, DisplayName = DisplayName, Model = new Model(Model)
        };
    }

    public static void CheckGeneratedFleet(string json, string original, string pod, string prior, string reports)
    {
        var cart = JsonSerializer.Deserialize<FleetAsset>(json, new JsonSerializerOptions {
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
        });
        var other = JsonSerializer.Deserialize<FleetAsset>(pod);
        var id = cart.VehicleId;
        Check(cart == JsonSerializer.Deserialize<FleetAsset>(original)
            && VehicleModelCatalog.TryBuild([cart.Mount(),other.Mount()], out var models, out _)
            && models.Single(v => v.Id == id).ModelPath == cart.Model, "generated vehicle matches Millhaven metadata");
        foreach (var model in new Model[] { null, new(cart.Model, IsError:true), new(cart.Model, IsValid:false) })
            Check(!VehicleModelCatalog.TryBuild([other.Mount(), new VehicleModelResource {
                VehicleId = id, DisplayName = cart.DisplayName, Model = model
            }], out var partial, out _) && partial.Count == 0, "unresolved generated model rejects whole fleet");

        var labels = new VehicleLabelsConfig();
        const string labelPath = VehicleLabelsConfig.Path;
        string[] trusted = [id, other.VehicleId];
        var names = JsonSerializer.Serialize(new Dictionary<string, object> {
            [id] = new { English = "Cart", French = "École", Tags = new[] { "paper", "paperback" },
                Aliases = new[] { "Broom cart","Sweeper","Brush",new string('x',32) }, FrenchAliases = new[] { "Équipe de propreté","Cœur" } },
            [other.VehicleId] = new { English = "Pod", Aliases = new[] { "Survey capsule" } }
        });
        FileSystem.Data[labelPath] = names;
        Check(labels.TryReload(trusted, out _) && labels.Get(id, true) == "École" && labels.Get(other.VehicleId, true) == "Pod"
            && labels.Get(id.ToUpperInvariant(), false) == null, "trusted vehicle IDs use exact bilingual names and English fallback");
        Check(labels.MatchesMetadata(id, "ecole", true) && !labels.MatchesMetadata(id, "ecole", false)
            && labels.MatchesMetadata(id, "PAPER", false) && !labels.MatchesMetadata(id, id, true),
            "vehicle metadata folds localized labels and keeps model ID matching separate");
        Check(labels.MatchesMetadata(id,"broom",false) && !labels.MatchesMetadata(id,"broom",true)
            && labels.MatchesMetadata(id,"EQUIPE",true) && labels.MatchesMetadata(id,"coeur",true)
            && !labels.MatchesMetadata(id,"equipe",false) && labels.MatchesMetadata(other.VehicleId,"capsule",true)
            && labels.MatchesMetadata(id,new string('x',32),false) && !labels.MatchesMetadata(id,"coeur",true,includeAliases:false),
            "localized alias lists replace English only when present and fold accents and ligatures");
        foreach (var invalidAlias in new[] { "null","42","[]","[false]","[\"cœur\",\"COEUR\"]","[\"a\",\"b\",\"c\",\"d\",\"e\"]",
            JsonSerializer.Serialize(new[] { new string('x',33) }),"[\"one\"],\"Aliases\":[\"two\"]" })
        {
            FileSystem.Data[labelPath] = "{\"" + id + "\":{\"English\":\"Changed\",\"Aliases\":" + invalidAlias + "}}";
            Check(!labels.TryReload(trusted,out _) && labels.MatchesMetadata(id,"coeur",true)
                && labels.Get(id,false) == "Cart","invalid alias candidate preserves prior names and aliases");
        }
        FileSystem.Data[labelPath] = "{";
        Check(!labels.TryReload(trusted, out _) && labels.Get(id, false) == "Cart"
            && !labels.TryReload([other.VehicleId], out _) && labels.Get(id, false) == null, "removed model drops stale labels even on malformed edit");
        FileSystem.Data[labelPath] = names;
        Check(labels.TryReload(trusted, out _) && !labels.TryReload([id,id], out _) && labels.Get(id, true) == null,
            "ambiguous vehicle catalog clears overrides");
        FileSystem.Data.Remove(labelPath);
        var prices = new VehiclePrices();
        foreach (var example in JsonSerializer.Deserialize<JsonElement[]>(reports))
        {
            var mode = example.GetProperty("Mode").GetString();
            var rows = example.GetProperty("Rows");
            var priced = mode is "missing" or "withdrawn";
            var missing = mode == "missing";
            var state = priced ? "Priced" : mode == "blocked" ? "Blocked" : "Omitted";
            Check(rows.GetArrayLength() == 2 && rows[0].GetProperty("VehicleId").GetString() == id
                && rows[0].GetProperty("Candidate").GetString() == state && rows[0].GetProperty("Defined").GetBoolean()
                && rows[0].GetProperty("Price").Deserialize<int?>() == (priced ? 1 : (int?)null)
                && rows[1].GetProperty("VehicleId").GetString() == other.VehicleId
                && rows[1].GetProperty("Candidate").GetString() == (missing ? "Blocked" : "Omitted")
                && rows[1].GetProperty("MissingDefinition").GetBoolean() == missing
                && rows[1].GetProperty("Changed").GetBoolean() != missing, "fleet comparison " + mode);
            FileSystem.Data[VehiclePrices.Path] = prior;
            Check(prices.TryReload([id,other.VehicleId], out _), "fleet comparison baseline");
            FileSystem.Data[VehiclePrices.Path] = example.GetProperty("Policy").GetString();
            Check(prices.TryReload([id], out _) == !missing && prices.TryGetPrice(id, out var amount) == priced
                && amount == (missing ? 12500 : priced ? 1 : 0), "vehicle price retention or replacement " + mode);
        }
        FileSystem.Data.Remove(VehiclePrices.Path);
    }

    public static void CheckVehicles(string cart, string pod, string prices)
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.ExerciseVehicles(JsonSerializer.Deserialize<FleetAsset>(cart),
            JsonSerializer.Deserialize<FleetAsset>(pod), prices);
    }

    private readonly List<(Connection Target,Guid Recipient,Guid Token,string First,string Second,string Third)> listingChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehicleListingChoices(Guid recipient,Guid request,string first,string second,string third,bool capture = true) =>
        listingChoices.Add((Rpc.Recipient,recipient,request,first,second,third));

    private readonly List<(Connection,Guid,Guid,int,int)> listingPairs = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehiclePricePair(Guid recipient,Guid request,int first,int second,bool capture = true) =>
        listingPairs.Add((Rpc.Recipient,recipient,request,first,second));
    private readonly List<(Connection,Guid,Guid,int,int,int,int)> affordabilityPairs = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehicleAffordabilityPair(Guid recipient,Guid request,int price,int gap,int otherPrice,int otherGap,bool capture = true) =>
        affordabilityPairs.Add((Rpc.Recipient,recipient,request,price,gap,otherPrice,otherGap));
    private readonly List<(Connection,Guid,Guid,int,int,int,int)> vehicleComparisons = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehicleComparison(Guid recipient,Guid request,int firstPrice,int firstSeats,int secondPrice,int secondSeats,bool capture = true) =>
        vehicleComparisons.Add((Rpc.Recipient,recipient,request,firstPrice,firstSeats,secondPrice,secondSeats));
    private readonly List<(Connection,Guid,Guid,int,int)> capacityPairs = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehicleCapacityPair(Guid recipient,Guid request,int first,int second,bool capture = true) =>
        capacityPairs.Add((Rpc.Recipient,recipient,request,first,second));
    private readonly List<(Connection,Guid,Guid,int)> listingCapacities = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehicleListingCapacity(Guid recipient,Guid request,int total,bool capture = true) =>
        listingCapacities.Add((Rpc.Recipient,recipient,request,total));
    private readonly List<(Connection,Guid,Guid,string,int,int)> roomiestReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveRoomiestVehicle(Guid recipient,Guid request,string id,int price,int passengers,bool capture = true) =>
        roomiestReplies.Add((Rpc.Recipient,recipient,request,id,price,passengers));
    private readonly List<(Connection,Guid,Guid,string,int)> cheapestVehicles = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveCheapestVehicle(Guid recipient,Guid request,string id,int price,bool capture = true) =>
        cheapestVehicles.Add((Rpc.Recipient,recipient,request,id,price));
    private readonly List<(Connection,Guid,Guid,int,int)> affordabilityReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehicleAffordability(Guid recipient,Guid request,int price,int shortfall,bool capture = true) =>
        affordabilityReplies.Add((Rpc.Recipient,recipient,request,price,shortfall));
    private readonly List<(Connection,Guid,Guid,string,int)> listingPrices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveVehicleListingPrice(Guid recipient,Guid request,string id,int price,bool capture = true) =>
        listingPrices.Add((Rpc.Recipient,recipient,request,id,price));

    private void ExerciseVehicles(FleetAsset cart, FleetAsset pod, string prices)
    {
        const string path = VehiclePrices.Path;
        const string settings = "darkrp/settings.json";
        const string paused = "Vehicle listings unavailable.";
        const string empty = "No vehicle listings on this page.";
        const string listed = "Market Cleanup Cart (millhaven.market_cart) — $12500";
        var host = new Connection { IsHost = true };
        owner.SteamId = 76561198000000677;
        var observer = new Connection { SteamId = 76561198000000678 };
        Connection.All.Clear();
        Connection.All.AddRange([owner, observer]);
        var system = new VehicleListings(Scene);
        void Start() => ((ISceneStartup)system).OnHostInitialize();
        void Refresh() => VehicleListings.Reload(host);
        string Page(int page = 1, double elapsed = 0.25, Connection who = null, int? budget = null, bool? french = null, string term = null, bool combined = false)
        {
            Time.NowDouble += elapsed;
            var caller = Rpc.Caller = who ?? owner;
            var before = replies.Count;
            if (combined || term != null && budget.HasValue) SearchVehicleBudget(term,budget.Value,page,french == true);
            else if (term != null) SearchVehicles(term, page, french == true);
            else if (french is bool language)
            {
                if (budget is int maximum) BrowseLocalizedVehicleBudget(maximum, page, language);
                else BrowseLocalizedVehicles(page, language);
            }
            else if (budget is int limit) BrowseVehicleBudget(limit, page);
            else BrowseVehicles(page);
            if (replies.Count == before) return null;
            if (replies.Count != before + 1 || recipients.Last() != (caller, caller.Id)
                || Rpc.Recipient != null || !replies.Last().StartsWith("Citizen | $500 | "))
                throw new Exception("Expected one private vehicle page");
            return replies.Last()["Citizen | $500 | ".Length..];
        }
        var unpriced = new FleetAsset("fleet.free", "Staff cart", cart.Model);
        void Mount(FleetAsset first) => ResourceLibrary.Mounted = [pod.Mount(), unpriced.Mount(), first.Mount()];
        Mount(cart);
        Check(Page() == null, "unready profile cannot browse");
        Check(OpenProfile(owner) && OpenProfile(observer), "vehicle caller and observer ready");
        var nextGuest = new Connection { SteamId = 76561198000000679 };
        Connection.All.Add(nextGuest);
        Check(OpenProfile(nextGuest),"replacement guest ready before vehicle write baseline");
        var original = profiles.Get(owner.Id);
        var writes = LocalStore.Writes.Count;
        void Choices(string term,int maximum,int page,bool french,params string[] expected) =>
            ChoicePage(term,maximum,page,french,null,expected);
        void ChoicePage(string term,int maximum,int page,bool french,int? passengers,params string[] expected)
        {
            var before = (replies.Count,recipients.Count,notices.Count);
            Time.NowDouble += 0.25;
            Rpc.Caller = owner;
            listingChoices.Clear();
            var nonce = Guid.NewGuid();
            if (passengers.HasValue) RequestVehicleListingChoices(term,maximum,page,french,passengers.Value,nonce);
            else RequestVehicleListingChoices(term,maximum,page,french,nonce);
            string Slot(int i) => expected.ElementAtOrDefault(i) ?? "";
            Check((expected == null ? listingChoices.Count == 0 :
                listingChoices.Single() == (owner,owner.Id,nonce,Slot(0),Slot(1),Slot(2)))
                && Rpc.Recipient == null && before == (replies.Count,recipients.Count,notices.Count)
                && ReferenceEquals(original,profiles.Get(owner.Id)) && writes == LocalStore.Writes.Count,
                "private ordered vehicle choices without sale or text " + term);
        }
        void Unpriced(int page,params string[] expected)
        {
            var offset = Log.Lines.Count;
            var before = (replies.Count,notices.Count,listingPrices.Count,LocalStore.Writes.Count);
            VehicleListings.ListUnpriced(observer,page);
            Check(Log.Lines.Count == offset,"remote operator cannot list unpriced IDs");
            VehicleListings.ListUnpriced(host,page);
            Check(Log.Lines.Skip(offset).SequenceEqual(expected)
                && before == (replies.Count,notices.Count,listingPrices.Count,LocalStore.Writes.Count)
                && ReferenceEquals(original,profiles.Get(owner.Id)),"exact unpriced vehicle IDs only, page " + page);
        }
        void OperatorListing(string id,string expected)
        {
            var offset = Log.Lines.Count;
            var before = (replies.Count,notices.Count,listingPrices.Count,LocalStore.Writes.Count);
            VehicleListings.CheckListing(observer,id);
            Check(Log.Lines.Count == offset,"remote vehicle check is silent");
            VehicleListings.CheckListing(host,id);
            Check((expected == null ? Log.Lines.Count == offset : Log.Lines.Skip(offset).Single() == expected)
                && before == (replies.Count,notices.Count,listingPrices.Count,LocalStore.Writes.Count)
                && ReferenceEquals(original,profiles.Get(owner.Id)),"operator checks only the published listing " + id);
        }
        void Cheapest(string term,bool french,string id,int price)
        {
            var before = (replies.Count,recipients.Count,notices.Count,listingChoices.Count,listingPrices.Count);
            var offset = cheapestVehicles.Count;
            Time.NowDouble += 0.25;
            Rpc.Caller = owner;
            var request = Guid.NewGuid();
            ReadCheapestVehicle(term,french,Guid.Empty);
            ReadCheapestVehicle(term,french,request);
            ReadCheapestVehicle(term,french,Guid.NewGuid());
            Check(cheapestVehicles.Skip(offset).Single() == (owner,owner.Id,request,id,price) && Rpc.Recipient == null
                && before == (replies.Count,recipients.Count,notices.Count,listingChoices.Count,listingPrices.Count)
                && ReferenceEquals(original,profiles.Get(owner.Id)) && writes == LocalStore.Writes.Count,
                "one cheapest matching vehicle for this caller only " + term);
        }
        void Affordability(string id,int? price,int shortfall = -1)
        {
            var before = (replies.Count,recipients.Count,notices.Count,listingChoices.Count,listingPrices.Count,listingPairs.Count);
            var offset = affordabilityReplies.Count;
            Time.NowDouble += 0.25;
            Rpc.Caller = owner;
            var nonce = Guid.NewGuid();
            ReadVehicleAffordability(id,Guid.Empty);
            ReadVehicleAffordability(id,nonce);
            ReadVehicleAffordability(id,Guid.NewGuid());
            Check((price.HasValue ? affordabilityReplies.Skip(offset).Single() == (owner,owner.Id,nonce,price.Value,shortfall)
                : affordabilityReplies.Count == offset) && Rpc.Recipient == null
                && before == (replies.Count,recipients.Count,notices.Count,listingChoices.Count,listingPrices.Count,listingPairs.Count)
                && ReferenceEquals(original,profiles.Get(owner.Id)) && original.Balance == 500 && writes == LocalStore.Writes.Count,
                "only the current buyer receives a price and shortfall without a transaction " + id);
        }
        void ListingPrice(string id,int? expected)
        {
            var before = (replies.Count,recipients.Count,notices.Count,listingChoices.Count);
            var offset = listingPrices.Count;
            Time.NowDouble += 0.25;
            Rpc.Caller = owner;
            var request = Guid.NewGuid();
            ReadVehicleListingPrice(id,Guid.Empty);
            ReadVehicleListingPrice(id,request);
            ReadVehicleListingPrice(id,Guid.NewGuid());
            Check((expected is int value ? listingPrices.Skip(offset).Single() == (owner,owner.Id,request,id,value)
                    : listingPrices.Count == offset) && Rpc.Recipient == null
                && before == (replies.Count,recipients.Count,notices.Count,listingChoices.Count)
                && ReferenceEquals(original,profiles.Get(owner.Id)) && writes == LocalStore.Writes.Count,
                "one exact private listing price without transactions or page fallback " + id);
        }
        Application.IsDedicatedServer = false;
        Start();
        Check(Page() == null, "non-dedicated vehicle caller ignored");
        Application.IsDedicatedServer = true;
        Networking.IsHost = false;
        Check(Page() == null, "non-host vehicle request ignored");
        Networking.IsHost = true;
        Connection.All.Remove(owner);
        Check(Page() == null, "departed vehicle caller ignored");
        Connection.All.Add(owner);
        Check(Page() == paused, "non-dedicated startup left listing unavailable");
        ListingPrice(cart.VehicleId,-1);
        OperatorListing(cart.VehicleId,"Vehicle catalog paused or unavailable.");
        Unpriced(1,"Vehicle catalog paused or unavailable.");
        Start();
        Check(Page() == empty, "first load without prices lists nothing");
        Unpriced(1,"Unpriced vehicle models · 3 total · Page 1/1",unpriced.VehicleId,cart.VehicleId,pod.VehicleId);
        FileSystem.Data[path] = prices;
        VehicleListings.Reload(observer);
        Check(Page() == empty, "player cannot refresh prices");
        Refresh();
        ListingPrice(cart.VehicleId,12500);
        Affordability(cart.VehicleId,12500,12000);
        Affordability(pod.VehicleId,-1);
        Affordability(unpriced.VehicleId,-1);
        foreach (var price in new[] {501,500,499})
        {
            FileSystem.Data[path] = prices.Replace("12500",price.ToString());
            Refresh();
            Affordability(cart.VehicleId,price,price == 501 ? 1 : 0);
        }
        FileSystem.Data[path] = prices;
        Refresh();
        ListingPrice("fleet.missing",-1);
        ListingPrice(unpriced.VehicleId,-1);
        ListingPrice(cart.VehicleId.ToUpperInvariant(),null);
        var priceMounts = ResourceLibrary.Mounted;
        var omitted = Enumerable.Range(1,8).Select(n => new FleetAsset("fleet.a"+n,"Free cart "+n,cart.Model)).ToArray();
        ResourceLibrary.Mounted = [pod.Mount(),unpriced.Mount(),.. omitted.Reverse().Select(model => model.Mount()),cart.Mount()];
        Refresh();
        FileSystem.Data[path] = "{}";
        try
        {
            Unpriced(1,["Unpriced vehicle models · 9 total · Page 1/2",.. omitted.Select(model => model.VehicleId)]);
            Unpriced(2,"Unpriced vehicle models · 9 total · Page 2/2",unpriced.VehicleId);
            foreach (var invalid in new[] {0,3,int.MaxValue}) Unpriced(invalid,"Choose an unpriced vehicle page from 1 to 2.");
            var approvedMounts = ResourceLibrary.Mounted;
            ResourceLibrary.Mounted = priceMounts;
            Unpriced(1,"Vehicle catalog unavailable. Mounted definitions do not match the active snapshot.");
            ResourceLibrary.Mounted = approvedMounts;
            Unpriced(2,"Unpriced vehicle models · 9 total · Page 2/2",unpriced.VehicleId);
            ListingPrice(cart.VehicleId,12500);
        }
        finally { ResourceLibrary.Mounted = priceMounts; FileSystem.Data[path] = prices; }
        Refresh();
        OperatorListing(pod.VehicleId,"Vehicle listing explicitly blocked.");
        OperatorListing(unpriced.VehicleId,"Vehicle mounted but unpriced.");
        FileSystem.Data[path] = prices.Replace("12500","12345");
        try
        {
            OperatorListing(cart.VehicleId,"Vehicle listed at $12500.");
            ResourceLibrary.Mounted = [pod.Mount(),unpriced.Mount()];
            OperatorListing(cart.VehicleId,"Vehicle model missing from current mounts.");
            Mount(cart with { DisplayName = "Changed" });
            OperatorListing(cart.VehicleId,"Vehicle catalog unavailable. Mounted definitions do not match the active snapshot.");
        }
        finally { ResourceLibrary.Mounted = priceMounts; FileSystem.Data[path] = prices; }
        OperatorListing(cart.VehicleId,"Vehicle listed at $12500.");
        IEnumerable<GameResource> RetirePriceScene()
        {
            Game.ActiveScene = null;
            foreach (var model in priceMounts) yield return model;
        }
        ResourceLibrary.Mounted = RetirePriceScene();
        try
        {
            OperatorListing("Bad ID","Use rp_vehicles_check with an exact lowercase pack.vehicle ID.");
            Check(Game.ActiveScene == Scene,"invalid ID does not discover models");
            OperatorListing(cart.VehicleId,null);
            Check(Game.ActiveScene == null,"operator result drops when scene retires during discovery");
            Game.ActiveScene = Scene;
            ListingPrice(cart.VehicleId,null);
            Check(Game.ActiveScene == null,"price lookup crossed the catalog discovery callback");
            Game.ActiveScene = Scene;
            Affordability(cart.VehicleId,null);
            Check(Game.ActiveScene == null,"retired scene cannot answer affordability");
        }
        finally { Game.ActiveScene = Scene; ResourceLibrary.Mounted = priceMounts; }
        ListingPrice(cart.VehicleId,12500);
        const string labelPath = VehicleLabelsConfig.Path;
        ResourceLibrary.Mounted = [cart.Mount(), pod.Mount()];
        Refresh();
        Unpriced(1,"No unpriced vehicle models.");
        ExerciseGarage(cart, observer, nextGuest);
        CloseProfile(nextGuest);
        Connection.All.Remove(nextGuest);
        Mount(cart);
        Refresh();
        FileSystem.Data[labelPath] = """{"millhaven.market_cart":{"English":"Cart","French":"École","Tags":["paper","paperback"],"Aliases":["Broom cart"],"FrenchAliases":["Équipe de propreté"]},"fleet.free":{"English":"Hidden","Tags":["paper"]}}""";
        Refresh();
        const string cartHint = "No matches within budget. The lowest matching price is $12500 (millhaven.market_cart).";
        const string cartHintFr = "Aucun résultat dans ce budget. Le prix le plus bas est de 12500 $ (millhaven.market_cart).";
        Check(Page(term:"Market Cleanup Cart",budget:12500) == "Cart (millhaven.market_cart) — $12500"
            && Page(term:"Market Cleanup Cart",budget:12499) == cartHint
            && Page(term:"Market Cart") == empty,"authored phrase must be contiguous and fit the budget");
        var originalLabels = FileSystem.Data[labelPath];
        FileSystem.Data[labelPath] = """{"millhaven.market_cart":{"English":"Market Cart","French":"École mobile"},"fleet.free":{"English":"Hidden cart"}}""";
        Refresh();
        Check(Page(term:"Market Cart") == "Market Cart (millhaven.market_cart) — $12500"
            && Page(term:"ecole mobile",french:true,budget:12500) == "École mobile (millhaven.market_cart) — 12500 $"
            && Page(term:"Hidden cart") == empty && Page(term:"Market Cart",budget:12499) == cartHint,
            "phrase search respects vehicle language, approval and inclusive price");
        FileSystem.Data[labelPath] = originalLabels;
        Refresh();
        const string translated = "École (millhaven.market_cart) — 12500 $";
        Cheapest("ecole",true,cart.VehicleId,12500);
        Cheapest("survey_pod",false,"",-1);
        Choices("ecole",12500,1,true,cart.VehicleId);
        Choices("ecole",12499,1,true);
        Choices("ecole",12500,1,false);
        Check(Page(french:false) == "Cart (millhaven.market_cart) — $12500" && Page(french:true) == translated
            && Page(elapsed:0) == null && Page(budget:12500, french:true) == translated
            && Page(budget:0, french:true) == cartHintFr,
            "localized vehicle pages preserve zero budget, exact price and private throttle");
        Check(Page(term:"Broom cart") == empty && Page(term:"equipe",french:true) == "Aucune annonce de véhicule sur cette page.",
            "public vehicle browsing does not expose owned search aliases");
        Check(Page(term:"ecole", french:true) == translated && Page(term:"ecole") == empty
            && Page(term:"paper", french:true) == translated && Page(term:"Cleanup", french:true) == translated
            && Page(term:"fleet.free") == empty && Page(term:"survey_pod") == empty
            && Page(term:"bad  term") == "Invalid vehicle search." && Page(10000, term:"cart", french:true) == "Recherche de véhicule invalide.",
            "localized and authored names, overlapping tags once, blocked and unpriced vehicles hidden");
        const string noCombined = "No vehicles match this search and budget on this page.";
        Check(Page(budget:12500,term:"ecole",french:true) == translated && Page(elapsed:0) == null
            && Page(budget:12499,term:"ecole",french:true) == cartHintFr
            && Page(budget:12500,term:"ecole") == noCombined
            && Page(budget:12500,term:"paper") == "Cart (millhaven.market_cart) — $12500"
            && Page(budget:0,term:"paper") == cartHint
            && Page(2,budget:0,term:"paper") == noCombined && Page(budget:0,term:"survey_pod") == noCombined
            && Page(budget:0,term:"fleet.free") == noCombined,
            "combined search includes exact price, applies localized labels and counts overlapping tags once");
        Check(Page(budget:-1,term:"paper") == "Enter a vehicle budget of zero or more."
            && Page(budget:1,combined:true) == "Invalid vehicle search."
            && Page(budget:1,term:"bad\tterm") == "Invalid vehicle search."
            && Page(0,budget:1,term:"paper") == "Invalid vehicle search."
            && Page(10000,budget:1,term:"paper",french:true) == "Recherche de véhicule invalide.",
            "invalid combined requests cannot fall back to unfiltered pages");
        Check(Page() == listed && Page(elapsed: 0) == null && Page(who: observer) == listed,
            "private exact price, hidden blocked and unpriced models, independent cooldown");
        Check(Page(budget: 12500) == listed && Page(elapsed: 0) == null
            && Page() == listed && Page(elapsed: 0, budget: 12500) == null,
            "private vehicle budget and ordinary listing share throttle in both directions");
        foreach (var (language,budget,query) in new (bool?,int?,string)[]
            { (null,null,null), (null,12500,null), (true,null,null), (true,12500,null), (true,12500,"ecole") })
        {
            var mounted = ResourceLibrary.Mounted;
            var prior = sessions[observer.Id];
            IEnumerable<GameResource> ReplaceDuringDiscovery()
            {
                ResourceLibrary.Mounted = mounted;
                CloseProfile(observer);
                if (!OpenProfile(observer)) throw new Exception("vehicle observer readmission");
                foreach (var resource in mounted) yield return resource;
            }
            ResourceLibrary.Mounted = ReplaceDuringDiscovery();
            // Re-admission itself sends one private welcome. No vehicle reply may follow it.
            Check(Page(who: observer, budget: budget, french:language, term:query)?.StartsWith("Welcome!") == true && sessions[observer.Id] != prior
                && Page(who: observer, budget: budget, french:language, term:query) == (language == true ? translated : listed),
                "vehicle session replacement suppresses stale page and permits fresh retry " + (budget?.ToString() ?? "ordinary"));
        }
        FileSystem.Data[labelPath] = "{";
        Refresh();
        Check(Page(french:true) == "Market Cleanup Cart (millhaven.market_cart) — 12500 $", "invalid labels fall back to authored vehicle name");
        FileSystem.Data.Remove(labelPath);
        Mount(cart with { DisplayName = "Changed" });
        ListingPrice(cart.VehicleId,-1);
        Affordability(cart.VehicleId,-1);
        Check(Page(term:"cart") == paused, "vehicle search detects stale model catalog");
        Check(Page() == paused, "display name change pauses");
        Mount(cart);
        Check(Page() == paused, "metadata restoration requires refresh");
        Refresh();
        Check(Page() == listed, "host restores reviewed fleet");
        Mount(cart with { Model = pod.Model });
        Check(Page() == paused, "model path change pauses");
        Mount(cart);
        Refresh();
        ResourceLibrary.Mounted = [cart.Mount()];
        Check(Page() == paused, "removing blocked model also invalidates pair");
        Refresh();
        Mount(cart);
        Check(Page() == paused, "missing reviewed ID blocks reload even after remount");
        Refresh();
        Check(Page() == listed, "remount and refresh");
        foreach (var bad in new[] { "{", """{"millhaven.market_cart":{"Price":0}}""", null })
        {
            if (bad == null) FileSystem.Data.Remove(path);
            else FileSystem.Data[path] = bad;
            Refresh();
            Check(Page() == paused, "failed price refresh hides previous approval");
            FileSystem.Data[path] = prices;
            Refresh();
            Check(Page() == listed, "valid price reload resumes");
        }
        void PartyPages()
        {
            var assets = Enumerable.Range(1,9).Select(i => new FleetAsset($"party.car{i}",$"Shuttle {i}",$"models/shuttle{i}.vmdl")).ToArray();
            var mountedBefore = ResourceLibrary.Mounted;
            var componentOffset = Scene.Components.Count;
            var registry = new GarageBindings(Scene);
            try
            {
                ResourceLibrary.Mounted = assets.Select(asset => asset.Mount()).ToArray();
                FileSystem.Data[path] = JsonSerializer.Serialize(assets.Select((asset,i) => (asset.VehicleId,Cost:i+1))
                    .ToDictionary(row => row.VehicleId,row => new { Price = row.Cost }));
                Refresh();
                // Car 1 has no authored layout. Car 2 has only the driver.
                BaseChair reviewSeat = null;
                foreach (var asset in assets.Skip(1))
                {
                    var root = new GameObject(Scene);
                    var driver = new GarageDriverSeat { GameObject = root };
                    Scene.Components.AddRange([root,driver,new FourWheelVehicle { GameObject = root, Seat = driver },
                        new SkinnedModelRenderer { GameObject = root, Model = new(asset.Model) }]);
                    if (asset == assets[1]) continue;
                    var chair = new BaseChair { GameObject = root };
                    reviewSeat ??= chair;
                    if (asset == assets[^1]) Scene.Components.Add(new BaseChair { GameObject = root });
                    Scene.Components.AddRange([chair,new BaseChair { GameObject = root }]);
                }
                var dormant = new BaseChair { GameObject = reviewSeat.GameObject, Active = false };
                Scene.Components.Add(dormant);
                ((ISceneStartup)registry).OnHostInitialize();
                void ListingCapacity(string model,int? expected,string second = null,int other = 0)
                {
                    Time.NowDouble += 0.25;
                    Rpc.Caller = owner;
                    var nonce = Guid.NewGuid();
                    var offset = listingCapacities.Count;
                    var pairOffset = capacityPairs.Count;
                    var before = (replies.Count,listingChoices.Count,listingPrices.Count,LocalStore.Writes.Count);
                    var replace = !expected.HasValue;
                    var index = Scene.Components.IndexOf(reviewSeat);
                    if (replace) Rpc.OnNextRecipient = _ => Scene.Components[index] = new BaseChair { GameObject = reviewSeat.GameObject };
                    try
                    {
                        if (second == null) ReadVehicleListingCapacity(model,nonce);
                        else ReadVehicleCapacityPair(model,second,nonce);
                        Check((expected is int total
                            ? second == null
                                ? listingCapacities.Skip(offset).Single() == (owner,owner.Id,nonce,total) && capacityPairs.Count == pairOffset
                                : capacityPairs.Skip(pairOffset).Single() == (owner,owner.Id,nonce,total,other) && listingCapacities.Count == offset
                            : listingCapacities.Count == offset && capacityPairs.Count == pairOffset && !ReferenceEquals(Scene.Components[index],reviewSeat))
                            && Rpc.Recipient == null && Rpc.OnNextRecipient == null && ReferenceEquals(original,profiles.Get(owner.Id))
                            && before == (replies.Count,listingChoices.Count,listingPrices.Count,LocalStore.Writes.Count),
                            "listing capacity distinguishes missing, driver-only and current passenger layouts " + model);
                    }
                    finally { Rpc.OnNextRecipient = null; if (replace) Scene.Components[index] = reviewSeat; }
                }
                void CompareListings(string left,string right,(int Price,int Seats,int OtherPrice,int OtherSeats)? expected)
                {
                    var prior = (listingPairs.Count,capacityPairs.Count,replies.Count,recipients.Count,LocalStore.Writes.Count);
                    var start = vehicleComparisons.Count;
                    var nonce = Guid.NewGuid();
                    var source = ResourceLibrary.Mounted;
                    var scans = 0;
                    IEnumerable<GameResource> ObserveModels()
                    {
                        scans++;
                        foreach (var model in source) yield return model;
                    }
                    var index = Scene.Components.IndexOf(reviewSeat);
                    ResourceLibrary.Mounted = ObserveModels();
                    if (!expected.HasValue) Rpc.OnNextRecipient = _ =>
                        Scene.Components[index] = new BaseChair { GameObject = reviewSeat.GameObject };
                    try
                    {
                        Rpc.Caller = owner;
                        Time.NowDouble += 0.25;
                        ReadVehicleComparison(left,right,nonce);
                        Check((expected is { } row
                            ? vehicleComparisons.Skip(start).Single() == (owner,owner.Id,nonce,row.Price,row.Seats,row.OtherPrice,row.OtherSeats)
                            : vehicleComparisons.Count == start && !ReferenceEquals(Scene.Components[index],reviewSeat))
                            && scans == 1 && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                            && prior == (listingPairs.Count,capacityPairs.Count,replies.Count,recipients.Count,LocalStore.Writes.Count)
                            && ReferenceEquals(original,profiles.Get(owner.Id)),
                            "ordered comparison uses one model scan and rejects a replaced chair");
                    }
                    finally
                    {
                        Rpc.OnNextRecipient = null;
                        Scene.Components[index] = reviewSeat;
                        ResourceLibrary.Mounted = source;
                    }
                }
                CompareListings("party.car2","party.car1",(2,0,1,-1));
                CompareListings("party.car2","party.car3",null);
                CompareListings("party.car2","party.car3",(2,0,3,2));
                ListingCapacity("party.car1",-1);
                ListingCapacity("party.car2",0);
                ListingCapacity("party.car3",null);
                ListingCapacity("party.car3",2);
                ListingCapacity("party.car1",-1,"party.car2",0);
                ListingCapacity("party.car2",0,"party.car1",-1);
                ListingCapacity("party.car3",null,"party.car2");
                ListingCapacity("party.car2",null,"party.car3");
                ListingCapacity("party.car3",2,"party.car2",0);
                var extra = new BaseChair { GameObject = reviewSeat.GameObject, Active = false };
                var parkedRoot = reviewSeat.GameObject;
                parkedRoot.Enabled = false;
                try
                {
                    ListingCapacity("party.car3",2);
                    Time.NowDouble += 0.25;
                    var priorCapacity = listingCapacities.Count;
                    Rpc.OnNextRecipient = _ => Scene.Components.Add(extra);
                    ReadVehicleListingCapacity("party.car3",Guid.NewGuid());
                    Check(Scene.Components.Contains(extra) && listingCapacities.Count == priorCapacity && Rpc.Recipient == null,
                        "an added inactive chair retires the captured layout");
                    ListingCapacity("party.car3",-1);
                    Scene.Components.Remove(extra);
                    ListingCapacity("party.car3",2);
                    Check(!parkedRoot.Enabled,"layout inspection leaves the parked root inactive");
                }
                finally { Rpc.OnNextRecipient = null; Scene.Components.Remove(extra); parkedRoot.Enabled = true; }
                Choices("Shuttle",6,1,false,"party.car1","party.car2","party.car3");
                ChoicePage("Shuttle",6,1,false,2,"party.car3","party.car4","party.car5");
                ChoicePage("Shuttle",6,2,false,2,"party.car6");
                var seatIndex = Scene.Components.IndexOf(reviewSeat);
                Rpc.OnNextRecipient = _ => Scene.Components.RemoveAt(seatIndex);
                try
                {
                    ChoicePage("Shuttle",-1,2,false,2,null);
                    Check(Rpc.OnNextRecipient == null && !Scene.Components.Contains(reviewSeat),
                        "losing a skipped model retires page two with its returned cars intact");
                    ChoicePage("Shuttle",-1,2,false,2,"party.car7","party.car8","party.car9");
                    ChoicePage("Shuttle",6,2,false,2);
                }
                finally
                {
                    Rpc.OnNextRecipient = null;
                    if (!Scene.Components.Contains(reviewSeat)) Scene.Components.Insert(seatIndex,reviewSeat);
                }
                ChoicePage("Shuttle",-1,2,false,2,"party.car6","party.car7","party.car8");
                ChoicePage("Shuttle",5,2,false,2);
                ChoicePage("Shuttle",4,1,false,2,"party.car3","party.car4");
                Choices("Shuttle",6,2,false,"party.car4","party.car5","party.car6");
                void Roomiest(int budget,string expected,int price,int seats,bool replace = false)
                {
                    var before = (replies.Count,recipients.Count,notices.Count,listingChoices.Count,listingPrices.Count,LocalStore.Writes.Count);
                    var offset = roomiestReplies.Count;
                    var index = Scene.Components.IndexOf(reviewSeat);
                    var request = Guid.NewGuid();
                    Time.NowDouble += 0.25;
                    Rpc.Caller = owner;
                    if (replace) Rpc.OnNextRecipient = viewer =>
                    {
                        Check(ReferenceEquals(viewer,owner),"roomiest listing selects the buyer before layout replacement");
                        Scene.Components[index] = new BaseChair { GameObject = reviewSeat.GameObject };
                    };
                    try
                    {
                        ReadRoomiestVehicle("Shuttle",budget,false,request);
                        Check((replace ? roomiestReplies.Count == offset && !ReferenceEquals(Scene.Components[index],reviewSeat)
                            : roomiestReplies.Skip(offset).Single() == (owner,owner.Id,request,expected,price,seats))
                            && Rpc.OnNextRecipient == null && Rpc.Recipient == null && ReferenceEquals(original,profiles.Get(owner.Id))
                            && before == (replies.Count,recipients.Count,notices.Count,listingChoices.Count,listingPrices.Count,LocalStore.Writes.Count),
                            "roomiest passenger listing is private and read-only at budget " + budget);
                    }
                    finally { Rpc.OnNextRecipient = null; if (replace) Scene.Components[index] = reviewSeat; }
                }
                Roomiest(2,"",-1,-1);
                Roomiest(3,"party.car3",3,2);
                Roomiest(8,"party.car3",3,2);
                Roomiest(9,"party.car9",9,3);
                FileSystem.Data[path] = """{"party.car3":{"Price":4},"party.car4":{"Price":3}}""";
                Refresh();
                Roomiest(-1,"party.car4",3,2);
                FileSystem.Data[path] = """{"party.car4":{"Price":3},"party.car3":{"Price":3}}""";
                Refresh();
                Roomiest(3,null,0,0,replace:true);
                Roomiest(3,"party.car3",3,2);
            }
            finally
            {
                registry.Dispose();
                Scene.Components.RemoveRange(componentOffset,Scene.Components.Count-componentOffset);
                ResourceLibrary.Mounted = mountedBefore;
                FileSystem.Data[path] = prices;
                Refresh();
            }
        }
        PartyPages();
        ResourceLibrary.Mounted = [cart.Mount(), cart.Mount(), pod.Mount()];
        Refresh();
        Check(Page() == paused, "duplicate model blocks listing");
        ResourceLibrary.Mounted = [cart.Mount(), pod.Mount(), new VehicleModelResource
            { VehicleId = "fleet.error", DisplayName = "Missing", Model = new Model(cart.Model, IsError: true) }];
        Refresh();
        Check(Page() == paused, "error model blocks listing");
        ResourceLibrary.Mounted = [pod.Mount(), new FleetAsset("fleet.c", "C", cart.Model).Mount(),
            unpriced.Mount(), cart.Mount(), new FleetAsset("fleet.a", "A", cart.Model).Mount(),
            new FleetAsset("fleet.b", "B", cart.Model).Mount()];
        FileSystem.Data[path] = """{"fleet.a":{"Price":1},"fleet.b":{"Price":2},"fleet.c":{"Price":3},"millhaven.market_cart":{"Price":4200},"millhaven.survey_pod":{"Purchasable":false}}""";
        Refresh();
        Check(Page(term:".") == "A (fleet.a) — $1\nB (fleet.b) — $2\nC (fleet.c) — $3\nNext page: 2"
            && Page(2, term:".", french:true) == "Market Cleanup Cart (millhaven.market_cart) — 4200 $",
            "priced search pagination excludes blocked models");
        Check(Page() == "A (fleet.a) — $1\nB (fleet.b) — $2\nC (fleet.c) — $3\nNext page: rp_vehicles 2",
            "ordinal page of three priced models");
        Check(Page(2) == "Market Cleanup Cart (millhaven.market_cart) — $4200" && Page(3) == empty,
            "updated price on last page and empty beyond");
        Check(Page(0) == "Use rp_vehicles 1 to browse." && Page(int.MaxValue) == "Use rp_vehicles 1 to browse.",
            "invalid and overflowing pages");
        foreach (var module in new[] { "Commerce", "Economy", "Characters", "Vehicles" })
        {
            FileSystem.Data[settings] = JsonSerializer.Serialize(new { Modules = new Dictionary<string,bool> { [module] = false } });
            RpConfig.ReloadCommand(host);
            Check(Page() == (module == "Characters" ? null : "Vehicle listings disabled."), module + " vehicle gate");
        }
        var fleet = ResourceLibrary.Mounted;
        var listingDiscoveries = 0;
        IEnumerable<GameResource> CountListingDiscoveries()
        {
            listingDiscoveries++;
            foreach (var model in fleet) yield return model;
        }
        ResourceLibrary.Mounted = CountListingDiscoveries();
        var disabledOutput = (recipients.Count,listingChoices.Count,listingPrices.Count,notices.Count,LocalStore.Writes.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner) && !RpConfig.Current.Enabled("Vehicles"),
                "disabled vehicle page selects the original requester");
            FileSystem.Data[settings] = "{}";
            RpConfig.ReloadCommand(host);
        };
        try
        {
            Check(Page(2,french:true) == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && RpConfig.Current.Enabled("Vehicles") && ReferenceEquals(original,profiles.Get(owner.Id))
                && listingDiscoveries == 0
                && disabledOutput == (recipients.Count,listingChoices.Count,listingPrices.Count,notices.Count,LocalStore.Writes.Count),
                "reenabling listings inside delivery suppresses the stale refusal without a substitute page or purchase");
        }
        finally { Rpc.OnNextRecipient = null; ResourceLibrary.Mounted = fleet; }
        Check(Page(2) == "Market Cleanup Cart (millhaven.market_cart) — $4200",
            "fresh request after restoring the vehicle switch keeps the approved listing and price");

        void PricePair(string first,string second,(int First,int Second)? expected)
        {
            var offset = listingPairs.Count;
            var before = (listingPrices.Count,listingChoices.Count,replies.Count,notices.Count,LocalStore.Writes.Count);
            var nonce = Guid.NewGuid();
            Time.NowDouble += 0.25;
            Rpc.Caller = owner;
            ReadVehiclePricePair(first,second,nonce);
            ReadVehiclePricePair(first,second,Guid.NewGuid());
            Check((expected is { } amounts ? listingPairs.Skip(offset).Single() == (owner,owner.Id,nonce,amounts.First,amounts.Second)
                : listingPairs.Count == offset) && Rpc.Recipient == null && ReferenceEquals(original,profiles.Get(owner.Id))
                && before == (listingPrices.Count,listingChoices.Count,replies.Count,notices.Count,LocalStore.Writes.Count),
                "one ordered catalog price pair without purchase, fallback or mixed snapshots");
        }
        ResourceLibrary.Mounted = CountListingDiscoveries();
        try
        {
            PricePair(cart.VehicleId,"fleet.c",(4200,3));
            Check(listingDiscoveries == 1,"both listing prices share one discovery");
        }
        finally { ResourceLibrary.Mounted = fleet; }
        void CompareWallet(Connection who,string first,string second,int price,int gap,int otherPrice,int otherGap,bool credit = false)
        {
            var wallet = profiles.Get(who.Id);
            var offset = affordabilityPairs.Count;
            var before = (replies.Count,notices.Count,affordabilityReplies.Count,listingPairs.Count);
            var nonce = Guid.NewGuid();
            Time.NowDouble++;
            Rpc.Caller = who;
            if (credit) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who) && profiles.Commit(who.Id,wallet,wallet with
                    { Balance = wallet.Balance+1, Sequence = wallet.Sequence+1, Receipt = Guid.NewGuid() }),
                    "replace only the observer wallet during affordability delivery");
            };
            try
            {
                ReadVehicleAffordabilityPair(first,second,nonce);
                ReadVehicleAffordabilityPair(first,second,Guid.NewGuid());
                Check((credit ? affordabilityPairs.Count == offset
                    : affordabilityPairs.Skip(offset).Single() == (who,who.Id,nonce,price,gap,otherPrice,otherGap))
                    && Rpc.Recipient == null && Rpc.OnNextRecipient == null
                    && before == (replies.Count,notices.Count,affordabilityReplies.Count,listingPairs.Count)
                    && profiles.Get(who.Id).Balance == wallet.Balance+(credit ? 1 : 0)
                    && LocalStore.Writes.Count == writes+(credit ? 1 : 0),
                    credit ? "wallet replacement suppresses both comparison results"
                        : "one ordered private affordability pair, no purchase or single-model fallback");
                if (credit) writes++;
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        CompareWallet(owner,"fleet.c",cart.VehicleId,3,0,4200,3700);
        CompareWallet(owner,cart.VehicleId,"fleet.missing",4200,3700,-1,-1);
        CompareWallet(observer,cart.VehicleId,"fleet.c",-1,-1,-1,-1,credit:true);
        CompareWallet(observer,cart.VehicleId,"fleet.c",4200,3699,3,0);
        // Isolate publication identity from ordinary refresh, which also clears the catalog.
        void RetirePublication(Action read)
        {
            var source = VehicleListings.Get(Scene);
            var snapshot = source.PageSnapshot;
            var field = typeof(VehicleListings).GetField("latestRefresh",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var next = new object();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner),"vehicle publication change targets the buyer");
                field.SetValue(source,next);
            };
            try
            {
                read();
                Check(ReferenceEquals(source.PageSnapshot.Refresh,next) && snapshot.Catalog != null
                    && ReferenceEquals(source.PageSnapshot.Catalog,snapshot.Catalog),"only the vehicle refresh identity changed");
            }
            finally { Rpc.OnNextRecipient = null; field.SetValue(source,snapshot.Refresh); }
        }
        RetirePublication(() => ListingPrice(cart.VehicleId,-1));
        RetirePublication(() => Affordability(cart.VehicleId,-1));
        RetirePublication(() => PricePair("fleet.c",cart.VehicleId,null));
        RetirePublication(() => Choices("",-1,1,false,null));
        ListingPrice(cart.VehicleId,4200);
        Affordability(cart.VehicleId,4200,3700);
        Choices("",-1,1,false,"fleet.a","fleet.b","fleet.c");
        PricePair("fleet.c",cart.VehicleId,(3,4200));
        PricePair("fleet.missing",cart.VehicleId,(-1,4200));
        PricePair(cart.VehicleId,pod.VehicleId,(4200,-1));
        PricePair(cart.VehicleId,cart.VehicleId,null);
        IEnumerable<GameResource> RefreshDuringPair()
        {
            ResourceLibrary.Mounted = fleet;
            Refresh();
            foreach (var model in fleet) yield return model;
        }
        ResourceLibrary.Mounted = RefreshDuringPair();
        PricePair("fleet.a","fleet.b",null);
        Check(ReferenceEquals(ResourceLibrary.Mounted,fleet),"catalog replaced during paired lookup");
        PricePair("fleet.a","fleet.b",(1,2));
        ResourceLibrary.Mounted = [.. fleet, new FleetAsset("fleet.aa", "Premium", cart.Model).Mount()];
        FileSystem.Data[path] = """{"fleet.a":{"Price":1},"fleet.aa":{"Price":4201},"fleet.b":{"Price":2},"fleet.c":{"Price":3},"millhaven.market_cart":{"Price":4200},"millhaven.survey_pod":{"Purchasable":false}}""";
        Refresh();
        const string affordable = "A (fleet.a) — $1\nB (fleet.b) — $2\nC (fleet.c) — $3";
        const string noMatch = "No vehicles within budget on this page.";
        Check(Page(budget:4200,term:".") == affordable + "\nNext page 2 · Search “.” · Maximum $4200"
            && Page(2,budget:4200,term:".") == "Market Cleanup Cart (millhaven.market_cart) — $4200"
            && Page(budget:4200,term:".",french:true) == "A (fleet.a) — 1 $\nB (fleet.b) — 2 $\nC (fleet.c) — 3 $\nPage suivante 2 · Recherche « . » · Maximum 4200 $"
            && Page(2,budget:4200,term:".",french:true) == "Market Cleanup Cart (millhaven.market_cart) — 4200 $"
            && Page(budget:4200,term:"fleet.") == affordable && Page(2,budget:4200,term:"fleet.") == noCombined,
            "both filters precede pagination and localized continuation names the exact term and ceiling");
        Check(Page(budget: 4200) == affordable + "\nNext page: rp_vehicle_budget 4200 2"
            && Page(2, budget: 4200) == "Market Cleanup Cart (millhaven.market_cart) — $4200"
            && system.BrowseWithinBudget(4200, 3) == noMatch, "vehicle budget filters before paging and includes exact ceiling");
        Check(system.BrowseWithinBudget(4199, 1) == affordable && system.BrowseWithinBudget(4199, 2) == noMatch
            && system.BrowseWithinBudget(0, 1) == noMatch && Page().Contains("Premium (fleet.aa) — $4201"),
            "lower vehicle budget drops next link and preserves unfiltered catalog");
        Check(system.BrowseWithinBudget(-1, 1) == "Enter a vehicle budget of zero or more."
            && system.BrowseWithinBudget(3, int.MaxValue) == "Use rp_vehicle_budget 3 1 to browse.",
            "vehicle budget rejects negative maximum and overflowing page");
        ResourceLibrary.Mounted = fleet;
        Choices(".",4200,1,true,(string[])null);
        Check(system.BrowseWithinBudget(4200, 1) == paused, "vehicle budget also checks withdrawn expensive models");

        const string order = VehicleListingOrder.Path;
        const string byId = "A (fleet.a) — $4200\nB (fleet.b) — $2\nC (fleet.c) — $3";
        const string byPrice = "B (fleet.b) — $2\nC (fleet.c) — $3\nA (fleet.a) — $4200";
        const string next = "\nNext page: rp_vehicle_budget 4200 2";
        FileSystem.Data[path] = """{"fleet.a":{"Price":4200},"fleet.b":{"Price":2},"fleet.c":{"Price":3},"millhaven.market_cart":{"Price":4200},"millhaven.survey_pod":{"Purchasable":false}}""";
        Refresh();
        Cheapest("a",false,"fleet.a",4200);
        const string tiedHint = "No matches within budget. The lowest matching price is $4200 (fleet.a).";
        Check(Page(budget:0,term:"a") == tiedHint && Page(budget: 4200) == byId + next, "vehicle budget defaults to catalog order");
        FileSystem.Data[order] = """{"AffordableFirst":true}""";
        Check(VehiclePrices.Preview().Contains("Proposed vehicle budget order: affordable first")
            && Page(budget: 4200) == byId + next,"proposed budget ordering does not activate itself");
        Refresh();
        Choices("",-1,1,false,"fleet.a","fleet.b","fleet.c");
        Choices(".",4200,1,true,"fleet.b","fleet.c","fleet.a");
        Choices(".",4200,2,true,cart.VehicleId);
        Check(Page(budget:0,term:"a") == tiedHint && Page(budget: 4200) == byPrice + next && Page(2, budget: 4200) == "Market Cleanup Cart (millhaven.market_cart) — $4200"
            && Page() == byId + "\nNext page: rp_vehicles 2", "vehicle budget sorts before paging with ordinal ties, ordinary order unchanged");
        foreach (var bad in new[] { "{", """{"AffordableFirst":1}""", """{"AffordableFirst":false,"AffordableFirst":true}""", null })
        {
            if (bad == null) FileSystem.Data.Remove(order);
            else FileSystem.Data[order] = bad;
            Refresh();
            Check(Page(budget: 4200) == byPrice + next, "vehicle budget retains prior order after invalid or missing preference");
        }
        FileSystem.Data[order] = "{}";
        Check(VehiclePrices.Preview().EndsWith("Accepted budget order: affordable first.")
            && Page(budget: 4200) == byPrice + next,"pending reset compares against retained affordable order");
        Refresh();
        Check(VehiclePrices.Preview().EndsWith("Accepted budget order: default catalog order."),"explicit reset publishes default ordering");
        Check(Page(budget: 4200) == byId + next, "vehicle budget explicit reset restores catalog order");
        var acceptedPrices = FileSystem.Data[path];
        const string newerLabels = """{"fleet.b":{"English":"New cart"}}""";
        void Baseline(bool pausedExpected)
        {
            IReadOnlyDictionary<string,int?> baseline = null;
            bool? affordable = null;
            var stopped = !pausedExpected;
            system.ReadPublishedPrices(ref baseline,ref stopped,ref affordable);
            Check(stopped == pausedExpected && affordable == true && baseline["fleet.a"] == 4200
                && baseline["fleet.b"] == 2,"only the latest accepted price and order survive, paused " + pausedExpected);
        }
        void AcceptedFiles()
        {
            FileSystem.Data[path] = acceptedPrices;
            FileSystem.Data[order] = """{"AffordableFirst":true}""";
            FileSystem.Data[labelPath] = newerLabels;
        }
        void PendingFiles()
        {
            FileSystem.Data[path] = acceptedPrices.Replace("4200","4100");
            FileSystem.Data[order] = "{}";
            FileSystem.Data[labelPath] = """{"fleet.b":{"English":"Old cart"}}""";
        }
        foreach (var stage in new[] { "discovery",path,order,labelPath })
        {
            var entered = false;
            void PublishInner()
            {
                entered = true;
                ResourceLibrary.Mounted = fleet;
                FileSystem.Data.DuringVehicleRead = null;
                AcceptedFiles();
                Refresh();
                PendingFiles();
            }
            IEnumerable<GameResource> NestedDiscovery()
            {
                PublishInner();
                foreach (var model in fleet) yield return model;
            }
            PendingFiles();
            if (stage == "discovery") ResourceLibrary.Mounted = NestedDiscovery();
            else FileSystem.Data.DuringVehicleRead = file => { if (file == stage) PublishInner(); };
            try { Refresh(); }
            finally { FileSystem.Data.DuringVehicleRead = null; ResourceLibrary.Mounted = fleet; }
            Check(entered && Page(budget:4200) == byPrice+next
                && Page(budget:4200,french:false).StartsWith("New cart (fleet.b) — $2"),
                "nested refresh owns names, prices and sorted budget after " + stage);
            Baseline(false);
        }
        var republished = false;
        IEnumerable<GameResource> ReplaceDuringBrowse()
        {
            ResourceLibrary.Mounted = fleet;
            AcceptedFiles();
            Refresh();
            republished = true;
            foreach (var model in fleet) yield return model;
        }
        ResourceLibrary.Mounted = ReplaceDuringBrowse();
        try
        {
            Check(Page(term:"fleet.b",budget:4200) == null && republished,
                "a nested catalog publication suppresses even an unavailable reply from the retired read");
        }
        finally { ResourceLibrary.Mounted = fleet; PendingFiles(); }
        Check(Page(term:"fleet.b",budget:4200) == "New cart (fleet.b) — $2",
            "deliberate browse uses the current publication despite pending files");
        FileSystem.Data.DuringVehicleRead = file =>
        {
            if (file != labelPath) return;
            FileSystem.Data.DuringVehicleRead = null;
            FileSystem.Data[path] = "{";
            Refresh();
            PendingFiles();
        };
        try { Refresh(); }
        finally { FileSystem.Data.DuringVehicleRead = null; }
        Baseline(true);
        Check(Page() == paused,"older successful candidate cannot reactivate a failed inner refresh");
        AcceptedFiles();
        Refresh();
        PendingFiles();
        priceMounts = fleet;
        ResourceLibrary.Mounted = RetirePriceScene();
        try
        {
            Refresh();
            Check(Game.ActiveScene == null,"retire active scene during a valid pending catalog discovery");
        }
        finally { Game.ActiveScene = Scene; ResourceLibrary.Mounted = fleet; }
        Baseline(true);
        Check(Page() == paused,"retired scene never publishes pending prices");
        FileSystem.Data[order] = "{";
        Refresh();
        Check(Page(budget:4200) == byPrice.Replace("4200","4100") + next,
            "valid price change retains the last accepted sort when optional ordering fails");
        var formerListings = system;
        FileSystem.Data.DuringVehicleRead = file =>
        {
            if (file != path) return;
            FileSystem.Data.DuringVehicleRead = null;
            system = new VehicleListings(Scene);
            AcceptedFiles();
            Refresh();
            PendingFiles();
        };
        try { Refresh(); }
        finally { FileSystem.Data.DuringVehicleRead = null; }
        Check(!ReferenceEquals(formerListings,system) && Page(budget:4200) == byPrice+next
            && formerListings.BrowseWithinBudget(4200,1) == paused,"retired system cannot resume publication");
        Baseline(false);
        FileSystem.Data.Remove(labelPath);
        FileSystem.Data.Remove(order);
        FileSystem.Data[path] = "{}";
        Refresh();
        Check(Page() == empty,"explicit empty prices accepted");
        FileSystem.Data.Remove(path);
        Refresh();
        Check(Page() == paused,"missing prices after accepted empty rules pause the catalog");
        FileSystem.Data[path] = "{}";
        Refresh();
        Check(Page() == empty && ReferenceEquals(original, profiles.Get(owner.Id)) && writes == LocalStore.Writes.Count,
            "clearing approvals removes all pages without profile changes");
    }
}
