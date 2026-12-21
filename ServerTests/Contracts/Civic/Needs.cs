// Civic supplies the approved shop snapshot. Commerce tests own live discovery.
namespace DarkRPNext
{
    internal sealed class ShopStartup(Scene scene, ProductCatalog catalog) : GameObjectSystem<ShopStartup>(scene)
    {
        internal static void ProviderChanged(string id) => throw new NotSupportedException();
        internal bool TryGet(string id, out ProductDefinition product, out ShopPrice price)
        {
            var definition = catalog.Resolve(id).Definition;
            product = definition.GetValueOrDefault();
            price = new ShopPrice(5, 5);
            return definition.HasValue;
        }
        internal object ApprovalIdentity(string id) => catalog.Resolve(id).Definition is null ? null : catalog;
        internal Action DuringDiscovery;
        internal bool Unavailable { get; set; }
        internal ProductCatalog PickerCatalog { get; set; }
        internal object CatalogIdentity => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
            && Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor && Scene == Game.ActiveScene
            && Get(Scene) == this && !Unavailable ? PickerCatalog ?? catalog : null;
        internal bool TryGetApprovedProducts(out ProductCatalog products)
        {
            var callback = DuringDiscovery;
            DuringDiscovery = null;
            callback?.Invoke();
            products = Unavailable ? null : (PickerCatalog ?? catalog);
            return products != null;
        }
    }
}

sealed partial class Actor
{
    internal static Actor FindForConnection(Connection owner) => GameManager.Current?.FindNeedsActor(owner);
}

public sealed partial class GameManager
{
    internal Actor FindNeedsActor(Connection owner) => FindLivePlayer(owner);
    private readonly ConsumableValues consumables = new();
    private sealed partial class Session
    {
        internal object Survival;
    }

    private void PushSurvivalState(Connection owner, NeedsController handle, object liveState, double now,
        bool sprinting, bool alive, bool force) => throw new InvalidOperationException("The Needs fixture has no HUD observer.");

    // Civic links the actual label reader without the separate Commerce inventory command surface.
    private readonly List<(Connection,Guid,Guid,string,int)> mealChoices = [];
    private void ReceiveSuggestedMeal(Guid recipient,Guid request,string product,int gain) =>
        mealChoices.Add((Rpc.Recipient,recipient,request,product,gain));

    private readonly InventoryLabelsConfig inventoryLabels = new();
    private readonly List<(Connection,Guid,Guid,string,string,string)> tagPages = [];
    private void ReceiveHeldTags(Guid recipient,Guid request,string first,string second,string third) =>
        tagPages.Add((Rpc.Recipient,recipient,request,first,second,third));

    private void CheckTagPage(Connection player,TestJournal journal,int page,string first,string second = "",string third = "",
        bool unavailable = false,bool emptyNonce = false)
    {
        var request = emptyNonce ? Guid.Empty : Guid.NewGuid();
        var visit = sessions[player.Id];
        var locks = visit.ProtectedDiscards;
        var saved = locks?.ToArray();
        var profile = Accounts.Get(player.Id);
        var before = (journal.Data.Count,heldPages.Count,visit.Needs?.LastFoodReceipt,inventoryDiscards.Count);
        var texts = replies.Count;
        tagPages.Clear();
        Time.NowDouble += 0.5;
        ReadHeldTags(player,page,request);
        Check((first == null ? tagPages.Count == 0 : tagPages.Single() == (player,player.Id,request,first,second,third))
            && Rpc.Recipient == null && (unavailable ? replies.Count == texts + 1 && recipients.Last() == (player,player.Id)
                && replies.Last() == ReplyStatus(player) + "Inventory tags unavailable." : replies.Count == texts)
            && before == (journal.Data.Count,heldPages.Count,visit.Needs?.LastFoodReceipt,inventoryDiscards.Count)
            && ReferenceEquals(profile,Accounts.Get(player.Id)) && ReferenceEquals(locks,visit.ProtectedDiscards)
            && (locks == null || locks.SetEquals(saved)),"private tag choices preserve inventory and protection state");
    }
    private readonly List<(Connection Filter, Guid Recipient, int Page, Guid Request, string Rows)> heldPages = new();
    private void ReceiveHeldItems(Guid recipient, int page, Guid requestId, string rows) =>
        heldPages.Add((Rpc.Recipient, recipient, page, requestId, rows));

    private void CheckHeldPage(Connection player, int page, string expected, TestJournal journal, string action = "items", bool? byQuantity = null, string protectedFilter = null,
        string label = null, bool french = false, string delisted = null, int? maximum = null, string nonce = null, bool unprotectedOnly = false, string exact = null,
        HeldDiscardView discardView = HeldDiscardView.None, string filter = "", string tag = null, bool expectTurnover = false)
    {
        var before = Accounts.Get(player.Id);
        var rows = journal.Data.Count;
        var notices = replies.Count;
        var admission = sessions[player.Id];
        var receipt = admission.Needs?.LastFoodReceipt;
        var request = Guid.NewGuid();
        heldPages.Clear();
        Time.NowDouble += 0.5;
        if (tag != null) ReadFilteredHeldItems(player,page,request.ToString("N"),byQuantity == true,tag,byTag:true);
        else if (discardView != HeldDiscardView.None)
            ReadFilteredHeldItems(player,page,nonce ?? request.ToString("N"),byQuantity == true,filter,discardView:discardView);
        else if (exact != null) ReadExactHeldItem(player,exact,nonce ?? request.ToString("N"));
        else if (unprotectedOnly) ReadUnprotectedHeldItems(player,page,nonce ?? request.ToString("N"));
        else if (maximum is int limit) ReadLowHeldItems(player,page,nonce ?? request.ToString("N"),limit);
        else if (delisted != null) ReadFilteredHeldItems(player,page,request.ToString("N"),byQuantity == true,delisted,delistedOnly:true);
        else if (label != null) ReadFilteredHeldItems(player,page,request.ToString("N"),byQuantity == true,label,byLabel:true,french:french);
        else if (protectedFilter != null) ReadProtectedHeldItems(player,page,request.ToString("N"),byQuantity == true,protectedFilter);
        else if (byQuantity is bool quantity) ReadSortedHeldItems(player,page,request.ToString("N"),quantity);
        else RunRoleplay(player, $"{action} {page} {request:N}", Guid.Empty);
        Check((expected == null ? heldPages.Count == 0 : heldPages.Single() == (player, player.Id, page, request, expected))
            && replies.Count == notices && Rpc.Recipient == null && ReferenceEquals(before, Accounts.Get(player.Id))
            && journal.Data.Count == rows && receipt == admission.Needs?.LastFoodReceipt
            && ReferenceEquals(admission, sessions[player.Id]) != expectTurnover,
            $"private read-only held {action} sort={byQuantity} maximum={maximum} for requester and page {page}");
    }

