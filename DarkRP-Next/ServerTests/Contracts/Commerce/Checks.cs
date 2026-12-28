global using System.IO;
using System.Text.Json;

namespace Sandbox
{
    sealed partial class MemoryData
    {
        internal Action DuringInventoryRead;
        partial void OnRead(string path)
        {
            if (path != InventoryLabelsConfig.Path && path != CollectionGoalsConfig.Path) return;
            var callback = DuringInventoryRead;
            DuringInventoryRead = null;
            callback?.Invoke();
        }
    }
}

public sealed partial class GameManager
{
    private static GameManager Current { get; set; }
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        Console.WriteLine("PASS simulated " + label);
    }

    public static void CheckCommerce(string notebook, string postcard, string prices, string vendor, string bindery)
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        ResourceLibrary.Mounted.Add(JsonSerializer.Deserialize<ProductResource>(postcard));
        ResourceLibrary.Mounted.Add(JsonSerializer.Deserialize<ProductResource>(notebook));
        var mounted = ResourceLibrary.Mounted.ToArray();
        ResourceLibrary.Vendors = [JsonSerializer.Deserialize<VendorResource>(vendor)];
        Current.Exercise(prices);
        ResourceLibrary.Vendors = [];
        ResourceLibrary.Mounted = mounted.ToList();
        Transactions(prices, bindery);
    }

    private string Ask(Connection caller, int page = 1, double advance = 1, bool inventory = false)
    {
        Rpc.Caller = caller;
        Time.NowDouble += advance;
        var before = replies.Count;
        if (inventory) BrowseInventory(page);
        else BrowseShop(page);
        if (before == replies.Count) return null;
        if (replies.Count != before + 1 || recipients.Last() != (caller, caller.Id) || Rpc.Recipient != null)
            throw new Exception("Wrong private reply scope or count");
        return replies.Last();
    }

    private readonly List<(Connection,Guid,Guid,int,int,int)> restockAmounts = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveRestockAmounts(Guid recipient,Guid request,int a,int b,int c,bool capture = true) =>
        restockAmounts.Add((Rpc.Recipient,recipient,request,a,b,c));

    private readonly List<(Connection,Guid,Guid,int)> affordableReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveAffordableQuickSet(Guid recipient,Guid request,int mask,bool capture = true) =>
        affordableReplies.Add((Rpc.Recipient,recipient,request,mask));

    private readonly List<(Connection,Guid,Guid,int,bool,string,string)> sellerChoiceReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveSellerChoices(Guid recipient,Guid request,int page,bool more,string first,string second,bool capture = true) =>
        sellerChoiceReplies.Add((Rpc.Recipient,recipient,request,page,more,first,second));

    private readonly List<(Connection,Guid,Guid,int,bool,string,string)> shopChoiceReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveShopChoices(Guid recipient,Guid request,int page,bool more,string first,string second,bool capture = true) =>
        shopChoiceReplies.Add((Rpc.Recipient,recipient,request,page,more,first,second));

    private void CheckApprovedProducts(Connection host, string prices)
    {
        const string book = "papermill.notebook", card = "papermill.postcard";
        bool Lists(params string[] ids) => Rp.Server.TryGetApprovedProducts(Scene,out var catalog)
            && catalog.Products.Select(p => p.Id).SequenceEqual(ids);
        bool Unavailable() => !Rp.Server.TryGetApprovedProducts(Scene,out var catalog) && catalog == null;
        void Refresh(string json)
        {
            FileSystem.Data.Prices = json;
            ShopStartup.RefreshCommand(host);
        }
        Check(Rp.Server.TryGetApprovedProducts(Scene,out var saved) && Lists(book,card), "approved metadata sorted");
        void Choices(string left,string right,string ending,int page = 1,bool french = false,string vendor = null)
        {
            Rpc.Caller = owner;
            Time.NowDouble++;
            var nonce = Guid.NewGuid();
            var prior = replies.Count;
            var writes = LocalStore.Writes.Count;
            var profile = profiles.Get(owner.Id);
            shopChoiceReplies.Clear();
            if (vendor == null) ReadShopChoices(page,french,nonce);
            else ReadVendorChoices(vendor,page,french,nonce);
            Check(shopChoiceReplies.Single() == (owner,owner.Id,nonce,page,false,left,right)
                && replies.Count == prior + 1 && replies.Last().EndsWith(ending)
                && recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null
                && ReferenceEquals(profile,profiles.Get(owner.Id)) && LocalStore.Writes.Count == writes,
                "private shop picker returns current approved IDs and display without a purchase " + ending);
        }
        var pickerShop = ShopStartup.Get(Scene);
        Check(pickerShop.TryGet(book,out var pickerProduct,out var pickerPrice),"approved picker control product");
        var pickerOffer = purchaseQuotes.Issue(owner.Id,profiles.Get(owner.Id),pickerProduct,pickerPrice,
            RpConfig.Current,RealTime.NowDouble,pickerShop.ApprovalIdentity(book));
        Choices(book,card,"Canal postcard (papermill.postcard) — $5 each, limit 50");
        Choices("","","Aucun produit sur cette page.",2,true);
        Choices(card,book,"Pocket notebook (papermill.notebook) — $25 each, limit 8",vendor:"papermillvendor.canal");
        Choices("","","Vendor unavailable.",vendor:"papermillvendor.missing");
        Choices("","","Vendeur indisponible.",2,true,"papermillvendor.canal");
        var ownerSlot = Connection.All.IndexOf(owner);
        var replacementBuyer = new Connection { Id = owner.Id, SteamId = owner.SteamId };
        var pickerMessages = replies.Count;
        shopChoiceReplies.Clear();
        try
        {
            ResourceLibrary.OnProductScan = () => Connection.All[ownerSlot] = replacementBuyer;
            Time.NowDouble++;
            Rpc.Caller = owner;
            ReadShopChoices(1,false,Guid.NewGuid());
            Check(ReferenceEquals(Connection.All[ownerSlot],replacementBuyer) && shopChoiceReplies.Count == 0
                && replies.Count == pickerMessages && Rpc.Recipient == null,
                "same-ID replacement during approval discovery suppresses both text and picker IDs");
        }
        finally
        {
            ResourceLibrary.OnProductScan = null;
            Connection.All[ownerSlot] = owner;
        }
        Check(pickerOffer != null && ReferenceEquals(pickerOffer,
            purchaseQuotes.Take(owner.Id,pickerOffer.Code.ToString("N"),RealTime.NowDouble)),
            "picker reads cannot replace an outstanding quote");
        var pickerSettings = RpConfig.Current;
        try
        {
            RpConfig.Current = RpSettings.Parse("""{"Modules":{"Commerce":false}}""");
            Choices("","","Shop unavailable.");
        }
        finally { RpConfig.Current = pickerSettings; }
        var mounts = ResourceLibrary.Mounted;
        var removed = mounts.Single(p => p.ProductId == book);
        mounts.Remove(removed);
        Check(Lists(card) && saved.Resolve(book).Definition != null, "unmount withdraws row without mutating prior snapshot");
        Choices(card,"","Canal postcard (papermill.postcard) — $5 each, limit 50");
        var revised = new ProductResource { SchemaVersion = 1, ProductId = book, DisplayName = removed.DisplayName,
            Description = "New description" };
        mounts.Add(revised);
        Check(Lists(card), "description drift withheld until reapproval");
        mounts.Remove(revised);
        mounts.Add(removed);
        ResourceLibrary.OnProductScan = () => Game.ActiveScene = new Scene();
        Check(Unavailable(), "scene replaced during product discovery");
        ResourceLibrary.OnProductScan = null;
        Game.ActiveScene = Scene;
        Check(Lists(book,card), "restored scene resolves original metadata");
        Refresh("{}");
        Check(Lists(), "successful empty approvals yield an empty catalog");
        Refresh("""{"papermill.notebook":{"Cost":0,"StockLimit":8}}""");
        Check(Unavailable(), "invalid cost makes approval query unavailable");
        Choices("","","Boutique indisponible.",french:true);
        FileSystem.Data.Prices = prices;
        Check(Unavailable(), "file repair alone cannot restore rejected approvals");
        Refresh("""{"papermill.notebook":{"Cost":25,"StockLimit":0}}""");
        Check(Lists(), "zero stock hides approved metadata");
        var compiled = new ProductDefinition(1,"qa.paper","Paper","Plain paper");
        Check(Rp.Server.TryRegisterProduct(compiled,out var handle,out _), "register compiled product");
        const string policy = """{"qa.paper":{"Cost":1,"StockLimit":1}}""";
        Refresh(policy);
        Check(Lists(compiled.Id), "positive compiled price and stock");
        handle.Dispose();
        Check(Lists(), "compiled product withdrawn immediately");
        Check(Rp.Server.TryRegisterProduct(compiled,out var replacement,out _) && Lists(),
            "identical replacement still requires fresh approval");
        using (replacement)
        {
            Refresh(policy);
            Check(Lists(compiled.Id), "replacement included after approval");
        }
        Refresh(prices);
        Check(Lists(book,card), "original approvals restored");
    }

    private void CheckRefreshOwnership(Connection host, string prices, string listing)
    {
        const string book = "papermill.notebook", card = "papermill.postcard";
        const string stall = "papermillvendor.canal", denied = "Vendor unavailable.";
        const string bookOnly = """{"papermill.notebook":{"Cost":25,"StockLimit":8}}""";
        const string cardOnly = """{"papermill.postcard":{"Cost":5,"StockLimit":50}}""";
        void Refresh(string policy)
        {
            FileSystem.Data.Prices = policy;
            ShopStartup.RefreshCommand(host);
        }
        var a = ShopStartup.Get(Scene);
        var identity = a.ApprovalIdentity(card);
        var other = Game.ActiveScene = new Scene();
        var b = new ShopStartup(other);
        try
        {
            Refresh(prices);
            Check(identity != null && b.BrowseVendor(stall,1) == listing, "second scene has independent stall");
            Game.ActiveScene = Scene;
            ResourceLibrary.OnProductScan = () =>
            {
                ResourceLibrary.OnProductScan = null;
                Game.ActiveScene = other;
            };
            Refresh(bookOnly);
            Check(Game.ActiveScene == other && b.BrowseVendor(stall,1) == listing,
                "interrupted refresh cannot publish into successor scene");
            Game.ActiveScene = Scene;
            Check(a.TryGet(book,out _,out _) && a.TryGet(card,out _,out _)
                && ReferenceEquals(identity,a.ApprovalIdentity(card)) && a.BrowseVendor(stall,1) == denied,
                "interrupted refresh retains original listing and identity, vendor waits for retry");
            Refresh(prices);
            Check(a.BrowseVendor(stall,1) == listing && ReferenceEquals(identity,a.ApprovalIdentity(card)),
                "stable retry restores vendor without changing unchanged approval");
            ResourceLibrary.OnVendorScan = () => Game.ActiveScene = other;
            Check(a.BrowseVendor(stall,1) == denied && Game.ActiveScene == other,
                "scene replacement during vendor scan withholds stale page");
            ResourceLibrary.OnVendorScan = null;
            Game.ActiveScene = Scene;
            foreach (var nested in new[] { "{", cardOnly })
            {
                ResourceLibrary.OnProductScan = () =>
                {
                    ResourceLibrary.OnProductScan = null;
                    Refresh(nested);
                };
                Refresh(bookOnly);
                Check(a.TryGet(card,out _,out _) && a.TryGet(book,out _,out _) == (nested == "{")
                    && a.BrowseVendor(stall,1) == denied, "nested refresh supersedes outer candidate " +
                    (nested == "{" ? "on rejection" : "on success"));
                Refresh(prices);
                Check(a.BrowseVendor(stall,1) == listing, "vendor recovers after nested refresh");
            }
            Game.ActiveScene = other;
            ResourceLibrary.OnVendorScan = () => _ = new ShopStartup(other);
            Check(b.BrowseVendor(stall,1) == denied && ShopStartup.Get(other) != b,
                "same-scene startup replacement suppresses old vendor page");
        }
        finally
        {
            ResourceLibrary.OnProductScan = ResourceLibrary.OnVendorScan = null;
            ShopStartup.Get(other)?.Dispose();
            Game.ActiveScene = Scene;
            FileSystem.Data.Prices = prices;
        }
    }

    private void Exercise(string prices)
    {
        Connection.All.Add(owner);
        Check(OpenProfile(owner), "owner has an active profile");
        sessions[owner.Id].NextBallotView = double.MaxValue; // Ballot cooldown must not block unrelated commands.
        var system = new ShopStartup(Scene);
        void Start() => ((ISceneStartup)system).OnHostInitialize();
        Start();
        Check(Ask(owner).EndsWith("No products listed."), "absent price file leaves catalog empty");
        FileSystem.Data.Prices = prices;
        Game.IsOnMenu = true;
        Start();
        Game.IsOnMenu = false;
        Check(Ask(owner).EndsWith("No products listed."), "menu initialization skipped");
        Application.IsDedicatedServer = false;
        Start();
        Check(Ask(owner).EndsWith("Shop unavailable."), "non-dedicated browsing denied");
        Application.IsDedicatedServer = true;
        Check(Ask(owner).EndsWith("No products listed."), "non-dedicated startup skipped");
        Start();
        const string stall = "papermillvendor.canal";
        const string denied = "Vendor unavailable.";
        string Vendor(Connection who, string id = stall, int page = 1, double advance = 1)
        {
            Rpc.Caller = who;
            Time.NowDouble += advance;
            var before = replies.Count;
            BrowseVendor(id, page);
            if (Rpc.Recipient != null) throw new Exception("vendor filter leaked");
            if (before == replies.Count) return null;
            if (replies.Count != before + 1 || recipients.Last() != (who, who.Id))
                throw new Exception("wrong vendor recipient or count");
            return replies.Last().Split(" | ").Last();
        }
        const string book = "Pocket notebook (papermill.notebook) — $25 each, limit 8";
        const string card = "Canal postcard (papermill.postcard) — $5 each, limit 50";
        Check(Ask(owner).EndsWith(book + "\n" + card), "PaperMill prices and sorted display through SERVER command");
        FileSystem.Data.Prices = """{"papermill.notebook":{"Cost":25,"StockLimit":8},"papermill.postcard":{"Cost":5,"StockLimit":0}}""";
        Start();
        var visible = Ask(owner);
        Check(visible.EndsWith(book) && !visible.Contains("postcard")
            && !system.TryGet("papermill.postcard", out _, out _), "zero stock hides disabled postcard");

        var host = new Connection { IsHost = true, SteamId = 999 };
        var visitor = new Connection { SteamId = 202 };
        Connection.All.Add(visitor);
        Check(OpenProfile(visitor), "second active profile");
        var baseline = LocalStore.Writes.ToArray();
        Application.IsDedicatedServer = false;
        Check(Vendor(owner) == null, "non-dedicated vendor request ignored");
        Application.IsDedicatedServer = true;
        Check(Vendor(owner) == denied, "unavailable stock prevents partial vendor display");
        var first = profiles.Get(owner.Id);
        var second = profiles.Get(visitor.Id);
        Check(Ask(visitor).EndsWith(book) && Ask(owner).EndsWith(book)
            && recipients.TakeLast(2).SequenceEqual(new[] { (visitor, visitor.Id), (owner, owner.Id) }),
            "each caller gets a separate owner filter and matching recipient ID");
        foreach (var module in new[] { "Characters", "Economy", "Commerce", "Inventory" })
        {
            RpConfig.Current = RpSettings.Parse("{\"Modules\":{\"" + module + "\":false}}");
            var response = Ask(owner);
            Check(Vendor(owner) == (module == "Characters" ? null : denied), module + " vendor gate");
            Check((module == "Characters" ? response is null : response?.EndsWith("Shop unavailable.") == true)
                && !system.TryGet("papermill.notebook", out _, out _)
                && system.Browse(1) == "Shop unavailable.", module + " disabled blocks browsing and lookup");
            RpConfig.Current = RpSettings.Parse("{}");
            Check(Ask(owner).EndsWith(book), module + " restored");
        }

        Networking.IsHost = false;
        Check(Ask(owner) is null, "non-host dispatch ignored");
        Networking.IsHost = true;
        Check(Ask(null) is null, "missing caller ignored");
        Connection.All.Remove(owner);
        Check(Ask(owner) is null, "inactive caller with cached session ignored");
        Connection.All.Add(owner);
        owner.SteamId = 303;
        Check(Ask(owner) is null, "stale profile identity ignored");
        owner.SteamId = 101;

        foreach (var page in new[] {int.MinValue, -1, 0, int.MaxValue / 3 + 1, int.MaxValue})
            Check(Ask(owner, page).EndsWith("Use rp_shop 1 to browse."), "invalid page " + page);
        Check(Ask(owner, int.MaxValue / 3).EndsWith("No listings on that page."), "largest bounded page");
        Check(Ask(owner).EndsWith(book) && Ask(owner, advance:0.125) is null
            && Ask(visitor, advance:0).EndsWith(book) && Ask(owner, advance:0.125).EndsWith(book),
            "per-actor cooldown suppresses early retry and admits exact boundary");

        FileSystem.Data.Prices = prices;
        ShopStartup.RefreshCommand(visitor);
        Check(Ask(owner).EndsWith(book), "non-host refresh denied");
        ShopStartup.RefreshCommand(host);
        Check(Ask(owner).EndsWith(book + "\n" + card), "host refresh restores approved postcard");

        CheckApprovedProducts(host, prices);
        var sample = ResourceLibrary.Vendors.Single();
        string listing = "Canal Stationery Stall (1/1)\n" + card + "\n" + book;
        CheckRefreshOwnership(host,prices,listing);
        // Retired f48167b: CheckPaperMill (the PaperMill map stalls and their VendorMarker binding were deleted with Nearby.cs).
        Check(Vendor(owner) == listing && Ask(owner, advance:0) == null && Vendor(visitor, advance:0) == listing,
            "private vendor pages follow author order and share per-session shop cooldown");
        foreach (var vendorPage in new[] { false,true })
        {
            var browseAdmission = sessions[owner.Id];
            var browseOutput = (replies.Count,recipients.Count,LocalStore.Writes.Count,browseAdmission.Route.Ticket);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,owner),"browse selects the original owner");
                sessions[owner.Id] = new Session { Owner = owner };
            };
            try
            {
                Check((vendorPage ? Vendor(owner) : Ask(owner)) == null && Rpc.OnNextRecipient == null
                    && Rpc.Recipient == null && !ReferenceEquals(sessions[owner.Id],browseAdmission)
                    && browseOutput == (replies.Count,recipients.Count,LocalStore.Writes.Count,browseAdmission.Route.Ticket),
                    "a new admission for the same owner cannot inherit a pending browse");
            }
            finally { Rpc.OnNextRecipient = null; sessions[owner.Id] = browseAdmission; }
            Check(vendorPage ? Vendor(owner) == listing : Ask(owner).EndsWith(book + "\n" + card),
                "fresh browse preserves vendor and shop ordering");
        }
        Check(Vendor(owner, null).StartsWith("Use rp_vendor ") && Vendor(owner, page:int.MaxValue).StartsWith("Use rp_vendor ")
            && Vendor(owner, "pack.unknown") == denied && Vendor(owner, page:2) == denied, "vendor request bounds");
        ResourceLibrary.Vendors = [];
        Check(Vendor(owner) == denied, "vendor unload clears display immediately");
        ResourceLibrary.Vendors = [sample,sample];
        Check(Vendor(owner) == denied, "duplicate vendor fails closed");
        ResourceLibrary.Vendors = [sample];
        Check(Vendor(owner) == listing, "valid remount restores display");
        // Retired f48167b: CheckNearby (the nearby-vendor read was removed in c47eb55; Places pins that VendorMarker stays gone).
        Connection.All.Remove(visitor);
        Check(Vendor(visitor) == null, "departed vendor reader ignored");
        Connection.All.Add(visitor);
        var original = ResourceLibrary.Mounted.ToArray();
        ResourceLibrary.Mounted.Clear();
        ResourceLibrary.Mounted.Add(new ProductResource { SchemaVersion = 1, ProductId = "papermill.notebook",
            DisplayName = "Revised notebook", Description = "Updated" });
        ShopStartup.RefreshCommand(host);
        Check(Log.Lines.Last().Contains("rejected") && Ask(owner).EndsWith(book + "\n" + card),
            "missing approved asset preserves previous catalog");
        Check(Vendor(owner) == denied, "failed refresh retains shop but closes vendor");
        ResourceLibrary.Mounted.Add(original.Single(p => p.ProductId == "papermill.postcard"));
        FileSystem.Data.Prices = """{"papermill.notebook":{"Cost":0,"StockLimit":8}}""";
        ShopStartup.RefreshCommand(host);
        Check(Log.Lines.Last().Contains("rejected") && Ask(owner).EndsWith(book + "\n" + card),
            "zero price rejected without publishing revised product or price");
        FileSystem.Data.Prices = """{"papermill.notebook":{"Cost":30,"StockLimit":4}}""";
        ShopStartup.RefreshCommand(host);
        var updated = Ask(owner);
        Check(updated.EndsWith("Revised notebook (papermill.notebook) — $30 each, limit 4")
            && !updated.Contains("postcard"), "corrected pair published together and unapproved product hidden");

        Check(Vendor(owner) == denied, "withdrawn product hides entire vendor");
        var purchased = CheckApprovedPurchase(system);
        var approvals = new Dictionary<string,ShopPrice>();
        for (int i = 4; i > 0; i--)
        {
            var id = "qa.item" + i;
            ResourceLibrary.Mounted.Add(new ProductResource { SchemaVersion = 1, ProductId = id,
                DisplayName = "Item " + i, Description = "Paging fixture" });
            approvals.Add(id, new ShopPrice(i, 10));
        }
        FileSystem.Data.Prices = JsonSerializer.Serialize(approvals);
        ShopStartup.RefreshCommand(host);
        ResourceLibrary.Vendors = [new VendorResource { VendorId = stall, DisplayName = "Replacement",
            ProductIds = ["qa.item4", "qa.item1", "qa.item3"] }];
        Check(Vendor(owner) == "Replacement (1/2)\nItem 4 (qa.item4) — $4 each, limit 10\nItem 1 (qa.item1) — $1 each, limit 10"
            && Vendor(visitor, page:2) == "Replacement (2/2)\nItem 3 (qa.item3) — $3 each, limit 10",
            "same-ID vendor replacement has exact private pages");
        void VendorPicker(int page,bool more,string left,string right)
        {
            Time.NowDouble++;
            Rpc.Caller = owner;
            var token = Guid.NewGuid();
            var priorReplies = replies.Count;
            shopChoiceReplies.Clear();
            ReadVendorChoices(stall,page,false,token);
            Check(shopChoiceReplies.Single() == (owner,owner.Id,token,page,more,left,right)
                && replies.Count == priorReplies + 1 && recipients.Last() == (owner,owner.Id) && Rpc.Recipient == null
                && (left == "" ? replies.Last().EndsWith(denied) : replies.Last().Contains($"Replacement ({page}/2)")),
                "vendor picker validates the entire authored list before returning private page " + page);
        }
        VendorPicker(1,true,"qa.item4","qa.item1");
        VendorPicker(2,false,"qa.item3","");
        var hidden = ResourceLibrary.Mounted.Single(p => p.ProductId == "qa.item3");
        ResourceLibrary.OnVendorScan = () => ResourceLibrary.Mounted.Remove(hidden);
        try { VendorPicker(1,false,"",""); }
        finally { ResourceLibrary.OnVendorScan = null; }
        Check(!ResourceLibrary.Mounted.Contains(hidden),"off-page approval withdrawn during vendor discovery");
        Check(Vendor(owner) == denied, "second page removal also withdraws page one");
        ResourceLibrary.Mounted.Add(hidden);
        var one = Ask(owner).Split('\n');
        var two = Ask(owner, 2);
        Check(one.Length == 4 && one[0].Contains("qa.item1") && one[1].Contains("qa.item2")
            && one[2].Contains("qa.item3") && one[3] == "Next page: rp_shop 2"
            && two.EndsWith("Item 4 (qa.item4) — $4 each, limit 10") && !two.Contains('\n')
            && Ask(owner, 3).EndsWith("No listings on that page."), "three per page and no extra continuation");
        approvals["qa.item2"] = new ShopPrice(99, 10);
        approvals["qa.item5"] = new ShopPrice(4, 10);
        ResourceLibrary.Mounted.Add(new ProductResource { SchemaVersion = 1, ProductId = "qa.item5",
            DisplayName = "Item 5", Description = "Paging fixture" });
        FileSystem.Data.Prices = JsonSerializer.Serialize(approvals);
        ShopStartup.RefreshCommand(host);
        string Budget(int maximum, int page, bool french = false) => Filter(() => BrowseShopBudget(maximum, page, french));
        string Search(string term, int page = 1, bool french = false) => Filter(() => SearchShop(term, page, french));
        string Combined(string term,int maximum,int page = 1,bool french = false) =>
            Filter(() => SearchShopBudget(term,maximum,page,french));
        string Filter(Action request)
        {
            Rpc.Caller = owner;
            Time.NowDouble++;
            var before = replies.Count;
            request();
            if (before == replies.Count) return null;
            if (replies.Count != before + 1 || recipients.Last() != (owner, owner.Id) || Rpc.Recipient != null)
                throw new Exception("Wrong private filtered shop recipient or count");
            var prefix = ReplyStatus(owner);
            if (!replies.Last().StartsWith(prefix,StringComparison.Ordinal)) throw new Exception("Missing private shop status");
            return replies.Last()[prefix.Length..];
        }
        Check(Budget(4, 1) == "Item 1 (qa.item1) — $1 each, limit 10\nItem 3 (qa.item3) — $3 each, limit 10\nItem 4 (qa.item4) — $4 each, limit 10\nNext page: rp_shop_budget 4 2"
            && Budget(4, 2) == "Item 5 (qa.item5) — $4 each, limit 10"
            && Budget(4, 1, true).EndsWith("Page suivante : rp_shop_budget 4 2 true")
            && Budget(4, 2, true) == "Item 5 (qa.item5) — 4 $ l’unité, limite 10"
            && Budget(4, 3, true) == "Aucun produit sur cette page."
            && Budget(0, 1) == "Invalid maximum price or page.", "approved products filtered inclusively before private budget paging");
        owner.SteamId = 303;
        Check(Budget(4, 1) == null, "changed account receives no budget page");
        owner.SteamId = 101;
        const string metadata = InventoryLabelsConfig.Path;
        FileSystem.Data[metadata] = """{"qa.item1":{"English":"Book","French":"Livre","Tags":["paper","paperback"],"Aliases":["Ledger"]}}""";
        Check(Search("two  words") == "Invalid shop search." && Search("qa", 0, true) == "Recherche invalide."
            && Search("qa", 10000) == "Invalid shop search." && Search("qa", 9999) == "No listings on that page."
            && Search("ledger") == "No matching products."
            && Search("paper") == "Item 1 — Book (qa.item1) — $1 each, limit 10"
            && Search("livre", 1, true) == "Item 1 — Livre (qa.item1) — 1 $ l’unité, limite 10"
            && Search("ITEM").EndsWith("Next page: rp_shop_find ITEM 2")
            && Search("ITEM", 2) == "Item 4 (qa.item4) — $4 each, limit 10\nItem 5 (qa.item5) — $4 each, limit 10",
            "shop term and page bounds, two matching tags yield one localized listing and stable pages");
        Check(Combined("qa.item1",1) == Search("qa.item1") && Combined("paper",1) == Search("paper")
            && Combined("livre",1,french:true) == Search("livre",1,true)
            && Combined("qa.item2",98) == "No matching products."
            && Combined("qa.item2",99) == "Item 2 (qa.item2) — $99 each, limit 10"
            && Combined("papermill.notebook",int.MaxValue) == "No matching products.",
            "combined search retains exact affordable IDs, translated labels and matching tags only for approved products");
        Check(Combined("ITEM",4) == "Item 1 — Book (qa.item1) — $1 each, limit 10\nItem 3 (qa.item3) — $3 each, limit 10\nItem 4 (qa.item4) — $4 each, limit 10\nNext page: rp_shop_find_budget ITEM 4 2"
            && Combined("ITEM",4,2) == "Item 5 (qa.item5) — $4 each, limit 10"
            && Combined("ITEM",4,1,true).EndsWith("Page suivante : rp_shop_find_budget ITEM 4 2 true")
            && Combined("ITEM",4,2,true) == "Item 5 (qa.item5) — 4 $ l’unité, limite 10"
            && !DarkRPNext.Api.InventorySearch.IsValidTerm("two words")
            && Combined("two\twords",4) == "Invalid shop search." && Combined("ITEM",0,french:true) == "Recherche invalide.",
            "combined continuation keeps the literal token, ceiling and locale while rejecting controls and zero");
        var phraseWrites = LocalStore.Writes.Count;
        FileSystem.Data[metadata] = JsonSerializer.Serialize(Enumerable.Range(1,5).ToDictionary(i => $"qa.item{i}",
            i => new { English = $"Paper Book {i}", French = $"Livre bleu {i}" }));
        Check(system.TryGet("qa.item1",out var searchProduct,out var searchPrice),"approved product for search quote");
        var searchOffer = purchaseQuotes.Issue(owner.Id,profiles.Get(owner.Id),searchProduct,searchPrice,
            RpConfig.Current,RealTime.NowDouble,system.ApprovalIdentity("qa.item1"));
        void MatchPage(int number,bool more,string left,string right)
        {
            var requestId = Guid.NewGuid();
            shopChoiceReplies.Clear();
            var display = Filter(() => ReadShopMatches("Livre bleu",number,true,requestId));
            Check(shopChoiceReplies.Single() == (owner,owner.Id,requestId,number,more,left,right)
                && (left == "" ? display == "Aucun produit sur cette page." : display.Contains("Livre bleu"))
                && LocalStore.Writes.Count == phraseWrites,"French metadata controls private choice page " + number);
        }
        MatchPage(1,true,"qa.item1","qa.item2");
        MatchPage(2,true,"qa.item3","qa.item4");
        MatchPage(3,false,"qa.item5","");
        shopChoiceReplies.Clear();
        Check(Filter(() => ReadShopMatches("Livre  bleu",1,true,Guid.NewGuid())) == null && shopChoiceReplies.Count == 0,
            "invalid phrase cannot fall back to an unfiltered picker");
        Check(Search("Paper Book").EndsWith("Next page: rp_shop_find \"Paper Book\" 2")
            && Combined("Livre bleu",4,1,true).EndsWith("Page suivante : rp_shop_find_budget \"Livre bleu\" 4 2 true")
            && Combined("Livre bleu",4,2,true) == "Item 5 — Livre bleu 5 (qa.item5) — 4 $ l’unité, limite 10"
            && Search("Item 1 Paper") == "No matching products." && Combined("Item 2",98) == "No matching products." && Search("Livre bleu") == "No matching products."
            && LocalStore.Writes.Count == phraseWrites,"quoted phrase continuation retains locale, price limit and page with no purchase");
        var searchLabels = FileSystem.Data[metadata];
        foreach (var limitedSearch in new[] { false,true })
        {
            string SearchFirst() => limitedSearch ? Combined("qa.item1",1,french:true) : Search("qa.item1");
            var deliveryCount = recipients.Count;
            Rpc.OnNextRecipient = viewer =>
            {
                var publication = inventoryLabels.ActiveSnapshot;
                FileSystem.Data[metadata] = searchLabels.Replace("Paper Book 1","Notebook").Replace("Livre bleu 1","Cahier");
                Check(ReferenceEquals(viewer,owner) && inventoryLabels.TryRefresh(out _)
                    && !ReferenceEquals(publication,inventoryLabels.ActiveSnapshot),"publish changed labels during private search");
            };
            try
            {
                Check(SearchFirst() == null && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && recipients.Count == deliveryCount,"changed labels retire the pending shop search");
                Check(SearchFirst() == (limitedSearch ? "Item 1 — Cahier (qa.item1) — 1 $ l’unité, limite 10"
                    : "Item 1 — Notebook (qa.item1) — $1 each, limit 10") && LocalStore.Writes.Count == phraseWrites,
                    "fresh search reads the replacement label without purchase");
            }
            finally { Rpc.OnNextRecipient = null; FileSystem.Data[metadata] = searchLabels; }
        }
        FileSystem.Data[metadata] = "{";
        Check(Search("paper") == "No matching products." && Search("qa.item1") == "Item 1 (qa.item1) — $1 each, limit 10",
            "invalid optional labels retain ID search without stale tags");
        MatchPage(1,false,"","");
        Check(searchOffer != null && ReferenceEquals(searchOffer,
            purchaseQuotes.Take(owner.Id,searchOffer.Code.ToString("N"),RealTime.NowDouble)),
            "metadata withdrawal and picker searches preserve the original pending quote");
        var priorProduct = ResourceLibrary.Mounted.Single(p => p.ProductId == "qa.item1");
        FileSystem.Data.DuringInventoryRead = () =>
        {
            ResourceLibrary.Mounted.Remove(priorProduct);
            ResourceLibrary.Mounted.Add(new ProductResource { SchemaVersion = 1, ProductId = "qa.item1",
                DisplayName = "New title", Description = "Replacement" });
        };
        Check(Search("qa.item1") == "No matching products.", "replacement during metadata read requires new approval");
        ShopStartup.RefreshCommand(host);
        Check(Search("title") == "New title (qa.item1) — $1 each, limit 10" && Combined("title",1) == Search("title"), "refreshed replacement searchable by display name");
        FileSystem.Data.Remove(metadata);
        const string shelf = ShopShelfConfig.Path;
        var policy = new ShopShelfConfig();
        string Featured(int page, bool french = false) => Filter(() => BrowseFeaturedShop(page, french));
        FileSystem.Data[shelf] = """{"Featured":["qa.item1"]}""";
        Check(policy.TryReload(out _) && !policy.Enabled && Featured(1) == "Featured products unavailable.",
            "featured IDs need explicit opt-in");
        FileSystem.Data[shelf] = """{"Enabled":true,"Featured":["qa.item5","papermill.notebook","qa.item3","qa.item4","qa.item2","qa.item1"]}""";
        Check(policy.TryReload(out _) && policy.Featured.SequenceEqual(["qa.item5", "papermill.notebook", "qa.item3",
            "qa.item4", "qa.item2", "qa.item1"]), "shelf retains operator order");
        ResourceLibrary.Mounted.Remove(hidden);
        Check(Featured(1) == "Item 5 (qa.item5) — $4 each, limit 10\nItem 4 (qa.item4) — $4 each, limit 10\nItem 2 (qa.item2) — $99 each, limit 10\nNext page: rp_shop_featured 2"
            && Featured(2, true) == "New title (qa.item1) — 1 $ l’unité, limite 10"
            && Featured(5) == "Featured products unavailable.", "featured order skips unlisted and unmounted products before paging");
        ResourceLibrary.Mounted.Add(hidden);
        var ordered = policy.Featured;
        FileSystem.Data[shelf] = """{"Enabled":true,"Featured":["qa.item1","qa.item1"]}""";
        Check(!policy.TryReload(out _) && ReferenceEquals(ordered, policy.Featured)
            && Featured(1) == "Featured products unavailable.", "duplicate shelf retains snapshot but suppresses stale page");
        FileSystem.Data[shelf] = JsonSerializer.Serialize(new { Enabled = true, Featured = Enumerable.Range(1, 12).Select(i => $"qa.item{i}") });
        Check(policy.TryReload(out _) && policy.Featured.Count == 12, "twelve featured IDs accepted");
        FileSystem.Data[shelf] = JsonSerializer.Serialize(new { Enabled = true, Featured = Enumerable.Range(1, 13).Select(i => $"qa.item{i}") });
        Check(!policy.TryReload(out _) && policy.Featured.Count == 12, "thirteenth featured ID rejected without truncation");
        FileSystem.Data.Remove(shelf);
        Check(policy.TryReload(out _) && !policy.Enabled, "deleting shelf clears order");
        CheckVendorDirectory(Filter, hidden);
        Check(LocalStore.Writes.SequenceEqual(baseline) && first == profiles.Get(owner.Id)
            && second == profiles.Get(visitor.Id), "browsing and refresh never change profiles or save money");
        CheckLabelRefresh();
        CheckInventory(purchased,host);
    }

    // No sale command exists. Exercise the two existing server APIs directly,
    // using a separate journal so the browse-only assertions remain independent.
    private static Profile CheckApprovedPurchase(ShopStartup shop)
    {
        var store = new TestJournal { Corrupt = false };
        var players = new Profiles(store);
        var buyer = Guid.NewGuid();
        var peer = Guid.NewGuid();
        Check(players.Open(701, buyer, 100) && players.Open(702, peer, 100), "purchase fixture ready");
        var quotes = new PaymentQuotes();
        var pending = quotes.Issue(players, buyer, peer, 20, 0, RpConfig.Current);
        var incoming = quotes.Issue(players, peer, buyer, 10, 0, RpConfig.Current);
        const string id = "papermill.notebook";
        Check(shop.TryGet(id, out var product, out var price) && price == new ShopPrice(30, 4),
            "resolve refreshed approval instead of earlier display price");
        var receipt = Guid.NewGuid();
        Check(players.TryPurchase(buyer, product.Id, price.Cost, price.StockLimit, receipt)
            && players.Get(buyer).Balance == 70 && players.GetInventory(buyer)[id] == 1
            && store.Data.Count == 3, "one approved purchase commits debit and item in one row");
        Check(pending != null && incoming != null
            && quotes.Take(players, buyer, pending.Code.ToString("N"), 1, RpConfig.Current) == null
            && quotes.Take(players, peer, incoming.Code.ToString("N"), 1, RpConfig.Current) == null
            && players.Get(peer).Balance == 100, "purchase invalidates both sides of older payment quotes");
        var restored = new TestJournal();
        foreach (var row in store.Data) restored.Data.Add(row.Key, row.Value);
        var reopened = new Profiles(restored);
        var fresh = Guid.NewGuid();
        Check(reopened.Open(701, fresh, 999)
            && !reopened.TryPurchase(fresh, product.Id, price.Cost, price.StockLimit, receipt)
            && reopened.Get(fresh).Balance == 70 && reopened.GetInventory(fresh)[id] == 1
            && restored.Data.Count == 3, "replayed approved receipt after restart cannot charge twice");
        return reopened.Get(fresh);
    }

    private void CheckVendorDirectory(Func<Action, string> filter, ProductResource hidden)
    {
        string Read(int page, bool french = false) => filter(() => BrowseVendors(page, french));
        var previous = ResourceLibrary.Vendors;
        ResourceLibrary.Vendors = [
            new() { VendorId = "qa.west", DisplayName = "Books", ProductIds = ["qa.item3"] },
            new() { VendorId = "qa.south", DisplayName = "Paper", ProductIds = ["qa.item4"] },
            new() { VendorId = "qa.north", DisplayName = "Cards", ProductIds = ["qa.item2"] },
            new() { VendorId = "qa.east", DisplayName = "Supplies", ProductIds = ["qa.item1", "qa.item5"] }
        ];
        Check(Read(1) == "Supplies (qa.east) — Products: 2\nCards (qa.north) — Products: 1\nPaper (qa.south) — Products: 1\nNext page: rp_vendors 2"
            && Read(2) == "Books (qa.west) — Products: 1" && Read(9999) == "No vendors on that page."
            && Read(0) == "Invalid vendor page." && Read(10000, true) == "Page invalide.",
            "private vendor directory ordered by ID with exact counts and bounds");
        ResourceLibrary.OnVendorScan = () =>
        {
            ResourceLibrary.OnVendorScan = null;
            ResourceLibrary.Mounted.Remove(hidden);
        };
        Check(Read(1) == "Vendors unavailable.", "later page approval lost during scan suppresses entire directory");
        ResourceLibrary.Mounted.Add(hidden);
        string Sellers(string id, int page = 1, bool french = false) => filter(() => FindSellers(id, page, french));
        CheckVendorHints(Read, Sellers);
        void SellerPage(string product,int page,bool more,string firstId,string secondId,string expected,bool french = false,string partner = null)
        {
            var token = Guid.NewGuid();
            var before = (shopChoiceReplies.Count,LocalStore.Writes.Count,profiles.Get(owner.Id));
            sellerChoiceReplies.Clear();
            var text = partner == null ? filter(() => ReadSellerChoices(product,page,french,token))
                : filter(() => ReadJointSellerChoices(product,partner,page,french,token));
            Check(sellerChoiceReplies.Single() == (owner,owner.Id,token,page,more,firstId,secondId)
                && text == expected && before == (shopChoiceReplies.Count,LocalStore.Writes.Count,profiles.Get(owner.Id)),
                "seller choice channel returns private ordered vendor IDs only for " + product + " page " + page);
        }
        var listedVendors = ResourceLibrary.Vendors;
        ResourceLibrary.Vendors = listedVendors.Where(v => v.VendorId != "qa.north").ToArray();
        SellerPage("qa.item2",1,false,"","","qa.item2 — $99 each, limit per account: 10\nNo sellers listed for this product.");
        SellerPage("qa.item",1,false,"","","No approved listing for this product.");
        Check(Sellers("qa.item2") == "qa.item2 — $99 each, limit per account: 10\nNo sellers listed for this product."
            && Sellers("qa.item2",1,true) == "qa.item2 — 99 $ l’unité, limite par compte : 10\nAucun vendeur répertorié pour ce produit."
            && Sellers("qa.item",1,true) == "Aucune offre approuvée pour ce produit.",
            "approved sellerless product retains its exact price while unknown products reveal no price");
        ResourceLibrary.Vendors = listedVendors;
        ResourceLibrary.Vendors = [.. ResourceLibrary.Vendors,
            new() { VendorId = "qa.middle", DisplayName = "Gifts", ProductIds = ["qa.item1"] },
            new() { VendorId = "qa.upper", DisplayName = "Stamps", ProductIds = ["qa.item1"] },
            new() { VendorId = "qa.lower", DisplayName = "Pens", ProductIds = ["qa.item1"] }];
        const string itemPrice = "qa.item1 — $1 each, limit per account: 10\n";
        SellerPage("qa.item1",1,true,"qa.east","qa.lower",itemPrice + "Supplies (qa.east) — Products: 2\nPens (qa.lower) — Products: 1");
        SellerPage("qa.item1",2,false,"qa.middle","qa.upper",
            "qa.item1 — 1 $ l’unité, limite par compte : 10\nGifts (qa.middle) — Produits : 1\nStamps (qa.upper) — Produits : 1",true);
        SellerPage("qa.item1",3,false,"","",itemPrice + "No sellers on that page.");
        Check(Sellers("qa.item1") == itemPrice + "Supplies (qa.east) — Products: 2\nPens (qa.lower) — Products: 1\nGifts (qa.middle) — Products: 1\nNext page: rp_sellers qa.item1 2"
            && Sellers("qa.item1", 2, true) == "qa.item1 — 1 $ l’unité, limite par compte : 10\nStamps (qa.upper) — Produits : 1"
            && Sellers("qa.item1",3) == itemPrice + "No sellers on that page."
            && Sellers("qa.item") == "No approved listing for this product." && Sellers(" qa.item1") == "Invalid product ID."
            && Sellers("qa.item1", 10000) == "Invalid vendor page.", "exact sellers filtered before pagination");
        string Joint(string a = "qa.item1",string b = "qa.item3",int page = 1,bool french = false) =>
            filter(() => ReadJointSellers(a,b,page,french));
        Check(!Pending(purchaseQuotes,owner.Id) && Joint() == "No seller lists both products."
            && Joint(b:"qa.item1") == "Choose two distinct product IDs."
            && Joint(a:" qa.item1") == "Choose two distinct product IDs."
            && Joint(page:0) == "Invalid vendor page.","two exact distinct IDs are required for common sellers");
        ResourceLibrary.Vendors = [.. listedVendors,
            new() { VendorId = "qa.upper", DisplayName = "Stamps", ProductIds = ["qa.item3","qa.item1"] },
            new() { VendorId = "qa.middle", DisplayName = "Gifts", ProductIds = ["qa.item1","qa.item3"] },
            new() { VendorId = "qa.lower", DisplayName = "Pens", ProductIds = ["qa.item3","qa.item1"] },
            new() { VendorId = "qa.bottom", DisplayName = "Ink", ProductIds = ["qa.item1","qa.item3"] }];
        const string sharedPage = "Ink (qa.bottom) — Products: 2\nPens (qa.lower) — Products: 2\nGifts (qa.middle) — Products: 2\nNext page: 2";
        SellerPage("qa.item1",1,true,"qa.bottom","qa.lower",
            "Ink (qa.bottom) — Products: 2\nPens (qa.lower) — Products: 2",partner:"qa.item3");
        SellerPage("qa.item3",2,false,"qa.middle","qa.upper",
            "Gifts (qa.middle) — Produits : 2\nStamps (qa.upper) — Produits : 2",true,"qa.item1");
        SellerPage("qa.item1",3,false,"","","No common sellers on that page.",partner:"qa.item3");
        sellerChoiceReplies.Clear();
        Check(filter(() => ReadJointSellerChoices("qa.item1","qa.item1",1,false,Guid.NewGuid())) == null
            && sellerChoiceReplies.Count == 0 && !Pending(purchaseQuotes,owner.Id),"joint seller choices never quote or accept duplicate IDs");
        Check(Joint() == sharedPage && Joint("qa.item3","qa.item1",2,true) == "Stamps (qa.upper) — Produits : 2"
            && Joint(page:3) == "No common sellers on that page." && Joint(b:"qa.item") == "Vendors unavailable.",
            "both IDs filter before the three-row boundary irrespective of product order");
        ResourceLibrary.OnVendorScan = () =>
        {
            ResourceLibrary.OnVendorScan = null;
            ResourceLibrary.Mounted.Remove(hidden);
        };
        Check(Joint() == "Vendors unavailable." && ResourceLibrary.OnVendorScan == null,
            "withdrawal of the second product during discovery suppresses the whole joint page");
        ResourceLibrary.Mounted.Add(hidden);
        Check(Joint() == sharedPage && !Pending(purchaseQuotes,owner.Id),"restored joint pages never reserve a purchase");
        string StockPair(string vendorId,bool french = false) =>
            filter(() => ReadVendorStockPair(vendorId,"qa.item1","qa.item3",french));
        const string both = "Ink (qa.bottom)\nqa.item1 — Listed | Catalog unit price: $1\nqa.item3 — Listed | Catalog unit price: $3";
        Check(StockPair("qa.bottom") == both
            && StockPair("qa.east",true) == "Supplies (qa.east)\nqa.item1 — Répertorié | Prix unitaire au catalogue : 1 $\nqa.item3 — Non répertorié | Prix unitaire au catalogue : 3 $"
            && StockPair("qa.north") == "Cards (qa.north)\nqa.item1 — Not listed | Catalog unit price: $1\nqa.item3 — Not listed | Catalog unit price: $3"
            && StockPair("qa.bot") == "Vendors unavailable." && StockPair("qa.bottom ") == "Invalid vendor ID.",
            "exact vendor reports both ordered products even when only one or neither is listed");
        var beforeSwap = ResourceLibrary.Vendors;
        var scans = 0;
        try
        {
            ResourceLibrary.OnVendorScan = () =>
            {
                scans++;
                ResourceLibrary.Vendors = [.. listedVendors,
                    new() { VendorId = "qa.bottom", DisplayName = "Rebound", ProductIds = ["qa.item3"] }];
            };
            Check(StockPair("qa.bottom") == "Rebound (qa.bottom)\nqa.item1 — Not listed | Catalog unit price: $1\nqa.item3 — Listed | Catalog unit price: $3"
                && scans == 1 && !Pending(purchaseQuotes,owner.Id),"one discovery reads both rows from the same replacement without a quote");
        }
        finally
        {
            ResourceLibrary.OnVendorScan = null;
            ResourceLibrary.Vendors = beforeSwap;
        }
        ResourceLibrary.Mounted.Remove(hidden);
        Check(Sellers("qa.item3") == "Vendors unavailable.", "withdrawn product cannot return stale sellers");
        ResourceLibrary.Mounted.Add(hidden);
        ResourceLibrary.Vendors = previous;
    }

    private static void CheckVendorHints(Func<int, bool, string> read, Func<string, int, bool, string> sellers)
    {
        const string path = VendorHintsConfig.Path;
        var hints = new VendorHintsConfig();
        FileSystem.Data[path] = """{"qa.east":{"English":"East","French":"Est"},"qa.west":{"English":"West"}}""";
        Check(read(1, true).StartsWith("Supplies (qa.east) — Produits : 2 — Est\n")
            && read(2, true) == "Books (qa.west) — Produits : 1 — West", "private directory uses translated and fallback hints");
        Check(hints.TryReload(out _) && hints.Get("qa.east", true) == "Est" && hints.Get("qa.east", false) == "East"
            && hints.Get("qa.west", true) == "West" && hints.Get("QA.WEST", true) == null,
            "vendor directions use exact IDs with English fallback");
        FileSystem.Data[path] = """{"qa.east":{"English":"Changed"},"qa.west":{"French":"Ouest"}}""";
        Check(read(2, true) == "Books (qa.west) — Produits : 1" && !hints.TryReload(out _) && hints.Get("qa.east", false) == "East" && hints.Get("qa.west", true) == "West",
            "invalid last hint rejects entire update");
        Check(hints.GetName("qa.east", true) == null, "legacy directions retain mounted display name");
        var full = new string('A', 32);
        FileSystem.Data[path] = JsonSerializer.Serialize(new Dictionary<string, object> {
            ["qa.east"] = new { English = "East", Name = "Stationery", FrenchName = "Papeterie" },
            ["qa.west"] = new { English = "West", Name = full }
        });
        Check(hints.TryReload(out _) && hints.GetName("qa.east", true) == "Papeterie"
            && hints.GetName("qa.east", false) == "Stationery" && hints.GetName("qa.west", true) == full,
            "French vendor name preferred with full length English fallback");
        Check(read(1, false).StartsWith("Stationery (qa.east)") && sellers("qa.item1", 1, true) == "qa.item1 — 1 $ l’unité, limite par compte : 10\nPapeterie (qa.east) — Produits : 2 — East"
            && sellers("qa.item3", 1, true) == "qa.item3 — 3 $ l’unité, limite par compte : 10\n" + full + " (qa.west) — Produits : 1 — West", "directory and sellers preserve IDs across translated display names");
        foreach (var fields in new[] { "\"FrenchName\":\"Est\"", "\"Name\":\"A\",\"Name\":\"B\"", $"\"Name\":\"{full}B\"" })
        {
            FileSystem.Data[path] = "{\"qa.east\":{\"English\":\"Changed\"," + fields + "}}";
            Check(!hints.TryReload(out _) && hints.Get("qa.east", false) == "East" && hints.GetName("qa.east", true) == "Papeterie",
                "invalid vendor name preserves both name and directions");
        }
        FileSystem.Data.Remove(path);
        Check(hints.TryReload(out _) && hints.Get("qa.east", false) == null, "deleted directions cleared");
    }

    private static void CheckLabelRefresh()
    {
        const string path = InventoryLabelsConfig.Path, id = "archive.item";
        var data = FileSystem.Data;
        var labels = new InventoryLabelsConfig();
        const string source = """{"archive.item":{"English":"Book","Tags":["paper"],"Aliases":["Ledger"]}}""";
        data[path] = source;
        Check(labels.TryRefresh(out _), "initial inventory label refresh");
        var tags = labels.GetTags(id);
        var read = false;
        data.DuringInventoryRead = () => read = true;
        data[path] = new string(source.ToCharArray());
        Check(labels.TryRefresh(out _) && read && tags.Count == 1 && ReferenceEquals(tags, labels.GetTags(id)),
            "exact inventory source still read and validated snapshot reused");
        foreach (var badAliases in new[] { """["cœur","COEUR"]""", """["one"],"\u0041liases":["two"]""" })
        {
            data[path] = source.Replace("[\"Ledger\"]",badAliases);
            Check(!labels.TryRefresh(out _) && ReferenceEquals(tags,labels.GetTags(id))
                && labels.MatchesLabel(id,"ledger",true) && !labels.MatchesMetadata(id,"ledger",true),
                "duplicate folded aliases or decoded fields preserve prior private aliases and literal tags");
        }
        data.Remove(path);
        Check(!labels.TryRefresh(out _) && ReferenceEquals(tags, labels.GetTags(id)),
            "removed inventory source fails refresh without replacing prior snapshot");
        data[path] = source.Replace("Book", "book");
        var nestedRejected = false;
        data.DuringInventoryRead = () =>
        {
            nestedRejected = !labels.TryReload(out _) && !labels.TryRefresh(out _);
            throw new InvalidOperationException("interrupted inventory read");
        };
        Check(!labels.TryRefresh(out _) && nestedRejected && labels.Get(id, false) == "Book",
            "nested inventory loads rejected and interrupted refresh leaves prior label intact");
        Check(labels.TryRefresh(out _) && labels.Get(id, false) == "book" && !ReferenceEquals(tags, labels.GetTags(id)),
            "next inventory refresh accepts a same-length case change after callback failure");
        data.Remove(path);
    }

    private void CheckInventory(Profile purchase,Connection host)
    {
        // Feed a recovered profile to the same manager used for shop requests.
        LocalStore.Writes.Add(purchase);
        var buyer = new Connection { SteamId = purchase.Account };
        Connection.All.Add(buyer);
        Check(OpenProfile(buyer), "recovered buyer ready");
        string Page(int page = 1, double elapsed = 1) => Ask(buyer, page, elapsed, inventory:true);
        void Localized(Connection who, int page, bool french)
        {
            Rpc.Caller = who;
            BrowseLocalizedInventory(page, french);
        }
        string Find(Connection who, string command, Action<Connection> request = null)
        {
            Time.NowDouble++;
            var profile = profiles.Get(who.Id);
            var ticket = sessions[who.Id].Route.Ticket;
            var prior = replies.Count;
            var sends = recipients.Count;
            var saves = LocalStore.Writes.Count;
            if (request == null) RunRoleplay(who, command, Guid.Empty);
            else request(who);
            if (replies.Count != prior + 1 || recipients.Count != sends + 1 || recipients.Last() != (who, who.Id)
                || Rpc.Recipient != null || LastReplyTicket != ticket || sessions[who.Id].Route.Ticket != ticket
                || !ReferenceEquals(profile, profiles.Get(who.Id)) || LocalStore.Writes.Count != saves
                || !replies.Last().StartsWith(ReplyStatus(who), StringComparison.Ordinal))
                throw new Exception("inventory request changed state or wrong recipient: " + command);
            return replies.Last()[ReplyStatus(who).Length..];
        }
        void RequestSummary(Connection who,bool? french)
        {
            Rpc.Caller = who;
            if (french is bool language) BrowseInventorySummary(language);
            else BrowseInventorySummary();
        }
        void RequestDetails(Connection who,string id,bool french)
        {
            Rpc.Caller = who;
            InspectHeldStack(id,french);
        }
        string Details(Connection who,string id,bool french = false) =>
            Find(who,"inspect stack",caller => RequestDetails(caller,id,french));
        void RequestDelisted(Connection who,int page,bool french)
        {
            Rpc.Caller = who;
            BrowseDelistedStacks(page,french);
        }
        string Delisted(Connection who,int page,bool french = false) =>
            Find(who,"delisted stacks",caller => RequestDelisted(caller,page,french));
        void RequestRoom(Connection who,string key,bool french)
        {
            Rpc.Caller = who;
            ReadStackRoom(key,french);
        }
        string PairRoom(bool french = false) =>
            Find(buyer,"held pair capacity",caller => { Rpc.Caller = caller; ReadHeldPairRoom("qa.item1","archive.second",french); });
        string StackRoom(string key,bool french = false) =>
            Find(buyer,"stack capacity",caller => RequestRoom(caller,key,french));
        void DelistedChoices(int page,params string[] expected)
        {
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
            var original = profiles.Get(buyer.Id);
            var prior = delistedStackChoices.Count;
            var token = Guid.NewGuid();
            string Slot(int n) => expected.ElementAtOrDefault(n) ?? "";
            Rpc.Caller = buyer;
            Time.NowDouble++;
            ReadDelistedStackChoices(page,token);
            Check((expected == null ? delistedStackChoices.Count == prior :
                delistedStackChoices.Skip(prior).Single() == (buyer,buyer.Id,token,Slot(0),Slot(1),Slot(2),Slot(3)))
                && Rpc.Recipient == null && ReferenceEquals(original,profiles.Get(buyer.Id))
                && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                "private delisted choices require current approvals and leave the profile unchanged");
        }
        void StackWindow(int min,int max,int page,int count,long units,params string[] ids)
        {
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,lowStackChoices.Count,highStackChoices.Count);
            var original = profiles.Get(buyer.Id);
            var rows = rangeRows.Count;
            var totals = rangeTotals.Count;
            var nonce = Guid.NewGuid();
            var sum = Guid.NewGuid();
            string Slot(int n) => ids.ElementAtOrDefault(n) ?? "";
            Rpc.Caller = buyer;
            Time.NowDouble++;
            RequestStackRange(min,max,page,Guid.Empty);
            RequestStackRange(min,max,page,nonce);
            RequestStackRangeTotals(min,max,Guid.NewGuid());
            Time.NowDouble++;
            RequestStackRangeTotals(min,max,sum);
            Check((count < 0 ? rangeRows.Count == rows && rangeTotals.Count == totals :
                    rangeRows.Skip(rows).Single() == (buyer,buyer.Id,nonce,Slot(0),Slot(1),Slot(2),Slot(3))
                    && rangeTotals.Skip(totals).Single() == (buyer,buyer.Id,sum,count,units))
                && Rpc.Recipient == null && ReferenceEquals(original,profiles.Get(buyer.Id))
                && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,lowStackChoices.Count,highStackChoices.Count),
                $"private stack range {min}..{max} page {page} and totals share cooldown without changing holdings");
        }
        void LowChoices(int maximum,int page,params string[] expected) => QuantityChoices(false,maximum,page,expected);
        void QuantityChoices(bool high,int threshold,int page,params string[] expected)
        {
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
            var original = profiles.Get(buyer.Id);
            var choices = high ? highStackChoices : lowStackChoices;
            var prior = choices.Count;
            var otherCount = (high ? lowStackChoices : highStackChoices).Count;
            Action<int,int,Guid> read = high ? ReadHighStackChoices : ReadLowStackChoices;
            var token = Guid.NewGuid();
            string Slot(int n) => expected.ElementAtOrDefault(n) ?? "";
            Rpc.Caller = buyer;
            Time.NowDouble++;
            read(threshold,page,Guid.Empty);
            read(threshold,page,token);
            read(threshold,page,Guid.NewGuid());
            Check((expected == null ? choices.Count == prior : choices.Skip(prior).Single() == (buyer,buyer.Id,token,Slot(0),Slot(1),Slot(2),Slot(3)))
                && (high ? lowStackChoices : highStackChoices).Count == otherCount
                && Rpc.Recipient == null && ReferenceEquals(original,profiles.Get(buyer.Id))
                && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                "private quantity filter without a purchase, ticket or profile change");
        }
        string Low(Connection who,int cap,int page = 1,bool french = false) =>
            Find(who,"low stacks",caller => { Rpc.Caller = caller; ReadLowStacks(cap,page,french); });
        string Unprotected(Connection who,int page,bool french = false) =>
            Find(who,"unprotected stacks",caller => { Rpc.Caller = caller; ReadUnprotectedStacks(page,french); });
        string Smallest(Connection who,int page,bool french = false) =>
            Find(who,"smallest stacks",caller => { Rpc.Caller = caller; ReadSmallestStacks(page,french); });
        string Largest(Connection who,int page,bool french = false) =>
            Find(who,"largest stacks",caller => { Rpc.Caller = caller; BrowseLargestStacks(page,french); });
        string Summary(Connection who,bool? french = null) =>
            Find(who,"inventory summary",caller => RequestSummary(caller,french));
        Check(Summary(owner) == "Inventory | Units: 0 | Stacks: 0 | Delisted stacks: 0",
            "private default summary for empty inventory");
        Check(Low(owner,1) == "No stacks match this quantity limit."
            && Low(owner,0) == "Invalid maximum quantity or page."
            && Low(owner,9999,9999) == "No items on that page."
            && Low(owner,10000) == "Invalid maximum quantity or page."
            && Low(owner,9999,10000) == "Invalid maximum quantity or page."
            && Low(owner,9999,int.MaxValue,true) == "Quantité maximale ou page invalide.",
            "empty inventory and invalid low-stock bounds are distinct");
        Check(Largest(owner,1,true) == "Votre inventaire est vide.","largest stacks keeps empty holdings private");
        Check(Smallest(owner,1) == "Your inventory is empty." && Smallest(owner,1,true) == "Votre inventaire est vide.",
            "smallest stacks localizes empty holdings");
        Check(Delisted(owner,1) == "No delisted stacks.","empty owner has no delisted stacks");
        const string item = "papermill.notebook × 1";
        Check(Page().EndsWith(item) && Ask(owner, inventory:true).EndsWith("Your inventory is empty."),
            "owner sees unlisted saved product and unrelated account sees no holdings");
        Check(Ask(buyer, advance:0.5) != null && Page(1, 0.125) is null && Page(1, 0.125).EndsWith(item),
            "shop and inventory share the same session cooldown");
        var settings = RpConfig.Current;
        RpConfig.Current = RpSettings.Parse("""{"Modules":{"Inventory":false}}""");
        QuantityChoices(true,1,1,null);
        Check(Page().EndsWith("Inventory is disabled."), "disabled inventory hides holdings");
        Check(Summary(buyer,false) == "Inventory is disabled." && Summary(buyer,true) == "Inventaire désactivé.",
            "disabled inventory hides summary in both languages");
        Check(Delisted(buyer,1,true) == "Inventaire désactivé.","delisted stacks respects inventory switch");
        Check(Low(buyer,1,1,true) == "Inventaire désactivé.","disabled inventory cannot disclose low stock");
        Check(Largest(buyer,1) == "Inventory is disabled.","largest stacks respects inventory switch");
        Check(Find(buyer, "itemcount papermill.notebook") == "Item count unavailable."
            && Find(buyer, "itemcountfr papermill.notebook") == "Quantité indisponible.",
            "disabled inventory hides exact count in either language");
        Check(Find(buyer, "invfind 1 notebook") == "Inventory is disabled."
            && Find(buyer, "invfindfr 1 notebook") == "Inventaire désactivé.", "disabled inventory search hides holdings");
        RpConfig.Current = RpSettings.Parse("""{"Modules":{"Commerce":false}}""");
        Check(Low(buyer,1) == item,"low-stock read does not depend on commerce");
        Check(Delisted(buyer,1) == "Approved catalog unavailable.","disabled commerce cannot classify holdings");
        Check(Page().EndsWith(item) && Find(buyer, "invfind 1 MILL.NOTE") == "Matches: 1 | Pages: 1\n" + item
            && Find(owner, "invfind 1 notebook") == "Matches: 0 | Pages: 0\nNo matching items.", "inventory search uses caller holdings without commerce");
        RpConfig.Current = RpSettings.Parse("""{"Modules":{"Characters":false}}""");
        Check(Page() is null, "disabled characters suppress inventory replies");
        RpConfig.Current = settings;
        buyer.SteamId = 9999;
        Check(Page() is null, "stale inventory identity rejected");
        QuantityChoices(true,1,1,null);
        StackWindow(1,5,1,-1,0);
        buyer.SteamId = purchase.Account;
        Connection.All.Remove(buyer);
        Check(Page() is null, "departed buyer cannot browse");
        Connection.All.Add(buyer);
        CloseProfile(buyer);
        Check(Page() is null, "closed inventory session ignored");

        var longestId = new string('z',32) + "." + new string('a',32);
        LocalStore.Writes.Add(purchase with { Inventory = new Dictionary<string,int> {
            [longestId] = 1, ["archive.second"] = 2, ["qa.item1"] = 4, ["archive.first"] = 1
        } });
        Check(OpenProfile(buyer) && Summary(buyer) ==
            "Inventory | Units: 8 | Stacks: 4 | Delisted stacks: 3\narchive.first, archive.second, " + longestId,
            "summary includes complete maximum-length ID at bound and excludes an approved stack");
        Check(Details(buyer,"qa.item1") == "qa.item1 × 4\nDiscard protection for this session: off\nServer discard protection: off\nCatalog: Approved\nUnit price: $1 | Account limit: 10 | Room under limit: 6\nCatalog estimate for 6 more: $6"
            && Details(buyer,"qa.item1",true) == "qa.item1 × 4\nProtection contre la suppression pour cette session : désactivée\nProtection contre la suppression par le serveur : désactivée\nCatalogue : Approuvé\nPrix unitaire : 1 $ | Limite par compte : 10 | Marge sous la limite : 6\nEstimation au prix catalogue pour 6 unité(s) : 6 $"
            && Details(owner,"qa.item1") == "Item not held." && Details(buyer,"QA.item1",true) == "Objet absent de votre inventaire.",
            "approved detail requires the caller's exact held ID");
        Check(Delisted(buyer,1) == "archive.first × 1\narchive.second × 2\n" + longestId + " × 1",
            "delisted page omits approved stack and retains complete saved IDs");
        ResourceLibrary.OnProductScan = () => Game.ActiveScene = new Scene();
        try
        {
            DelistedChoices(1,null);
            Check(Game.ActiveScene != Scene,"delisted choice discovery crossed a shop scene change");
        }
        finally { ResourceLibrary.OnProductScan = null; Game.ActiveScene = Scene; }
        DelistedChoices(1,"archive.first","archive.second",longestId);
        StackWindow(1,1,1,2,2,"archive.first",longestId);
        LowChoices(2,1,"archive.first",longestId,"archive.second");
        QuantityChoices(true,1,1,"qa.item1","archive.second","archive.first",longestId);
        Check(Low(buyer,2) == "archive.first × 1\n" + longestId + " × 1\narchive.second × 2",
            "inclusive low count orders delisted ties by exact ID");
        Check(Largest(buyer,1) == "qa.item1 × 4\narchive.second × 2\narchive.first × 1\n" + longestId + " × 1",
            "equal counts use ordinal ID despite reverse insertion and missing catalog entries");
        Check(Unprotected(buyer,1) == "qa.item1 × 4\narchive.second × 2\narchive.first × 1\n" + longestId + " × 1"
            && Unprotected(owner,1,true) == "Aucune pile sans protection contre la suppression.",
            "unprotected view keeps withdrawn ties in ordinal order and isolates the empty owner");
        string Estimate(int target,bool french = false,string product = "qa.item1") => Find(buyer,"restock estimate",caller =>
        {
            Rpc.Caller = caller;
            ReadRestockEstimate(product,target,french);
        });
        const string roomEstimate = "qa.item1 × 4 | Target: 9999 | Unit price: $1 | Room under limit: 6\nEstimated within balance: +6 for $6\nUnits short of target: 9989 | Limited by space: 9989 | Limited by budget: 0";
        var estimatePrices = FileSystem.Data.Prices;
        var revisedPrices = JsonSerializer.Deserialize<Dictionary<string,ShopPrice>>(estimatePrices);
        revisedPrices["qa.item1"] = new ShopPrice(2,10);
        var estimateBuyer = profiles.Get(buyer.Id);
        var estimateOutput = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
        Time.NowDouble++;
        Rpc.Caller = buyer;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer),"single desired total targets only the original buyer");
            FileSystem.Data.Prices = JsonSerializer.Serialize(revisedPrices);
            ShopStartup.RefreshCommand(host);
        };
        try
        {
            ReadRestockEstimate("qa.item1",6,true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && estimateOutput == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket)
                && ReferenceEquals(estimateBuyer,profiles.Get(buyer.Id)) && estimateBuyer.Inventory["qa.item1"] == 4
                && !Pending(purchaseQuotes,buyer.Id),"price publication retires the stale single estimate without a debit or quote");
            Check(Estimate(6) == "qa.item1 × 4 | Target: 6 | Unit price: $2 | Room under limit: 6\nEstimated within balance: +2 for $4",
                "fresh estimate prices both missing units at the new approval");
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            FileSystem.Data.Prices = estimatePrices;
            ShopStartup.RefreshCommand(host);
        }
        Check(Estimate(9999) == roomEstimate
            && Estimate(6,true) == "qa.item1 × 4 | Objectif : 6 | Prix unitaire : 1 $ | Marge sous la limite : 6\nEstimation selon le solde : +2 pour 2 $"
            && Estimate(4) == "qa.item1 | Target already met."
            && Estimate(0) == "Invalid target. Choose 1 to 9999."
            && Estimate(10000,true) == "Objectif invalide. Choisissez de 1 à 9999.",
            "restock estimates cap additional units by remaining room and desired total");

        string QuickRestock(string third,bool french = false,string firstSlot = "qa.item3",int? expectedMask = null)
        {
            var current = profiles.Get(buyer.Id);
            var before = (current.Balance,current.Sequence,current.Receipt);
            var held = current.Inventory.ToArray();
            var locks = sessions[buyer.Id].ProtectedDiscards;
            var locked = locks?.ToArray();
            var result = Find(buyer,"quick restock",caller =>
            {
                Rpc.Caller = caller;
                ReadQuickRestock(firstSlot,"qa.item1",third,french);
            });
            if (expectedMask is int mask)
            {
                var request = Guid.NewGuid();
                var count = affordableReplies.Count;
                var snapshot = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
                Time.NowDouble++;
                ReadAffordableQuickSet(request,firstSlot,"qa.item1",third,french);
                Check(affordableReplies.Count == count + 1 && affordableReplies.Last() == (buyer,buyer.Id,request,mask)
                    && Rpc.Recipient == null && snapshot == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                    "affordable slots match original positions in one private typed reply only");
            }
            Check(before == (current.Balance,current.Sequence,current.Receipt) && current.Inventory.SequenceEqual(held)
                && ReferenceEquals(locks,sessions[buyer.Id].ProtectedDiscards) && (locks == null || locks.SetEquals(locked)),
                "quick restock preserves balance, receipt, quantities and protection");
            return result;
        }
        string Plan(string firstId,int firstTarget,string secondId,int secondTarget,bool french = false) =>
            Find(buyer,"two-stack restock",caller =>
            {
                Rpc.Caller = caller;
                ReadRestockList(firstId,firstTarget,secondId,secondTarget,french);
            });
        string TrioEstimate(string third,bool french = false)
        {
            var current = profiles.Get(buyer.Id);
            var before = (current.Balance,current.Sequence,current.Receipt);
            var quantities = current.Inventory.ToArray();
            var result = Find(buyer,"three-stack restock",caller =>
            {
                Rpc.Caller = caller;
                ReadRestockTrio("qa.item1",5,"qa.item3",1,third,1,french);
            });
            Check(before == (current.Balance,current.Sequence,current.Receipt) && current.Inventory.SequenceEqual(quantities),
                "three desired totals leave every stack and receipt unchanged");
            return result;
        }
        void Amounts(Action<Guid> read,(int A,int B,int C)? expected)
        {
            var profile = profiles.Get(buyer.Id);
            var quantities = profile.Inventory.ToArray();
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,profile.Balance,profile.Sequence,profile.Receipt,sessions[buyer.Id].Route.Ticket);
            var nonce = Guid.NewGuid();
            restockAmounts.Clear();
            Time.NowDouble++;
            Rpc.Caller = buyer;
            read(nonce);
            var after = profiles.Get(buyer.Id);
            Check((expected is { } units ? restockAmounts.Single() == (buyer,buyer.Id,nonce,units.A,units.B,units.C) : restockAmounts.Count == 0)
                && Rpc.Recipient == null && quantities.SequenceEqual(after.Inventory)
                && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,after.Balance,after.Sequence,after.Receipt,sessions[buyer.Id].Route.Ticket),
                "typed restock returns only approved quantities privately in slot order without reserving or spending");
        }
        void TrioAmounts(string third,(int,int,int)? expected) =>
            Amounts(nonce => ReadRestockAmounts("qa.item1",5,"qa.item3",1,third,1,nonce),expected);
        TrioAmounts("archive.missing",null);
        TrioAmounts(null,null);
        Amounts(nonce => ReadRestockPairAmounts("qa.item1",5,null,0,nonce),null);
        Amounts(nonce => ReadRestockPairAmounts("qa.item1",5,"qa.item1",1,nonce),null);
        Amounts(nonce => ReadRestockSingleAmount("qa.item1",0,nonce),null);
        Amounts(nonce => ReadRestockSingleAmount("qa.item1",4,nonce),(0,0,0));
        Check(TrioEstimate("qa.item1") == "Choose three distinct products and targets from 1 to 9999."
            && TrioEstimate("archive.missing") == "Estimate unavailable. All three items need approved prices.",
            "the third product cannot duplicate a slot or silently fall back to a pair");
        Check(Plan("qa.item1",5,"qa.item1",6) == "Choose two distinct products and targets from 1 to 9999."
            && Plan("qa.item1",5,"archive.first",1) == "Estimate unavailable. Both items need approved prices.",
            "duplicates and delisted products cannot produce a partial estimate");

        // Four approved units and four delisted units already occupy eight slots.
        try
        {
            RpConfig.Current = RpSettings.Parse("""{"MaxUnitsPerStack":5,"MaxInventoryUnits":11}""");
            Check(Estimate(7) == "qa.item1 × 4 | Target: 7 | Unit price: $1 | Room under limit: 1\nEstimated within balance: +1 for $1\nUnits short of target: 2 | Limited by space: 2 | Limited by budget: 0"
                && Plan("qa.item1",7,"qa.item3",5) ==
                "qa.item1 | Held: 4 | Target: 7 | +1 for $1 | Shortfall: 2 | Stack room: 1 | Limited by space: 2 | Limited by budget: 0\nqa.item3 | Held: 0 | Target: 5 | +2 for $6 | Shortfall: 3 | Total room: 2 | Limited by space: 3 | Limited by budget: 0\nEstimated total: $7 | Nothing reserved.",
                "per-stack limit binds before total units and leaves two units for the second product");
            RpConfig.Current = RpSettings.Parse("""{"MaxUnitsPerStack":3}""");
            Check(Estimate(6) == "qa.item1 × 4 | Target: 6 | Unit price: $1 | Room under limit: 0\nEstimated within balance: +0 for $0\nUnits short of target: 2 | Limited by space: 2 | Limited by budget: 0"
                && Plan("qa.item1",6,"qa.item3",4) ==
                "qa.item1 | Held: 4 | Target: 6 | +0 for $0 | Shortfall: 2 | Stack room: 0 | Limited by space: 2 | Limited by budget: 0\nqa.item3 | Held: 0 | Target: 4 | +3 for $9 | Shortfall: 1 | Stack room: 3 | Limited by space: 1 | Limited by budget: 0\nEstimated total: $9 | Nothing reserved.",
                "excess stock never subtracts units or prevents planning a different stack");
            RpConfig.Current = RpSettings.Parse("""{"MaxUnitsPerStack":12}""");
            Check(Estimate(9999) == roomEstimate,"catalog stock remains tighter than the server stack cap");
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryStacks":5}""");
            var quickAdmission = sessions[buyer.Id];
            var quickOutput = (replies.Count,recipients.Count,affordableReplies.Count,LocalStore.Writes.Count,quickAdmission.Route.Ticket);
            Time.NowDouble++;
            Rpc.Caller = buyer;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"quick estimate selects the original buyer");
                sessions[buyer.Id] = new Session { Owner = buyer };
            };
            try
            {
                ReadQuickRestock("qa.item3","qa.item1","qa.item4",true);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !ReferenceEquals(sessions[buyer.Id],quickAdmission)
                    && quickOutput == (replies.Count,recipients.Count,affordableReplies.Count,LocalStore.Writes.Count,quickAdmission.Route.Ticket)
                    && !Pending(purchaseQuotes,buyer.Id),"replacement admission inherits no estimate, typed response or offer");
            }
            finally { Rpc.OnNextRecipient = null; sessions[buyer.Id] = quickAdmission; }
            Check(QuickRestock("qa.item4") ==
                "qa.item3 | +1 for $3\nqa.item1 | Held × 4\nqa.item4 | Stack count limit reached\nUnits included: 1 | Estimated total: $3 | Common seller not checked.",
                "only the first depleted slot fits the last free stack");
            Check(Plan("qa.item3",2,"qa.item4",1) ==
                "qa.item3 | Held: 0 | Target: 2 | +2 for $6 | Shortfall: 0\nqa.item4 | Held: 0 | Target: 1 | +0 for $0 | Shortfall: 1 | No free stack slots | Limited by space: 1 | Limited by budget: 0\nEstimated total: $6 | Nothing reserved."
                && Plan("qa.item4",1,"qa.item3",2,true) ==
                "qa.item4 | Stock : 0 | Objectif : 1 | +1 pour 4 $ | Manque : 0\nqa.item3 | Stock : 0 | Objectif : 2 | +0 pour 0 $ | Manque : 2 | Aucun emplacement de pile libre | Manque de place : 2 | Budget insuffisant : 0\nTotal estimé : 4 $ | Aucune réservation.",
                "the first new product consumes the last slot once regardless of quantity or request order");
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryStacks":4,"MaxInventoryUnits":9}""");
            Check(Estimate(3,false,"qa.item3") == "qa.item3 | Target: 3 | Stack limit reached. Estimated addition: +0.\nUnits short of target: 3 | Limited by space: 3 | Limited by budget: 0"
                && Estimate(3,true,"qa.item3") == "qa.item3 | Objectif : 3 | Limite de piles atteinte. Estimation : +0.\nUnités manquantes : 3 | Manque de place : 3 | Budget insuffisant : 0",
                "no free stack slot attributes every missing unit to space");
            Check(StackRoom("qa.item3") == "qa.item3 × 0 | Listed | Additional units within limits: 0 | Balance not checked."
                && StackRoom("qa.item1",true) == "qa.item1 × 4 | Au catalogue | Unités supplémentaires selon les limites : 1 | Solde non vérifié."
                && StackRoom("archive.second") == "archive.second × 2 | Unlisted | Additional inventory room only: 1"
                && StackRoom("archive.empty") == "Item neither held nor listed."
                && !Pending(purchaseQuotes,buyer.Id),"private stack room separates existing, new, delisted and missing IDs without an offer");
            Check(PairRoom().StartsWith("qa.item1 and archive.second | One more of each fits: no. Maximum addition: 0 of each. Limited by: total capacity.")
                && !Pending(purchaseQuotes,buyer.Id),"two individually possible additions cannot share the last unit");
            Check(Plan("qa.item3",1,"qa.item1",6) ==
                "qa.item3 | Held: 0 | Target: 1 | +0 for $0 | Shortfall: 1 | No free stack slots | Limited by space: 1 | Limited by budget: 0\nqa.item1 | Held: 4 | Target: 6 | +1 for $1 | Shortfall: 1 | Total room: 1 | Limited by space: 1 | Limited by budget: 0\nEstimated total: $1 | Nothing reserved.",
                "a blocked new stack leaves the last unit available to an existing stack");
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryUnits":10}""");
            foreach (var interruptedEstimate in new Action[]
            {
                () => ReadRestockAmounts("qa.item1",5,"qa.item3",1,"qa.item4",1,Guid.NewGuid()),
                () => ReadAffordableQuickSet(Guid.NewGuid(),"qa.item3","qa.item1","qa.item4",false),
                () => ReadQuickRestock("qa.item3","qa.item1","qa.item4",false),
                // Only qa.item1 changes within the pair. Exercise each position independently.
                () => ReadHeldPairRoom("qa.item1","archive.first",false),
                () => ReadHeldPairRoom("archive.first","qa.item1",true)
            })
            {
                var stock = new Dictionary<string,int>(profiles.Get(buyer.Id).Inventory);
                profiles.WithRoomHoldings(buyer.Id,stock,() =>
                {
                    var prior = (restockAmounts.Count,affordableReplies.Count,replies.Count,LocalStore.Writes.Count);
                    Time.NowDouble++;
                    Rpc.Caller = buyer;
                    Rpc.OnNextRecipient = viewer =>
                    {
                        Check(ReferenceEquals(viewer,buyer),"inventory estimate targets only the buyer");
                        stock["qa.item1"]++;
                        stock["archive.second"]--;
                    };
                    try
                    {
                        interruptedEstimate();
                        Check(stock["qa.item1"] == 5 && stock["archive.second"] == 1 && stock["archive.first"] == 1
                            && stock.Values.Sum() == 8 && Rpc.OnNextRecipient == null
                            && Rpc.Recipient == null && prior == (restockAmounts.Count,affordableReplies.Count,replies.Count,LocalStore.Writes.Count),
                            "changed requested quantity retires the estimate even with identical unit and stack usage");
                    }
                    finally { Rpc.OnNextRecipient = null; }
                });
            }
            TrioAmounts("qa.item4",(1,1,0));
            Amounts(nonce => ReadRestockPairAmounts("qa.item1",5,"qa.item3",1,nonce),(1,1,0));
            Amounts(nonce => ReadRestockSingleAmount("qa.item1",8,nonce),(2,0,0));
            Check(TrioEstimate("qa.item4",true) ==
                "qa.item1 | Stock : 4 | Objectif : 5 | +1 pour 1 $ | Manque : 0\nqa.item3 | Stock : 0 | Objectif : 1 | +1 pour 3 $ | Manque : 0\nqa.item4 | Stock : 0 | Objectif : 1 | +0 pour 0 $ | Manque : 1 | Marge totale : 0 | Manque de place : 1 | Budget insuffisant : 0\nTotal estimé : 4 $ | Aucune réservation.",
                "first two targets consume both free units before the third");
            Check(PairRoom(true).StartsWith("qa.item1 et archive.second | Une unité de chaque : oui. Ajout maximal : 1 de chaque. Limite : capacité totale.")
                && !Pending(purchaseQuotes,buyer.Id),"exactly two free units fit one pair without a purchase offer");
            Check(Plan("qa.item1",5,"qa.item3",2) ==
                "qa.item1 | Held: 4 | Target: 5 | +1 for $1 | Shortfall: 0\nqa.item3 | Held: 0 | Target: 2 | +1 for $3 | Shortfall: 1 | Total room: 1 | Limited by space: 1 | Limited by budget: 0\nEstimated total: $4 | Nothing reserved."
                && Plan("qa.item3",2,"qa.item1",5,true) ==
                "qa.item3 | Stock : 0 | Objectif : 2 | +2 pour 6 $ | Manque : 0\nqa.item1 | Stock : 4 | Objectif : 5 | +0 pour 0 $ | Manque : 1 | Marge totale : 0 | Manque de place : 1 | Budget insuffisant : 0\nTotal estimé : 6 $ | Aucune réservation.",
                "restock shares two free units in displayed order, including a first acquisition");
            Check(Estimate(9) == "qa.item1 × 4 | Target: 9 | Unit price: $1\nRoom under product limit: 6 | Free inventory units: 2\nEstimated total within balance and limits: 6 (+2 for $2)\nUnits short of target: 3 | Limited by space: 3 | Limited by budget: 0"
                && Estimate(6) == "qa.item1 × 4 | Target: 6 | Unit price: $1 | Room under limit: 6\nEstimated within balance: +2 for $2",
                "total room binds first while an exact fit preserves ordinary wording");
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryUnits":16}""");
            Check(Estimate(9999) == "qa.item1 × 4 | Target: 9999 | Unit price: $1\nRoom under product limit: 6 | Free inventory units: 8\nEstimated total within balance and limits: 10 (+6 for $6)\nUnits short of target: 9989 | Limited by space: 9989 | Limited by budget: 0",
                "product limit still caps the attainable total when more inventory space remains");
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryUnits":7}""");
            TrioAmounts("qa.item4",(0,0,0));
            Amounts(nonce => ReadRestockPairAmounts("qa.item1",5,"qa.item3",1,nonce),(0,0,0));
            Amounts(nonce => ReadRestockSingleAmount("qa.item1",8,nonce),(0,0,0));
            Check(Estimate(9,true) == "qa.item1 × 4 | Objectif : 9 | Prix unitaire : 1 $\nMarge pour ce produit : 6 | Places libres dans l’inventaire : 0\nTotal estimé selon le solde et les limites : 4 (+0 pour 0 $)\nUnités manquantes : 5 | Manque de place : 5 | Budget insuffisant : 0",
                "lowered total limit cannot turn a restock estimate into a negative adjustment");
        }
        finally { RpConfig.Current = settings; }
        var originalBuyer = profiles.Get(buyer.Id);
        var originalSession = sessions[buyer.Id];
        LocalStore.Writes.Add(originalBuyer with { Balance = 3 });
        var beforeEstimate = (replies.Count,recipients.Count,LocalStore.Writes.Count);
        ResourceLibrary.OnProductScan = () =>
        {
            ResourceLibrary.OnProductScan = null;
            profiles.Close(purchase.Account,buyer.Id);
            profiles.Open(purchase.Account,buyer.Id,0);
        };
        Time.NowDouble++;
        Rpc.Caller = buyer;
        ReadRestockEstimate("qa.item1",9999,false);
        Check(ResourceLibrary.OnProductScan == null && ReferenceEquals(originalSession,sessions[buyer.Id])
            && !ReferenceEquals(originalBuyer,profiles.Get(buyer.Id)) && profiles.Get(buyer.Id)?.Balance == 3
            && beforeEstimate == (replies.Count,recipients.Count,LocalStore.Writes.Count)
            && Estimate(9999) == "qa.item1 × 4 | Target: 9999 | Unit price: $1 | Room under limit: 6\nEstimated within balance: +3 for $3 | Remaining budget: $3 | For +6, need $3 more\nUnits short of target: 9992 | Limited by space: 9989 | Limited by budget: 3"
            && profiles.Get(buyer.Id).Inventory["qa.item1"] == 4 && profiles.Get(buyer.Id).Balance == 3,
            "profile turnover alone suppresses the old estimate and retry uses the new balance without spending");
        Check(Estimate(8) == "qa.item1 × 4 | Target: 8 | Unit price: $1 | Room under limit: 6\nEstimated within balance: +3 for $3 | Remaining budget: $3 | For +4, need $1 more\nUnits short of target: 1 | Limited by space: 0 | Limited by budget: 1"
            && !Pending(purchaseQuotes,buyer.Id),"budget alone leaves one missing unit without reserving a purchase");
        try
        {
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryStacks":5}""");
            Check(QuickRestock("qa.item3",firstSlot:"qa.item4",expectedMask:4) ==
                "qa.item4 | +1 for $4\nqa.item1 | Held × 4\nqa.item3 | Alternative: +1 for $3\nUnits included: 1 | Estimated total: $4 | Short by $1\nWithin-budget estimate | Slots: 3 | $3 | Common seller not checked."
                && QuickRestock("qa.item3",true,"qa.item4",4) ==
                "qa.item4 | +1 pour 4 $\nqa.item1 | En stock × 4\nqa.item3 | Autre choix : +1 pour 3 $\nUnités incluses : 1 | Total estimé : 4 $ | Manque : 1 $\nEstimation selon le solde | Emplacements : 3 | 3 $ | Vendeur commun non vérifié.",
                "unaffordable first item leaves the last free stack for slot three at exact balance");
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryUnits":12}""");
            var quickShop = ShopStartup.Get(Scene);
            Check(quickShop.TryGet("qa.item1",out var quickProduct,out var quickPrice),"existing quote product approved");
            var quickOffer = purchaseQuotes.Issue(buyer.Id,profiles.Get(buyer.Id),quickProduct,quickPrice,
                RpConfig.Current,RealTime.NowDouble,quickShop.ApprovalIdentity("qa.item1"));
            var priorLocks = originalSession.ProtectedDiscards;
            originalSession.ProtectedDiscards = new(StringComparer.Ordinal) { "qa.item3" };
            try
            {
                TrioAmounts("qa.item4",(1,0,0));
                Check(TrioEstimate("qa.item4") ==
                    "qa.item1 | Held: 4 | Target: 5 | +1 for $1 | Shortfall: 0\nqa.item3 | Held: 0 | Target: 1 | +0 for $0 | Shortfall: 1 | Remaining budget: $2 | For +1, need $1 more | Limited by space: 0 | Limited by budget: 1\nqa.item4 | Held: 0 | Target: 1 | +0 for $0 | Shortfall: 1 | Remaining budget: $2 | For +1, need $2 more | Limited by space: 0 | Limited by budget: 1\nEstimated total: $1 | Nothing reserved."
                    && originalSession.ProtectedDiscards.SetEquals(["qa.item3"]),
                    "unaffordable second slot leaves the same two dollars for the third and preserves protection");
                Check(quickOffer != null && QuickRestock("qa.item4",expectedMask:1) ==
                    "qa.item3 | +1 for $3\nqa.item1 | Held × 4\nqa.item4 | +1 for $4\nUnits included: 2 | Estimated total: $7 | Short by $4\nWithin-budget estimate | Slots: 1 | $3 | Common seller not checked."
                    && QuickRestock("archive.missing",true,expectedMask:1) ==
                    "qa.item3 | +1 pour 3 $\nqa.item1 | En stock × 4\narchive.missing | Hors catalogue\nUnités incluses : 1 | Total estimé : 3 $ | Vendeur commun non vérifié.",
                    "estimate prices one per depleted approved slot without buying or charging for delisted products");
                ResourceLibrary.OnProductScan = () => throw new InvalidOperationException("quick restock scan interrupted");
                Check(QuickRestock("archive.missing",expectedMask:0) ==
                    "qa.item3 | Catalog unavailable\nqa.item1 | Held × 4\narchive.missing | Catalog unavailable\nUnits included: 0 | Estimated total: $0 | Common seller not checked."
                    && ReferenceEquals(quickOffer,purchaseQuotes.Take(buyer.Id,quickOffer.Code.ToString("N"),RealTime.NowDouble)),
                    "failed discovery does not reuse stale prices, infer delisting or replace an existing quote");
            }
            finally
            {
                ResourceLibrary.OnProductScan = null;
                originalSession.ProtectedDiscards = priorLocks;
            }
            Check(Estimate(9) == "qa.item1 × 4 | Target: 9 | Unit price: $1\nRoom under product limit: 6 | Free inventory units: 4\nEstimated total within balance and limits: 7 (+3 for $3) | Remaining budget: $3 | For +4, need $1 more\nUnits short of target: 2 | Limited by space: 1 | Limited by budget: 1"
                && Estimate(9,true) == "qa.item1 × 4 | Objectif : 9 | Prix unitaire : 1 $\nMarge pour ce produit : 6 | Places libres dans l’inventaire : 4\nTotal estimé selon le solde et les limites : 7 (+3 pour 3 $) | Budget restant : 3 $ | Pour +4, il manque 1 $\nUnités manquantes : 2 | Manque de place : 1 | Budget insuffisant : 1",
                "balance can bind before either unit limit");
            Check(Plan("qa.item1",5,"qa.item4",5,true) ==
                "qa.item1 | Stock : 4 | Objectif : 5 | +1 pour 1 $ | Manque : 0\nqa.item4 | Stock : 0 | Objectif : 5 | +0 pour 0 $ | Manque : 5 | Marge totale : 3 | Budget restant : 2 $ | Pour +3, il manque 10 $ | Manque de place : 2 | Budget insuffisant : 3\nTotal estimé : 1 $ | Aucune réservation.",
                "mixed shortage prices only the three units that fit after the first allocation");
            Check(Plan("qa.item1",6,"qa.item3",1) ==
                "qa.item1 | Held: 4 | Target: 6 | +2 for $2 | Shortfall: 0\nqa.item3 | Held: 0 | Target: 1 | +0 for $0 | Shortfall: 1 | Remaining budget: $1 | For +1, need $2 more | Limited by space: 0 | Limited by budget: 1\nEstimated total: $2 | Nothing reserved."
                && Plan("qa.item3",1,"qa.item1",6) ==
                "qa.item3 | Held: 0 | Target: 1 | +1 for $3 | Shortfall: 0\nqa.item1 | Held: 4 | Target: 6 | +0 for $0 | Shortfall: 2 | Remaining budget: $0 | For +2, need $2 more | Limited by space: 0 | Limited by budget: 2\nEstimated total: $3 | Nothing reserved."
                && profiles.Get(buyer.Id).Balance == 3 && profiles.Get(buyer.Id).Inventory["qa.item1"] == 4
                && !profiles.Get(buyer.Id).Inventory.ContainsKey("qa.item3"),
                "reversing priority reallocates the same three dollars without reserving funds or adding items");
        }
        finally { RpConfig.Current = settings; }
        CloseProfile(buyer);
        LocalStore.Writes.Add(purchase with { Inventory = new Dictionary<string,int> { ["qa.item1"] = 11 } });
        Check(OpenProfile(buyer) && Details(buyer,"qa.item1") == "qa.item1 × 11\nDiscard protection for this session: off\nServer discard protection: off\nCatalog: Approved\nUnit price: $1 | Account limit: 10 | Room under limit: 0"
            && Details(buyer,"qa.item1",true) == "qa.item1 × 11\nProtection contre la suppression pour cette session : désactivée\nProtection contre la suppression par le serveur : désactivée\nCatalogue : Approuvé\nPrix unitaire : 1 $ | Limite par compte : 10 | Marge sous la limite : 0",
            "over-limit holdings keep the current price with no negative room or purchase estimate");
        ResourceLibrary.OnProductScan = () => throw new InvalidOperationException("detail approval interrupted");
        try
        {
            Check(Details(buyer,"qa.item1") == "qa.item1 × 11\nDiscard protection for this session: off\nServer discard protection: off\nCatalog: Unknown",
                "lost approval read cannot return a previously inspected price");
        }
        finally { ResourceLibrary.OnProductScan = null; }
        CloseProfile(buyer);
        var items = Enumerable.Range(1, 5).Reverse().ToDictionary(i => "archive.item" + i, i => i);
        LocalStore.Writes.Add(purchase with { Inventory = items });
        Check(OpenProfile(buyer), "multi-page inventory fixture");
        const string summaryEn = "Inventory | Units: 15 | Stacks: 5";
        const string summaryFr = "Inventaire | Unités : 15 | Piles : 5";
        const string summaryIds = "\narchive.item1, archive.item2, archive.item3";
        const string listedSummary = summaryEn + " | Delisted stacks: 5" + summaryIds + " (+2 more)";
        Check(Summary(buyer,false) == listedSummary
            && Summary(buyer,true) == summaryFr + " | Piles hors catalogue : 5" + summaryIds + " (+2 de plus)",
            "private summary bounds reverse-inserted delisted IDs in both languages");
        var summaryStock = new Dictionary<string,int>(items);
        profiles.WithRoomHoldings(buyer.Id,summaryStock,() =>
        {
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
            Time.NowDouble++;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"whole inventory summary selects the original buyer");
                // Keep the displayed three IDs, total units, stack count and delisted count identical.
                summaryStock.Add("archive.item6",summaryStock["archive.item4"]);
                summaryStock.Remove("archive.item4");
            };
            try
            {
                RequestSummary(buyer,true);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !summaryStock.ContainsKey("archive.item4")
                    && summaryStock["archive.item6"] == 4 && summaryStock.Count == 5 && summaryStock.Values.Sum() == 15
                    && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                    "a different positive ID retires the summary even when all displayed totals stay identical");
            }
            finally { Rpc.OnNextRecipient = null; }
            Check(Summary(buyer,false) == listedSummary,"fresh summary accepts the replacement stack outside the displayed IDs");
        });
        DelistedChoices(1,"archive.item1","archive.item2","archive.item3","archive.item4");
        void ShiftPage(Action interrupted,Action fresh)
        {
            var copy = new Dictionary<string,int>(items);
            profiles.WithRoomHoldings(buyer.Id,copy,() =>
            {
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,buyer),"page targets the current buyer");
                    copy.Remove("archive.item1");
                };
                try
                {
                    interrupted();
                    Check(!copy.ContainsKey("archive.item1") && Rpc.OnNextRecipient == null,
                        "a skipped holding was removed during delivery");
                    fresh();
                }
                finally { Rpc.OnNextRecipient = null; }
            });
        }
        ShiftPage(() =>
        {
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
            Check(Page(2) == null && Rpc.Recipient == null
                && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                "ordinary inventory suppresses a shifted second page without writing or rotating the ticket");
        },() => Check(Page(2) == ReplyStatus(buyer) + "No items on that page.",
            "fresh ordinary inventory page two is empty after the fifth stack moves to page one"));
        ShiftPage(() => DelistedChoices(2,null),() => DelistedChoices(2));
        ShiftPage(() =>
        {
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
            Time.NowDouble++;
            RequestDelisted(buyer,2,true);
            Check(Rpc.Recipient == null && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                "removing a skipped holding retires the plain second page without a fallback or write");
        },() => Check(Delisted(buyer,2) == "No items on that page.",
            "fresh second page is empty after four remaining delisted stacks fit on page one"));
        var activeShop = ShopStartup.Get(Scene);
        var priorCatalog = activeShop.CatalogIdentity;
        Rpc.OnNextRecipient = _ => ShopStartup.RefreshCommand(host);
        try
        {
            DelistedChoices(2,null);
            Check(Rpc.OnNextRecipient == null && ReferenceEquals(activeShop,ShopStartup.Get(Scene))
                && priorCatalog != null && activeShop.CatalogIdentity != null && !ReferenceEquals(priorCatalog,activeShop.CatalogIdentity),
                "same shop republishes identical rows under a different catalog");
        }
        finally { Rpc.OnNextRecipient = null; }
        DelistedChoices(2,"archive.item5");
        DelistedChoices(3);
        ResourceLibrary.OnProductScan = () => throw new InvalidOperationException("interrupted summary catalog");
        try
        {
            Check(Details(buyer,"archive.item2") == "archive.item2 × 2\nDiscard protection for this session: off\nServer discard protection: off\nCatalog: Unknown",
                "failed discovery does not imply delisting on private inspection");
            Check(Delisted(buyer,1,true) == "Catalogue approuvé indisponible.","failed scan cannot classify held items");
            DelistedChoices(1,null);
            Check(Summary(buyer) == summaryEn && Summary(buyer,true) == summaryFr,
                "failed discovery gives totals without inferring delisted holdings");
        }
        finally { ResourceLibrary.OnProductScan = null; }
        Check(Summary(buyer) == listedSummary,"summary recovers after catalog discovery resumes");
        var writes = LocalStore.Writes.Count;
        Check(Page().EndsWith("archive.item1 × 1\narchive.item2 × 2\narchive.item3 × 3\narchive.item4 × 4\nNext page: rp_inventory 2")
            && Page(2).EndsWith("archive.item5 × 5") && Page(3).EndsWith("No items on that page."),
            "ordinal four-item pages include orphan IDs once");
        Check(Page(int.MinValue).EndsWith("Use rp_inventory 1 to browse.")
            && Page(int.MaxValue).EndsWith("Use rp_inventory 1 to browse.")
            && Page(int.MaxValue / 4).EndsWith("No items on that page."), "inventory page arithmetic bounded");
        const string firstFour = "archive.item1 × 1\narchive.item2 × 2\narchive.item3 × 3\narchive.item4 × 4";
        Check(Delisted(buyer,1) == firstFour + "\nNext page: 2" && Delisted(buyer,1,true) == firstFour + "\nPage suivante : 2"
            && Delisted(buyer,2) == "archive.item5 × 5" && Delisted(buyer,3) == "No items on that page."
            && Delisted(buyer,0) == "Invalid page." && Delisted(buyer,int.MaxValue,true) == "Page invalide.",
            "recovered catalog yields bounded ordinal delisted pages");
        Check(Find(buyer, "invfind 1 ITEM") == "Matches: 5 | Pages: 2\n" + firstFour + "\nNext page: rp invfind 2 ITEM"
            && Find(buyer, "invfindfr 1 ITEM") == "Résultats : 5 | Pages : 2\n" + firstFour + "\nPage suivante : rp invfindfr 2 ITEM"
            && Find(buyer, "invfindfr 2 ITEM") == "Résultats : 5 | Pages : 2\narchive.item5 × 5"
            && Find(buyer, "invfind 1 .item5") == "Matches: 1 | Pages: 1\narchive.item5 × 5"
            && Find(buyer, "invfindfr 9999 item") == "Résultats : 5 | Pages : 2\nAucun objet correspondant.",
            "inventory search filters unmounted holdings before ordinal paging");
        foreach (var invalid in new[] { "0 item", "01 item", "10000 item", "1 ", "1 two words", "1 a\tb", "1 *", "1 " + new string('a',49) })
            Check(Find(buyer, "invfind " + invalid) == "Invalid inventory search."
                && Find(buyer, "invfindfr " + invalid) == "Recherche invalide.", "inventory search rejects " + invalid);
        Check(Find(buyer, "itemcount archive.item5") == "archive.item5 × 5"
            && Find(buyer, "itemcountfr archive.item") == "archive.item × 0"
            && Find(buyer, "itemcount Archive.item5") == "Item count unavailable."
            && Find(buyer, "itemcountfr archive.item5 extra") == "Quantité indisponible.",
            "exact count supports unmounted holdings and rejects noncanonical IDs");
        const string labels = InventoryLabelsConfig.Path;
        FileSystem.Data[labels] = """
            {"archive.item1":{"English":"Book","French":"Livre","Aliases":["Red cover"],"FrenchAliases":["Étiqueté"]},
             "archive.item2":{"English":"Notebook","Aliases":["Ledger"]},
             "archive.item3":{"English":"School","French":"École","Aliases":["Academy"]},
             "archive.item4":{"English":"Heart","French":"cœur"},
             "archive.item5":{"English":"Stamp","Tags":["coeur"]},
             "archive.missing":{"English":"Book"}}
            """;
        Check(Find(buyer, "invfind 1 BOOK") == "Matches: 2 | Pages: 1\narchive.item1 × 1 — Book\narchive.item2 × 2 — Notebook"
            && Find(buyer, "invfindfr 1 book") == "Résultats : 1 | Pages : 1\narchive.item2 × 2 — Notebook"
            && Find(buyer, "invfindfr 1 liv") == "Résultats : 1 | Pages : 1\narchive.item1 × 1 — Livre"
            && Find(owner, "invfindfr 1 liv") == "Résultats : 0 | Pages : 0\nAucun objet correspondant.",
            "inventory label lookup only searches selected language and caller holdings");
        Check(Find(buyer,"invfind 1 red") == "Matches: 1 | Pages: 1\narchive.item1 × 1 — Book"
            && Find(buyer,"invfindfr 1 red") == "Résultats : 0 | Pages : 0\nAucun objet correspondant."
            && Find(buyer,"invfindfr 1 etiquete") == "Résultats : 1 | Pages : 1\narchive.item1 × 1 — Livre"
            && Find(buyer,"invfindfr 1 academy") == "Résultats : 1 | Pages : 1\narchive.item3 × 3 — École"
            && Find(owner,"invfindfr 1 academy") == "Résultats : 0 | Pages : 0\nAucun objet correspondant.",
            "French aliases override English or fall back independently of the display label and caller holdings");
        Check(Find(buyer, "French inventory fallback", who => Localized(who, 2, true)) == "archive.item5 × 5 — Stamp",
            "localized inventory falls back to English without displaying tags");
        const string school = "Résultats : 1 | Pages : 1\narchive.item3 × 3 — École";
        Check(Find(buyer, "invfindfr 1 École") == school && Find(buyer, "invfindfr 1 école") == school
            && Find(buyer, "invfindfr 1 ecole") == school
            && Find(buyer, "invfind 1 école") == "Matches: 0 | Pages: 0\nNo matching items.",
            "French label search preserves the original spelling with or without accents");
        Check(Find(buyer, "invfindfr 1 coeur") == "Résultats : 2 | Pages : 1\narchive.item4 × 4 — cœur\narchive.item5 × 5 — Stamp"
            && Find(buyer, "invfindfr 1 cœur") == "Résultats : 1 | Pages : 1\narchive.item4 × 4 — cœur"
            && Find(buyer, "invfindfr 1 archive.itèm4") == "Résultats : 0 | Pages : 0\nAucun objet correspondant.",
            "French ligatures match labels while tags and saved IDs remain literal");
        FileSystem.Data[labels] = """
            {"archive.item1":{"English":"Item1 kit","Tags":["item1","item1-kit","set"],"Aliases":["Item1 bundle"]},
             "archive.item2":{"English":"Map","Tags":["set"]},
             "archive.item3":{"English":"Pass","Tags":["set","item1"]},
             "archive.item4":{"English":"Key","Tags":["set"]},
             "archive.item5":{"English":"Stamp","Tags":["set"]},
             "archive.missing":{"English":"Missing","Tags":["set","item1"]}}
            """;
        Check(Find(buyer, "invfind 1 ITEM1") == "Matches: 2 | Pages: 1\narchive.item1 × 1 — Item1 kit\narchive.item3 × 3 — Pass",
            "inventory tag, label and ID overlap counts once and excludes unrelated or unowned IDs");
        Check(Find(buyer, "invfind 1 set") == "Matches: 5 | Pages: 2\narchive.item1 × 1 — Item1 kit\narchive.item2 × 2 — Map\narchive.item3 × 3 — Pass\narchive.item4 × 4 — Key\nNext page: rp invfind 2 set"
            && Find(buyer, "invfindfr 2 SET") == "Résultats : 5 | Pages : 2\narchive.item5 × 5 — Stamp",
            "inventory tag pages include every unmounted holding in ordinal order");
        void TaggedChoices(string tag,int page,params string[] expected)
        {
            Time.NowDouble++;
            Rpc.Caller = buyer;
            var token = Guid.NewGuid();
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
            string Slot(int index) => expected.ElementAtOrDefault(index) ?? "";
            taggedStackChoices.Clear();
            ReadTaggedStackChoices(tag,page,token);
            Check((expected == null ? taggedStackChoices.Count == 0 :
                taggedStackChoices.Single() == (buyer,buyer.Id,token,Slot(0),Slot(1),Slot(2),Slot(3)))
                && Rpc.Recipient == null && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                "private exact held tag page without text, writes or route changes");
        }
        var tagSource = FileSystem.Data[labels];
        var tagVisit = sessions[buyer.Id];
        var savedLocks = tagVisit.ProtectedDiscards;
        var scannedShop = false;
        try
        {
            tagVisit.ProtectedDiscards = new(StringComparer.Ordinal) { "archive.item3" };
            ResourceLibrary.OnProductScan = () => scannedShop = true;
            TaggedChoices("set",1,"archive.item1","archive.item2","archive.item3","archive.item4");
            TaggedChoices("set",2,"archive.item5");
            ShiftPage(() => TaggedChoices("set",2,null),() => TaggedChoices("set",2));
            TaggedChoices("set",3);
            TaggedChoices("item1",1,"archive.item1","archive.item3");
            TaggedChoices("item1-",1);
            TaggedChoices("ITEM1",1,null);
            TaggedChoices("set",10000,null);
            profiles.WithRoomHoldings(buyer.Id,new Dictionary<string,int> { ["archive.item1"] = 0, ["archive.item3"] = 2 },
                () => TaggedChoices("item1",1,"archive.item3"));
            Check(!scannedShop && tagVisit.ProtectedDiscards.SetEquals(["archive.item3"]),
                "tag lookup includes protected delisted holdings independently of shop discovery");
            FileSystem.Data[labels] = "{";
            TaggedChoices("set",1,null);
            Check(Find(buyer,"unavailable tag summary",who =>
            {
                Rpc.Caller = who;
                ReadHeldTagSummary("set",false);
            }) == "Inventory tags unavailable.","failed tag refresh cannot return retained labels");
            var tagPublication = inventoryLabels.ActiveSnapshot;
            var tagOutput = (replies.Count,recipients.Count,taggedStackChoices.Count,LocalStore.Writes.Count,tagVisit.Route.Ticket);
            Time.NowDouble++;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer) && ReferenceEquals(tagPublication,inventoryLabels.ActiveSnapshot),
                    "unavailable tag summary targets its original buyer and publication");
                FileSystem.Data[labels] = tagSource.Replace("Stamp","Seal");
                Check(inventoryLabels.TryRefresh(out _) && !ReferenceEquals(tagPublication,inventoryLabels.ActiveSnapshot)
                    && inventoryLabels.Get("archive.item5",false) == "Seal",
                    "new label publication leaves held tag membership unchanged");
            };
            try
            {
                Rpc.Caller = buyer;
                ReadHeldTagSummary("set",true);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && tagOutput == (replies.Count,recipients.Count,taggedStackChoices.Count,LocalStore.Writes.Count,tagVisit.Route.Ticket),
                    "a new label publication retires stale unavailable text without a fallback");
            }
            finally { Rpc.OnNextRecipient = null; }
            TaggedChoices("set",2,"archive.item5");
            FileSystem.Data[labels] = tagSource;
            var previousProfile = profiles.Get(buyer.Id);
            FileSystem.Data.DuringInventoryRead = () =>
            {
                profiles.Close(purchase.Account,buyer.Id);
                profiles.Open(purchase.Account,buyer.Id,0);
            };
            TaggedChoices("set",1,null);
            Check(FileSystem.Data.DuringInventoryRead == null && !ReferenceEquals(previousProfile,profiles.Get(buyer.Id)),
                "profile replaced during tag refresh suppresses the prior selection");
            TaggedChoices("set",2,"archive.item5");
            ResourceLibrary.OnProductScan = null;
            var tagStock = new Dictionary<string,int>(items);
            profiles.WithRoomHoldings(buyer.Id,tagStock,() =>
            {
                var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,tagVisit.Route.Ticket);
                Time.NowDouble++;
                Rpc.Caller = buyer;
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,buyer),"tag totals select the original buyer");
                    (tagStock["archive.item1"],tagStock["archive.item2"]) = (tagStock["archive.item2"],tagStock["archive.item1"]);
                };
                try
                {
                    ReadHeldTagSummary("set",true);
                    Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && tagStock["archive.item1"] == 2
                        && tagStock["archive.item2"] == 1 && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,tagVisit.Route.Ticket),
                        "changed tag quantities invalidate delivery even with identical aggregate counts");
                }
                finally { Rpc.OnNextRecipient = null; }
                Check(Find(buyer,"fresh tag totals",who =>
                {
                    Rpc.Caller = who;
                    ReadHeldTagSummary("set",false);
                }) == "Tag set | Units: 15 | Stacks: 5\nStacks protected by you: 1 | By server: 0\nDelisted stacks: 5",
                    "fresh totals preserve the personal lock across the quantity swap");
            });
        }
        finally
        {
            FileSystem.Data.DuringInventoryRead = null;
            FileSystem.Data[labels] = tagSource;
            ResourceLibrary.OnProductScan = null;
            tagVisit.ProtectedDiscards = savedLocks;
        }
        FileSystem.Data[labels] = """
            {"archive.item1":{"English":"Book","French":"Livre","CountNote":"Read","FrenchCountNote":"Lire"},
             "archive.item2":{"English":"Map","French":"Carte","CountNote":"Fold"}}
            """;
        Check(Find(buyer, "itemcount archive.item1") == "archive.item1 × 1 — Book\nRead"
            && Find(buyer, "itemcountfr archive.item2") == "archive.item2 × 2 — Carte\nFold"
            && Find(owner, "itemcountfr archive.item1") == "archive.item1 × 0",
            "only positive counts include labels and selected or fallback notes");
        const string goals = CollectionGoalsConfig.Path;
        Check(Find(buyer, "collection 1") == "Collection unavailable.", "missing collection policy is off");
        FileSystem.Data[goals] = """
            {"Enabled":true,"Goals":{
              "city.z":{"Title":"Kit","Targets":{"archive.item5":3}},
              "city.a":{"Title":"Set","FrenchTitle":"Série","Targets":{"archive.none":2,"archive.item5":1,"archive.item1":3}}}}
            """;
        var config = new CollectionGoalsConfig();
        Check(config.TryRefresh(out _) && config.Enabled, "initial goals refresh");
        var accepted = config.Goals;
        var nestedRejected = false;
        FileSystem.Data.DuringInventoryRead = () => nestedRejected = !config.TryRefresh(out _) && !config.TryReload(out _);
        var source = FileSystem.Data[goals];
        FileSystem.Data[goals] = new string(source.ToCharArray());
        Check(config.TryRefresh(out _) && nestedRejected && ReferenceEquals(accepted, config.Goals),
            "goals reread exact source once, reject nested loads and reuse validated entries");
        FileSystem.Data.Remove(goals);
        Check(!config.TryRefresh(out _) && ReferenceEquals(accepted, config.Goals), "goals deletion fails closed");
        FileSystem.Data[goals] = source;
        Check(config.TryReload(out _) && !ReferenceEquals(accepted, config.Goals), "forced goals reload rebuilds identical source");
        var sourced = source.Replace("\"FrenchTitle\":\"Série\"", """
            "FrenchTitle":"Série","Sources":{"archive.item1":"Library","archive.none":"Market","archive.item5":"Depot"},
            "FrenchSources":{"archive.item1":"Bibliothèque"}
            """);
        FileSystem.Data[goals] = sourced;
        Check(config.TryRefresh(out _) && config.Goals[0].GetSource("archive.item1", true) == "Bibliothèque"
            && config.Goals[0].GetSource("archive.none", true) == "Market" && config.Goals[0].GetSource("archive.ITEM1", false) == null,
            "collection sources exact keys with per-product language fallback");
        var acceptedSources = config.Goals;
        foreach (var bad in new[] { sourced.Replace("archive.none\":\"Market", "archive.extra\":\"Market"),
            sourced.Replace("archive.none\":\"Market", "archive.item1\":\"Market"),
            sourced.Replace("\"archive.item1\":\"Library\",", "") })
        {
            FileSystem.Data[goals] = bad;
            Check(!config.TryRefresh(out _) && ReferenceEquals(acceptedSources, config.Goals),
                "unknown, duplicate or translation-only target retains prior sources");
        }
        FileSystem.Data[goals] = sourced;
        Check(Find(buyer, "sources 1") == "Sources — Set\narchive.item1 × 2 — Library\narchive.none × 2 — Market"
            && Find(buyer, "sourcesfr 1") == "Sources — Série\narchive.item1 × 2 — Bibliothèque\narchive.none × 2 — Market"
            && Find(buyer, "sourcesfr 2") == "Sources — Kit\nCollection complète."
            && Find(owner, "sources 2") == "Sources — Kit\narchive.item5 × 3 — No hint.",
            "only private outstanding quantities and approved hints, no stock or purchase claims");
        const string tracked = "Tracked collection — Set\narchive.item1 × 2\narchive.none × 2";
        Check(Find(buyer, "track 1") == tracked && Find(owner, "tracked") == "No tracked collection.",
            "tracking only applies to initiating session");
        FileSystem.Data[goals] = sourced.Replace("city.z", "bay.kit");
        Check(Find(buyer, "trackedfr") == "Collection suivie — Série\narchive.item1 × 2\narchive.none × 2"
            && Find(buyer, "sources 1") == "Sources — Kit\nCollection complete.", "tracking follows stable ID through reorder");
        FileSystem.Data[goals] = sourced.Replace("city.a", "city.b");
        Check(Find(buyer, "tracked") == "Collection unavailable." && Find(buyer, "tracked") == "No tracked collection.",
            "removed goal retires tracking without selecting same-position replacement");
        Check(Find(buyer, "track 1") == tracked, "replacement requires deliberate tracking");
        FileSystem.Data.Remove(goals);
        Check(Find(buyer, "untrackfr") == "Suivi arrêté." && Find(buyer, "trackedfr") == "Aucune collection suivie.",
            "clear does not require readable goal file");
        FileSystem.Data[goals] = source;
        Check(Find(buyer, "track 1") == tracked, "tracking before reconnect");
        const string partialTail = "\narchive.item5 1/1\narchive.none 0/2\n";
        const string partialRows = "archive.item1 1/3 — Book" + partialTail;
        const string checklistFr = "Collection 1/2 — Série\narchive.item1 1/3 — Livre" + partialTail + "Unités restantes : 4";
        const string complete = "Collection 2/2 — Kit\narchive.item5 3/3\nCollection complete.";
        Check(Find(buyer, "collection 1") == "Collection 1/2 — Set\n" + partialRows + "Remaining units: 4"
            && Find(buyer, "collectionfr 1") == checklistFr
            && Find(owner, "missing 1") == "Collection 1/2 — Set\narchive.item1 × 3 — Book\narchive.item5 × 1\narchive.none × 2\nRemaining units: 6"
            && Find(owner, "collection 2") == "Collection 2/2 — Kit\narchive.item5 0/3\nRemaining units: 3",
            "collection uses only caller holdings and clamps surplus before summing");
        Check(Find(buyer, "collection 2") == complete
            && Find(buyer, "collectionfr 2") == "Collection 2/2 — Kit\narchive.item5 3/3\nCollection complète.",
            "completed orphan collection and title fallback");
        RpConfig.Current = RpSettings.Parse("""{"Modules":{"Inventory":false}}""");
        Check(Find(buyer, "collectionfr 1") == "Inventaire désactivé.", "disabled inventory hides collection");
        RpConfig.Current = settings;

        const string deficits = "archive.item1 × 2 — Book\narchive.none × 2\n";
        const string missing = "Collection 1/2 — Set\n" + deficits + "Remaining units: 4";
        Check(Find(buyer, "missing 1") == missing, "legacy collection shows only positive deficits");
        var unknown = Find(buyer, "unrecognized");
        Check(Find(buyer, "missing 2147483648") == unknown && Find(buyer, "missingfr 2147483648") == unknown
            && !unknown.Contains("archive."), "overflow exceeds collection command length and follows unknown command path");
        foreach (var invalid in new[] { "-1", "0", "01", "3", "13", "1 2" })
            Check(Find(buyer, "missing " + invalid) == "Collection unavailable."
                && Find(buyer, "missingfr " + invalid) == "Collection indisponible.", "invalid collection index " + invalid);
        FileSystem.Data[goals] = FileSystem.Data[goals].Replace("\"Targets\"", "\"Hint\":\"Market\",\"FrenchHint\":\"Marché\",\"Targets\"");
        const string missingFr = "Collection 1/2 — Série\narchive.item1 × 2 — Livre\narchive.none × 2\nUnités restantes : 4\nMarché";
        Check(Find(buyer, "missing 1") == missing + "\nMarket" && Find(buyer, "missingfr 1") == missingFr
            && Find(buyer, "collection 1") == "Collection 1/2 — Set\n" + partialRows + "Remaining units: 4"
            && Find(buyer, "missingfr 2") == "Collection 2/2 — Kit\nCollection complète.",
            "only incomplete missing lists show localized hints");

        string Browse(int page, bool french) => Find(buyer, "localized inventory", who => Localized(who, page, french));
        const string tail = "\narchive.item3 × 3\narchive.item4 × 4\n";
        const string localized = "archive.item1 × 1 — Livre\narchive.item2 × 2 — Carte" + tail + "Page suivante : 2";
        Check(Browse(1, true) == localized && Browse(1, false) ==
            "archive.item1 × 1 — Book\narchive.item2 × 2 — Map" + tail + "Next page: 2"
            && Browse(2, true) == "archive.item5 × 5" && Browse(3, true) == "Aucun objet sur cette page.",
            "localized inventory shows four ordinal holdings without count notes and retains orphan IDs");
        Check(Page(1, 0.125) == null && Page(1, 0.125) == ReplyStatus(buyer) + firstFour + "\nNext page: rp_inventory 2",
            "localized and legacy inventory share throttle while legacy text stays unchanged");

        var rankedStock = new Dictionary<string,int> {
            ["archive.item5"] = 4, ["archive.item4"] = 4, ["archive.item3"] = 3,
            ["archive.item2"] = 1, ["archive.item1"] = 2, ["archive.empty"] = 0
        };
        profiles.WithRoomHoldings(buyer.Id,rankedStock,() =>
        {
            Check(Smallest(buyer,1,true) == "archive.item2 × 1 — Carte\narchive.item1 × 2 — Livre" + tail + "Page suivante : 2"
                && Smallest(buyer,2) == "archive.item5 × 4" && Smallest(buyer,3) == "No items on that page."
                && Smallest(buyer,3,true) == "Aucun objet sur cette page.",
                "smallest follows positive picker quantities and ordinal ties across the fourth slot");
            var snapshot = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"smallest page targets the buyer");
                rankedStock["archive.item5"] = 1;
            };
            try
            {
                Time.NowDouble++;
                Rpc.Caller = buyer;
                ReadSmallestStacks(2,false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && snapshot == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket)
                    && Smallest(buyer,2) == "archive.item4 × 4","a promoted fifth row retires its stale page before retry");
            }
            finally { Rpc.OnNextRecipient = null; }
        });

        const string largest = "archive.item5 × 5\narchive.item4 × 4\narchive.item3 × 3\narchive.item2 × 2";
        Check(Largest(buyer,1) == largest + " — Map\nNext page: 2"
            && Largest(buyer,1,true) == largest + " — Carte\nPage suivante : 2"
            && Largest(buyer,2,true) == "archive.item1 × 1 — Livre"
            && Largest(buyer,3,true) == "Aucun objet sur cette page." && Browse(1,true) == localized,
            "quantity sort precedes paging and leaves ordinary localized browsing unchanged");

        // Civic exercises the protection command. Here the same session flag feeds both catalog readers.
        var protections = sessions[buyer.Id].ProtectedDiscards = new(StringComparer.Ordinal) { "archive.empty" };
        var detailOutput = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
        Time.NowDouble++;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer) && !protections.Contains("archive.item2"),
                "inspection targets the buyer before the held stack becomes protected");
            protections.Add("archive.item2");
        };
        try
        {
            RequestDetails(buyer,"archive.item2",false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && detailOutput == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket)
                && protections.SetEquals(["archive.item2","archive.empty"]),
                "in-place lock change retires stale item detail without a journal write or lost protection");
        }
        finally { Rpc.OnNextRecipient = null; }
        Check(Summary(buyer) == listedSummary +
                "\nDiscard protection | Protected stacks: 1 | Unprotected stacks: 4 | Locks on depleted items: 1"
            && Summary(buyer,true) == summaryFr + " | Piles hors catalogue : 5" + summaryIds + " (+2 de plus)" +
                "\nProtection contre la suppression | Piles protégées : 1 | Non protégées : 4 | Protections sans stock : 1"
            && protections.SetEquals(["archive.item2","archive.empty"]),
            "summary counts held stacks once regardless of units and retains depleted session locks");
        var lockSettings = RpConfig.Current;
        try
        {
            RpConfig.Current = RpSettings.Parse("""{"MaxPersonalInventoryLocks":1}""");
            Check(Summary(buyer).EndsWith("\nFree personal lock slots: 0/1 | Over limit by 1. Existing locks kept.")
                && Summary(buyer,true).EndsWith("\nPlaces libres pour les protections : 0/1 | Dépassement : 1. Protections conservées.")
                && ReferenceEquals(protections,sessions[buyer.Id].ProtectedDiscards)
                && protections.SetEquals(["archive.item2","archive.empty"]),
                "lowered lock capacity counts depleted protections without negative space or eviction");
        }
        finally { RpConfig.Current = lockSettings; }
        LowChoices(5,1,"archive.item1","archive.item2","archive.item3","archive.item4");
        LowChoices(5,2,"archive.item5");
        StackWindow(1,5,1,5,15,"archive.item1","archive.item2","archive.item3","archive.item4");
        string RangeText(int minimum,int maximum,int page,bool french = false) =>
            Find(buyer,"stack range",caller => { Rpc.Caller = caller; ReadStackRangePage(minimum,maximum,page,french); });
        var equalStacks = Enumerable.Range(1,6).Reverse().ToDictionary(i => $"tie.item{i}",_ => 4);
        profiles.WithRoomHoldings(buyer.Id,equalStacks,() =>
        {
            StackWindow(4,4,1,6,24,"tie.item1","tie.item2","tie.item3","tie.item4");
            QuantityChoices(true,4,1,"tie.item1","tie.item2","tie.item3","tie.item4");
            StackWindow(4,4,2,6,24,"tie.item5","tie.item6");
            const string heading = "Units per stack: 4 to 4 inclusive\n";
            Check(RangeText(4,4,1) == heading + "tie.item1 × 4\ntie.item2 × 4\ntie.item3 × 4\ntie.item4 × 4\nNext page: 2"
                && RangeText(4,4,2) == heading + "tie.item5 × 4\ntie.item6 × 4",
                "equal quantities retain ordinal IDs across the fourth choice and fifth lookahead despite reverse insertion");
        });
        const string rangeFirst = "Quantité par pile : de 1 à 5 inclus\narchive.item1 × 1\narchive.item2 × 2 [Protégé]\narchive.item3 × 3\narchive.item4 × 4";
        Check(RangeText(1,5,1,true) == rangeFirst + "\nPage suivante : 2"
            && RangeText(1,5,2) == "Units per stack: 1 to 5 inclusive\narchive.item5 × 5"
            && RangeText(2,2,1) == "Units per stack: 2 to 2 inclusive\narchive.item2 × 2 [Protected]"
            && RangeText(6,9999,1,true) == "Quantité par pile : de 6 à 9999 inclus\nAucune pile dans cette plage de quantités.",
            "localized range text follows picker order, inclusive bounds and protection");
        Check(RangeText(0,5,1) == "Invalid quantity range or page."
            && RangeText(5,1,1,true) == "Plage de quantités ou page invalide."
            && RangeText(1,10000,1) == "Invalid quantity range or page."
            && RangeText(1,5,0) == "Invalid quantity range or page."
            && RangeText(1,5,10000) == "Invalid quantity range or page.","invalid ranges never become ordinary inventory pages");
        var rangeStock = new Dictionary<string,int>(items);
        profiles.WithRoomHoldings(buyer.Id,rangeStock,() =>
        {
            var before = (replies.Count,recipients.Count,rangeRows.Count,rangeTotals.Count,LocalStore.Writes.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"range text selects only the buyer");
                rangeStock["archive.item5"] = 6;
            };
            try
            {
                Time.NowDouble++;
                Rpc.Caller = buyer;
                ReadStackRangePage(1,5,1,true);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && before == (replies.Count,recipients.Count,rangeRows.Count,rangeTotals.Count,LocalStore.Writes.Count)
                    && RangeText(1,5,1,true) == rangeFirst,"retire the stale range continuation when only row five leaves");
            }
            finally { Rpc.OnNextRecipient = null; }
        });
        foreach (var totalsOnly in new[] { false,true })
        {
            ShiftPage(() =>
            {
                var counts = (rangeRows.Count,rangeTotals.Count,replies.Count,LocalStore.Writes.Count);
                Time.NowDouble++;
                Rpc.Caller = buyer;
                if (totalsOnly) RequestStackRangeTotals(1,5,Guid.NewGuid());
                else RequestStackRange(1,5,2,Guid.NewGuid());
                Check(Rpc.Recipient == null && counts == (rangeRows.Count,rangeTotals.Count,replies.Count,LocalStore.Writes.Count),
                    "a shifted range cannot publish its prior page or totals");
            },() => StackWindow(1,5,2,4,14));
        }
        StackWindow(1,5,2,5,15,"archive.item5");
        StackWindow(2,2,1,1,2,"archive.item2");
        StackWindow(6,9999,1,0,0);
        StackWindow(5,1,1,-1,0);
        StackWindow(0,5,1,-1,0);
        StackWindow(1,10000,1,-1,0);
        Check(protections.SetEquals(["archive.item2","archive.empty"]),"range reads preserve personal locks");
        LowChoices(4,2);
        QuantityChoices(true,2,1,"archive.item5","archive.item4","archive.item3","archive.item2");
        QuantityChoices(true,1,2,"archive.item1");
        QuantityChoices(true,9999,1);
        QuantityChoices(true,1,9999);
        QuantityChoices(true,0,1,null);
        QuantityChoices(true,10000,1,null);
        QuantityChoices(true,1,0,null);
        QuantityChoices(true,1,10000,null);
        var priorSortLabels = FileSystem.Data[labels];
        try
        {
            FileSystem.Data[labels] = """{"archive.item1":{"English":"zulu","French":"Aide"},"archive.item2":{"English":"Zulu"}}""";
            var labelStock = new Dictionary<string,int>(items) { ["archive.empty"] = 0 };
            profiles.WithRoomHoldings(buyer.Id,labelStock,() =>
            {
                string ByLabel(int page,bool french) => Find(buyer,"inventory by label",who =>
                {
                    Rpc.Caller = who;
                    ReadInventoryByLabel(page,french);
                });
                const string unlabeled = "archive.item3 × 3\narchive.item4 × 4\narchive.item5 × 5";
                Check(ByLabel(1,false) == unlabeled + "\narchive.item1 × 1 — zulu\nNext page: 2"
                    && ByLabel(2,false) == "archive.item2 × 2 [Protected] — Zulu",
                    "case-insensitive label ties split by exact ID between the fourth and fifth rows");
                Check(ByLabel(1,true) == "archive.item1 × 1 — Aide\n" + unlabeled + "\nPage suivante : 2"
                    && ByLabel(2,true) == "archive.item2 × 2 [Protégé] — Zulu"
                    && protections.SetEquals(["archive.item2","archive.empty"]),
                    "French ordering uses translated labels, English fallback and raw IDs while skipping depleted holdings");
                string SearchLabels(string term,int page,bool french) => Find(buyer,"filtered label page",who =>
                {
                    Rpc.Caller = who;
                    SearchInventoryByLabel(term,page,french);
                });
                Check(SearchLabels("AiDE",1,true) == "archive.item1 × 1 — Aide\nPiles trouvées : 1 | Unités : 1 | Protections personnelles contre la suppression : 0"
                    && SearchLabels("aide",1,false) == "No items match this search.\nMatching stacks: 0 | Units: 0 | Personal discard locks: 0"
                    && SearchLabels("ZUL",1,true) == "archive.item2 × 2 [Protégé] — Zulu\nPiles trouvées : 1 | Unités : 2 | Protections personnelles contre la suppression : 1"
                    && SearchLabels("VE.ITEM2",1,false) == "archive.item2 × 2 [Protected] — Zulu\nMatching stacks: 1 | Units: 2 | Personal discard locks: 1",
                    "localized title, fallback and ID fragment select matches before paging");
                const string allFrench = "\nPiles trouvées : 5 | Unités : 15 | Protections personnelles contre la suppression : 1";
                const string allEnglish = "\nMatching stacks: 5 | Units: 15 | Personal discard locks: 1";
                Check(SearchLabels(".ITEM",1,true) == "archive.item1 × 1 — Aide\n" + unlabeled + "\nPage suivante : 2" + allFrench
                    && SearchLabels(".ITEM",2,true) == "archive.item2 × 2 [Protégé] — Zulu" + allFrench
                    && SearchLabels(".ITEM",1,false) == unlabeled + "\narchive.item1 × 1 — zulu\nNext page: 2" + allEnglish
                    && SearchLabels(".ITEM",2,false) == "archive.item2 × 2 [Protected] — Zulu" + allEnglish
                    && SearchLabels("Aide",2,true) == "Aucun objet sur cette page.\nPiles trouvées : 1 | Unités : 1 | Protections personnelles contre la suppression : 0"
                    && SearchLabels("empty",1,true) == "Aucun objet ne correspond à cette recherche.\nPiles trouvées : 0 | Unités : 0 | Protections personnelles contre la suppression : 0",
                    "both localized pages include all matches, distinguishing out-of-range from depleted-only results");
                var searchSettings = RpConfig.Current;
                try
                {
                    RpConfig.Current = RpSettings.Parse("""{"NonDiscardableProducts":["archive.item3"]}""");
                    Check(!RpConfig.Current.CanDiscardProduct("archive.item3")
                        && SearchLabels(".item",2,false) == "archive.item2 × 2 [Protected] — Zulu" + allEnglish,
                        "server protection alone is excluded from personal search totals");
                    var beforeLockSearch = (replies.Count,recipients.Count,LocalStore.Writes.Count);
                    Time.NowDouble++;
                    Rpc.Caller = buyer;
                    Rpc.OnNextRecipient = viewer =>
                    {
                        Check(ReferenceEquals(viewer,buyer) && protections.Add("archive.item3"),
                            "a personally protected off-page stack also has server protection");
                    };
                    SearchInventoryByLabel(".item",2,false);
                    Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                        && beforeLockSearch == (replies.Count,recipients.Count,LocalStore.Writes.Count),
                        "the new personal lock retires the old total without a second reply");
                    Check(SearchLabels(".item",2,false) == "archive.item2 × 2 [Protected] — Zulu\nMatching stacks: 5 | Units: 15 | Personal discard locks: 2",
                        "fresh total counts each matching personal lock once and excludes depleted locks");
                }
                finally
                {
                    Rpc.OnNextRecipient = null;
                    protections.Remove("archive.item3");
                    RpConfig.Current = searchSettings;
                }
                void LabelTotals(string term,bool french,(int Stacks,long Units)? expected)
                {
                    Time.NowDouble++;
                    Rpc.Caller = buyer;
                    var nonce = Guid.NewGuid();
                    var state = (replies.Count,recipients.Count,labelChoices.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
                    labelTotals.Clear();
                    RequestInventoryLabelTotals(term,french,Guid.Empty);
                    RequestInventoryLabelTotals(term,french,nonce);
                    RequestInventoryLabelTotals(term,french,Guid.NewGuid());
                    Check((expected is { } count ? labelTotals.Single() == (buyer,buyer.Id,nonce,count.Stacks,count.Units)
                            : labelTotals.Count == 0)
                        && state == (replies.Count,recipients.Count,labelChoices.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket)
                        && Rpc.Recipient == null,"only the requested private total arrives without a page, selection or write");
                }
                LabelTotals("Aide",true,(1,1));
                LabelTotals("Aide",false,(0,0));
                LabelTotals(" ",false,null);
                profiles.WithRoomHoldings(buyer.Id,new Dictionary<string,int>(labelStock) { ["archive.item3"] = int.MaxValue },
                    () =>
                    {
                        Check(SearchLabels(".item",2,false) == "archive.item2 × 2 [Protected] — Zulu\nMatching stacks: 5 | Units: 2147483659 | Personal discard locks: 1",
                            "off-page holdings contribute to a total wider than Int32");
                        LabelTotals(".item",false,(5,2147483659L));
                    });
                var beforeLabelTotal = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
                Time.NowDouble++;
                Rpc.Caller = buyer;
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,buyer),"label totals select the original buyer");
                    labelStock["archive.item3"] = 4;
                };
                try
                {
                    SearchInventoryByLabel(".item",2,false);
                    Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                        && beforeLabelTotal == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket),
                        "an off-page amount change retires the stale total even when the visible row stays identical");
                    Check(SearchLabels(".item",2,false) == "archive.item2 × 2 [Protected] — Zulu\nMatching stacks: 5 | Units: 16 | Personal discard locks: 1",
                        "a fresh search uses the replacement total");
                }
                finally { Rpc.OnNextRecipient = null; labelStock["archive.item3"] = 3; }
                var invalidSearch = (replies.Count,recipients.Count,LocalStore.Writes.Count);
                Rpc.Caller = buyer;
                Time.NowDouble++;
                foreach (var badTerm in new[] { null,"","  ","z\tulu",new string('x',65) })
                {
                    SearchInventoryByLabel(badTerm,1,false);
                    RequestInventoryLabelSearch(badTerm,1,true);
                }
                Check(invalidSearch == (replies.Count,recipients.Count,LocalStore.Writes.Count)
                    && protections.SetEquals(["archive.item2","archive.empty"]) && Rpc.Recipient == null,
                    "invalid label searches never fall back to an ordinary page or change protection");
                void FilteredLabels(string term,int page,bool french,params string[] ids)
                {
                    Time.NowDouble++;
                    Rpc.Caller = buyer;
                    var nonce = Guid.NewGuid();
                    var offset = labelChoices.Count;
                    var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket);
                    var wallet = profiles.Get(buyer.Id);
                    RequestInventoryLabelChoices(term,page,french,nonce);
                    Check((ids == null ? labelChoices.Count == offset : labelChoices.Skip(offset).Single() ==
                        (buyer,buyer.Id,nonce,ids.ElementAtOrDefault(0) ?? "",ids.ElementAtOrDefault(1) ?? "",
                            ids.ElementAtOrDefault(2) ?? "",ids.ElementAtOrDefault(3) ?? ""))
                        && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,sessions[buyer.Id].Route.Ticket)
                        && ReferenceEquals(wallet,profiles.Get(buyer.Id)) && Rpc.Recipient == null
                        && protections.SetEquals(["archive.item2","archive.empty"]),
                        "private filtered label picker preserves holdings and returns only current ordered IDs");
                }
                FilteredLabels("item",1,true,"archive.item1","archive.item3","archive.item4","archive.item5");
                FilteredLabels("item",2,true,"archive.item2");
                FilteredLabels("zUL",1,false,"archive.item1","archive.item2");
                FilteredLabels("empty",1,false);
                FilteredLabels(" ",1,true,null);
                FilteredLabels("item",0,true,null);
                FilteredLabels("item",int.MaxValue/4+1,true,null);
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,buyer),"label search reaches the private buyer filter");
                    FileSystem.Data[labels] = FileSystem.Data[labels].Replace("Aide","Livre");
                    Check(inventoryLabels.TryRefresh(out _),"publish a new French title during delivery");
                };
                try
                {
                    FilteredLabels("Aide",1,true,null);
                    Check(Rpc.OnNextRecipient == null,"the old translated choice reached delivery");
                }
                finally { Rpc.OnNextRecipient = null; }
                FilteredLabels("Aide",1,true);
                FilteredLabels("Livre",1,true,"archive.item1");
            });
        }
        finally { FileSystem.Data[labels] = priorSortLabels; }
        var lowStockCopy = new Dictionary<string,int>(items);
        profiles.WithRoomHoldings(buyer.Id,lowStockCopy,() =>
        {
            var profile = profiles.Get(buyer.Id);
            var before = (replies.Count,recipients.Count,LocalStore.Writes.Count,profile.Balance,profile.Sequence,profile.Receipt,sessions[buyer.Id].Route.Ticket);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"low stock targets only the buyer");
                lowStockCopy["archive.item5"] = 6;
            };
            try
            {
                Time.NowDouble++;
                Rpc.Caller = buyer;
                ReadLowStacks(5,1,false);
                var after = profiles.Get(buyer.Id);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && ReferenceEquals(after,profile)
                    && after.Inventory["archive.item5"] == 6
                    && before == (replies.Count,recipients.Count,LocalStore.Writes.Count,after.Balance,after.Sequence,after.Receipt,sessions[buyer.Id].Route.Ticket),
                    "only the fifth stack leaves the low-stock range, retiring the next-page hint without a debit");
                Check(Low(buyer,5) == "archive.item1 × 1\narchive.item2 × 2 [Protected]\narchive.item3 × 3\narchive.item4 × 4",
                    "fresh low stock keeps the protected row and drops the next-page hint");
            }
            finally { Rpc.OnNextRecipient = null; }
        });
        Check(Low(buyer,2,1,true) == "archive.item1 × 1\narchive.item2 × 2 [Protégé]"
            && Low(buyer,5) == "archive.item1 × 1\narchive.item2 × 2 [Protected]\narchive.item3 × 3\narchive.item4 × 4\nNext page: 2"
            && Low(buyer,5,2) == "archive.item5 × 5" && Low(buyer,4,2,true) == "Aucun objet sur cette page."
            && protections.SetEquals(["archive.item2","archive.empty"]),
            "low stock filters before paging, preserves locks and omits depleted IDs");
        Check(Unprotected(buyer,1,true) == "archive.item5 × 5\narchive.item4 × 4\narchive.item3 × 3\narchive.item1 × 1 — Livre"
            && Unprotected(buyer,2) == "No items on that page." && protections.SetEquals(["archive.item2","archive.empty"]),
            "protected and depleted IDs are excluded before taking four positive holdings");
        protections.Remove("archive.empty");
        Check(Largest(buyer,1) == largest + " [Protected] — Map\nNext page: 2"
            && Largest(buyer,1,true) == largest + " [Protégé] — Carte\nPage suivante : 2"
            && Largest(buyer,2,true) == "archive.item1 × 1 — Livre",
            "only the protected stack is marked before its localized label, without changing quantity order");
        const string protectedStart = "archive.item1 × 1\narchive.item2 × 2 ";
        Check(Delisted(buyer,1) == protectedStart + "[Protected]" + tail + "Next page: 2"
            && Delisted(buyer,1,true) == protectedStart + "[Protégé]" + tail + "Page suivante : 2"
            && Delisted(buyer,2) == "archive.item5 × 5" && Delisted(owner,1) == "No delisted stacks.",
            "private ordinal delisted rows mark only the current session's protected ID");
        Check(Details(buyer,"archive.item2",true) ==
            "archive.item2 × 2 — Carte\nProtection contre la suppression pour cette session : activée\nProtection contre la suppression par le serveur : désactivée\nCatalogue : Hors catalogue",
            "held detail uses French label, current protection and delisted status");
        protections.Remove("archive.item2");
        Check(Unprotected(buyer,1) == largest + " — Map\nNext page: 2"
            && Unprotected(buyer,2,true) == "archive.item1 × 1 — Livre" && protections.Count == 0,
            "unlock restores the fourth row and pushes the smallest delisted stack onto page two");
        Check(Largest(buyer,1) == largest + " — Map\nNext page: 2"
            && Delisted(buyer,1,true) == firstFour + "\nPage suivante : 2" && Browse(1,true) == localized,
            "unlock restores exact unmarked inventory pages");

        Connection RejoinDuringRead(Connection current, string command, string expected, Action<Connection> request = null, bool secondRead = false, bool catalogRead = false)
        {
            var old = sessions[current.Id];
            var replacement = new Connection { Id = current.Id, SteamId = purchase.Account };
            var count = replies.Count;
            void Replace()
            {
                CloseProfile(current);
                Connection.All.Remove(current);
                Connection.All.Add(replacement);
                Check(OpenProfile(replacement), "inventory replacement admitted during read of " + command);
            }
            if (catalogRead)
                ResourceLibrary.OnProductScan = () => { ResourceLibrary.OnProductScan = null; Replace(); };
            else FileSystem.Data.DuringInventoryRead = secondRead ? () => FileSystem.Data.DuringInventoryRead = Replace : Replace;
            Time.NowDouble++;
            if (request == null) RunRoleplay(current, command, Guid.Empty);
            else request(current);
            Check(ResourceLibrary.OnProductScan == null && FileSystem.Data.DuringInventoryRead == null && sessions[current.Id] != old && replies.Count == count + 1
                && recipients.Last() == (replacement, replacement.Id) && replies.Last().StartsWith(ReplyStatus(replacement) + "Welcome!")
                && Find(replacement, command, request) == expected,
                "inventory stale read silent except fresh welcome, replacement retries privately");
            return replacement;
        }
        var fresh = RejoinDuringRead(buyer, "invfindfr 1 liv", "Résultats : 1 | Pages : 1\narchive.item1 × 1 — Livre");
        Check(Find(fresh, "tracked") == "No tracked collection.", "same ID reconnect loses tracked selection");
        fresh = RejoinDuringRead(fresh, "itemcountfr archive.item1", "archive.item1 × 1 — Livre\nLire");
        fresh = RejoinDuringRead(fresh, "inspect stack", "archive.item2 × 2 — Map\nDiscard protection for this session: off\nServer discard protection: off\nCatalog: Delisted",
            who => RequestDetails(who,"archive.item2",false),catalogRead:true);
        fresh = RejoinDuringRead(fresh, "delisted stacks", "archive.item5 × 5", who => RequestDelisted(who,2,true), catalogRead:true);
        fresh = RejoinDuringRead(fresh, "inventory summary", listedSummary, who => RequestSummary(who,false), catalogRead:true);
        fresh = RejoinDuringRead(fresh,"stack capacity","archive.item1 × 1 | Unlisted | Additional inventory room only: unlimited",
            who => RequestRoom(who,"archive.item1",false),catalogRead:true);
        fresh = RejoinDuringRead(fresh, "localized inventory", localized, who => Localized(who, 1, true));
        fresh = RejoinDuringRead(fresh, "collection 2", complete);
        fresh = RejoinDuringRead(fresh, "missingfr 1", missingFr, secondRead:true);
        fresh = RejoinDuringRead(fresh, "collectionfr 1", checklistFr, secondRead:true);
        var savedLabels = FileSystem.Data[labels];
        FileSystem.Data.Remove(labels);
        Check(Find(fresh, "collectionfr 1") == checklistFr.Replace(" — Livre", "")
            && Find(fresh, "missing 1") == missing.Replace(" — Book", "") + "\nMarket",
            "missing label file preserves raw target IDs and quantities");
        FileSystem.Data[labels] = savedLabels;
        FileSystem.Data[goals] = source.Replace("\"Targets\"", "\"CompletionNote\":\"Well done\",\"FrenchCompletionNote\":\"Bravo\",\"Targets\"");
        Check(Find(fresh, "collection 1") == "Collection 1/2 — Set\n" + partialRows + "Remaining units: 4"
            && Find(fresh, "missing 1") == missing && Find(owner, "missingfr 2") == "Collection 2/2 — Kit\narchive.item5 × 3\nUnités restantes : 3",
            "incomplete goals hide completion notes for both accounts");
        const string completedFrench = "Collection 2/2 — Kit\nCollection complète.\n";
        Check(Find(fresh, "collection 2") == complete + "\nWell done"
            && Find(fresh, "missingfr 2") == completedFrench + "Bravo",
            "complete checklist and missing view append only the selected completion note");
        var withNotes = FileSystem.Data[goals];
        FileSystem.Data[goals] = "{";
        Check(Find(fresh, "missingfr 2") == "Collection indisponible.", "failed refresh cannot disclose a previous completion note");
        FileSystem.Data[goals] = withNotes.Replace("\"FrenchCompletionNote\":\"Bravo\",", "");
        Check(Find(fresh, "missingfr 2") == completedFrench + "Well done",
            "restored goals refresh the completion note and use current English fallback");
        Check(Find(fresh, "goals 1") == "Collections — 1/1\n1. Set — 1/3\n2. Kit — 1/1"
            && Find(fresh, "goalsfr 1") == "Collections — 1/1\n1. Série — 1/3\n2. Kit — 1/1"
            && Find(owner, "goals 1") == "Collections — 1/1\n1. Set — 0/3\n2. Kit — 0/1"
            && Find(fresh, "goalsfr 2") == "Collections indisponibles.",
            "goal directory counts completed targets per caller with title fallback and no hints");
        FileSystem.Data[goals] = JsonSerializer.Serialize(new {
            Enabled = true,
            Goals = Enumerable.Range(1, 10).Reverse().ToDictionary(i => $"city.goal{i:00}", i => new {
                Title = $"Goal {i}", FrenchTitle = $"But {i}", Targets = new Dictionary<string,int> { ["archive.item5"] = i }
            })
        });
        const string finalPage = "Collections — 4/4\n10. But 10 — 0/1";
        Check(Find(fresh, "goals 1") == "Collections — 1/4\n1. Goal 1 — 1/1\n2. Goal 2 — 1/1\n3. Goal 3 — 1/1"
            && Find(fresh, "goalsfr 2") == "Collections — 2/4\n4. But 4 — 1/1\n5. But 5 — 1/1\n6. But 6 — 0/1"
            && Find(fresh, "goals 3") == "Collections — 3/4\n7. Goal 7 — 0/1\n8. Goal 8 — 0/1\n9. Goal 9 — 0/1"
            && Find(fresh, "goalsfr 4") == finalPage, "goal directory keeps global numbering through a partial last page");
        foreach (var bad in new[] { "0", "5", "x" })
            Check(Find(fresh, "goals " + bad) == "Collections unavailable."
                && Find(fresh, "goalsfr " + bad) == "Collections indisponibles.", "invalid goal page " + bad);
        foreach (var bad in new[] { "-1", "01", "1 extra" })
            Check(Find(fresh, "goals " + bad) == unknown && Find(fresh, "goalsfr " + bad) == unknown,
                "wrong-length goal page follows unknown command path " + bad);
        fresh = RejoinDuringRead(fresh, "goalsfr 4", finalPage);
        FileSystem.Data.Remove(goals);
        Check(Find(fresh, "goalsfr 4") == "Collections indisponibles."
            && Find(fresh, "collection 1") == "Collection unavailable.", "deleted goal source hides directory and checklist");
        FileSystem.Data[goals] = """{"Enabled":false}""";
        Check(Find(fresh, "missingfr 1") == "Collection indisponible." && Find(fresh, "collection 1") == "Collection unavailable.",
            "disabled goals hide prior deficits and hints");
        Check(profiles.Get(fresh.Id).Inventory.OrderBy(x => x.Key).SequenceEqual(items.OrderBy(x => x.Key)),
            "collection checks leave original quantities intact");
        FileSystem.Data.Remove(goals);
        FileSystem.Data.Remove(labels);
        Check(LocalStore.Writes.Count == writes && profiles.Get(buyer.Id).Balance == 70,
            "inventory reads leave recovered balance and storage unchanged");
    }
}
