static class RealTime { internal static double NowDouble; }

namespace DarkRPNext
{
    internal sealed partial class Profiles
    {
        internal void WithRoomHoldings(Guid session,IReadOnlyDictionary<string,int> inventory,Action inspect)
        {
            var prior = ready[session];
            ready[session] = prior with { Inventory = inventory };
            try { inspect(); }
            finally { ready[session] = prior; }
        }
    }
}

public sealed partial class GameManager
{
    // Take also rejects a missing profile. Inspect pending keys before any retry can consume them.
    private static bool Pending(object quotes, Guid session) =>
        ((System.Collections.IDictionary)quotes.GetType().GetField("pending",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(quotes)).Contains(session);

    private readonly List<(Connection Target,Guid Recipient,Guid Request,string Product,int Cost,Guid Code)> shopReviews = [];
    private readonly List<(Connection,Guid,Guid,string,string,string,string)> taggedStackChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveTaggedStackChoices(Guid recipient,Guid request,string first,string second,string third,string fourth,bool capture = true) =>
        taggedStackChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));

    private readonly List<(Connection,Guid,Guid,string,string,string,string)> delistedStackChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveDelistedStackChoices(Guid recipient,Guid request,string first,string second,string third,string fourth,bool capture = true) =>
        delistedStackChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));

    private readonly List<(Connection,Guid,Guid,string,string,string,string)> rangeRows = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveStackRange(Guid recipient,Guid request,string first,string second,string third,string fourth,bool capture = true) =>
        rangeRows.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));
    private readonly List<(Connection,Guid,Guid,int,long)> rangeTotals = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveStackRangeTotals(Guid recipient,Guid request,int stacks,long units,bool capture = true) =>
        rangeTotals.Add((Rpc.Recipient,recipient,request,stacks,units));

    private readonly List<(Connection,Guid,Guid,int,long)> labelTotals = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveInventoryLabelTotals(Guid recipient,Guid request,int stacks,long units,bool capture = true) =>
        labelTotals.Add((Rpc.Recipient,recipient,request,stacks,units));

    private readonly List<(Connection,Guid,Guid,string,string,string,string)> labelChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveInventoryLabelChoices(Guid recipient,Guid request,string first,string second,string third,string fourth,bool capture = true) =>
        labelChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));

    private readonly List<(Connection,Guid,Guid,string,string,string,string)> highStackChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveHighStackChoices(Guid recipient,Guid request,string first,string second,string third,string fourth,bool capture = true) =>
        highStackChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));

    private readonly List<(Connection,Guid,Guid,string,string,string,string)> lowStackChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveLowStackChoices(Guid recipient,Guid request,string first,string second,string third,string fourth,bool capture = true) =>
        lowStackChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));

    private readonly List<(Connection,Guid,Guid,string,string,string,long)> heldTrioSpaces = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveHeldTrioSpace(Guid recipient,Guid request,string first,string second,string third,long additional,bool capture = true) =>
        heldTrioSpaces.Add((Rpc.Recipient,recipient,request,first,second,third,additional));

    private readonly List<(Connection,Guid,Guid,string,string,long)> heldPairSpaces = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveHeldPairSpace(Guid recipient,Guid request,string first,string second,long pairs,bool capture = true) =>
        heldPairSpaces.Add((Rpc.Recipient,recipient,request,first,second,pairs));

    private readonly List<(Connection,Guid,Guid,string,int,long)> heldRooms = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveHeldRoom(Guid recipient,Guid request,string id,int held,long additionalRoom,bool capture = true) =>
        heldRooms.Add((Rpc.Recipient,recipient,request,id,held,additionalRoom));

    private readonly List<(Connection,Guid,Guid,long,int,int,int,int)> inventoryRooms = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveInventoryRoom(Guid recipient,Guid request,long usedUnits,int heldStacks,int unitLimit,int stackLimit,int perStackLimit,bool capture = true) =>
        inventoryRooms.Add((Rpc.Recipient,recipient,request,usedUnits,heldStacks,unitLimit,stackLimit,perStackLimit));

    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveShopReview(Guid recipient,Guid request,string product,int cost,Guid code,bool capture = true) =>
        shopReviews.Add((Rpc.Recipient,recipient,request,product,cost,code));

    private GameManager() { }
    private GameManager(TestJournal journal) => profiles = new Profiles(journal);

    private static void Transactions(string prices, string bindery)
    {
        const string id = "papermill.notebook";
        var a = new Connection { SteamId = 801 };
        var b = new Connection { SteamId = 802 };
        var host = new Connection { IsHost = true };
        var store = new TestJournal();
        Connection.All.Clear();
        FileSystem.Data.Prices = prices;
        void Restart()
        {
            var disk = new TestJournal();
            foreach (var row in store.Data) disk.Data.Add(row.Key, row.Value);
            store = disk;
            Current = new GameManager(store);
            Game.ActiveScene = Current.Scene;
            _ = new PurchaseAdmissionRules(Current.Scene);
            _ = new PurchaseEvents(Current.Scene);
            ((ISceneStartup)new ShopStartup(Current.Scene)).OnHostInitialize();
            Connection.All.Clear();
            Connection.All.AddRange([a,b]);
            if (!Current.OpenProfile(a) || !Current.OpenProfile(b)) throw new Exception("restart failed");
        }
        string Call(Connection caller, Action action, params Connection[] targets)
        {
            Rpc.Caller = caller;
            RealTime.NowDouble++;
            Time.NowDouble++;
            Current.recipients.Clear();
            Current.replies.Clear();
            action();
            if (!Current.recipients.SequenceEqual(targets.Select(c => (c,c.Id))) || Rpc.Recipient != null)
                throw new Exception("unexpected transaction recipients");
            return Current.replies.FirstOrDefault();
        }
        string Quote()
        {
            var reply = Call(a, () => QuotePurchase(id), a);
            var code = reply.Split(' ').Last();
            if (!reply.Contains("rp_buy_confirm") || !Guid.TryParseExact(code, "N", out _))
                throw new Exception("expected private buy quote");
            return code;
        }
        string Confirm(string code) => Call(a, () => ConfirmPurchase(code), a);
        void Refresh(string json)
        {
            FileSystem.Data.Prices = json;
            ShopStartup.RefreshCommand(host);
        }
        bool Balance(int left, int right) => Current.profiles.Get(a.Id)?.Balance == left
            && Current.profiles.Get(b.Id)?.Balance == right;

        Restart();
        void ReviewWindow()
        {
            string Issue()
            {
                Current.shopReviews.Clear();
                Call(a,() => RequestShopReview(id,Guid.NewGuid()));
                return Current.shopReviews.Single().Code.ToString("N");
            }
            var rows = store.Data.ToArray();
            var legacy = Quote();
            ConfirmPurchase(legacy);
            Check(Current.replies.Count == 1 && Pending(Current.purchaseQuotes,a.Id),
                "console quote retains its original confirmation throttle");
            var displaced = Issue();
            Current.sessions[a.Id] = new Session { Owner = a };
            Check(Confirm(displaced).Contains("unavailable"),"same buyer in a replacement admission cannot inherit a review");
            var expired = Issue();
            RealTime.NowDouble += PurchaseQuotes.Lifetime - 1;
            Check(Confirm(expired).Contains("unavailable") && !Pending(Current.purchaseQuotes,a.Id),
                "typed review expires at the exact deadline");
            var lost = Issue();
            var policy = RpConfig.Current;
            try
            {
                RpConfig.Current = null;
                ConfirmPurchase(lost);
                Check(!Pending(Current.purchaseQuotes,a.Id) && Current.replies.Count == 0,
                    "missing settings consume the exact immediate review silently");
            }
            finally { RpConfig.Current = policy; }
            Check(Confirm(lost).Contains("unavailable"),"restoring settings cannot revive the consumed review");
            var delayed = Issue();
            Current.sessions[a.Id].NextRequest += 0.5;
            ConfirmPurchase(delayed);
            Check(Current.replies.Count == 0 && Pending(Current.purchaseQuotes,a.Id),
                "later unrelated cooldown cannot use the issue exception");
            var immediate = Issue();
            var deadline = Current.sessions[a.Id].NextRequest;
            Time.NowDouble -= 0.125;
            ConfirmPurchase(immediate);
            Time.NowDouble += 0.125;
            ConfirmPurchase(delayed);
            Check(Current.replies.Count == 0 && Pending(Current.purchaseQuotes,a.Id)
                && store.Data.SequenceEqual(rows) && Balance(500,500),"rollback and superseded review preserve current offer without debit");
            ConfirmPurchase(immediate);
            ConfirmPurchase(immediate);
            Check(Current.replies.Single().Contains("Bought") && Current.recipients.Single() == (a,a.Id)
                && Current.sessions[a.Id].NextRequest == deadline && !Pending(Current.purchaseQuotes,a.Id)
                && Confirm(immediate).Contains("unavailable") && Balance(475,500) && store.Data.Count == 3
                && Current.profiles.GetInventory(a.Id)[id] == 1,"immediate review commits once without extending throttle");
        }
        ReviewWindow();
        store = new TestJournal();
        Restart();
        var custom = new ProductDefinition(1, "bindery.receipt", "Receipt", "Plain paper receipt.");
        const string approved = """{"bindery.receipt":{"Cost":7,"StockLimit":2}}""";
        var shop = ShopStartup.Get(Current.Scene);
        bool Hidden() => !shop.TryGet(custom.Id, out _, out _) && !shop.Browse(1).Contains(custom.Id);
        bool Rejected(ProductDefinition product) =>
            !DarkRPNext.Api.Rp.Server.TryRegisterProduct(product, out var token, out var error)
            && token == null && !string.IsNullOrWhiteSpace(error);
        Application.IsDedicatedServer = false;
        Check(Rejected(custom), "compiled registration requires dedicated host");
        Application.IsDedicatedServer = true;
        Check(Rejected(custom with { Id = id }) && Rejected(custom with { Id = "invalid" }),
            "mounted collision and invalid compiled metadata rejected");
        Check(DarkRPNext.Api.Rp.Server.TryRegisterProduct(custom, out var originalToken, out _)
            && Rejected(custom) && Hidden(), "compiled product unique and hidden before approval");
        Refresh(approved);
        Check(shop.TryGet(custom.Id, out var item, out var price) && item == custom && price.Cost == 7
            && shop.Browse(1).Contains(custom.Id), "approved compiled product visible");
        var offer = Call(a, () => QuotePurchase(custom.Id), a);
        Check(offer.Contains("rp_buy_confirm"), "compiled product receives private offer");
        originalToken.Dispose();
        Check(Hidden() && Confirm(offer.Split(' ').Last()).Contains("changed")
            && Balance(500,500) && store.Data.Count == 2, "disposal immediately blocks pending debit and listing");
        Check(DarkRPNext.Api.Rp.Server.TryRegisterProduct(custom, out var replacement, out _) && Hidden(),
            "identical replacement cannot inherit approval");
        Refresh("{");
        Check(Hidden(), "failed reload cannot restore disposed approval");
        Refresh(approved);
        originalToken.Dispose();
        Check(shop.TryGet(custom.Id, out _, out _) && shop.Browse(1).Contains(custom.Id),
            "fresh approval survives repeated disposal of old token");
        replacement.Dispose();
        Check(Hidden(), "replacement disposal hides listing");
        Refresh(prices);
        var buyerIndex = Connection.All.IndexOf(a);
        var swappedBuyer = new Connection { Id = a.Id, SteamId = a.SteamId };
        try
        {
            ResourceLibrary.OnProductScan = () => Connection.All[buyerIndex] = swappedBuyer;
            Call(a,() => RequestShopReview(id,Guid.NewGuid()));
            Check(ReferenceEquals(Connection.All[buyerIndex],swappedBuyer) && Current.shopReviews.Count == 0
                && !Pending(Current.purchaseQuotes,a.Id) && store.Data.Count == 2,
                "same-ID buyer replacement during listing discovery cannot issue or receive a review");
        }
        finally
        {
            ResourceLibrary.OnProductScan = null;
            Connection.All[buyerIndex] = a;
        }
        var code = Quote();
        Check(Balance(500,500) && store.Data.Count == 2, "private buy quote makes no posting");
        RealTime.NowDouble += 29;
        Check(Confirm(code).Contains("unavailable"), "purchase expires at 30 seconds");
        code = Quote();
        Refresh("""{"papermill.notebook":{"Cost":10,"StockLimit":1}}""");
        Check(Confirm(code).Contains("changed"), "reprice between quote and confirmation");
        code = Quote();
        Refresh("{}");
        Check(Confirm(code).Contains("changed"), "removed product blocks confirmation");
        Refresh(prices);
        foreach (var gate in new[] {"Characters", "Economy", "Commerce", "Inventory"})
        {
            code = Quote();
            var original = RpConfig.Current;
            RpConfig.Current = RpSettings.Parse("{\"Modules\":{\"" + gate + "\":false}}");
            if (gate == "Characters") Call(a, () => ConfirmPurchase(code));
            else Confirm(code);
            RpConfig.Current = original;
            Check(Confirm(code).Contains("unavailable") && store.Data.Count == 2, gate + " invalidates purchase");
        }

        code = Quote();
        Refresh("""{"papermill.notebook":{"Cost":25,"StockLimit":7}}""");
        Check(Confirm(code).Contains("changed") && store.Data.Count == 2, "limit-only change cancels quote");
        Refresh(prices);
        code = Quote();
        var index = ResourceLibrary.Mounted.FindIndex(p => p.ProductId == id);
        var saved = ResourceLibrary.Mounted[index];
        ResourceLibrary.Mounted[index] = new ProductResource { SchemaVersion = 1, ProductId = id,
            DisplayName = saved.DisplayName, Description = "Changed description only" };
        Refresh(prices);
        Check(Confirm(code).Contains("changed") && store.Data.Count == 2, "metadata-only change cancels quote");
        ResourceLibrary.Mounted[index] = saved;
        Refresh(prices);
        code = Quote();
        string Payment(Connection from, Connection to)
        {
            var reply = Call(from, () => QuotePayment(to.SteamId.Value.ToString(), "5"), from);
            if (!reply.Contains("rp_pay_confirm")) throw new Exception("expected transfer offer");
            return reply.Split(' ').Last();
        }
        var outgoing = Payment(a,b);
        var incoming = Payment(b,a);
        var peerBuy = Call(b, () => QuotePurchase(id), b).Split(' ').Last();
        Check(Pending(Current.paymentQuotes,a.Id) && Pending(Current.paymentQuotes,b.Id)
            && Pending(Current.purchaseQuotes,a.Id) && Pending(Current.purchaseQuotes,b.Id),
            "both sessions hold purchase and reciprocal payment quotes");
        Current.CloseProfile(a);
        Check(!Pending(Current.paymentQuotes,a.Id) && !Pending(Current.paymentQuotes,b.Id),
            "profile close immediately drops outgoing and incoming transfers");
        Check(!Pending(Current.purchaseQuotes,a.Id) && Pending(Current.purchaseQuotes,b.Id),
            "profile close removes only departing buyer offer");
        Connection.All.Remove(a);
        a = new Connection { SteamId = 801 };
        Connection.All.Add(a);
        Check(Current.OpenProfile(a) && Confirm(code).Contains("unavailable") && store.Data.Count == 2,
            "same account reconnect cannot confirm prior session offer");
        Check(Call(a, () => ConfirmPayment(outgoing), a).Contains("unavailable")
            && Call(b, () => ConfirmPayment(incoming), b).Contains("unavailable") && Balance(500,500)
            && store.Data.Count == 2, "reconnect cannot confirm either previous transfer");
        Check(Current.purchaseQuotes.Take(b.Id, peerBuy, RealTime.NowDouble) != null,
            "unrelated buyer retains usable offer");
        var delayed = Payment(a,b);
        var latest = Payment(a,b);
        Check(delayed != latest && Call(a, () => ConfirmPayment(delayed), a).Contains("unavailable")
            && Current.paymentQuotes.Take(Current.profiles, a.Id, latest, RealTime.NowDouble, RpConfig.Current) != null,
            "delayed confirmation preserves replacement transfer in same session");
        int committedCount = 0;
        ProductPurchased fact = default;
        Check(Rp.Server.TryObservePurchases(Current.Scene, "qa.post", 0, item => { committedCount++; fact = item; }, out var observer),
            "purchase observer registered");
        var unchanged = Current.profiles.Get(a.Id);
        bool NoSale() => committedCount == 0 && Balance(500,500) && store.Data.Count == 2
            && ReferenceEquals(Current.profiles.Get(a.Id),unchanged) && !Pending(Current.purchaseQuotes,a.Id)
            && Current.profiles.GetInventory(a.Id).Count == 0;
        void Withdraw(string mode)
        {
            if (mode == "unmount") ResourceLibrary.Mounted.RemoveAt(index);
            else if (mode == "metadata") ResourceLibrary.Mounted[index] = new ProductResource {
                SchemaVersion = 1, ProductId = id, DisplayName = saved.DisplayName, Description = "Unapproved revision" };
            else Refresh("{");
        }
        void Restore(string mode)
        {
            if (mode == "unmount") ResourceLibrary.Mounted.Insert(index,saved);
            else if (mode == "metadata") ResourceLibrary.Mounted[index] = saved;
            else Refresh(prices);
        }
        foreach (var mode in new[] { "unmount", "metadata", "failed refresh" })
        {
            var pending = Quote();
            Withdraw(mode);
            Check(shop.Browse(1).Contains(saved.DisplayName) && Confirm(pending).Contains("declined")
                && NoSale(), mode + " preserves browsing but denies settlement");
            Check(Call(a, () => QuotePurchase(id), a).Contains("Listing unavailable") && NoSale(),
                mode + " blocks fresh quote");
            Restore(mode);
            Check(Confirm(pending).Contains("unavailable") && NoSale(), mode + " cannot revive consumed offer");

            int calls = 0;
            Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene, "qa.withdraw", 0, request =>
            {
                calls++;
                Withdraw(mode);
                return false;
            }, out var rule), mode + " callback registered");
            var during = Quote();
            using (rule) Check(Confirm(during).Contains("declined") && calls == 1 && NoSale()
                && shop.Browse(1).Contains(saved.DisplayName), mode + " inside rule blocks charge and event");
            Restore(mode);
            Check(Confirm(during).Contains("unavailable") && NoSale(), mode + " callback refusal consumes quote");
        }
        void Cycle(string mode)
        {
            if (mode == "price")
            {
                Refresh("""{"papermill.notebook":{"Cost":26,"StockLimit":8}}""");
                if (!shop.TryGet(id,out _,out var high) || high.Cost != 26) throw new Exception("missing price change");
                Refresh(prices);
            }
            else
            {
                Withdraw("unmount");
                if (mode == "compiled")
                {
                    var same = new ProductDefinition(1,id,saved.DisplayName,saved.Description);
                    if (!Rp.Server.TryRegisterProduct(same,out var token,out var error)) throw new Exception(error);
                    token.Dispose();
                }
                else
                {
                    Refresh("{}");
                    if (shop.TryGet(id,out _,out _)) throw new Exception("withdrawal failed");
                }
                Restore("unmount");
                if (mode != "compiled") Refresh(prices);
            }
            if (!shop.TryGet(id,out _,out var restored) || restored.Cost != 25)
                throw new Exception("listing did not return");
        }
        foreach (var mode in new[] { "remount","price","compiled" })
        {
            var prior = Quote();
            Cycle(mode);
            RealTime.NowDouble += 28; // Confirm advances one more second.
            Check(Confirm(prior).Contains("changed") && NoSale() && Confirm(prior).Contains("unavailable"),
                mode + " retired approval cannot settle at 29 seconds");
            var calls = 0;
            Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene,"qa.cycle",0,_ =>
            {
                calls++;
                Cycle(mode);
                return false;
            },out var cycle),mode + " cycle rule installed");
            var during = Quote();
            RealTime.NowDouble += 28;
            using (cycle) Check(Confirm(during).Contains("declined") && calls == 1 && NoSale()
                && Confirm(during).Contains("unavailable"),mode + " restored during veto evaluation invalidates quote");
        }
        foreach (var dispose in new[] { false,true })
        {
            var previous = PurchaseAdmissionRules.Get(Current.Scene);
            int first = 0, queued = 0;
            Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene,"qa.owner",0,_ =>
            {
                first++;
                if (dispose) previous.Dispose();
                new PurchaseAdmissionRules(Current.Scene);
                return false;
            },out var switchOwner),"replacement rule registered");
            Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene,"qa.queued",1,_ => { queued++; return false; },
                out var pendingRule),"queued rule registered");
            var retired = Quote();
            using (switchOwner)
            using (pendingRule)
                Check(Confirm(retired).Contains("declined") && first == 1 && queued == 0 && NoSale()
                    && Confirm(retired).Contains("unavailable"),"retired rule owner skips queued callbacks, dispose=" + dispose);
            previous.Dispose();
        }
        Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene, "qa.stop", 0, request => request.ProductId == id, out var veto),
            "purchase veto registered");
        var stopped = Quote();
        Check(Confirm(stopped).Contains("declined") && Balance(500,500) && committedCount == 0 && store.Data.Count == 2,
            "veto makes no posting or notification");
        veto.Dispose();
        PurchaseAdmission seen = default;
        Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene, "qa.reprice", 0, request =>
        {
            seen = request;
            Refresh("""{"papermill.notebook":{"Cost":26,"StockLimit":8}}""");
            return false;
        }, out var reprice), "purchase callback registered");
        var changedCode = Quote();
        Check(Confirm(changedCode).Contains("declined") && seen == new PurchaseAdmission(801,id,25,0)
            && Balance(500,500) && store.Data.Count == 2 && committedCount == 0,
            "price change after admission never posts or announces");
        reprice.Dispose();
        Refresh(prices);
        Check(Confirm(changedCode).Contains("unavailable"), "declined quote remains consumed after price restore");
        Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene, "qa.fault", 0,
            _ => throw new InvalidOperationException("fixture veto"), out var fault), "faulting purchase rule registered");
        Check(Confirm(Quote()).Contains("declined") && Balance(500,500) && committedCount == 0
            && store.Data.Count == 2, "purchase rule fault closes transaction");
        fault.Dispose();
        Check(Rp.Server.TryObservePurchases(Current.Scene, "qa.fault", -1,
            _ => throw new InvalidOperationException("fixture observer"), out var broken), "faulting purchase observer registered");
        var cancellationRows = store.Data.ToArray();
        var cancelledCode = Guid.Empty;
        var cancelledReply = Call(a,() =>
        {
            RequestShopReview(id,Guid.NewGuid());
            cancelledCode = Current.shopReviews.Single().Code;
            CancelShopReview(cancelledCode);
        },a);
        Check(cancelledReply.EndsWith("Purchase review cancelled.") && !Pending(Current.purchaseQuotes,a.Id)
            && Confirm(cancelledCode.ToString("N")).Contains("unavailable")
            && store.Data.SequenceEqual(cancellationRows) && committedCount == 0,
            "immediate cancellation during quote cooldown retires exactly one review without a posting");
        Current.shopReviews.Clear();
        var old = Quote();
        Check(Call(a,() => CancelShopReview(Guid.ParseExact(old,"N")),a).EndsWith("Purchase review unavailable.")
            && Pending(Current.purchaseQuotes,a.Id),"typed cancellation leaves the exact console quote alone");
        var reviewRequest = Guid.NewGuid();
        var beforeReview = store.Data.ToArray();
        var reviewBuyer = Current.profiles.Get(a.Id);
        Check(Current.shopReviews.Count == 0 && Call(a,() => RequestShopReview(id,reviewRequest)) == null,
            "console quotes do not emit typed reviews and typed review does not duplicate console output");
        var review = Current.shopReviews.Single();
        Check(review == (a,a.Id,reviewRequest,id,25,review.Code) && review.Code != Guid.Empty
            && review.Code.ToString("N") != old && ReferenceEquals(reviewBuyer,Current.profiles.Get(a.Id))
            && store.Data.SequenceEqual(beforeReview) && Balance(500,500) && committedCount == 0,
            "private review identifies buyer, request, product and exact cost without charging");
        code = review.Code.ToString("N");
        Check(Call(a,() => CancelShopReview(cancelledCode),a).EndsWith("Purchase review unavailable.")
            && Call(b,() => CancelShopReview(review.Code),b).EndsWith("Purchase review unavailable.")
            && Pending(Current.purchaseQuotes,a.Id) && store.Data.SequenceEqual(cancellationRows)
            && Balance(500,500) && committedCount == 0,"stale and foreign cancellations preserve the replacement review");
        Check(Confirm(old).Contains("unavailable") && Call(b, () => ConfirmPurchase(code), b).Contains("unavailable"),
            "stale and foreign confirmations denied");
        Refresh(prices);
        Refresh("""{"papermill.notebook":{"Cost":25,"StockLimit":8},"papermill.postcard":{"Cost":6,"StockLimit":50}}""");
        Check(shop.TryGet("papermill.postcard",out _,out var otherPrice) && otherPrice.Cost == 6,
            "unrelated price refresh actually published");
        Refresh(prices);
        Check(Confirm(code).Contains("Bought") && Confirm(code).Contains("unavailable") && Balance(475,500)
            && store.Data.Count == 3 && Current.profiles.GetInventory(a.Id)[id] == 1,
            "replacement quote charges once and one private item survives replay");
        code = Quote();
        Check(committedCount == 1 && fact.Account == 801 && fact.ProductId == id && fact.Cost == 25 && fact.HeldCount == 1
            && fact.Receipt == Current.profiles.Get(a.Id).Receipt, "exactly one post-commit notification across retry");
        broken.Dispose();
        observer.Dispose();
        var pay = Call(a, () => QuotePayment("802", "75"), a).Split(' ').Last();
        Call(a, () => ConfirmPayment(pay), a, b);
        Check(Confirm(code).Contains("unavailable") && Balance(400,575) && store.Data.Count == 4,
            "payment changes profile and blocks the prior purchase");
        code = Quote();
        store.WriteOverride = (path, text) => { store.Data.Add(path, text); throw new IOException("lost purchase acknowledgement"); };
        Call(a, () => ConfirmPurchase(code));
        Check(!Current.ProfileReady(a) && Current.ProfileReady(b), "uncertain purchase evicts only buyer with no reply");
        Restart();
        Check(Confirm(code).Contains("unavailable") && Balance(375,575) && store.Data.Count == 5
            && Current.Ask(a, inventory:true).EndsWith(id + " × 2"), "lost purchase acknowledgement recovers once after transfer");
        pay = Call(b, () => QuotePayment("801", "25"), b).Split(' ').Last();
        var creditBefore = Current.profiles.Get(a.Id);
        var debitBefore = Current.profiles.Get(b.Id);
        var paymentWrites = 0;
        Guid paymentReceipt = default;
        store.WriteOverride = (path, text) =>
        {
            store.Data.Add(path, text);
            paymentWrites++;
            using var row = System.Text.Json.JsonDocument.Parse(text);
            paymentReceipt = row.RootElement.GetProperty("Pair").GetProperty("Receipt").GetGuid();
            throw new IOException("lost transfer acknowledgement");
        };
        Call(b, () => ConfirmPayment(pay));
        Check(!Current.ProfileReady(a) && !Current.ProfileReady(b) && Connection.All.Count == 0
            && Current.replies.Count == 0 && paymentWrites == 1 && paymentReceipt != Guid.Empty && paymentReceipt != Guid.Parse(pay),
            "ambiguous payment closes both sessions without replies after one distinct durable receipt");
        store.WriteOverride = null;
        bool Posted(Connection owner, Profile prior, int delta)
        {
            var after = Current.profiles.Get(owner.Id);
            return after.Account == prior.Account && after.Sequence == prior.Sequence + 1
                && after.Receipt == paymentReceipt && after.Balance == prior.Balance + delta;
        }
        bool Reconciled() => Call(b, () => ConfirmPayment(pay), b).Contains("unavailable") && Balance(400,550)
            && Posted(a, creditBefore, 25)
            && Posted(b, debitBefore, -25)
            && store.Data.Count == 6 && Current.profiles.GetInventory(a.Id)[id] == 2;
        a = new Connection { SteamId = 801, Id = a.Id };
        b = new Connection { SteamId = 802, Id = b.Id };
        Connection.All.AddRange([a,b]);
        Check(Current.OpenProfile(a) && Current.OpenProfile(b) && Reconciled(),
            "recycled connections reconcile both payment legs once before restart");
        Restart();
        Check(Reconciled(), "restart reconciles both transfer legs once and preserves purchases");

        // A protected delisted stack still consumes its two saved units, exactly once.
        store = new TestJournal();
        Restart();
        const string archived = "archive.retired";
        for (var n = 0; n < 2; n++)
            Check(Current.profiles.TryPurchase(a.Id,archived,1,5,Guid.NewGuid()),"seed delisted capacity fixture");
        var locks = Current.sessions[a.Id].ProtectedDiscards = new(StringComparer.Ordinal) { archived,"archive.depleted" };
        var defaults = RpConfig.Current;
        var three = RpSettings.Parse("""{"MaxInventoryUnits":3}""");
        var one = RpSettings.Parse("""{"MaxInventoryUnits":1}""");
        var initialBuyer = Current.profiles.Get(a.Id);
        var beforeCapacity = store.Data.ToArray();
        const string fullReason = "Total inventory capacity reached or exceeded. Consume eligible items or review an unprotected stack before discarding it to free space.";
        var purchases = new List<ProductPurchased>();
        Check(Rp.Server.TryObservePurchases(Current.Scene,"qa.capacity",0,purchases.Add,out var capacityObserver),
            "observe only confirmed purchases under the total cap");
        string Capacity(bool french = false) => Call(a,() => ReadInventoryCapacity(french),a);
        void HeldRoom(long expected)
        {
            var key = Guid.NewGuid();
            var priorCount = Current.heldRooms.Count;
            var hadQuote = Pending(Current.purchaseQuotes,a.Id);
            Call(a,() => ReadHeldRoom("archive.depleted",Guid.NewGuid()));
            Call(new Connection { Id = a.Id, SteamId = a.SteamId },() => ReadHeldRoom(archived,Guid.NewGuid()));
            Call(a,() =>
            {
                ReadHeldRoom(archived,Guid.Empty);
                ReadHeldRoom(archived,key);
                ReadHeldRoom(archived,Guid.NewGuid());
            });
            Check(Current.heldRooms.Skip(priorCount).Single() == (a,a.Id,key,archived,2,expected)
                && Current.replies.Count == 0 && ReferenceEquals(initialBuyer,Current.profiles.Get(a.Id))
                && store.Data.SequenceEqual(beforeCapacity) && purchases.Count == 0 && hadQuote == Pending(Current.purchaseQuotes,a.Id),
                "only a current positive holding returns physical room with no debit or quote change");
        }
        void ReadRoom(long used,int stacks,int unitLimit,int stackLimit,int perStack)
        {
            var token = Guid.NewGuid();
            var buyer = Current.profiles.Get(a.Id);
            var prior = Current.inventoryRooms.Count;
            var pending = Pending(Current.purchaseQuotes,a.Id);
            Call(a,() =>
            {
                ReadInventoryRoom(Guid.Empty);
                ReadInventoryRoom(token);
                ReadInventoryRoom(Guid.NewGuid());
            });
            Check(Current.inventoryRooms.Skip(prior).Single() == (a,a.Id,token,used,stacks,unitLimit,stackLimit,perStack)
                && Current.replies.Count == 0 && ReferenceEquals(buyer,Current.profiles.Get(a.Id))
                && store.Data.SequenceEqual(beforeCapacity) && purchases.Count == 0 && pending == Pending(Current.purchaseQuotes,a.Id),
                "one private room reply preserves wide holdings, pending quotes and account history");
        }
        void RetireRoomRead(Action read,Action change = null)
        {
            var admission = Current.sessions[a.Id];
            var before = (Current.heldRooms.Count,Current.inventoryRooms.Count,Current.heldPairSpaces.Count,Current.heldTrioSpaces.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,a),"room estimate targets the buyer");
                if (change == null) Current.sessions[a.Id] = new Session { Owner = a };
                else change();
            };
            try
            {
                Call(a,read);
                Check(Rpc.OnNextRecipient == null && Current.replies.Count == 0
                    && before == (Current.heldRooms.Count,Current.inventoryRooms.Count,Current.heldPairSpaces.Count,Current.heldTrioSpaces.Count),
                    "admission or inventory change retires the entire room reply");
            }
            finally { Rpc.OnNextRecipient = null; Current.sessions[a.Id] = admission; }
        }
        bool NoCapacityDebit() => purchases.Count == 0 && store.Data.SequenceEqual(beforeCapacity)
            && ReferenceEquals(initialBuyer,Current.profiles.Get(a.Id)) && Balance(498,500)
            && initialBuyer.Inventory[archived] == 2 && ReferenceEquals(locks,Current.sessions[a.Id].ProtectedDiscards)
            && locks.SetEquals([archived,"archive.depleted"])
            && !Pending(Current.purchaseQuotes,a.Id);
        try
        {
            var wideHoldings = new Dictionary<string,int> { ["a.x"] = int.MaxValue,
                ["b.x"] = int.MaxValue, ["c.x"] = 0 };
            Check(PurchaseQuotes.UsedUnits(wideHoldings) == 4294967294L
                && PurchaseQuotes.Usage(wideHoldings) == (4294967294L,2)
                && Capacity().EndsWith("Units held: 2 | Unlimited capacity"),"unlimited default and wide unit count");
            const string companion = "archive.second";
            var pairedStock = new Dictionary<string,int> { [archived] = 2, [companion] = 3 };
            Current.profiles.WithRoomHoldings(a.Id,pairedStock,() =>
            {
                void PairSpace(string policy,long expected)
                {
                    RpConfig.Current = RpSettings.Parse(policy);
                    var token = Guid.NewGuid();
                    var offset = Current.heldPairSpaces.Count;
                    Call(a,() => ReadHeldPairSpace(archived,archived,Guid.NewGuid()));
                    Call(a,() => ReadHeldPairSpace(archived,"archive.depleted",Guid.NewGuid()));
                    Call(a,() => ReadHeldPairSpace(archived,companion,token));
                    Check(Current.heldPairSpaces.Skip(offset).Single() == (a,a.Id,token,archived,companion,expected)
                        && Current.replies.Count == 0 && store.Data.SequenceEqual(beforeCapacity) && purchases.Count == 0
                        && pairedStock[archived] == 2 && pairedStock[companion] == 3 && !Pending(Current.purchaseQuotes,a.Id),
                        "physical pairs only for both positive stacks without a quote, debit or missing-item substitution");
                }
                RetireRoomRead(() => ReadHeldPairSpace(archived,companion,Guid.NewGuid()));
                PairSpace("{}",-1);
                PairSpace("""{"MaxInventoryUnits":10,"MaxInventoryStacks":1}""",2);
                PairSpace("""{"MaxInventoryUnits":10,"MaxUnitsPerStack":4}""",1);
                PairSpace("""{"MaxInventoryUnits":4}""",0);
                PairSpace("""{"MaxUnitsPerStack":2}""",0);
            });
            RpConfig.Current = defaults;
            Check(NoCapacityDebit(),"paired estimates preserve balance and saved profile");
            const string thirdStack = "archive.third";
            var trioStock = new Dictionary<string,int>(pairedStock) { [thirdStack] = 4 };
            Current.profiles.WithRoomHoldings(a.Id,trioStock,() =>
            {
                var pairCount = Current.heldPairSpaces.Count;
                var start = Current.heldTrioSpaces.Count;
                Call(a,() => ReadHeldTrioSpace(archived,companion,archived,Guid.NewGuid()));
                Call(a,() => ReadHeldTrioSpace(archived,companion,companion,Guid.NewGuid()));
                Call(a,() => ReadHeldTrioSpace(archived,archived,thirdStack,Guid.NewGuid()));
                Call(a,() => ReadHeldTrioSpace(archived,companion,"archive.depleted",Guid.NewGuid()));
                Check(Current.heldTrioSpaces.Count == start && Current.heldPairSpaces.Count == pairCount,
                    "duplicate or missing trio members cannot silently produce a pair estimate");
                void TrioSpace(string policy,long expected)
                {
                    RpConfig.Current = RpSettings.Parse(policy);
                    var nonce = Guid.NewGuid();
                    var offset = Current.heldTrioSpaces.Count;
                    Call(a,() => ReadHeldTrioSpace(archived,companion,thirdStack,nonce));
                    Check(Current.heldTrioSpaces.Skip(offset).Single() == (a,a.Id,nonce,archived,companion,thirdStack,expected)
                        && Current.heldPairSpaces.Count == pairCount && Current.replies.Count == 0
                        && trioStock[archived] == 2 && trioStock[companion] == 3 && trioStock[thirdStack] == 4
                        && !Pending(Current.purchaseQuotes,a.Id),"private complete sets obey shared space and the fullest stack");
                }
                RetireRoomRead(() => ReadHeldTrioSpace(archived,companion,thirdStack,Guid.NewGuid()));
                TrioSpace("{}",-1);
                TrioSpace("""{"MaxInventoryUnits":17,"MaxInventoryStacks":2}""",2);
                TrioSpace("""{"MaxInventoryUnits":17,"MaxUnitsPerStack":5}""",1);
                TrioSpace("""{"MaxInventoryUnits":11}""",0);
            });
            RpConfig.Current = defaults;
            Check(NoCapacityDebit(),"trio estimates retain the original profile and payment history");
            var changingStock = new Dictionary<string,int> { [archived] = 2 };
            Current.profiles.WithRoomHoldings(a.Id,changingStock,() =>
            {
                RetireRoomRead(() => ReadHeldRoom(archived,Guid.NewGuid()),() => changingStock[archived]++);
                RetireRoomRead(() => ReadInventoryRoom(Guid.NewGuid()),() => changingStock[companion] = 1);
                ReadRoom(4,2,0,0,0);
                RpConfig.Current = RpSettings.Parse("""{"MaxInventoryStacks":2}""");
                RetireRoomRead(() => ReadInventoryCapacity(false));
                RetireRoomRead(() => ReadInventoryCapacity(true),() =>
                {
                    changingStock.Remove(companion);
                    changingStock[archived] = 4;
                });
                RetireRoomRead(() => ReadInventoryCapacity(false),() => changingStock[archived]++);
                Check(Capacity().EndsWith("Units held: 5 | Unlimited units\nStacks: 1/2 | New product slots: 1"),
                    "fresh capacity reflects both stack-only and unit-only changes");
                RetireRoomRead(() => ReadInventoryCapacity(false),() => RpConfig.Current = defaults);
                Check(Capacity().EndsWith("Units held: 5 | Unlimited capacity"),
                    "fresh capacity uses the settings published during the prior read");
                RetireRoomRead(() => ReadRestockEstimate(archived,5,false));
                RetireRoomRead(() => ReadRestockEstimate(archived,5,true),() => changingStock[archived] = 4);
                Check(Call(a,() => ReadRestockEstimate(archived,4,false),a).EndsWith(archived + " | Target already met."),
                    "fresh estimate uses the reduced quantity after the earlier target stopped being met");
                Check(Call(a,() => InspectHeldStack(companion,false),a).EndsWith("Item not held."),
                    "the second stack is absent before acquisition");
                RetireRoomRead(() => InspectHeldStack(companion,true),() => changingStock.Add(companion,1));
                Check(Call(a,() => InspectHeldStack(companion,false),a).Contains(companion + " × 1\n")
                    && changingStock[companion] == 1 && changingStock[archived] == 4,
                    "fresh inspection shows the acquired stack after the stale absence reply was suppressed");
            });
            Check(NoCapacityDebit(),"interrupted capacity reads preserve the saved buyer");
            ReadRoom(2,1,0,0,0);
            HeldRoom(-1);
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryStacks":1,"MaxUnitsPerStack":5}""");
            HeldRoom(3);
            RpConfig.Current = RpSettings.Parse("""{"MaxUnitsPerStack":1}""");
            HeldRoom(0);
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryUnits":1,"MaxInventoryStacks":1,"MaxUnitsPerStack":2}""");
            Current.profiles.WithRoomHoldings(a.Id,wideHoldings,() => ReadRoom(4294967294L,2,1,1,2));
            Check(NoCapacityDebit(),"wide read restores the exact original buyer and protections");
            RpConfig.Current = three;
            Refresh("""{"papermill.notebook":{"Cost":499,"StockLimit":8}}""");
            Check(Call(a,() => QuotePurchase(id),a).EndsWith("Cannot buy this item. Insufficient funds for this item.")
                && NoCapacityDebit(),"a buyer with room receives private balance guidance without an offer");
            Refresh(prices);
            var twoStacks = RpSettings.Parse("""{"MaxInventoryStacks":2}""");
            var oneStack = RpSettings.Parse("""{"MaxInventoryStacks":1}""");
            RpConfig.Current = twoStacks;
            const string stackReason = "Inventory stack limit reached. A new product needs a free stack slot.";
            Check(Capacity().EndsWith("Units held: 2 | Unlimited units\nStacks: 1/2 | New product slots: 1"),
                "delisted protected units occupy one stack and depleted protection occupies none");
            var newStackCode = Quote();
            RpConfig.Current = oneStack;
            Check(Confirm(newStackCode).EndsWith("Quote unavailable because your profile or server settings changed. " + stackReason)
                && NoCapacityDebit() && Call(a,() => QuotePurchase(id),a).EndsWith("Cannot buy this item. " + stackReason)
                && NoCapacityDebit(),"a protected delisted stack fills the last slot and consumes a stale quote without debit");
            RpConfig.Current = twoStacks;
            Check(Confirm(newStackCode).Contains("unavailable") && NoCapacityDebit(),
                "restoring stack space cannot revive a consumed quote");
            RpConfig.Current = three;
            var reduced = Quote();
            ReadRoom(2,1,3,0,0);
            HeldRoom(1);
            Check(Capacity(true).EndsWith("Unités en inventaire : 2/3 | Places disponibles : 1")
                && Pending(Current.purchaseQuotes,a.Id),"capacity read leaves the original purchase pending");
            RpConfig.Current = one;
            HeldRoom(0);
            Check(Confirm(reduced).EndsWith("Quote unavailable because your profile or server settings changed. " + fullReason) && Capacity().EndsWith("Units held: 2/1 | Available space: 0")
                && Call(a,() => QuotePurchase(id),a).EndsWith("Cannot buy this item. " + fullReason) && NoCapacityDebit(),
                "lowering capacity consumes the quote without removing held items or debiting the buyer");
            RpConfig.Current = three;
            Check(Confirm(reduced).Contains("unavailable") && NoCapacityDebit(),"lifting a cap cannot revive the old quote");
            ResourceLibrary.OnProductScan = () => { ResourceLibrary.OnProductScan = null; RpConfig.Current = one; };
            Check(Call(a,() => QuotePurchase(id),a).EndsWith("Listing unavailable. Check rp_shop.")
                && ResourceLibrary.OnProductScan == null && ReferenceEquals(RpConfig.Current,one) && NoCapacityDebit(),
                "settings replaced during discovery prevent a new offer");
            RpConfig.Current = three;
            Check(Rp.Server.TryRegisterPurchaseRule(Current.Scene,"qa.limit",0,_ =>
                { RpConfig.Current = one; return false; },out var lowerLimit),"install capacity change during admission");
            using (lowerLimit)
                Check(Confirm(Quote()).Contains("declined") && ReferenceEquals(RpConfig.Current,one) && NoCapacityDebit(),
                    "final admission rechecks capacity settings before debit");
            RpConfig.Current = three;
            var exactFit = Quote();
            Check(Confirm(exactFit).Contains("Bought") && Confirm(exactFit).Contains("unavailable")
                && Call(a,() => QuotePurchase(id),a).EndsWith("Cannot buy this item. " + fullReason)
                && !Pending(Current.purchaseQuotes,a.Id) && Balance(473,500)
                && store.Data.Count == beforeCapacity.Length+1 && purchases.Count == 1
                && purchases[0].Receipt != Guid.Empty && purchases[0].ProductId == id && purchases[0].Cost == 25
                && Current.profiles.GetInventory(a.Id)[id] == 1 && Current.profiles.GetInventory(a.Id)[archived] == 2,
                "only the last available unit can be bought and the receipt cannot be replayed");
            RpConfig.Current = one;
            Check(Current.profiles.TryDebitItem(a.Id,Current.profiles.Get(a.Id),id,Guid.NewGuid()) > 0,
                "reduced purchase cap never prevents consumption");
            Restart();
            Check(Balance(473,500) && Capacity().EndsWith("Units held: 2/1 | Available space: 0")
                && Current.profiles.GetInventory(a.Id)[archived] == 2 && store.Data.Count == beforeCapacity.Length+2,
                "purchase and consumption replay once with the delisted units intact");
            RpConfig.Current = twoStacks;
            Check(Confirm(Quote()).Contains("Bought"),"two delisted units occupy one distinct slot");
            RpConfig.Current = oneStack;
            var refillCode = Quote();
            Check(Confirm(refillCode).Contains("Bought") && Confirm(refillCode).Contains("unavailable")
                && Balance(423,500) && store.Data.Count == beforeCapacity.Length+4,
                "a lowered distinct limit still allows one confirmed refill of the exact held product");
            RpConfig.Current = RpSettings.Parse("""{"MaxInventoryStacks":1,"MaxInventoryUnits":4}""");
            Check(Call(a,() => QuotePurchase(id),a).EndsWith("Cannot buy this item. " + fullReason)
                && !Pending(Current.purchaseQuotes,a.Id),"existing stacks still obey the independent unit limit");
            Restart();
            Check(Balance(423,500) && Current.profiles.GetInventory(a.Id)[id] == 2
                && Current.profiles.GetInventory(a.Id)[archived] == 2 && store.Data.Count == beforeCapacity.Length+4,
                "cold replay under a lower distinct cap preserves both stacks and exact debits");

            RpConfig.Current = defaults;
            Refresh("""{"papermill.notebook":{"Cost":25,"StockLimit":8},"papermill.postcard":{"Cost":6,"StockLimit":50}}""");
            var perProductQuote = Quote();
            var savedExcess = Current.profiles.Get(a.Id);
            var priorRows = store.Data.ToArray();
            RpConfig.Current = RpSettings.Parse("""{"MaxUnitsPerStack":1}""");
            const string perProductReason = "This product has reached or exceeded the server limit per stack.";
            Check(Confirm(perProductQuote).EndsWith("Quote unavailable because your profile or server settings changed. " + perProductReason)
                && Confirm(perProductQuote).Contains("unavailable")
                && Call(a,() => QuotePurchase(id),a).EndsWith("Cannot buy this item. " + perProductReason)
                && !Pending(Current.purchaseQuotes,a.Id) && ReferenceEquals(savedExcess,Current.profiles.Get(a.Id))
                && store.Data.SequenceEqual(priorRows) && Balance(423,500),
                "lower per-stack limit rejects pending and fresh top-ups without trimming existing excess");
            const string cardId = "papermill.postcard";
            var cardOffer = Call(a,() => QuotePurchase(cardId),a);
            Check(cardOffer.Contains("rp_buy_confirm") && Confirm(cardOffer.Split(' ').Last()).Contains("Bought")
                && Call(a,() => QuotePurchase(cardId),a).EndsWith("Cannot buy this item. " + perProductReason)
                && !Pending(Current.purchaseQuotes,a.Id) && Balance(417,500) && store.Data.Count == priorRows.Length+1
                && Current.profiles.GetInventory(a.Id)[id] == 2 && Current.profiles.GetInventory(a.Id)[archived] == 2
                && Current.profiles.GetInventory(a.Id)[cardId] == 1,
                "another product can fill its own limit once while two stacks remain above the new limit");
            Refresh(prices);
        }
        finally
        {
            capacityObserver.Dispose();
            ResourceLibrary.OnProductScan = null;
            RpConfig.Current = defaults;
        }

        // Use the sample business and operator file with two independent live quotes.
        store = new TestJournal();
        Restart();
        const string bookmark = "bindery.bookmark";
        IDisposable Register()
        {
            if (!CityExamples.BinderyBusiness.TryRegister(out var handle,out var error)) throw new Exception(error);
            return handle;
        }
        string Offer(Connection buyer)
        {
            var reply = Call(buyer, () => QuotePurchase(bookmark), buyer);
            if (!reply.Contains("rp_buy_confirm")) throw new Exception(reply);
            return reply.Split(' ').Last();
        }
        string Buy(Connection buyer, string offerCode) => Call(buyer, () => ConfirmPurchase(offerCode), buyer);
        var sales = new List<ProductPurchased>();
        Check(Rp.Server.TryObservePurchases(Current.Scene,"qa.bindery",0,sales.Add,out var subscription),
            "observe Bindery purchases");
        bool Exact(int units) => Balance(500 - 7 * units,500 - 7 * units)
            && store.Data.Count == 2 + 2 * units && sales.Count == 2 * units
            && new[] {a,b}.All(buyer => Current.profiles.GetInventory(buyer.Id)[bookmark] == units
                && sales.Count(s => s.Account == buyer.SteamId.Value && s.ProductId == bookmark && s.Cost == 7) == units);
        ResourceLibrary.OnProductScan = () => throw new InvalidOperationException("SDK228_SENTINEL");
        Check(!CityExamples.BinderyBusiness.TryRegister(out var failed,out var discoveryError)
            && failed == null && discoveryError == "Product discovery failed." && CompiledProducts.Find(bookmark) == null,
            "Bindery discovery fault returns stable error and leaves no registration");
        ResourceLibrary.OnProductScan = null;
        using var business = Register();
        Refresh(bindery);
        var left = Offer(a);
        var right = Offer(b);
        Refresh(bindery);
        Check(left != right && Buy(a,left).Contains("Bought") && Buy(b,right).Contains("Bought") && Exact(1),
            "both Bindery buyers retain quotes across unchanged refresh");
        IDisposable remount = null;
        foreach (var replace in new[] {false,true})
        {
            left = Offer(a);
            var issued = RealTime.NowDouble;
            right = Offer(b);
            if (replace) business.Dispose();
            else Refresh("{}");
            Check(Buy(a,left).Contains("changed") && Exact(1), "first buyer refused during withdrawal, replacement " + replace);
            if (replace) remount = Register();
            Refresh(bindery);
            Check(Buy(b,right).Contains("changed") && Buy(a,left).Contains("unavailable") && Buy(b,right).Contains("unavailable")
                && RealTime.NowDouble - issued < 30 && Exact(1), "second buyer cannot revive old code before expiry, replacement " + replace);
        }
        left = Offer(a);
        right = Offer(b);
        Check(Buy(b,right).Contains("Bought") && Buy(a,left).Contains("Bought") && Exact(2),
            "fresh reverse-order purchases after identical Bindery replacement");
        subscription.Dispose();
        remount.Dispose();
        Restart();
        Check(Exact(2), "Bindery balances and holdings survive restart after disposal");
    }
}