    private static void CheckRestSession()
    {
        var rest = new RestSession();
        Check(!rest.TryStart(0, true, true, 4) && !rest.TryStart(0, true, true, 121)
            && !rest.TryStart(0, false, true, 5) && !rest.TryStart(0, true, false, 5) && !rest.Active,
            "rest rejects invalid duration, ineligibility and movement");
        Check(rest.TryStart(0, true, true, 5) && !rest.TryStart(1, true, true, 120)
            && !rest.Advance(4.999, true, true) && rest.Active && rest.Advance(5, true, true)
            && !rest.Active && !rest.Advance(5, true, true), "rest deadline unchanged by repeat start, completes once");
        Check(rest.TryStart(5, true, true, 120) && !rest.Advance(124, true, true)
            && rest.Advance(126, true, true) && !rest.Active, "maximum rest completes on first late sample");
        foreach (var (time, eligible, stationary) in new[] { (135d, true, false), (135d, false, true),
            (129d, true, true), (double.NaN, true, true) })
        {
            rest = new RestSession();
            Check(rest.TryStart(130, true, true, 5) && !rest.Advance(time, eligible, stationary)
                && !rest.Active && !rest.Advance(136, true, true), $"rest interruption cannot resume {time}/{eligible}/{stationary}");
        }
        Check(rest.TryStart(136, true, true, 5), "fresh rest after interruption");
        rest.Cancel();
        Check(!rest.Advance(141, true, true) && !rest.Active, "cancelled rest never completes");
        Check(!rest.BeginBenefit(141, 10), "cancelled rest grants no benefit");
        Check(rest.TryStart(142, true, true, 5) && rest.Advance(147, true, true)
            && !rest.BeginBenefit(147, 0) && !rest.BeginBenefit(147, 10), "zero benefit cannot be claimed later");
        Check(rest.TryStart(148, true, true, 5) && rest.Advance(153, true, true)
            && rest.BeginBenefit(153, 10) && !rest.BeginBenefit(153, 10) && rest.BenefitRemaining(153.25) == 10,
            "fresh completed rest grants one rounded countdown");
        Check(rest.TryStart(154, true, true, 5) && rest.Advance(159, true, true)
            && !rest.BeginBenefit(159, 300) && rest.BenefitRemaining(162.99) == 1
            && rest.BenefitRemaining(163) == 0, "second rest cannot stack or extend benefit");
        Check(rest.TryStart(164, true, true, 5) && rest.Advance(169, true, true)
            && rest.BeginBenefit(169, 300) && rest.BenefitRemaining(170) == 299
            && rest.BenefitRemaining(169) == 0 && rest.BenefitRemaining(171) == 0, "rollback retires benefit");

        rest = new RestSession();
        Check(rest.TryStart(0, true, true, 5) && rest.Advance(5, true, true)
            && rest.BeginBenefit(5, 10, 20) && rest.BenefitCooldownRemaining(14.99) == 0
            && rest.BenefitRemaining(15) == 0 && rest.BenefitCooldownRemaining(15) == 20,
            "rest wait begins only when earned pause ends");
        rest.Cancel();
        Check(rest.BenefitCooldownRemaining(14) == 0 && rest.BenefitCooldownRemaining(16) == 19
            && rest.TryStart(16, true, true, 5) && rest.Advance(21, true, true)
            && !rest.BeginBenefit(21, 10) && rest.BenefitRemaining(21) == 0 && rest.BenefitCooldownRemaining(21) == 14,
            "cancel and clock rollback never shorten wait, normal rest can complete without a pause");
        Check(rest.TryStart(30, true, true, 5) && rest.BenefitCooldownRemaining(34.99) == 1
            && rest.Advance(35, true, true) && rest.BenefitCooldownRemaining(35) == 0
            && rest.BeginBenefit(35, 10, 20) && rest.BenefitRemaining(35) == 10 && !rest.BeginBenefit(35, 10, 20),
            "fresh completion grants exactly once at cooldown deadline");
    }

    public static void CheckNeeds()
    {
        CheckRestSession();
        var clock = Time.NowDouble;
        const string apple = "orchardtray.apple";
        var journal = new TestJournal();
        journal.Save(new Profile(1, 8031, JobId.Citizen, 500));
        for (var i = 0; i < 2; i++)
            Check(journal.TryPurchase(journal.Load(8031), apple, 5, 5, Guid.NewGuid()) != null, "seed held apple");
        // Fig lacks food approval. Kiwi has food approval but no current shop definition.
        string[] fruit = ["plum", "pear", "apple", "lime", "apple", "fig", "kiwi", "melon", "kiwi", "kiwi", "plum"];
        journal.Save(new Profile(1, 8033, JobId.Citizen, 500));
        foreach (var name in fruit)
            Check(journal.TryPurchase(journal.Load(8033), "orchardtray." + name, 5, 5, Guid.NewGuid()) != null,
                "seed held picker fruit " + name);
        var productsByName = fruit.Distinct().Where(name => name != "kiwi")
            .Select(name => new ProductDefinition(1, "orchardtray." + name, name, "Fresh fruit")).ToArray();
        FileSystem.Data[FoodApprovals.Path] = System.Text.Json.JsonSerializer.Serialize(
            fruit.Distinct().Where(name => name != "fig").ToDictionary(name => "orchardtray." + name, name => name == "lime" ? 20 : 15));
        Check(ProductCatalog.TryBuild(productsByName, productsByName.Select(p => p.Id), out var products, out _),
            "approved picker snapshot");
        foreach (var mode in new[] { "disabled", "preview", "suggest", "fit", "distance", "debit" })
        {
            var manager = Current = new GameManager(journal);
            Game.ActiveScene = manager.Scene;
            manager.Scene.Manager = manager;
            Connection.All.Clear();
            if (mode == "debit") FileSystem.Data[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10,"AllowV4FoodDebits":true,"ShowFoodPicker":false,"LowFullnessHint":99,"AllowLowFullnessReminder":true}""";
            else if (mode == "distance") FileSystem.Data[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10,"LowFullnessHint":97,"ShowLowFullnessDistance":true,"AllowLowFullnessReminder":true}""";
            else if (mode == "fit") FileSystem.Data[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10,"ShowFoodSuggestion":true,"AvoidFoodWaste":true,"ShowFoodCapacity":true,"AllowV4FoodDebits":true}""";
            else if (mode == "suggest") FileSystem.Data[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10,"ShowFoodSuggestion":true,"AllowV4FoodDebits":true}""";
            else if (mode == "preview") FileSystem.Data[NeedsConfig.Path] = """{"Enabled":true,"SecondsPerPoint":10,"LowFullnessHint":98,"ShowFoodInfo":false}""";
            else FileSystem.Data[NeedsConfig.Path] = """{"Enabled":false}""";
            var shop = new ShopStartup(manager.Scene, products);
            manager.ExerciseNeeds(mode, journal);
            shop.Dispose();
        }
        Connection.All.Clear();
        FileSystem.Data.Remove(NeedsConfig.Path);
        FileSystem.Data.Remove(FoodApprovals.Path);
        Time.NowDouble = clock;
    }

    private void CheckPriceDoctor(Connection buyer,TestJournal journal)
    {
        const string id = "orchardtray.apple";
        const string path = ShopPrices.Path;
        var data = FileSystem.Data;
        var hadFile = data.TryGetValue(path,out var old);
        var failure = data.FailedRead;
        var console = new Connection { IsHost = true };
        var shop = ShopStartup.Get(Scene);
        var identity = shop.ApprovalIdentity(id);
        var profile = Accounts.Get(buyer.Id);
        var rows = journal.Data.ToArray();
        Check(identity != null && profile != null && RpConfig.EnsureLoaded(),"pending price preview fixture");
        Check(shop.TryGet(id,out var product,out var price),"approved item before price preview");
        var quotes = new PurchaseQuotes();
        var offer = quotes.Issue(buyer.Id,profile,product,price,RpConfig.Current,RealTime.NowDouble,identity);
        var accepted = new ShopPrices();
        void Preview(string expected)
        {
            var start = Log.Lines.Count;
            RpConfig.DoctorCommand(buyer,"prices");
            Check(Log.Lines.Count == start,"nonhost price preview is silent");
            RpConfig.DoctorCommand(console,"prices");
            var diagnostic = Log.Lines.Skip(start).Single();
            Check(diagnostic.StartsWith(expected,StringComparison.Ordinal)
                && (!expected.StartsWith("Shop price dry run") || (diagnostic.Contains("Comparison pending. No current shop snapshot available.")
                    && !diagnostic.Contains("Override keys added")))
                && ReferenceEquals(identity,shop.ApprovalIdentity(id)) && accepted.TryGet(id,out var retained) && retained == price
                && ReferenceEquals(profile,Accounts.Get(buyer.Id)) && journal.Data.SequenceEqual(rows),
                "price preview preserves accepted terms and journal " + expected);
        }
        try
        {
            data[path] = """{"orchardtray.apple":{"Cost":5,"StockLimit":5}}""";
            Check(offer != null && accepted.TryReload(ids => ids,out _),"pending quote and accepted price snapshot");
            data.Remove(path);
            Preview($"Missing {path}.");
            data[path] = """{"orchardtray.apple":{"Cost":8,"StockLimit":0},"unknown.fruit":{"Cost":2,"StockLimit":5}}""";
            Preview("Shop price dry run valid, not applied — 2 entries, 1 with zero stock limit.");
            Check(!accepted.TryReload(_ => new[] { id },out var missing) && missing.Contains("unknown.fruit"),
                "only an actual reload checks unavailable product definitions");
            data.FailedRead = path;
            Preview($"Cannot read {path}.");
            data.FailedRead = failure;
            data[path] = "{";
            Preview($"Invalid {path}.");
            data[path] = """{"orchardtray.apple":{"Cost":1,"StockLimit":1},"orchardtray.apple":{"Cost":2,"StockLimit":2}}""";
            Preview($"Invalid {path}.");
            data[path] = "{}";
            Preview("Shop price dry run valid, not applied — 0 entries, 0 with zero stock limit.");
            Check(ReferenceEquals(offer,quotes.Take(buyer.Id,offer.Code.ToString("N"),RealTime.NowDouble)),
                "the original quote remains available after all price previews");
        }
        finally
        {
            data.FailedRead = failure;
            if (hadFile) data[path] = old;
            else data.Remove(path);
        }
    }

    private void ExerciseNeeds(string mode, TestJournal journal)
    {
        void Join(Connection player)
        {
            Connection.All.Add(player);
            additionalPlayers[player] = new Actor { Owner = player };
            Check(OpenProfile(player), "Needs profile admitted");
        }
        const string preview = "food orchardtray.apple";
        const string info = "foodinfo orchardtray.apple";
        const string infoFr = "foodinfofr orchardtray.apple";
        const string valueFr = "orchardtray.apple | Satiété de base : +15 avant plafonnement.";
        const string value = "orchardtray.apple | Base fullness: +15 before cap.";
        const string unavailable = "Food information unavailable.";
        const string fruitA = "orchardtray.apple", fruitB = "orchardtray.lime";
        void Compare(Connection player,string first,string second,string expected,bool french = false)
        {
            var session = sessions[player.Id];
            var profile = Accounts.Get(player.Id);
            var inventory = profile.Inventory.ToArray();
            var before = (session.Needs?.Fullness,session.Route.Ticket,session.Needs?.LastFoodReceipt,journal.Data.Count,notices.Count);
            Time.NowDouble += 0.5;
            replies.Clear();
            recipients.Clear();
            Rpc.Caller = player;
            CompareHeldFood(first,second,french);
            Check(replies.Single() == ReplyStatus(player) + expected && recipients.Single() == (player,player.Id)
                && Rpc.Recipient == null && ReferenceEquals(profile,Accounts.Get(player.Id))
                && inventory.SequenceEqual(profile.Inventory) && ReferenceEquals(session,sessions[player.Id])
                && before == (session.Needs?.Fullness,session.Route.Ticket,session.Needs?.LastFoodReceipt,journal.Data.Count,notices.Count),
                "private comparison preserves both stacks, receipt and fullness " + expected);
        }
        void Suggested(Connection player,string product,int gain,bool french = false)
        {
            var admission = sessions[player.Id];
            var profile = Accounts.Get(player.Id);
            var held = profile.Inventory.ToArray();
            var before = (admission.Needs?.LastFoodReceipt,journal.Data.Count,replies.Count,recipients.Count,admission.Needs?.Fullness);
            var nonce = Guid.NewGuid();
            mealChoices.Clear();
            Time.NowDouble += 0.25;
            ReadSuggestedMeal(player,french,nonce);
            if (product != null) ReadSuggestedMeal(player,french,Guid.NewGuid());
            Check((product == null ? mealChoices.Count == 0 : mealChoices.Single() == (player,player.Id,nonce,product,gain))
                && Rpc.Recipient == null
                && ReferenceEquals(profile,Accounts.Get(player.Id)) && held.SequenceEqual(profile.Inventory)
                && before == (admission.Needs?.LastFoodReceipt,journal.Data.Count,replies.Count,recipients.Count,admission.Needs?.Fullness),
                "private suggestion preserves food receipt, fullness and held quantities " + product);
        }
        void Read(Connection player, string expected, string action = "needs", double elapsed = 0.5)
        {
            Time.NowDouble += elapsed;
            var profile = Accounts.Get(player.Id);
            var ticket = sessions[player.Id].Route.Ticket;
            var writes = journal.Data.Count;
            var receipt = sessions[player.Id].Needs?.LastFoodReceipt;
            replies.Clear();
            recipients.Clear();
            RunRoleplay(player, action, Guid.Empty);
            Check(replies.Count == 1 && replies[0] == ReplyStatus(player) + expected
                && recipients.Single() == (player, player.Id) && Rpc.Recipient == null
                && LastReplyTicket == ticket && sessions[player.Id].Route.Ticket == ticket
                && ReferenceEquals(profile, Accounts.Get(player.Id)) && journal.Data.Count == writes
                && sessions[player.Id].Needs?.LastFoodReceipt == receipt, "private read-only Needs status " + expected);
        }

        Time.NowDouble = 100;
        var a = new Connection { SteamId = 8031 };
        var b = new Connection { SteamId = 8032 };
        Join(a);
        Join(b);
        if (mode == "preview") CheckPriceDoctor(a,journal);
        var picker = new Connection { SteamId = 8033 };
        Check(DarkRPNext.Api.Rp.Needs.TryGetReminderThreshold(Scene, out var threshold) == (mode is "debit" or "distance")
            && threshold == (mode == "debit" ? 99 : mode == "distance" ? 97 : 0), "SDK reminder threshold " + mode);
        if (mode is "preview" or "suggest" or "fit")
        {
            Join(picker);
            CheckHeldPage(picker, 1, "", journal, "foods");
        }
        additionalPlayers[b].Health = 0;
        var priorReplies = replies.Count;
        AdvanceNeeds();
        Time.NowDouble += 20;
        AdvanceNeeds();
        Check(replies.Count == priorReplies, "Needs sampling never sends automatic fullness hints");
        if (mode == "disabled")
        {
            Read(a, unavailable, info);
            Read(a, "Needs are disabled.");
            Read(a, "Les besoins sont désactivés.", "needs fr");
            Read(a, "Fullness reminders unavailable.", "remindon");
            Read(a, "Needs are disabled.", $"{preview} {Guid.NewGuid():N}");
            Check(sessions.Values.All(s => s.Needs == null), "disabled Needs has no player handles");
            Join(picker);
            Compare(picker,fruitA,fruitB,"Food comparison unavailable.");
            CheckHeldPage(picker, 1, "", journal, "foods");
            CheckHeldPage(picker, 1, "orchardtray.apple:2\norchardtray.fig:1\norchardtray.kiwi:3\norchardtray.lime:1", journal);
            CheckHeldPage(picker, 2, "orchardtray.melon:1\norchardtray.pear:1\norchardtray.plum:2", journal);
            CheckHeldPage(picker, 1, "", journal, protectedFilter:"");
            CheckHeldPage(picker,1,"orchardtray.kiwi:3\norchardtray.apple:2\norchardtray.plum:2\norchardtray.fig:1",journal,unprotectedOnly:true);
            CheckHeldPage(picker,2,"orchardtray.lime:1\norchardtray.melon:1\norchardtray.pear:1",journal,unprotectedOnly:true);
            sessions[picker.Id].ProtectedDiscards = ["orchardtray.apple","orchardtray.fig","orchardtray.lime",
                "orchardtray.pear","orchardtray.plum","orchardtray.gone","orchardtray.KIWI"];
            CheckHeldPage(picker, 1, "orchardtray.apple:2\norchardtray.plum:2\norchardtray.fig:1\norchardtray.lime:1",
                journal, byQuantity:true, protectedFilter:"");
            CheckHeldPage(picker, 2, "orchardtray.pear:1", journal, byQuantity:true, protectedFilter:"");
            CheckHeldPage(picker,1,"orchardtray.kiwi:3\norchardtray.melon:1",journal,unprotectedOnly:true);
            CheckHeldPage(picker, 1, "orchardtray.pear:1\norchardtray.plum:2", journal, protectedFilter:".p");
            CheckHeldPage(picker, 1, "orchardtray.pear:1\norchardtray.plum:2", journal, protectedFilter:".P");
            // Delisted kiwi leads. Plum moves from page two, ties split across the boundary.
            CheckHeldPage(picker, 1, "orchardtray.kiwi:3\norchardtray.apple:2\norchardtray.plum:2\norchardtray.fig:1", journal, byQuantity:true);
            CheckHeldPage(picker, 2, "orchardtray.lime:1\norchardtray.melon:1\norchardtray.pear:1", journal, byQuantity:true);
            CheckHeldPage(picker, 2, "orchardtray.melon:1\norchardtray.pear:1\norchardtray.plum:2", journal, byQuantity:false);
            var catalog = DarkRPNext.ShopStartup.Get(Scene);
            const string labelPath = InventoryLabelsConfig.Path;
            var hadLabels = FileSystem.Data.TryGetValue(labelPath,out var originalLabels);
            try
            {
                FileSystem.Data.Remove(labelPath);
                CheckTagPage(picker,journal,1,"");
                FileSystem.Data[labelPath] = """
                    {"orchardtray.apple":{"English":"Box + apple","French":"Caisse + pomme"},
                     "orchardtray.fig":{"English":"Box + fig"},"orchardtray.lime":{"English":"Box + lime"},
                     "orchardtray.pear":{"English":"Box + pear"},"orchardtray.plum":{"English":"Box + plum"},
                     "orchardtray.kiwi":{"English":"Box + kiwi"}}
                    """;
                CheckHeldPage(picker,1,"orchardtray.apple:2\norchardtray.plum:2\norchardtray.fig:1\norchardtray.lime:1",
                    journal,byQuantity:true,label:"BOX +");
                CheckHeldPage(picker,2,"orchardtray.pear:1",journal,byQuantity:true,label:"box +");
                CheckHeldPage(picker,1,"orchardtray.fig:1\norchardtray.lime:1\norchardtray.pear:1\norchardtray.plum:2",
                    journal,label:"Box +",french:true);
                CheckHeldPage(picker,1,"orchardtray.apple:2",journal,label:"POMME",french:true);
                CheckHeldPage(picker,1,"orchardtray.melon:1",journal,label:"Melon",french:true);
                CheckHeldPage(picker,1,"",journal,label:"orchardtray.");
                CheckHeldPage(picker,1,"",journal,label:"kiwi");
                CheckHeldPage(picker,1,"orchardtray.kiwi:3",journal,delisted:"");
                CheckHeldPage(picker,1,"",journal,delisted:"Box +");
                var onlyMelon = new ProductDefinition(1,"orchardtray.melon","melon","Fresh fruit");
                Check(ProductCatalog.TryBuild([onlyMelon],[onlyMelon.Id],out var reduced,out _),"reduced picker approvals");
                catalog.PickerCatalog = reduced;
                CheckHeldPage(picker,1,"orchardtray.kiwi:3\norchardtray.apple:2\norchardtray.plum:2\norchardtray.fig:1",
                    journal,byQuantity:true,delisted:"");
                CheckHeldPage(picker,2,"orchardtray.lime:1\norchardtray.pear:1",journal,byQuantity:true,delisted:"");
                CheckHeldPage(picker,1,"orchardtray.pear:1\norchardtray.plum:2",journal,delisted:".P");
                catalog.PickerCatalog = null;
                catalog.Unavailable = true;
                CheckHeldPage(picker,1,"orchardtray.fig:1\norchardtray.lime:1\norchardtray.melon:1\norchardtray.pear:1",journal,maximum:1);
                CheckHeldPage(picker,2,"",journal,maximum:1);
                CheckHeldPage(picker,2,"orchardtray.apple:2\norchardtray.plum:2",journal,maximum:2);
                CheckHeldPage(picker,2,"orchardtray.apple:2\norchardtray.plum:2\norchardtray.kiwi:3",journal,maximum:9999);
                CheckHeldPage(picker,9999,"",journal,maximum:9999);
                foreach (var (page,limit) in new[] { (0,1),(10000,1),(1,0),(1,10000),(1,int.MaxValue) })
                    CheckHeldPage(picker,page,null,journal,maximum:limit);
                CheckHeldPage(picker,1,null,journal,maximum:1,nonce:Guid.Empty.ToString("N"));
                CheckHeldPage(picker,1,null,journal,maximum:1,nonce:Guid.NewGuid().ToString("D"));
                CheckHeldPage(picker,1,"",journal,delisted:"");
                CheckHeldPage(picker,1,"",journal,label:"Box +");
                var labelSource = FileSystem.Data[labelPath];
                FileSystem.Data[labelPath] = """
                    {"orchardtray.apple":{"English":"Apple","Tags":["fresh","orchard"]},
                     "orchardtray.kiwi":{"English":"Kiwi","Tags":["fresh","delisted"]},
                     "orchardtray.gone":{"English":"Gone","Tags":["depleted"]},
                     "orchardtray.fig":{"English":"Fig","Tags":["fresh"]},
                     "orchardtray.lime":{"English":"Lime","Tags":["fresh"]},
                     "orchardtray.melon":{"English":"Melon","Tags":["fresh"]},
                     "orchardtray.pear":{"English":"fresh","Tags":["fresh-fruit"]}}
                    """;
                CheckHeldPage(picker,1,"orchardtray.kiwi:3\norchardtray.apple:2\norchardtray.fig:1\norchardtray.lime:1",journal,byQuantity:true,tag:"fresh");
                CheckHeldPage(picker,2,"orchardtray.melon:1",journal,byQuantity:true,tag:"fresh");
                CheckTagPage(picker,journal,1,"delisted","fresh","fresh-fruit");
                CheckTagPage(picker,journal,2,"orchard");
                CheckTagPage(picker,journal,3,"");
                CheckTagPage(picker,journal,1,null,emptyNonce:true);
                CheckTagPage(a,journal,1,"fresh","orchard");
                CheckTagPage(b,journal,1,"");
                var tagAdmission = sessions[picker.Id];
                try
                {
                    FileSystem.Data.DuringLabelRead = () => sessions[picker.Id] = new Session { Owner = picker };
                    CheckHeldPage(picker,1,null,journal,tag:"fresh",expectTurnover:true);
                    Check(!ReferenceEquals(tagAdmission,sessions[picker.Id]),"same-owner turnover during label refresh suppresses tag rows");
                    sessions[picker.Id] = tagAdmission;
                    FileSystem.Data.DuringLabelRead = () => sessions[picker.Id] = new Session { Owner = picker };
                    CheckTagPage(picker,journal,1,null);
                    Check(!ReferenceEquals(tagAdmission,sessions[picker.Id]),"replacement admission cannot receive a tag list");
                }
                finally
                {
                    FileSystem.Data.DuringLabelRead = null;
                    sessions[picker.Id] = tagAdmission;
                }
                CheckHeldPage(picker,1,"orchardtray.pear:1",journal,tag:"fresh-fruit");
                CheckHeldPage(picker,1,"",journal,tag:"apple");
                CheckHeldPage(picker,1,null,journal,tag:"Fresh");
                FileSystem.Data[labelPath] = "{";
                CheckHeldPage(picker,1,"",journal,tag:"fresh");
                CheckTagPage(picker,journal,1,null,unavailable:true);
                FileSystem.Data.Remove(labelPath);
                CheckTagPage(picker,journal,1,null,unavailable:true);
                FileSystem.Data[labelPath] = """{"orchardtray.pear":{"English":"Pear","Tags":["fresh"]}}""";
                CheckHeldPage(picker,1,"orchardtray.pear:1",journal,tag:"fresh");
                FileSystem.Data[labelPath] = labelSource;
                catalog.Unavailable = false;
                catalog.DuringDiscovery = () => { CloseProfile(picker); Connection.All.Remove(picker); };
                heldPages.Clear();
                Time.NowDouble++;
                ReadFilteredHeldItems(picker,1,Guid.NewGuid().ToString("N"),false,"Box +",byLabel:true);
                Check(catalog.DuringDiscovery == null && !Connection.All.Contains(picker) && heldPages.Count == 0,
                    "a departure during product discovery cannot receive label rows");
            }
            finally
            {
                catalog.PickerCatalog = null;
                catalog.Unavailable = false;
                if (hadLabels) FileSystem.Data[labelPath] = originalLabels;
                else FileSystem.Data.Remove(labelPath);
            }
            CheckHeldPage(b, 1, "", journal);
            CheckHeldPage(b,1,"",journal,maximum:1);
            var tied = new Connection { SteamId = 8034 };
            Join(tied);
            foreach (var name in new[] { "z","d","b","a","c" })
                Check(profiles.TryPurchase(tied.Id,"archive."+name,1,5,Guid.NewGuid()),"seed tied delisted stock");
            sessions[tied.Id].ProtectedDiscards = ["archive.z"];
            CheckHeldPage(tied,1,"archive.a:1\narchive.b:1\narchive.c:1\narchive.d:1",journal,maximum:1);
            CheckHeldPage(tied,2,"archive.z:1",journal,maximum:1);
            CheckHeldPage(tied,1,"archive.z:1",journal,exact:"archive.z");
            CheckHeldPage(tied,1,"archive.a:1",journal,exact:"archive.a");
            CheckHeldPage(tied,1,"",journal,exact:"archive.absent");
            CheckHeldPage(tied,1,null,journal,exact:"archive.z ");
            CheckHeldPage(tied,1,null,journal,exact:"archive.z",nonce:Guid.Empty.ToString("N"));
            FileSystem.Data.DuringSettingsRead = () => Connection.All.Remove(tied);
            typeof(RpConfig).GetProperty(nameof(RpConfig.Current)).SetValue(null,null);
            CheckHeldPage(tied,1,null,journal,exact:"archive.z");
            Check(!Connection.All.Contains(tied),"exact response retired during settings read");
            Connection.All.Add(tied);
            var originalLocks = sessions[tied.Id].ProtectedDiscards;
            FileSystem.Data.DuringSettingsRead = () => sessions[tied.Id].ProtectedDiscards = new(originalLocks,StringComparer.Ordinal);
            typeof(RpConfig).GetProperty(nameof(RpConfig.Current)).SetValue(null,null);
            CheckHeldPage(tied,1,null,journal,unprotectedOnly:true);
            Check(FileSystem.Data.DuringSettingsRead == null && !ReferenceEquals(originalLocks,sessions[tied.Id].ProtectedDiscards),
                "replacement lock set with identical contents retires the in-flight unprotected picker");
            CheckHeldPage(tied,1,"archive.a:1\narchive.b:1\narchive.c:1\narchive.d:1",journal,unprotectedOnly:true);
            CheckHeldPage(tied,2,"",journal,unprotectedOnly:true);
            const string settings = "darkrp/settings.json";
            var configured = FileSystem.Data.TryGetValue(settings,out var saved);
            var console = new Connection { IsHost = true };
            try
            {
                const HeldDiscardView serverOnly = HeldDiscardView.ServerProtected;
                const HeldDiscardView candidates = HeldDiscardView.Candidates;
                FileSystem.Data[settings] = """{"NonDiscardableProducts":["archive.z","archive.d","archive.b","archive.a","archive.c","archive.empty"]}""";
                RpConfig.ReloadCommand(console);
                CheckHeldPage(tied,1,"archive.a:1\narchive.b:1\narchive.c:1\narchive.d:1",journal,byQuantity:true,discardView:serverOnly);
                CheckHeldPage(tied,2,"archive.z:1",journal,byQuantity:true,discardView:serverOnly);
                CheckHeldPage(tied,1,"",journal,discardView:candidates);
                var manual = sessions[tied.Id].ProtectedDiscards;
                manual.Add("archive.c");
                FileSystem.Data[settings] = """{"NonDiscardableProducts":["archive.z","archive.a","archive.empty"]}""";
                RpConfig.ReloadCommand(console);
                CheckHeldPage(tied,1,"archive.a:1\narchive.z:1",journal,discardView:serverOnly);
                CheckHeldPage(tied,1,"archive.a:1",journal,discardView:serverOnly,filter:".A");
                CheckHeldPage(tied,1,"archive.c:1\narchive.z:1",journal,protectedFilter:"");
                CheckHeldPage(tied,1,"archive.a:1\narchive.b:1\narchive.d:1",journal,unprotectedOnly:true);
                CheckHeldPage(tied,1,"archive.b:1\narchive.d:1",journal,discardView:candidates);
                CheckHeldPage(tied,1,"archive.d:1",journal,discardView:candidates,filter:".D");
                FileSystem.Data[settings] = """{"Modules":{"InventoryDiscard":false},"NonDiscardableProducts":["archive.z"]}""";
                RpConfig.ReloadCommand(console);
                CheckHeldPage(tied,1,"archive.z:1",journal,discardView:serverOnly);
                CheckHeldPage(tied,1,"",journal,discardView:candidates);
                Check(ReferenceEquals(manual,sessions[tied.Id].ProtectedDiscards) && manual.SetEquals(["archive.c","archive.z"])
                    && inventoryDiscards.Count == 0,"picker reads never unlock or queue items");
                manual.Remove("archive.c");
                FileSystem.Data[settings] = """{"Modules":{"Inventory":false},"NonDiscardableProducts":["archive.z"]}""";
                RpConfig.ReloadCommand(console);
                CheckHeldPage(tied,1,"",journal,discardView:serverOnly);
                CheckHeldPage(tied,1,"",journal,discardView:candidates);
                CheckHeldPage(tied,1,"",journal,maximum:1);
                CheckHeldPage(tied,1,"",journal,exact:"archive.z");
                CheckHeldPage(tied,1,"",journal,unprotectedOnly:true);
            }
            finally
            {
                if (configured) FileSystem.Data[settings] = saved;
                else FileSystem.Data.Remove(settings);
                RpConfig.ReloadCommand(console);
            }
            Connection.All.Remove(tied);
            CheckHeldPage(tied,1,null,journal,maximum:1);
            CheckHeldPage(tied,1,null,journal,unprotectedOnly:true);
            Check(sessions[tied.Id].ProtectedDiscards.SetEquals(["archive.z"]),"low-stock read preserves protection");
            CloseProfile(tied);
            additionalPlayers.Remove(tied);
        }
        else if (mode == "distance")
        {
            const string off = "Rappels de satiété désactivés.";
            const string on = "Rappels de satiété activés pour cette session à 97/100 ou moins.";
            Read(a, "Fullness: 98/100. Points above the low fullness threshold: 1.");
            Read(a, "Satiété : 98/100. Points au-dessus du seuil de satiété faible : 1.", "needs fr");
            Read(a, off, "remindstatus fr");
            Read(a, on, "remindon fr");
            Read(a, off, "remindoff fr");
            Check(!sessions[a.Id].Needs.ReminderEnabled, "explicit French opt-out");
            Read(a, on, "remindon fr");
            Read(a, "Fullness reminders on for this session at 97/100 or below.", "remindstatus");
            replies.Clear();
            recipients.Clear();
            Time.NowDouble = 130;
            AdvanceNeeds();
            AdvanceNeeds();
            Check(replies.Single() == ReplyStatus(a) + "Satiété faible : 97/100. Ouvrez votre inventaire pour voir l’aperçu des aliments."
                && recipients.Single() == (a,a.Id), "English read preserves French reminder at threshold");
            Read(a, "Fullness: 97/100. Low fullness. Check Inventory for food and preview an item before using it.");
            CloseProfile(a);
            Connection.All.Remove(a);
            var replacement = new Connection { SteamId = a.SteamId, Id = a.Id };
            Join(replacement);
            Read(replacement, off, "remindstatus fr");
            Check(!sessions[a.Id].ReminderFrench && !sessions[a.Id].Needs.ReminderEnabled,
                "same-ID rejoin resets reminder language and opt-in");
            CloseProfile(replacement);
            Connection.All.Remove(replacement);
        }
        else if (mode == "fit")
        {
            // The Release Audit retired Session.Meal in db37631a. A legacy nonce is still accepted for a read-only preview.
            Read(picker, "orchardtray.apple (held: 2) | Fullness: 98 → 100/100. Preview only.",
                $"{preview} {Guid.NewGuid():N}", elapsed:1);
            Compare(picker,fruitA,fruitB,"orchardtray.apple | Fullness gain +2, excess 13\norchardtray.lime | Fullness gain +2, excess 18");
            Compare(picker,fruitB,fruitA,"orchardtray.lime | Gain de satiété +2, excédent 18\norchardtray.apple | Gain de satiété +2, excédent 13",true);
            foreach (var invalid in new[] { fruitA, "orchardtray.fig", "orchardtray.kiwi" })
                Compare(picker,fruitA,invalid,"Food comparison unavailable.");
            Compare(a,fruitA,fruitB,"Comparaison des aliments indisponible.",true);
            Read(picker, value + " Remaining room: 2. Effective gain: +2.", info);
            Read(picker, valueFr + " Capacité restante : 2. Gain actuel : +2.", infoFr);
            Read(b, valueFr + " Capacité restante : 0. Gain actuel : +0.", infoFr);
            Read(picker, "No held food can restore its full amount right now.", "foodsuggest");
            Suggested(picker,"",0);
            Read(picker, "Aucun aliment de votre inventaire ne peut apporter tous ses points de satiété pour le moment.", "foodsuggest fr");
            Read(picker, "orchardtray.apple (held: 2) | Fullness: 98 → 100/100. Preview only.", preview);
            Time.NowDouble = 250;
            Read(picker, "Suggested food: orchardtray.apple (+15 fullness). Preview it in Inventory before use.", "foodsuggest");
            Suggested(picker,fruitA,15);
            Time.NowDouble = 260;
            Read(picker, "Aliment suggéré : orchardtray.apple (+15 de satiété). Consultez l’aperçu dans votre inventaire avant de le consommer.", "foodsuggest fr");
            Time.NowDouble = 300;
            Read(picker, "Suggested food: orchardtray.lime (+20 fullness). Preview it in Inventory before use.", "foodsuggest");
            Time.NowDouble += 11;
            Read(picker, value + " Remaining room: 20. Effective gain: +15.", info);
            var replacement = new Connection { Id = picker.Id, SteamId = picker.SteamId };
            var rows = journal.Data.Count;
            DarkRPNext.ShopStartup.Get(Scene).DuringDiscovery = () =>
            {
                CloseProfile(picker);
                Connection.All.Remove(picker);
                Join(replacement);
            };
            replies.Clear();
            recipients.Clear();
            Time.NowDouble++;
            RunRoleplay(picker, infoFr, Guid.Empty);
            Check(replies.Single().StartsWith(ReplyStatus(replacement) + "Welcome!")
                && recipients.Single() == (replacement, replacement.Id) && journal.Data.Count == rows,
                "stale capacity request suppressed during provider turnover");
            Read(replacement, valueFr + " Capacité restante : 0. Gain actuel : +0.", infoFr);
            var successor = new Connection { Id = replacement.Id, SteamId = replacement.SteamId };
            DarkRPNext.ShopStartup.Get(Scene).DuringDiscovery = () =>
            {
                CloseProfile(replacement);
                Connection.All.Remove(replacement);
                Join(successor);
            };
            replies.Clear();
            recipients.Clear();
            Time.NowDouble++;
            Rpc.Caller = replacement;
            CompareHeldFood(fruitA,fruitB,true);
            Check(replies.Single().StartsWith(ReplyStatus(successor) + "Welcome!") && recipients.Single() == (successor,successor.Id)
                && journal.Data.Count == rows,"replaced session receives no retired comparison");
            replacement = successor;
            CloseProfile(replacement);
            Connection.All.Remove(replacement);
            CloseProfile(a);
        }
        else if (mode == "suggest")
        {
            const string suggest = "foodsuggest";
            Read(picker, "Suggested food: orchardtray.apple (+2 fullness). Preview it in Inventory before use.", suggest);
            // Cross the sixteenth full drain interval, including the initial held-page read.
            Time.NowDouble = 261;
            var request = Guid.NewGuid();
            Read(picker, "orchardtray.apple (held: 2) | Fullness: 84 → 99/100. Preview only.", $"{preview} {request:N}", elapsed:0);
            Read(picker, "Suggested food: orchardtray.lime (+16 fullness). Preview it in Inventory before use.", suggest);
            Read(picker, "Aliment suggéré : orchardtray.lime (+16 de satiété). Consultez l’aperçu dans votre inventaire avant de le consommer.", "foodsuggest fr");
            Suggested(picker,fruitB,16,true);
            var suggestionShop = DarkRPNext.ShopStartup.Get(Scene);
            var figOnly = new ProductDefinition(1,"orchardtray.fig","fig","Fresh fruit");
            Check(ProductCatalog.TryBuild([figOnly],[figOnly.Id],out var figCatalog,out _),"shop-only fig has no food approval");
            try
            {
                suggestionShop.PickerCatalog = figCatalog;
                Suggested(picker,"",0);
            }
            finally { suggestionShop.PickerCatalog = null; }
            additionalPlayers[b].Health = 100;
            Read(b, "No held food can restore fullness right now.", suggest);
            Suggested(b,"",0);
            Read(b, "Aucun aliment de votre inventaire ne peut augmenter votre satiété pour le moment.", "foodsuggest fr");
            var successor = new Connection { SteamId = picker.SteamId, Id = picker.Id };
            var old = sessions[picker.Id];
            var rows = journal.Data.Count;
            try
            {
                suggestionShop.DuringDiscovery = () => sessions[picker.Id] = new Session { Owner = picker };
                Suggested(picker,null,0);
                Check(!ReferenceEquals(old,sessions[picker.Id]),"retired meal query cannot deliver to a new admission");
            }
            finally
            {
                sessions[picker.Id] = old;
                suggestionShop.DuringDiscovery = null;
            }
            DarkRPNext.ShopStartup.Get(Scene).DuringDiscovery = () =>
            {
                CloseProfile(picker);
                Connection.All.Remove(picker);
                Join(successor);
                Check(replies.Single().StartsWith(ReplyStatus(successor) + "Welcome!") && recipients.Single() == (successor, successor.Id),
                    "only fresh welcome during discovery");
                replies.Clear();
                recipients.Clear();
            };
            replies.Clear();
            recipients.Clear();
            Time.NowDouble++;
            RunRoleplay(picker, suggest, Guid.Empty);
            Check(sessions[picker.Id] != old && ProfileReady(successor) && sessions[successor.Id].Needs.LastFoodReceipt == Guid.Empty
                && replies.Count == 0 && recipients.Count == 0 && journal.Data.Count == rows,
                "food suggestion retires on same-ID rejoin during discovery");
            Read(successor, "No held food can restore fullness right now.", suggest);
            CloseProfile(successor);
            Connection.All.Remove(successor);
            CloseProfile(a);
        }
        else if (mode == "debit")
        {
            const string apple = "orchardtray.apple";
            const string inventoryHint = "Eat and drink from your Inventory.";
            var rows = journal.Data.Count;
            const string on = "Fullness reminders on for this session at 99/100 or below.";
            var original = Accounts.Get(a.Id);
            var other = Accounts.Get(b.Id);
            var currentHandle = sessions[a.Id].Needs;
            Read(a, "Food suggestions unavailable.", "foodsuggest");
            Suggested(a,"",0);
            Read(a, "Suggestions de nourriture indisponibles.", "foodsuggest fr",elapsed:0.25);
            Read(a, on, "remindon");
            Read(a, "Rappels de satiété activés pour cette session à 99/100 ou moins.", "remindstatus fr");
            replies.Clear();
            recipients.Clear();
            Time.NowDouble = 122;
            AdvanceNeeds();
            Time.NowDouble++;
            AdvanceNeeds();
            Check(replies.Single() == ReplyStatus(a) + "Low fullness: 98/100. Open Inventory to preview food."
                && recipients.Single() == (a, a.Id) && LastReplyTicket == sessions[a.Id].Route.Ticket
                && Rpc.Recipient == null && !sessions[b.Id].Needs.ReminderEnabled
                && ReferenceEquals(original, Accounts.Get(a.Id)) && ReferenceEquals(other, Accounts.Get(b.Id))
                && journal.Data.Count == rows, "private low reminder once to exact current recipient without charge");
            const string hint = " Low fullness. Check Inventory for food and preview an item before using it.";
            Read(a, "Fullness: 98/100." + hint);
            Read(a, "orchardtray.apple (held: 2) | Fullness: 98 → 100/100. Preview only.", preview);
            var legacyRequest = Guid.NewGuid();
            Read(a, "orchardtray.apple (held: 2) | Fullness: 98 → 100/100. Preview only.", $"{preview} {legacyRequest:N}");
            Time.NowDouble += 29.5;
            Read(a, inventoryHint, $"eat {legacyRequest:N}");
            Read(a, inventoryHint, "eat");
            Read(b, inventoryHint, $"eat {legacyRequest:N}");
            Read(a, value, info, 0.25);
            Read(a, valueFr, infoFr, 0.25);
            CheckHeldPage(a, 1, "", journal, "foods");
            CheckHeldPage(a, 1, "orchardtray.apple:2", journal);
            var beforeUse = Accounts.Get(a.Id);
            Time.NowDouble += 0.5;
            Check(TryConsumeItem(a, apple, out var usedApple) && usedApple == "Ate orchardtray.apple",
                "Inventory Use accepts a held and approved apple");
            var after = Accounts.Get(a.Id);
            Check(after.Receipt != Guid.Empty && after.Receipt != beforeUse.Receipt
                && after.Receipt == currentHandle.LastFoodReceipt && after.Inventory[apple] == 1 && after.Balance == 490
                && journal.Data.Count == rows + 1 && currentHandle.Fullness == 100,
                "Inventory Use debits once and restores only the available fullness");
            Check(!TryConsumeItem(a, apple, out var full) && full == "Already full"
                && ReferenceEquals(after, Accounts.Get(a.Id)) && journal.Data.Count == rows + 1,
                "a second use at the fullness cap is inert");
            Time.NowDouble += 10;
            CloseProfile(a);
            Connection.All.Remove(a);
            var fresh = new Connection { SteamId = a.SteamId, Id = a.Id };
            Join(fresh);
            Check(!currentHandle.ReminderEnabled && !currentHandle.TakeLowFullnessReminder()
                && !needs.TryGetStatus(a.Id, currentHandle, out _), "retired reminder handle cannot deliver");
            Read(fresh, "Fullness reminders off.", "remindstatus");
            var sent = replies.Count;
            Time.NowDouble += 0.5;
            RunRoleplay(a, "remindon", Guid.Empty);
            Check(replies.Count == sent && !sessions[fresh.Id].Needs.ReminderEnabled,
                "stale reminder command cannot opt replacement in");
            Read(fresh, inventoryHint, $"eat {legacyRequest:N}");
            Check(!TryConsumeItem(a, apple, out _), "stale owner cannot debit after reconnect");
            Check(Accounts.Get(fresh.Id).Inventory[apple] == 1 && journal.Data.Count == rows + 1,
                "same-ID reconnect keeps one apple and retires both prior receipts");
            CloseProfile(fresh);
            Connection.All.Remove(fresh);

            additionalPlayers[b].Health = 100;
            AdvanceNeeds();
            Time.NowDouble += 10;
            var rules = new PurchaseAdmissionRules(Scene);
            var events = new PurchaseEvents(Scene);
            var buyer = Accounts.Get(b.Id);
            var prior = journal.Data.Count;
            Rpc.Caller = b;
            QuotePurchase(apple);
            var code = replies.Last().Split(' ').Last();
            Check(!buyer.Inventory.ContainsKey(apple) && Guid.TryParseExact(code, "N", out _), "quoted apple before ownership");
            Read(b, value, info, 0.25);
            Read(b, valueFr, infoFr, 0.25);
            Read(b, "Informations nutritionnelles indisponibles.", "foodinfofr orchardtray.fig", 0.25);
            Read(b, unavailable, "foodinfo orchardtray.fig", 0.25);
            Read(b, unavailable, "foodinfo orchardtray.kiwi");
            Time.NowDouble += 0.5;
            ConfirmPurchase(code);
            Check(Accounts.Get(b.Id).Balance == buyer.Balance - 5 && Accounts.Get(b.Id).Inventory[apple] == 1
                && journal.Data.Count == prior + 1, "food information leaves original shop quote usable");
            Time.NowDouble += 0.5;
            FileSystem.Data[RestConfig.Path] = """{"Enabled":true,"SecondsToRest":5,"RestBenefitSeconds":10}""";
            const string startRest = "Rest started. Stay still for 5 seconds.";
            var purchased = Accounts.Get(b.Id);
            var handle = sessions[b.Id].Needs;
            Read(b, startRest, "rest");
            Time.NowDouble += 4.5;
            Read(b, "Rest complete. Fullness drain paused for 10s.", "reststatus");
            var expires = Time.NowDouble + 10;
            Read(b, "orchardtray.apple (held: 1) | Fullness: 99 → 100/100. Preview only.", preview);
            var purchasePreview = Guid.NewGuid();
            Read(b, "orchardtray.apple (held: 1) | Fullness: 99 → 100/100. Preview only.", $"{preview} {purchasePreview:N}");
            Check(ReferenceEquals(purchased, Accounts.Get(b.Id)) && handle.LastFoodReceipt == Guid.Empty
                && handle.Fullness == 99 && journal.Data.Count == prior + 1 && Time.NowDouble < expires,
                "rest completion and held preview preserve purchase and food receipts");
            Check(handle.TrySetReminder(true) && handle.TakeLowFullnessReminder() && !handle.TakeLowFullnessReminder(),
                "held apple preview does not reset low reminder");
            Time.NowDouble += 0.5;
            Check(TryConsumeItem(b, apple, out var usedPurchase) && usedPurchase == "Ate orchardtray.apple",
                "purchased apple can be used during the rest pause");
            var consumedReceipt = Accounts.Get(b.Id).Receipt;
            Check(consumedReceipt != Guid.Empty && consumedReceipt != purchased.Receipt && handle.LastFoodReceipt == consumedReceipt
                && Accounts.Get(b.Id).Inventory.GetValueOrDefault(apple) == 0 && Accounts.Get(b.Id).Balance == buyer.Balance - 5
                && journal.Data.Count == prior + 2, "purchased apple consumed once without second charge");
            Read(b, inventoryHint, $"eat {purchasePreview:N}");
            Check(!TryConsumeItem(b, apple, out var empty) && empty == "Item not owned"
                && handle.LastFoodReceipt == consumedReceipt && handle.Fullness == 100
                && sessions[b.Id].Rest.BenefitRemaining(Time.NowDouble) > 0 && journal.Data.Count == prior + 2,
                "one explicit food debit during rest pause and inert replay");
            var consumed = Accounts.Get(b.Id);
            Read(b, startRest, "rest");
            Time.NowDouble += 4.5;
            Read(b, "Rest complete.", "reststatus");
            Read(b, "Fullness drain paused for 2s.", "restbenefit");
            Time.NowDouble = expires - 0.5;
            Read(b, "Complete a rest to pause fullness drain for 10s.", "restbenefit");
            // The purchase and rest used 18 active seconds before the first pause.
            Time.NowDouble = expires + 1;
            Read(b, "Fullness: 100/100.");
            Check(!handle.TakeLowFullnessReminder(), "full player has no reminder after eating");
            Read(b, "Fullness: 99/100." + hint);
            Check(handle.TakeLowFullnessReminder() && !handle.TakeLowFullnessReminder(),
                "one committed apple rearms exactly one reminder after drain resumes");
            Check(ReferenceEquals(consumed, Accounts.Get(b.Id)) && handle.LastFoodReceipt == consumedReceipt
                && journal.Data.Count == prior + 2, "overlapping rest never extends first pause or changes either receipt");
            FileSystem.Data.Remove(RestConfig.Path);
            events.Dispose();
            rules.Dispose();
        }
        else
        {
            CheckHeldPage(picker, 1, "orchardtray.apple:2\norchardtray.lime:1\norchardtray.melon:1\norchardtray.pear:1", journal, "foods");
            CheckHeldPage(picker, 2, "orchardtray.plum:2", journal, "foods");
            CheckHeldPage(picker, 3, "", journal, "foods");
            CloseProfile(picker);
            Connection.All.Remove(picker);
            Read(a, unavailable, info);
            const string low = "Fullness: 98/100. Low fullness. Check Inventory for food and preview an item before using it.";
            Read(a, low);
            Read(a, "Satiété : 98/100. Votre satiété est faible. Consultez l’aperçu d’un aliment dans votre inventaire avant de le consommer.", "needs fr");
            Read(b, "Satiété : 100/100.", "needs fr");
            Read(b, "Fullness: 100/100.");
            Read(a, "orchardtray.apple (held: 2) | Fullness: 98 → 100/100. Preview only.", preview);
            Read(a, low);
            Read(a, "orchardtray.apple (held: 2) | Fullness: 98 → 100/100. Preview only.", $"{preview} {Guid.NewGuid():N}");
            additionalPlayers[b].Health = 100;
            AdvanceNeeds();
            Time.NowDouble += 10;
            Read(b, "Fullness: 99/100.");
            Read(b, "Food unavailable. Check your inventory and fullness.", preview);
            Check(Accounts.Get(a.Id).Inventory["orchardtray.apple"] == 2, "preview keeps both held apples");
            var retired = sessions[a.Id].Needs;
            CloseProfile(a);
            Connection.All.Remove(a);
            var replacement = new Connection { SteamId = a.SteamId, Id = a.Id };
            Join(replacement);
            var before = replies.Count;
            CloseProfile(a);
            RunRoleplay(a, "needs", Guid.Empty);
            Check(replies.Count == before && !needs.TryGetStatus(a.Id, retired, out _)
                && ProfileReady(replacement), "retired Needs owner cannot query or close replacement");
            Read(replacement, "Fullness: 100/100.");
            CloseProfile(replacement);
        }
        if (mode == "disabled") CloseProfile(a);
        CloseProfile(b);
    }
}
