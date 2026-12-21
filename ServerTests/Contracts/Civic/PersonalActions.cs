enum SyncFlags { FromHost }
sealed class SyncAttribute : Attribute { public SyncAttribute(SyncFlags flags) { } }
readonly record struct Color(float R,float G,float B)
{
    internal static Color White => new(1,1,1);
}
sealed partial class Actor
{
    private readonly PlayerData clothing = new();
    internal Action AfterTint;
    internal int TintWrites { get; private set; }
    internal int ClothingPreset
    {
        get => clothing.ClothingPreset;
        set
        {
            TintWrites++;
            clothing.ClothingPreset = value;
            var callback = AfterTint;
            AfterTint = null;
            callback?.Invoke();
        }
    }
}

public sealed partial class GameManager
{
    private readonly List<(Connection,Guid,Guid,int,int,int)> quickCountReplies = [];
    private void ReceiveQuickCounts(Guid recipient,Guid request,int first,int second,int third) =>
        quickCountReplies.Add((Rpc.Recipient,recipient,request,first,second,third));
    private readonly List<(Connection,Guid,Guid,string,string,string,string)> personalLockPages = [];
    private void ReceivePersonalLockChoices(Guid recipient,Guid request,string first,string second,string third,string fourth) =>
        personalLockPages.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));
    private readonly List<(Connection,Guid,Guid,Guid,int)> unlockReviews = [];
    private void ReceiveTaggedUnlockReview(Guid recipient,Guid request,Guid token,int count) =>
        unlockReviews.Add((Rpc.Recipient,recipient,request,token,count));
    private readonly List<(Connection,Guid,Guid,Guid,int,int)> heldReviews = [];
    private void ReceiveHeldProtectionReview(Guid recipient,Guid request,Guid token,int additions,int available) =>
        heldReviews.Add((Rpc.Recipient,recipient,request,token,additions,available));
    private readonly List<(Connection,Guid,Guid,int,int,int)> capacityReplies = [];
    private void ReceiveProtectionCapacity(Guid recipient,Guid request,int total,int limit,int depleted) =>
        capacityReplies.Add((Rpc.Recipient,recipient,request,total,limit,depleted));
    private readonly List<(Connection,Guid,Guid,(int,bool,bool,int,bool,bool))> pairStates = [];
    private void ReceivePairLockStatus(Guid recipient,Guid request,int firstHeld,bool firstPersonal,bool firstServer,
        int secondHeld,bool secondPersonal,bool secondServer) =>
        pairStates.Add((Rpc.Recipient,recipient,request,(firstHeld,firstPersonal,firstServer,secondHeld,secondPersonal,secondServer)));
    private readonly List<(Connection,Guid,Guid,string,int,bool,bool)> protectionStates = [];
    private readonly List<(Connection,Guid,Guid,int,int,int,int)> heldPageCounts = [];
    private void ReceiveHeldPageQuantities(Guid recipient,Guid request,int a,int b,int c,int d) =>
        heldPageCounts.Add((Rpc.Recipient,recipient,request,a,b,c,d));
    private readonly List<(Connection,Guid,Guid,int,int,int)> heldPageMasks = [];
    private void ReceiveHeldPageStatus(Guid recipient,Guid request,int present,int personal,int server) =>
        heldPageMasks.Add((Rpc.Recipient,recipient,request,present,personal,server));
    private readonly List<(Connection,Guid,Guid,int)> pageProtections = [];
    private void ReceiveHeldPageProtection(Guid recipient,Guid request,int newlyProtected) =>
        pageProtections.Add((Rpc.Recipient,recipient,request,newlyProtected));
    private readonly List<(Connection,Guid,Guid,int,int)> protectionBatches = [];
    private void ReceiveProtectionBatchResult(Guid recipient,Guid request,int changed,int remaining) =>
        protectionBatches.Add((Rpc.Recipient,recipient,request,changed,remaining));
    private readonly List<(Connection,Guid,Guid,string,int,bool,bool)> reviewedLocks = [];
    private void ReceiveReviewedProtectionResult(Guid recipient,Guid request,string id,int held,bool personal,bool serverProtected) =>
        reviewedLocks.Add((Rpc.Recipient,recipient,request,id,held,personal,serverProtected));
    private void ReceiveStackProtection(Guid recipient,Guid request,string id,int held,bool personal,bool serverProtected) =>
        protectionStates.Add((Rpc.Recipient,recipient,request,id,held,personal,serverProtected));
    private readonly List<(Connection,Guid,Guid,int,string)> depletedPages = [];
    private void ReceiveDepletedLocks(Guid recipient,Guid request,int page,string rows) =>
        depletedPages.Add((Rpc.Recipient,recipient,request,page,rows));
    private readonly List<(Connection Filter,Guid Recipient,Guid Request,Guid Token,int Count)> depletedReviewReplies = [];
    private void ReceiveDepletedRemoval(Guid recipient,Guid request,Guid token,int count) =>
        depletedReviewReplies.Add((Rpc.Recipient,recipient,request,token,count));
    private readonly List<(Connection,Guid,Guid,string,string,string,string)> smallestChoices = [];
    private void ReceiveSmallestStackChoices(Guid recipient,Guid request,string first,string second,string third,string fourth) =>
        smallestChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));
    private readonly List<(Connection,Guid,Guid,string,string,string,string)> unprotectedChoices = [];
    private void ReceiveUnprotectedChoices(Guid recipient,Guid request,string first,string second,string third,string fourth) =>
        unprotectedChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));
    private readonly List<(Connection,Guid,Guid,string,string,string,string)> largestChoices = [];
    private void ReceiveLargestStackChoices(Guid recipient,Guid request,string first,string second,string third,string fourth) =>
        largestChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));
    private readonly List<(Connection,Guid,Guid,int)> discardLimits = [];
    private void ReceiveDiscardLimit(Guid recipient,Guid request,int limit) =>
        discardLimits.Add((Rpc.Recipient,recipient,request,limit));
    private readonly List<(Connection,Guid,Guid,string,string,string,string)> reclaimableChoices = [];
    private void ReceiveReclaimableChoices(Guid recipient,Guid request,string first,string second,string third,string fourth) =>
        reclaimableChoices.Add((Rpc.Recipient,recipient,request,first,second,third,fourth));
    private readonly List<(Connection,Guid,Guid,string,int,int)> discardResults = [];
    private readonly List<(Connection,Guid,Guid,string,int,int)> discardDisabled = [];
    private readonly List<(Connection,Guid,Guid,string,int)> discardProgress = [];
    private void ReceiveDiscardPending(Guid recipient,Guid request,string id,int removed) =>
        discardProgress.Add((Rpc.Recipient,recipient,request,id,removed));
    private readonly List<(Connection,Guid,Guid,string,int,int)> serverProtectedResults = [];
    // Server 83d30ccf: the result carries one DarkRPNext.DrnDiscardRefusal code instead of the disabled and protected flags.
    private void ReceiveInventoryDiscard(Guid recipient,Guid request,string id,int removed,int remaining,int reason = 0)
    {
        var receipt = (Rpc.Recipient,recipient,request,id,removed,remaining);
        discardResults.Add(receipt);
        if (reason == (int)DarkRPNext.DrnDiscardRefusal.Disabled) discardDisabled.Add(receipt);
        if (reason == (int)DarkRPNext.DrnDiscardRefusal.Protected) serverProtectedResults.Add(receipt);
    }

    private void CheckGivePreviews(TestJournal disk,string item)
    {
        var peer = new Connection { SteamId = 8088 };
        disk.Save(new Profile(1,8088,JobId.Citizen,375));
        Connection.All.Add(peer);
        Check(OpenProfile(peer),"preview recipient ready");
        actor.Scene = Scene;
        var target = additionalPlayers[peer] = new Actor { Owner = peer, Scene = Scene, Position = new(160) };
        Scene.Trace.GameObject = new GameObject(Scene) { Resident = target };
        Scene.Trace.HitPosition = new(160);
        var rows = disk.Data.ToArray();
        var source = Accounts.Get(owner.Id);
        var destination = Accounts.Get(peer.Id);
        void Preview(bool aimed,bool french,string expected)
        {
            Time.NowDouble += 1;
            replies.Clear();
            recipients.Clear();
            if (aimed) CheckInventoryGive(owner,null,item,2,french,true);
            else ShowInventoryGivePreview(owner,"8088",item,2,french);
            Check(replies.Single() == ReplyStatus(owner) + expected && recipients.Single() == (owner,owner.Id) && Rpc.Recipient == null,
                "private give preview with exact recipient disclosure");
            Check(ReferenceEquals(Accounts.Get(owner.Id),source) && ReferenceEquals(Accounts.Get(peer.Id),destination)
                && source.Balance == 470 && source.Inventory.Count == 1 && source.Inventory[item] == 6
                && destination.Balance == 375 && destination.Inventory.Count == 0 && disk.Data.SequenceEqual(rows),
                "preview leaves both inventories, money and journal unchanged");
        }
        Preview(false,false,$"Preview only — {item} × 2 to 8088. Transfers unavailable. No items moved.");
        Preview(true,true,$"Aperçu uniquement — {item} × 2 vers le joueur visé. Transfert indisponible. Aucun objet déplacé.");
        const string denied = "Preview unavailable. Both players must be active within 160 units.";
        // Same live pawn, connection and object. Only the controller changes during target selection.
        Scene.Trace.OnHit = () =>
        {
            Scene.Trace.OnHit = null;
            actor.Controller = new Actor { Owner = owner, Scene = Scene, GameObject = actor };
        };
        Preview(true,false,denied);
        Check(actor.Controller != actor && actor.Controller.GameObject == actor,"controller changed during give trace");
        Preview(true,false,$"Preview only — {item} × 2 to the targeted player. Transfers unavailable. No items moved.");
        actor.Controller = actor;
        target.Position = new(161);
        Preview(true,false,denied);
        target.Position = new(160);
        peer.IsActive = false;
        Preview(true,false,denied);
        peer.IsActive = true;
        Scene.Trace.GameObject = new GameObject(Scene) { Resident = actor };
        Preview(true,false,denied);
        CloseProfile(peer);
        additionalPlayers.Remove(peer);
        Connection.All.Remove(peer);
    }

    private readonly List<(Connection,Guid,Guid,int,bool,int)> tintReadiness = [];
    private readonly List<(Connection,Guid,Guid,int,int,int,int)> tintPairs = [];
    private readonly List<(Connection,Guid,Guid,bool)> appearanceResults = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveReviewedAppearanceResult(Guid recipient,Guid request,bool accepted,bool capture = true) =>
        appearanceResults.Add((Rpc.Recipient,recipient,request,accepted));
    private readonly List<(Connection,Guid,Guid,int,int)> tintStatuses = [];
    private readonly List<(Connection,Guid,Guid,int)> tintMasks = [];

    private static void CheckVisiblePresets()
    {
        var palette = AppearancePresets.GetAll().ToDictionary(row => row.Id);
        AppearancePreset[] sparse = [palette[14] with { Hue = "sage" }, palette[14], palette[0],
            new(4,"original",0), new(11,"plum",1), new(15,"rose",0.5f), new(99,"sage",1),
            palette[1] with { Intensity = 0.5f }, palette[1], palette[5], palette[14], palette[8]];
        var originalRows = sparse.ToArray();
        var light = AppearancePresets.FilterByStrength(sparse,true);
        var strong = AppearancePresets.FilterByStrength(sparse,false);
        Check(light.SequenceEqual([palette[14],palette[0],palette[5]])
            && strong.SequenceEqual([palette[0],palette[1],palette[8]]) && sparse.SequenceEqual(originalRows),
            "strength filters keep the first canonical rows in order without accepting forged or reserved presets");
        Check(AppearancePresets.FilterByStrength([palette[8],palette[5]],true).SequenceEqual([palette[5]])
            && AppearancePresets.FilterByStrength([palette[0] with { Intensity = 1 },palette[1]],false).SequenceEqual([palette[1]])
            && AppearancePresets.FilterByStrength(null,false).Count == 0,
            "a missing or forged Original never adds a reset choice");

        void Position(IReadOnlyList<AppearancePreset> visible,int id,int expected)
        {
            Check(AppearancePresets.TryGetVisiblePosition(visible,id,out var position) == (expected > 0)
                && position == expected,$"visible preset {id} requires position {expected}");
        }
        Position(light,14,1);
        Position(light,0,2);
        Position(light,5,3);
        Position(light,1,0);
        Position(strong,8,3);
        Position(sparse,14,2);
        Position([palette[5]],0,0);
        Position([sparse[0]],14,0);
        Position([palette[1] with { Intensity = 0.5f }],1,0);
        foreach (var invalid in new[] { 4,11,15,99 }) Position(sparse,invalid,0);
        Position([],0,0);
        Position(null,0,0);
    }

    public static void CheckPersonalActions()
    {
        CheckVisiblePresets();
        var clock = Time.NowDouble;
        var real = RealTime.NowDouble;
        const long account = 8087;
        const string item = "orchardtray.apple";
        var disk = new TestJournal();
        disk.Save(new Profile(1,account,JobId.Citizen,500));
        for (var i = 0; i < 6; i++)
            Check(disk.TryPurchase(disk.Load(account),item,5,10,Guid.NewGuid()) != null,"inventory discard seed");
        GameManager Join(TestJournal storage)
        {
            var manager = Current = new GameManager(storage);
            Game.ActiveScene = manager.Scene;
            manager.Scene.Manager = manager;
            Connection.All.Clear();
            manager.owner.SteamId = account;
            manager.actor.Owner = manager.owner;
            Connection.All.Add(manager.owner);
            Check(manager.OpenProfile(manager.owner),"inventory discard profile ready");
            return manager;
        }
        var host = Join(disk);
        host.CheckGivePreviews(disk,item);
        RealTime.NowDouble = 100;
        void Apply(int requested,int expected,string result = null,bool french = false,int? reviewed = null,bool? accepted = null,bool retireReceipt = false)
        {
            var who = host.owner;
            var prior = host.Accounts.Get(who.Id);
            var rows = disk.Data.Count;
            host.replies.Clear();
            host.recipients.Clear();
            if (accepted is bool changed)
            {
                var nonce = Guid.NewGuid();
                var offset = host.appearanceResults.Count;
                var writes = host.actor.TintWrites;
                var admission = host.sessions[who.Id];
                var deadline = admission.NextAppearance;
                var replacement = retireReceipt ? new Session { Owner = who } : null;
                // Keep the ordinary private feedback current. Replace only at the typed receipt.
                if (retireReceipt) Rpc.OnNextRecipient = _ => Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,who) && host.replies.Count == 1,"appearance receipt follows private feedback");
                    host.sessions[who.Id] = replacement;
                };
                try
                {
                    host.ApplyReviewedAppearance(who,host.actor,requested,reviewed.Value,french,nonce);
                    Check((retireReceipt
                        ? ReferenceEquals(host.sessions[who.Id],replacement) && host.appearanceResults.Count == offset
                            && admission.NextAppearance == (changed ? RealTime.NowDouble + 0.5 : deadline)
                        : host.appearanceResults.Skip(offset).Single() == (who,who.Id,nonce,changed))
                        && host.actor.TintWrites == writes + (changed ? 1 : 0),
                        "reviewed appearance commits once and sends the result only to the original admission");
                }
                finally
                {
                    if (retireReceipt) { Rpc.OnNextRecipient = null; host.sessions[who.Id] = admission; }
                }
            }
            else if (reviewed is int worn) host.ApplyReviewedAppearance(who,host.actor,requested,worn,french);
            else if (french) host.ApplyAppearance(who,host.actor,requested,true);
            else host.ApplyAppearance(who,host.actor,requested);
            Check(host.actor.ClothingPreset == expected && ReferenceEquals(prior,host.Accounts.Get(who.Id))
                && disk.Data.Count == rows && Rpc.Recipient == null && (result is null
                ? host.replies.Count == 0 && host.recipients.Count == 0
                : host.replies.Single() == host.ReplyStatus(who) + result && host.recipients.Single() == (who,who.Id)),
                $"clothing preset {requested} leaves {expected} with expected private response");
        }
        void PaletteStatus(int? wait,params int[] allowed)
        {
            Time.NowDouble += 0.25;
            var who = Rpc.Caller = host.owner;
            var nonce = Guid.NewGuid();
            var visit = host.sessions[who.Id];
            var before = (host.actor.TintWrites,visit.NextAppearance,host.replies.Count,host.tintMasks.Count);
            host.tintStatuses.Clear();
            host.FetchTintPaletteStatus(nonce);
            var mask = allowed.Aggregate(0,(bits,id) => bits | (1 << id));
            Check((wait == null ? host.tintStatuses.Count == 0
                    : host.tintStatuses.Single() == (who,who.Id,nonce,mask,wait.Value))
                && before == (host.actor.TintWrites,visit.NextAppearance,host.replies.Count,host.tintMasks.Count)
                && Rpc.Recipient == null,"private combined palette and delivery wait leave tint and deadline intact");
        }
        void Options(params int[] allowed)
        {
            Time.NowDouble += 0.25;
            var who = Rpc.Caller = host.owner;
            var nonce = Guid.NewGuid();
            var visit = host.sessions[who.Id];
            var before = (host.actor.ClothingPreset,visit.NextAppearance,host.replies.Count,host.recipients.Count,disk.Data.Count,host.tintReadiness.Count);
            host.tintMasks.Clear();
            host.FetchTintOptions(Guid.Empty);
            host.FetchTintOptions(nonce);
            host.FetchTintOptions(Guid.NewGuid());
            var mask = allowed.Aggregate(0,(bits,id) => bits | (1 << id));
            Check((allowed.Length == 0 ? host.tintMasks.Count == 0 : host.tintMasks.Single() == (who,who.Id,nonce,mask))
                && Rpc.Recipient == null && before == (host.actor.ClothingPreset,visit.NextAppearance,host.replies.Count,
                    host.recipients.Count,disk.Data.Count,host.tintReadiness.Count),
                "private palette uses actual preset bits independently of cooldown and does not apply a tint");
        }
        void PairReadiness(int first,int second,int? mask,int wait = 0)
        {
            Time.NowDouble += 0.25;
            var who = Rpc.Caller = host.owner;
            var nonce = Guid.NewGuid();
            var visit = host.sessions[who.Id];
            var before = (host.actor.ClothingPreset,visit.NextAppearance,host.replies.Count,host.recipients.Count,disk.Data.Count,host.tintReadiness.Count);
            host.tintPairs.Clear();
            host.FetchTintPairReadiness(first,second,nonce);
            Check((mask is int bits ? host.tintPairs.Single() == (who,who.Id,nonce,first,second,bits,wait)
                    : host.tintPairs.Count == 0) && Rpc.Recipient == null
                && before == (host.actor.ClothingPreset,visit.NextAppearance,host.replies.Count,host.recipients.Count,disk.Data.Count,host.tintReadiness.Count),
                "ordered favorite policy bits and shared wait are private and read-only");
        }
        void Readiness(int preset,bool? permitted,int wait = 0)
        {
            Time.NowDouble += 0.25;
            var who = Rpc.Caller = host.owner;
            var nonce = Guid.NewGuid();
            var visit = host.sessions[who.Id];
            var before = (host.actor.ClothingPreset,visit.NextAppearance,host.replies.Count,host.recipients.Count,disk.Data.Count);
            host.tintReadiness.Clear();
            host.FetchTintReadiness(preset,nonce);
            Check((permitted is bool allowed ? host.tintReadiness.Single() == (who,who.Id,nonce,preset,allowed,wait)
                    : host.tintReadiness.Count == 0) && Rpc.Recipient == null
                && before == (host.actor.ClothingPreset,visit.NextAppearance,host.replies.Count,host.recipients.Count,disk.Data.Count),
                "typed readiness is private and never submits or reserves a tint");
        }
        void AppearanceRead(string expected,bool french = false,double elapsed = 0.25)
        {
            var who = host.owner;
            var current = host.sessions[who.Id];
            var deadline = current.NextAppearance;
            var tint = host.actor.ClothingPreset;
            var profile = host.Accounts.Get(who.Id);
            var rows = disk.Data.Count;
            host.replies.Clear();
            host.recipients.Clear();
            Time.NowDouble += elapsed;
            Rpc.Caller = who;
            ReadAppearanceStatus(french);
            Check(host.actor.ClothingPreset == tint && current.NextAppearance == deadline
                && ReferenceEquals(profile,host.Accounts.Get(who.Id)) && rows == disk.Data.Count && Rpc.Recipient == null
                && (expected == null ? host.replies.Count == 0 && host.recipients.Count == 0
                    : host.replies.Single() == host.ReplyStatus(who) + expected && host.recipients.Single() == (who,who.Id)),
                "private appearance eligibility preserves preset and change deadline " + expected);
        }
        AppearanceRead("Current tint: original | Changes: available | Original tint can always be restored.",elapsed:1);
        AppearanceRead(null,elapsed:0);
        Apply(-1,0);
        Check(!Appearance.Valid(4) && Appearance.WithStrength(Appearance.Original,true) == 0
            && Appearance.Swatch(0) == Color.White, "reserved light flag cannot tint original clothing");
        Apply(4,0);
        Apply(11,0);
        Apply(15,0);
        Apply(Appearance.Count-1,3,"Clothing tint applied.");
        AppearanceRead("Current tint: terracotta | Changes: wait 500 ms | Original tint can always be restored.");
        Apply(1,3,"Patientez avant de changer de teinte. Délai restant : 500 ms. Retour à la teinte d’origine toujours possible.",true);
        RealTime.NowDouble += 0.25;
        AppearanceRead("Teinte actuelle : terre cuite | Changement : attendre 250 ms | Retour à la teinte d’origine toujours possible.",true);
        Apply(3,3,"Teinte inchangée.",true);
        Apply(1,3,"Wait before changing your clothing tint again. Remaining wait: 250 ms. Original tint can always be restored.");
        RealTime.NowDouble += 0.25;
        AppearanceRead("Current tint: terracotta | Changes: available | Original tint can always be restored.");
        const string settingsPath = "darkrp/settings.json";
        var hadSettings = FileSystem.Data.TryGetValue(settingsPath,out var priorSettings);
        var console = new Connection { IsHost = true };
        try
        {
            FileSystem.Data[settingsPath] = """{"AppearanceCooldownMilliseconds":2000}""";
            RpConfig.ReloadCommand(console);
            var appearanceSession = host.sessions[host.owner.Id];
            var reviewDeadline = appearanceSession.NextAppearance;
            Apply(1,3,reviewed:4);
            Apply(0,3,"Your outfit changed. Check your current tint again.",reviewed:2);
            FileSystem.Data.DuringSettingsRead = () => host.actor.ClothingPreset = 2;
            typeof(RpConfig).GetProperty(nameof(RpConfig.Current)).SetValue(null,null);
            Apply(1,2,"Votre tenue a changé. Vérifiez à nouveau la teinte portée.",true,reviewed:3);
            Check(FileSystem.Data.DuringSettingsRead == null && appearanceSession.NextAppearance == reviewDeadline,
                "a different worn tint during policy load survives without spending the change deadline");
            Apply(0,0,"Original clothing tint restored.",reviewed:2,accepted:true);
            Check(appearanceSession.NextAppearance == RealTime.NowDouble + 2,"reviewed restore starts the configured wait");
            RealTime.NowDouble = appearanceSession.NextAppearance;
            Apply(1,1,"Clothing tint applied.",reviewed:0,accepted:true);
            var unchangedWrites = host.actor.TintWrites;
            var unchangedDeadline = appearanceSession.NextAppearance;
            var nextVisit = new Session { Owner = host.owner };
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,host.owner) && ReferenceEquals(host.sessions[viewer.Id],appearanceSession),
                    "unchanged tint feedback targets the original admission");
                host.sessions[viewer.Id] = nextVisit;
            };
            try
            {
                Apply(1,1,reviewed:1);
                Check(ReferenceEquals(host.sessions[host.owner.Id],nextVisit) && Rpc.OnNextRecipient == null
                    && host.actor.TintWrites == unchangedWrites && appearanceSession.NextAppearance == unchangedDeadline,
                    "replacement admission receives no prior tint feedback and the original cooldown stays fixed");
            }
            finally { Rpc.OnNextRecipient = null; host.sessions[host.owner.Id] = appearanceSession; }
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,host.owner),"unchanged tint targets the wearer");
                host.actor.ClothingPreset = 2;
            };
            try
            {
                Apply(1,2,reviewed:1);
                Check(host.actor.TintWrites == unchangedWrites + 1 && appearanceSession.NextAppearance == unchangedDeadline,
                    "only the intervening tint write survives and the stale unchanged reply is silent");
            }
            finally { Rpc.OnNextRecipient = null; host.actor.ClothingPreset = 1; }
            Apply(1,1,"Clothing tint unchanged.",reviewed:1,accepted:false);
            var longDeadline = RealTime.NowDouble + 2;
            RealTime.NowDouble += 0.25;
            FileSystem.Data[settingsPath] = """{"AppearanceCooldownMilliseconds":125}""";
            RpConfig.ReloadCommand(console);
            AppearanceRead("Current tint: sky blue | Changes: wait 1750 ms | Original tint can always be restored.");
            var shiftedDeadline = longDeadline - 0.0005;
            var waitWrites = host.actor.TintWrites;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,host.owner) && appearanceSession.NextAppearance == longDeadline
                    && AppearanceWaitMilliseconds(shiftedDeadline,RealTime.NowDouble) == 1750,
                    "replacement deadline keeps the same displayed millisecond count");
                appearanceSession.NextAppearance = shiftedDeadline;
            };
            try
            {
                Apply(3,1,reviewed:1);
                Check(Rpc.OnNextRecipient == null && appearanceSession.NextAppearance == shiftedDeadline
                    && host.actor.TintWrites == waitWrites,
                    "a changed cooldown retires stale wait text without resetting the deadline or writing a tint");
            }
            finally { Rpc.OnNextRecipient = null; appearanceSession.NextAppearance = longDeadline; }
            Apply(3,1,"Wait before changing your clothing tint again. Remaining wait: 1750 ms. Original tint can always be restored.",reviewed:1,accepted:false);
            Readiness(3,true,1750);
            PairReadiness(3,5,3,1750);
            PairReadiness(3,3,null);
            PairReadiness(0,5,null);
            PairReadiness(4,5,null);
            Options(0,1,2,3,5,6,7,8,9,10,12,13,14);
            Readiness(4,null);
            var visitor = new Connection { Id = host.owner.Id, SteamId = account };
            void RetireAppearanceRead(Action read,bool changePolicy)
            {
                var originalSettings = FileSystem.Data[settingsPath];
                var originalPolicy = RpConfig.Current;
                var writes = host.actor.TintWrites;
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,host.owner),"appearance read enters the caller filter");
                    if (!changePolicy) host.actor.Owner = visitor;
                    else
                    {
                        FileSystem.Data[settingsPath] = """{"Modules":{"FullStrengthTints":false}}""";
                        RpConfig.ReloadCommand(console);
                        Check(!ReferenceEquals(originalPolicy,RpConfig.Current),"appearance policy replaced during delivery");
                    }
                };
                try
                {
                    read();
                    Check(Rpc.OnNextRecipient == null && host.actor.TintWrites == writes,
                        "retired appearance read never reapplies the worn tint");
                }
                finally
                {
                    Rpc.OnNextRecipient = null;
                    host.actor.Owner = host.owner;
                    if (changePolicy)
                    {
                        FileSystem.Data[settingsPath] = originalSettings;
                        RpConfig.ReloadCommand(console);
                    }
                }
            }
            RetireAppearanceRead(() => PaletteStatus(null),false);
            RetireAppearanceRead(() => PaletteStatus(null),true);
            RetireAppearanceRead(() => Options(),false);
            RetireAppearanceRead(() => PairReadiness(3,5,null),true);
            RetireAppearanceRead(() => Readiness(3,null),false);
            RetireAppearanceRead(() => AppearanceRead(null,true),true);
            PairReadiness(3,5,3,1750);
            Connection.All[0] = visitor;
            try { Readiness(3,null); PairReadiness(3,5,null); Options(); }
            finally { Connection.All[0] = host.owner; }
            Check(appearanceSession.NextAppearance == longDeadline,"shorter policy cannot truncate the existing wait");
            RealTime.NowDouble = longDeadline;
            Apply(3,3,"Clothing tint applied.");
            var shortDeadline = RealTime.NowDouble + 0.125;
            FileSystem.Data[settingsPath] = """{"AppearanceCooldownMilliseconds":10000}""";
            RpConfig.ReloadCommand(console);
            AppearanceRead("Current tint: terracotta | Changes: wait 125 ms | Original tint can always be restored.");
            Check(appearanceSession.NextAppearance == shortDeadline,"longer policy cannot extend the existing wait");
            var beforeStatus = RealTime.NowDouble;
            foreach (var sample in new[] { double.NaN, beforeStatus - 0.125 })
            {
                Rpc.OnNextRecipient = _ => RealTime.NowDouble = sample;
                try
                {
                    AppearanceRead(null);
                    Check(Rpc.OnNextRecipient == null,"invalid delivery clocks suppress status");
                }
                finally { Rpc.OnNextRecipient = null; RealTime.NowDouble = beforeStatus; }
            }
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,host.owner) && RealTime.NowDouble < shortDeadline,
                    "the owner still has an active cooldown when status enters the filter");
                RealTime.NowDouble = shortDeadline;
            };
            try
            {
                AppearanceRead("Current tint: terracotta | Changes: available | Original tint can always be restored.");
                Check(Rpc.OnNextRecipient == null && RealTime.NowDouble == shortDeadline,
                    "a wait expiring during delivery cannot reach the owner as a stale countdown");
            }
            finally { Rpc.OnNextRecipient = null; }
            AppearanceRead("Current tint: terracotta | Changes: available | Original tint can always be restored.");
            FileSystem.Data[settingsPath] = """{"Modules":{"FullStrengthTints":false}}""";
            RpConfig.ReloadCommand(console);
            var priorDeadline = host.sessions[host.owner.Id].NextAppearance;
            AppearanceRead("Current tint: terracotta | Changes: available | Only light tints are allowed. | Original tint can always be restored.");
            Apply(3,3,"Clothing tint unchanged.");
            Apply(1,3,"Only light tints are allowed. Original tint can always be restored.");
            Apply(8,3,"Only light tints are allowed. Original tint can always be restored.");
            Check(host.sessions[host.owner.Id].NextAppearance == priorDeadline,"strength refusal leaves the expired deadline intact");
            Apply(6,6,"Clothing tint applied.");
            var lightDeadline = host.sessions[host.owner.Id].NextAppearance;
            RealTime.NowDouble += 0.25;
            AppearanceRead("Teinte actuelle : vert sauge (légère) | Changement : attendre 250 ms | Seules les teintes légères sont autorisées. | Retour à la teinte d’origine toujours possible.",true);
            Apply(2,6,"Seules les teintes légères sont autorisées. Retour à la teinte d’origine toujours possible.",true);
            Apply(5,6,"Wait before changing your clothing tint again. Remaining wait: 250 ms. Original tint can always be restored.");
            Options(0,5,6,7,12,13,14);
            PaletteStatus(250,0,5,6,7,12,13,14);
            var paletteTime = RealTime.NowDouble;
            try
            {
                Rpc.OnNextRecipient = _ => RealTime.NowDouble = paletteTime - 0.125;
                PaletteStatus(null);
                RealTime.NowDouble = paletteTime;
                Rpc.OnNextRecipient = _ => RealTime.NowDouble = lightDeadline;
                PaletteStatus(0,0,5,6,7,12,13,14);
            }
            finally { Rpc.OnNextRecipient = null; RealTime.NowDouble = paletteTime; }
            Readiness(1,false,250);
            Readiness(5,true,250);
            PairReadiness(1,5,2,250);
            PairReadiness(5,1,1,250);
            PairReadiness(1,2,0,250);
            Check(host.sessions[host.owner.Id].NextAppearance == lightDeadline,"full strength refusal cannot extend an active cooldown");
            Apply(Appearance.Original,0,"Original clothing tint restored.");
            RealTime.NowDouble += 0.5;
            Apply(14,14,"Clothing tint applied.");
            AppearanceRead("Current tint: rose (light) | Changes: wait 500 ms | Only light tints are allowed. | Original tint can always be restored.");
            FileSystem.Data[settingsPath] = """{"Modules":{"ExtendedTints":false}}""";
            RpConfig.ReloadCommand(console);
            RealTime.NowDouble += 0.5;
            AppearanceRead("Current tint: rose (light) | Changes: available | Palette limited to sky blue, sage and terracotta. | Original tint can always be restored.");
            Apply(1,1,"Clothing tint applied.");
            RealTime.NowDouble += 0.5;
            var paletteDeadline = host.sessions[host.owner.Id].NextAppearance;
            foreach (var restrictedTint in new[] { 8, 9, 10, 12, 13, 14 })
                Apply(restrictedTint,1,"Palette limited to sky blue, sage and terracotta. Original tint can always be restored.");
            Options(0,1,2,3,5,6,7);
            Readiness(12,false);
            Check(host.sessions[host.owner.Id].NextAppearance == paletteDeadline,"palette refusals preserve the expired deadline");
            FileSystem.Data[settingsPath] = """{"Modules":{"ExtendedTints":false,"FullStrengthTints":false}}""";
            RpConfig.ReloadCommand(console);
            AppearanceRead("Current tint: sky blue | Changes: available | Palette limited to sky blue, sage and terracotta. | Only light tints are allowed. | Original tint can always be restored.");
            Options(0,5,6,7);
            Apply(12,1,"Palette limitée au bleu ciel, au vert sauge et à la terre cuite. Retour à la teinte d’origine toujours possible.",true);
            Apply(7,7,"Clothing tint applied.");
            Apply(Appearance.Original,0,"Original clothing tint restored.");
            RealTime.NowDouble += 0.5;
            Apply(5,5,"Clothing tint applied.");
            FileSystem.Data[settingsPath] = """{"Modules":{"Characters":false}}""";
            RpConfig.ReloadCommand(console);
            AppearanceRead("Current tint: sky blue (light) | Changes: disabled | Original tint can always be restored.");
            Options(0);
            Readiness(2,false,500);
            Readiness(Appearance.Original,true);
            Apply(2,5,"Appearance changes are disabled. Original tint can always be restored.");
            FileSystem.Data[settingsPath] = """{"Modules":{"Appearance":false,"FullStrengthTints":false}}""";
            RpConfig.ReloadCommand(console);
            Check(RpConfig.Current.Enabled("Characters") && !RpConfig.Current.Enabled("Appearance"),
                "only clothing changes disabled for the live character");
            Options(0);
            PaletteStatus(500,0);
            Readiness(6,false,500);
            Readiness(Appearance.Original,true);
            AppearanceRead("Current tint: sky blue (light) | Changes: disabled | Original tint can always be restored.");
            Apply(5,5,"Teinte inchangée.",true);
            Apply(6,5,"Appearance changes are disabled. Original tint can always be restored.");
            Apply(2,5,"Appearance changes are disabled. Original tint can always be restored.");
            Apply(Appearance.Original,0,"Original clothing tint restored.");
            Apply(Appearance.Original,0,"Clothing tint unchanged.");
            AppearanceRead("Teinte actuelle : d’origine | Changement : désactivé | Retour à la teinte d’origine toujours possible.",true);
            FileSystem.Data[settingsPath] = """{"DisabledClothingHues":["sky_blue","rose"]}""";
            RpConfig.ReloadCommand(console);
            RealTime.NowDouble += 1;
            var beforeHue = appearanceSession.NextAppearance;
            Options(0,2,3,6,7,8,9,12,13);
            foreach (var id in new[] { 1,5,10,14 })
            {
                Readiness(id,false);
                Apply(id,0,"This clothing color is disabled. Original tint can always be restored.");
            }
            Check(appearanceSession.NextAppearance == beforeHue,"hue refusals do not spend a cooldown");
            Readiness(6,true);
            Apply(6,6,"Clothing tint applied.");
            var heldDeadline = appearanceSession.NextAppearance;
            Apply(14,6,"Cette couleur de vêtement est désactivée. Retour à la teinte d’origine toujours possible.",true);
            Check(appearanceSession.NextAppearance == heldDeadline,"restricted color preserves an active deadline and applied tint");
            Apply(Appearance.Original,0,"Original clothing tint restored.");
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }

        (int Id,string Name,string French,Color Light)[] hues = [
            (1,"sky blue","bleu ciel",new(0.69f,0.88f,1f)), (2,"sage","vert sauge",new(0.74f,0.97f,0.815f)),
            (3,"terracotta","terre cuite",new(1f,0.78f,0.69f)), (8,"plum","prune",new(0.86f,0.72f,0.93f)),
            (9,"amber","ambre",new(1f,0.87f,0.61f)), (10,"rose","rose",new(1f,0.73f,0.82f)) ];
        foreach (var (hue,name,frenchName,light) in hues)
        {
            var preset = hue + 4;
            Check(Appearance.Valid(preset) && Appearance.WithStrength(hue,true) == preset
                && Appearance.Light(preset) && Appearance.Hue(preset) == hue
                && Appearance.WithStrength(hue,false) == hue && Appearance.Swatch(preset) == light,
                $"light clothing tint {preset} retains hue and expected multiplier");
            RealTime.NowDouble += 0.5;
            if (hue == 1)
                AppearanceRead("Teinte actuelle : d’origine | Changement : disponible | Retour à la teinte d’origine toujours possible.",true);
            Networking.IsHost = false;
            try { Apply(preset,0); }
            finally { Networking.IsHost = true; }
            Apply(hue,hue,"Clothing tint applied.");
            AppearanceRead($"Current tint: {name} | Changes: wait 500 ms | Original tint can always be restored.");
            RealTime.NowDouble += 0.5;
            Apply(preset,preset,"Teinte appliquée.",true);
            AppearanceRead($"Current tint: {name} (light) | Changes: wait 500 ms | Original tint can always be restored.");
            AppearanceRead($"Teinte actuelle : {frenchName} (légère) | Changement : attendre 500 ms | Retour à la teinte d’origine toujours possible.",true);
            Application.IsDedicatedServer = false;
            try { Apply(Appearance.Original,preset); }
            finally { Application.IsDedicatedServer = true; }
            Apply(Appearance.Original,0,"Teinte d’origine rétablie.",true);
        }

        RealTime.NowDouble += 0.5;
        Apply(1,1,"Clothing tint applied.",reviewed:0,accepted:true,retireReceipt:true);
        Apply(2,1,"Your outfit changed. Check your current tint again.",reviewed:0,accepted:false,retireReceipt:true);
        RealTime.NowDouble += 0.25;
        var restoreWrites = host.actor.TintWrites;
        var restoreSession = host.sessions[host.owner.Id];
        var restoreDeadline = RealTime.NowDouble + 0.5;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,host.owner) && host.actor.ClothingPreset == Appearance.Original
                && host.actor.TintWrites == restoreWrites + 1 && restoreSession.NextAppearance == restoreDeadline,
                "original tint and cooldown commit before the private restore confirmation");
            host.actor.ClothingPreset = 1;
        };
        try
        {
            Apply(Appearance.Original,1,reviewed:1);
            Check(Rpc.OnNextRecipient == null && host.actor.TintWrites == restoreWrites + 2
                && restoreSession.NextAppearance == restoreDeadline,
                "a newer tint retires the restore confirmation without replaying the original write");
        }
        finally { Rpc.OnNextRecipient = null; }
        Apply(0,0,"Original clothing tint restored.",reviewed:1,accepted:true);
        RealTime.NowDouble += 0.5;
        var replacementPawn = new Actor { Owner = host.owner, Scene = host.Scene };
        host.actor.AfterTint = () => host.additionalPlayers[host.owner] = replacementPawn;
        Apply(1,1);
        Check(host.FindLivePlayer(host.owner) == replacementPawn && replacementPawn.ClothingPreset == 0,
            "replacement during tint write inherits neither change nor reply");
        Apply(2,1);
        host.additionalPlayers.Remove(host.owner);
        Apply(Appearance.Original,0,"Original clothing tint restored.");

        var request = Guid.NewGuid();
        void Send(int count,int? removed,int held,int? reviewed = null)
        {
            Time.NowDouble += 1;
            var who = host.owner;
            host.discardResults.Clear();
            host.DiscardInventory(who,item,count,request.ToString("N"),reviewed);
            for (var step = 0; step < 8 && host.inventoryDiscards.Count > 0; step++)
            {
                var rows = disk.Data.Count;
                host.AdvanceInventoryDiscard();
                Check(disk.Data.Count <= rows + 1, "inventory discard bounded update");
            }
            Check(host.inventoryDiscards.Count == 0 && Rpc.Recipient == null && (removed is int n
                ? host.discardResults.Single() == (who,who.Id,request,item,n,held)
                : host.discardResults.Count == 0), $"inventory discard {count} receipt {removed} remaining {held}");
        }
        void Protection(bool? enabled,string expected,string product = item,bool list = false,bool french = false,bool all = false,bool depletedOnly = false,bool single = false,bool preview = false,string pair = null,string tag = null,string third = null,bool readSet = false,int? expectedCount = null,bool expectedPersonal = false)
        {
            Time.NowDouble += 1;
            var who = host.owner;
            var profile = host.Accounts.Get(who.Id);
            var rows = disk.Data.ToArray();
            host.replies.Clear();
            host.recipients.Clear();
            if (tag != null) host.HandleHeldTagProtection(who,tag,!preview,french);
            else if (readSet) host.ShowQuickSet(who,product,pair,third,french);
            else if (third != null) host.ProtectHeldSelection(who,french,product,pair,third);
            else if (pair != null) host.ProtectHeldStackPair(who,product,pair,french);
            else if (preview) host.ShowProtectedSummary(who,french);
            else if (single) host.RemoveDepletedProtection(who,product,french);
            else if (depletedOnly) host.RemoveDepletedProtections(who,french);
            else if (all) host.ProtectAllHeldStacks(who,french);
            else if (list) host.ShowProtectedStacks(who,1,french);
            else if (expectedCount.HasValue) host.HandleDiscardProtection(who,product,enabled,french,expectedCount,expectedPersonal);
            else host.HandleDiscardProtection(who,product,enabled,false);
            Check(host.replies.Single() == host.ReplyStatus(who) + expected
                && host.recipients.Single() == (who,who.Id) && Rpc.Recipient == null
                && ReferenceEquals(host.Accounts.Get(who.Id),profile) && disk.Data.SequenceEqual(rows),
                "private discard protection response without profile mutation " + expected);
        }
        void LockPage(int page,string firstId,string secondId = "",string thirdId = "",string fourthId = "",
            (int Minimum,int Maximum)? range = null)
        {
            var who = host.owner;
            var locks = host.sessions[who.Id].ProtectedDiscards;
            var saved = locks.ToArray();
            var beforeRead = (host.replies.Count,host.recipients.Count,disk.Data.Count);
            var sent = host.personalLockPages.Count;
            var token = Guid.NewGuid();
            Time.NowDouble++;
            host.SendPersonalLockChoices(who,0,token);
            host.SendPersonalLockChoices(who,17,token);
            host.SendPersonalLockChoices(who,page,Guid.Empty);
            if (range.HasValue) host.ShowProtectedStacks(who,page,false,range,token);
            else host.SendPersonalLockChoices(who,page,token);
            Check(host.personalLockPages.Skip(sent).Single() == (who,who.Id,token,firstId,secondId,thirdId,fourthId)
                && beforeRead == (host.replies.Count,host.recipients.Count,disk.Data.Count) && Rpc.Recipient == null
                && ReferenceEquals(locks,host.sessions[who.Id].ProtectedDiscards) && locks.SetEquals(saved),
                "one private ordered lock page includes depleted IDs and never removes them");
        }
        void PairState(string first,string second,(int,bool,bool,int,bool,bool)? expected)
        {
            var who = host.owner;
            var token = Guid.NewGuid();
            var offset = host.pairStates.Count;
            var locks = host.sessions[who.Id].ProtectedDiscards;
            var snapshot = locks.ToArray();
            var reviews = host.heldProtectionReviews.ToArray();
            var saved = disk.Data.ToArray();
            var before = (host.replies.Count,host.recipients.Count,host.heldReviews.Count,host.unlockReviews.Count);
            Time.NowDouble++;
            host.SendPairLockStatus(new Connection { Id = who.Id, SteamId = who.SteamId },first,second,Guid.NewGuid());
            Time.NowDouble++;
            host.SendPairLockStatus(who,first,second,Guid.Empty);
            host.SendPairLockStatus(who,first,second,token);
            host.SendPairLockStatus(who,first,second,Guid.NewGuid());
            Check((expected is { } pair ? host.pairStates.Skip(offset).Single() == (who,who.Id,token,pair)
                    : host.pairStates.Count == offset) && Rpc.Recipient == null
                && ReferenceEquals(locks,host.sessions[who.Id].ProtectedDiscards) && locks.SetEquals(snapshot)
                && reviews.SequenceEqual(host.heldProtectionReviews) && saved.SequenceEqual(disk.Data)
                && before == (host.replies.Count,host.recipients.Count,host.heldReviews.Count,host.unlockReviews.Count),
                "private ordered pair status leaves both protections, journal and outstanding review intact");
        }
        void PageMasks((int Held,int Personal,int Server)? expected,string first,string second = "",string third = "",string fourth = "")
        {
            var who = host.owner;
            var token = Guid.NewGuid();
            var offset = host.heldPageMasks.Count;
            var locks = host.sessions[who.Id].ProtectedDiscards;
            var snapshot = locks?.ToArray();
            var saved = disk.Data.ToArray();
            var profile = host.Accounts.Get(who.Id);
            var before = (host.replies.Count,host.recipients.Count,host.pageProtections.Count,host.inventoryDiscards.Count);
            Time.NowDouble++;
            host.SendHeldPageProtection(who,first,second,third,fourth,Guid.Empty);
            host.SendHeldPageProtection(who,first,second,third,fourth,token);
            host.SendHeldPageProtection(who,first,second,third,fourth,Guid.NewGuid());
            Check((expected is { } flags ? host.heldPageMasks.Skip(offset).Single() ==
                (who,who.Id,token,flags.Held,flags.Personal,flags.Server) : host.heldPageMasks.Count == offset)
                && Rpc.Recipient == null && ReferenceEquals(locks,host.sessions[who.Id].ProtectedDiscards)
                && (locks == null || locks.SetEquals(snapshot)) && saved.SequenceEqual(disk.Data)
                && ReferenceEquals(profile,host.Accounts.Get(who.Id))
                && before == (host.replies.Count,host.recipients.Count,host.pageProtections.Count,host.inventoryDiscards.Count),
                "held page status preserves displayed bit order and distinguishes personal locks from server policy");
        }
        void StackState(string id,int? held,bool personal = false,bool serverProtected = false)
        {
            var who = host.owner;
            var token = Guid.NewGuid();
            var previous = host.protectionStates.Count;
            var locks = host.sessions[who.Id].ProtectedDiscards;
            var snapshot = locks?.ToArray();
            var state = (host.replies.Count,host.recipients.Count,host.discardResults.Count,host.inventoryDiscards.Count);
            var saved = disk.Data.ToArray();
            Time.NowDouble++;
            host.SendStackProtection(new Connection { Id = who.Id, SteamId = who.SteamId },id,Guid.NewGuid());
            Time.NowDouble++;
            host.SendStackProtection(who,id,Guid.Empty);
            host.SendStackProtection(who,id,token);
            host.SendStackProtection(who,id,Guid.NewGuid());
            Check((held == null ? host.protectionStates.Count == previous :
                host.protectionStates.Skip(previous).Single() == (who,who.Id,token,id,held.Value,personal,serverProtected))
                && Rpc.Recipient == null && ReferenceEquals(locks,host.sessions[who.Id].ProtectedDiscards)
                && (locks == null || locks.SetEquals(snapshot)) && saved.SequenceEqual(disk.Data)
                && state == (host.replies.Count,host.recipients.Count,host.discardResults.Count,host.inventoryDiscards.Count),
                "only current admission reads exact held and independent lock flags without changing locks or discarding");
        }
        void ReadCapacity(int total,int limit,int depletedCount)
        {
            Time.NowDouble++;
            var who = host.owner;
            var token = Guid.NewGuid();
            var previous = host.capacityReplies.Count;
            var locks = host.sessions[who.Id].ProtectedDiscards;
            var state = (host.replies.Count,host.recipients.Count,disk.Data.Count);
            host.ShowProtectedSummary(who,false,token);
            host.ShowProtectedSummary(who,false,Guid.NewGuid());
            Check(host.capacityReplies.Skip(previous).Single() == (who,who.Id,token,total,limit,depletedCount)
                && Rpc.Recipient == null && state == (host.replies.Count,host.recipients.Count,disk.Data.Count)
                && ReferenceEquals(locks,host.sessions[who.Id].ProtectedDiscards),
                "typed lock capacity has one private recipient without text, writes or rapid replay");
        }
        void PreviewProtection(string expected,bool french = false)
        {
            var current = host.sessions[host.owner.Id];
            var locks = current.ProtectedDiscards;
            var saved = locks?.ToArray();
            var holdings = host.Accounts.Get(host.owner.Id).Inventory.ToArray();
            Protection(null,expected,french:french,preview:true);
            Check(ReferenceEquals(locks,current.ProtectedDiscards) && (locks == null || locks.SetEquals(saved))
                && host.Accounts.Get(host.owner.Id).Inventory.SequenceEqual(holdings),
                "capacity preview neither publishes nor edits the protection set");
        }
        void Rules(string state,string guidance,bool french = false) =>
            CheckDiscardRead(() => host.ShowDiscardRules(host.owner,french), (french
                ? $"Suppression manuelle : {state} | Limite par action : 8 unités."
                : $"Manual discard: {state} | Limit per action: 8 units.") + " " + guidance);
        void CheckDiscardRead(Action read,string expected)
        {
            Time.NowDouble++;
            var who = host.owner;
            var profile = host.Accounts.Get(who.Id);
            var held = profile.Inventory.ToArray();
            var locks = host.sessions[who.Id].ProtectedDiscards;
            var saved = locks?.ToArray();
            var rows = disk.Data.ToArray();
            var queue = host.inventoryDiscards.ToArray();
            var counts = (host.discardResults.Count,host.discardProgress.Count,host.discardDisabled.Count);
            host.replies.Clear();
            host.recipients.Clear();
            read();
            Check(host.replies.Single() == host.ReplyStatus(who) + expected
                && host.recipients.Single() == (who,who.Id) && Rpc.Recipient == null
                && ReferenceEquals(host.Accounts.Get(who.Id),profile) && profile.Inventory.SequenceEqual(held)
                && ReferenceEquals(locks,host.sessions[who.Id].ProtectedDiscards) && (locks == null || locks.SetEquals(saved))
                && host.inventoryDiscards.SequenceEqual(queue) && disk.Data.SequenceEqual(rows)
                && counts == (host.discardResults.Count,host.discardProgress.Count,host.discardDisabled.Count),
                "private discard read leaves inventory, locks and receipts untouched " + expected);
        }
        const string protectedOn = item + " | Discard protection for this session: on.";
        const string protectedOff = item + " | Discard protection for this session: off.";
        var start = disk.Data.Count;
        foreach (var reviewed in new[] { 5,7,0 })
        {
            request = Guid.NewGuid();
            Send(1,0,6,reviewed);
            Check(disk.Data.Count == start && disk.Load(account).Inventory[item] == 6,
                "stale or empty review returns the actual private remainder without a debit");
        }
        request = Guid.NewGuid();
        Send(0,null,6);
        Send(9,null,6);
        Send(7,0,6);
        StackState(item,6);
        CheckDiscardRead(() => host.ShowDiscardRoom(host.owner,item,2,false),
            $"Discard preview | {item} × 2\nHeld: 6 | Would remain: 4 | Units freed: 2 | Stack slots freed: 0");
        CheckDiscardRead(() => host.ShowDiscardRoom(host.owner,item,6,true),
            $"Aperçu de suppression | {item} × 6\nEn stock : 6 | Reste prévu : 0 | Unités libérées : 6 | Emplacements de pile libérés : 1");
        var previewProfile = host.Accounts.Get(host.owner.Id);
        var previewRows = disk.Data.ToArray();
        var previewQueue = host.inventoryDiscards.ToArray();
        var previewResults = (host.discardResults.Count,host.discardProgress.Count,host.discardDisabled.Count);
        host.replies.Clear();
        host.recipients.Clear();
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,host.owner),"discard projection selected the current inventory owner");
            Time.NowDouble++;
            host.HandleDiscardProtection(host.owner,item,true,false);
        };
        try
        {
            Time.NowDouble++;
            host.ShowDiscardRoom(host.owner,item,6,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && host.replies.Single() == host.ReplyStatus(host.owner) + protectedOn
                && host.recipients.Single() == (host.owner,host.owner.Id)
                && ReferenceEquals(previewProfile,host.Accounts.Get(host.owner.Id)) && previewProfile.Inventory[item] == 6
                && disk.Data.SequenceEqual(previewRows) && host.inventoryDiscards.SequenceEqual(previewQueue)
                && previewResults == (host.discardResults.Count,host.discardProgress.Count,host.discardDisabled.Count),
                "new protection retires the six-unit discard projection and only the lock confirmation arrives");
        }
        finally { Rpc.OnNextRecipient = null; }
        CheckDiscardRead(() => host.ShowDiscardRoom(host.owner,item,6,false),
            $"Discard preview | {item} × 6\nHeld: 6 | Would remain: 6 | Units freed: 0 | Stack slots freed: 0\nPersonal lock");
        PreviewProtection("Protected held stacks: 1 | Protected units: 6 | Depleted locks: 0\nFree slots: 63/64 | Room to protect all held stacks: yes");
        Send(1,0,6);
        Check(disk.Data.Count == start && disk.Load(account).Inventory[item] == 6,"protected discard has no debit");
        host.CloseProfile(host.owner);
        Check(host.OpenProfile(host.owner),"same account returns for fresh discard session");
        Protection(null,protectedOff);
        Protection(true,protectedOn);
        StackState(item,6,personal:true);
        try
        {
            FileSystem.Data[settingsPath] = """{"NonDiscardableProducts":["orchardtray.apple"]}""";
            RpConfig.ReloadCommand(console);
            PreviewProtection("Held stacks protected by server: 1 | By you: 1 | Unique protected stacks: 1\nPersonal locks | Protected units: 6 | Depleted locks: 0 | Free slots: 63/64 | Room to protect all held stacks: yes");
            StackState(item,6,personal:true,serverProtected:true);
            Protection(null,item + " × 6 | Also protected by server",list:true);
            CheckDiscardRead(() => host.ShowProtectedStacks(host.owner,1,false,(6,9999)),item + " × 6 | Also protected by server");
            CheckDiscardRead(() => host.ShowProtectedStacks(host.owner,1,true,(1,6)),item + " × 6 | Aussi protégé par le serveur");
            CheckDiscardRead(() => host.ShowProtectedStacks(host.owner,1,false,(0,5)),"No protected stacks in this quantity range.");
            foreach (var bounds in new[] { (-1,1),(7,6),(0,10000) })
                CheckDiscardRead(() => host.ShowProtectedStacks(host.owner,1,false,bounds),"Enter a quantity range from 0 to 9999.");
            Protection(null,item + " × 6 | Aussi protégé par le serveur",list:true,french:true);
            Protection(false,item + " | Personal lock removed. The server still blocks discard.");
            StackState(item,6,serverProtected:true);
            Protection(false,protectedOff);
            PreviewProtection("Piles en stock protégées par le serveur : 1 | Par vous : 0 | Total sans doublons : 1\nProtections personnelles | Unités protégées : 0 | Protections sans stock : 0 | Places libres : 64/64 | Assez de place pour protéger toutes les piles en stock : oui",true);
            Rules("enabled","Protected stacks are excluded. Removing a personal lock does not allow discarding a server-protected item.");
            Rules("activée","Les piles protégées sont exclues. Retirer une protection personnelle ne permet pas de supprimer un objet protégé par le serveur.",true);
            var acceptedPolicy = RpConfig.Current;
            foreach (var invalidList in new[] { """["archive.other","Bad"]""", """["archive.other","archive.other"]""" })
            {
                FileSystem.Data[settingsPath] = "{\"NonDiscardableProducts\":" + invalidList + "}";
                RpConfig.ReloadCommand(console);
                Check(ReferenceEquals(acceptedPolicy,RpConfig.Current),"invalid operator discard list retains previous policy");
            }
            var refused = Guid.NewGuid();
            Time.NowDouble++;
            host.discardResults.Clear();
            host.DiscardInventory(host.owner,item,1,refused.ToString("N"),6);
            Check(host.inventoryDiscards.Count == 0 && host.serverProtectedResults.Single() == (host.owner,host.owner.Id,refused,item,0,6)
                && host.discardResults.Single() == host.serverProtectedResults.Single() && host.discardDisabled.Count == 0
                && Rpc.Recipient == null && disk.Data.Count == start && disk.Load(account).Inventory[item] == 6,
                "player unlock cannot bypass the operator rule or enqueue a debit");
            FileSystem.Data[settingsPath] = """{"MaxDiscardUnitsPerAction":1}""";
            RpConfig.ReloadCommand(console);
            ReadLimit(host.owner,1);
            CheckDiscardRead(() => host.ShowDiscardRoom(host.owner,item,2,false),
                "Enter an exact item ID and a quantity from 1 to 1.");
            CheckDiscardRead(() => host.ShowDiscardRoom(host.owner,item,1,true),
                $"Aperçu de suppression | {item} × 1\nEn stock : 6 | Reste prévu : 5 | Unités libérées : 1 | Emplacements de pile libérés : 0\nLimite par action : 1");
            var overLimit = Guid.NewGuid();
            Time.NowDouble++;
            host.discardResults.Clear();
            host.DiscardInventory(host.owner,item,2,overLimit.ToString("N"),6);
            Check(host.inventoryDiscards.Count == 0 && host.discardResults.Single() == (host.owner,host.owner.Id,overLimit,item,0,6)
                && disk.Data.Count == start && disk.Load(account).Inventory[item] == 6 && Rpc.Recipient == null,
                "over-cap request with sufficient stock returns zero before enqueue or debit");
            FileSystem.Data[settingsPath] = """{"NonDiscardableProducts":["orchardtray.pear"]}""";
            RpConfig.ReloadCommand(console);
            Check(RpConfig.Current.CanDiscardProduct(item) && !RpConfig.Current.CanDiscardProduct("orchardtray.pear"),
                "same-size replacement protects only the new exact ID");
            Send(1,1,5);
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        void ReadLimit(Connection caller,int? expected)
        {
            Time.NowDouble++;
            var nonce = Guid.NewGuid();
            var rows = disk.Data.ToArray();
            var prior = (host.replies.Count,host.discardResults.Count,host.inventoryDiscards.Count);
            host.discardLimits.Clear();
            host.ShowDiscardRules(caller,false,nonce);
            Check((expected is int value ? host.discardLimits.Single() == (caller,caller.Id,nonce,value)
                    : host.discardLimits.Count == 0) && Rpc.Recipient == null && disk.Data.SequenceEqual(rows)
                && prior == (host.replies.Count,host.discardResults.Count,host.inventoryDiscards.Count),
                "only the current caller receives the typed discard limit without text or mutation");
        }
        const string staleProtection = "The quantity or protection changed. Check the stack again.";
        void ReviewLock(int count,bool prior,bool result)
        {
            Time.NowDouble += 1;
            var caller = host.owner;
            var token = Guid.NewGuid();
            var offset = host.reviewedLocks.Count;
            var before = (host.replies.Count,host.discardResults.Count,host.inventoryDiscards.Count);
            var saved = disk.Data.ToArray();
            host.HandleDiscardProtection(caller,item,!prior,false,count,prior,token);
            Check(host.reviewedLocks.Skip(offset).Single() == (caller,caller.Id,token,item,5,result,false)
                && (host.sessions[caller.Id].ProtectedDiscards?.Contains(item) == true) == result
                && before == (host.replies.Count,host.discardResults.Count,host.inventoryDiscards.Count)
                && saved.SequenceEqual(disk.Data) && Rpc.Recipient == null,
                "reviewed protection returns the exact resulting stack privately without a second read or item change");
        }
        ReviewLock(6,false,false);
        ReviewLock(5,false,true);
        ReviewLock(4,true,true);
        ReviewLock(5,true,false);
        Protection(true,staleProtection,expectedCount:6);
        StackState(item,5);
        Protection(true,protectedOn,expectedCount:5);
        Protection(false,"La quantité ou la protection a changé. Vérifiez à nouveau la pile.",french:true,expectedCount:5);
        StackState(item,5,personal:true);
        Protection(false,protectedOff,expectedCount:5,expectedPersonal:true);
        Protection(true,staleProtection,expectedCount:5,expectedPersonal:true);
        StackState(item,5);
        ReadLimit(host.owner,8);
        ReadLimit(new Connection { Id = host.owner.Id, SteamId = host.owner.SteamId },null);
        var afterCommit = host.Accounts.Get(host.owner.Id);
        var savedRows = disk.Data.ToArray();
        host.discardResults.Clear();
        var pendingRequest = Guid.NewGuid();
        Time.NowDouble++;
        host.DiscardInventory(host.owner,item,1,pendingRequest.ToString("N"),5);
        Check(host.inventoryDiscards.Count == 1,"one fresh discard admitted before policy change");
        try
        {
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,host.owner),"limit reload targets the requesting owner");
                FileSystem.Data[settingsPath] = """{"Modules":{"InventoryDiscard":false}}""";
                RpConfig.ReloadCommand(console);
            };
            try
            {
                ReadLimit(host.owner,null);
                Check(Rpc.OnNextRecipient == null && !RpConfig.Current.Enabled("InventoryDiscard"),
                    "disabling discard inside delivery retires the former limit");
            }
            finally { Rpc.OnNextRecipient = null; }
            ReadLimit(host.owner,0);
            Check(!RpConfig.Current.Enabled("InventoryDiscard") && RpConfig.Current.Enabled("Inventory"),
                "disable only intentional discards");
            host.AdvanceInventoryDiscard();
            Check(host.inventoryDiscards.Count == 0 && disk.Data.SequenceEqual(savedRows)
                && host.discardResults.Single() == (host.owner,host.owner.Id,pendingRequest,item,0,5)
                && host.discardDisabled.Single() == (host.owner,host.owner.Id,pendingRequest,item,0,5) && Rpc.Recipient == null,
                "reload between admission and commit retires the queued debit");
            Protection(true,protectedOn);
            Protection(null,item + " × 5",list:true);
            Rules("disabled","Inventory reads and protection remain enabled.");
            Rules("désactivée","La consultation et la protection restent activées.",true);
            Protection(false,protectedOff);
            foreach (var attempt in new[] { Guid.NewGuid(), request })
            {
                Time.NowDouble++;
                host.discardResults.Clear();
                host.discardDisabled.Clear();
                host.DiscardInventory(host.owner,item,1,attempt.ToString("N"),5);
                Check(host.inventoryDiscards.Count == 0 && ReferenceEquals(host.Accounts.Get(host.owner.Id),afterCommit)
                    && host.Accounts.Get(host.owner.Id).Inventory[item] == 5 && disk.Data.SequenceEqual(savedRows)
                    && host.discardResults.Single() == (host.owner,host.owner.Id,attempt,item,0,5)
                    && host.discardDisabled.Single() == (host.owner,host.owner.Id,attempt,item,0,5) && Rpc.Recipient == null,
                    "disabled discard and committed replay cannot spend another unit or report a fresh debit");
            }
            Time.NowDouble++;
            var beforeRules = (host.replies.Count,host.recipients.Count,host.discardResults.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,host.owner),"discard rules filter selects the owner");
                FileSystem.Data[settingsPath] = """{"Modules":{"Inventory":false}}""";
                RpConfig.ReloadCommand(console);
            };
            try
            {
                host.ShowDiscardRules(host.owner,false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !RpConfig.Current.Enabled("Inventory")
                    && beforeRules == (host.replies.Count,host.recipients.Count,host.discardResults.Count)
                    && disk.Data.SequenceEqual(savedRows) && ReferenceEquals(host.Accounts.Get(host.owner.Id),afterCommit),
                    "retire plain rules when inventory access changes even though discard stays disabled");
            }
            finally { Rpc.OnNextRecipient = null; }
            Rules("disabled","Inventory reads and protection unavailable.");
            Rules("désactivée","Consultation et protection indisponibles.",true);
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        Check(RpConfig.Current.Enabled("InventoryDiscard"),"restored policy permits deliberate discard");
        Send(1,0,5);
        Check(disk.Data.Count == start+1 && disk.Load(account).Inventory[item] == 5,"inventory discard exactly one durable debit");
        request = Guid.NewGuid();
        disk.WriteOverride = (path,json) =>
        {
            disk.Data.Add(path,json);
            // The writer delegates readback to rolling verification. Lose the create acknowledgement after persistence.
            if (disk.Data.Count == start+3) throw new System.IO.IOException(path);
        };
        Send(3,null,3);
        Check(!Connection.All.Contains(host.owner) && disk.Data.Count == start+3,"inventory discard lost second acknowledgement retires owner");
        var restored = new TestJournal();
        foreach (var row in disk.Data) restored.Data.Add(row.Key,row.Value);
        disk = restored;
        host = Join(restored);
        Send(3,0,3);
        var after = restored.Load(account);
        Check(after.Inventory[item] == 3 && after.Balance == 470 && restored.Data.Count == start+3,
            "inventory discard partial retry preserves committed prefix and money");
        request = Guid.NewGuid();
        Time.NowDouble += 1;
        var buyer = host.owner;
        host.discardResults.Clear();
        host.DiscardInventory(buyer,item,2,request.ToString("N"));
        host.AdvanceInventoryDiscard();
        Check(host.discardResults.Count == 0 && host.Accounts.Get(buyer.Id).Inventory[item] == 2
            && host.profiles.TryPurchase(buyer.Id,"orchardtray.pear",5,10,Guid.NewGuid()),
            "inventory discard prefix followed by another purchase");
        host.AdvanceInventoryDiscard();
        Check(host.discardResults.Single() == (buyer,buyer.Id,request,item,1,2),
            "inventory discard exact partial receipt on profile change");
        Send(2,0,2);
        Check(disk.Load(account).Inventory[item] == 2, "inventory discard spent request cannot debit remaining pair");
        request = Guid.NewGuid();
        var before = disk.Data.Count;
        void Enqueue(Guid nonce,int quantity)
        {
            Time.NowDouble += 0.25;
            host.DiscardInventory(buyer,item,quantity,nonce.ToString("N"),2);
        }
        host.discardResults.Clear();
        void DepletedPage(int page,string expected)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            host.depletedPages.Clear();
            host.SendDepletedLocks(buyer,page,nonce);
            Check(host.depletedPages.Single() == (buyer,buyer.Id,nonce,page,expected) && Rpc.Recipient == null,
                "private depleted protection page " + page);
        }
        void Reclaim(int page,string expected,bool french = false,Connection caller = null)
        {
            var active = host.sessions[buyer.Id];
            var profile = host.Accounts.Get(buyer.Id);
            var held = profile.Inventory.ToArray();
            var locks = active.ProtectedDiscards;
            var saved = locks?.ToArray();
            var queue = host.inventoryDiscards.ToArray();
            var rows = disk.Data.ToArray();
            host.replies.Clear();
            host.recipients.Clear();
            Time.NowDouble += 0.25;
            host.ShowReclaimableStacks(caller ?? buyer,page,french);
            Check(Rpc.Recipient == null && (expected == null ? host.replies.Count == 0 && host.recipients.Count == 0
                : host.replies.Single() == host.ReplyStatus(buyer) + expected && host.recipients.Single() == (buyer,buyer.Id))
                && ReferenceEquals(profile,host.Accounts.Get(buyer.Id)) && profile.Inventory.SequenceEqual(held)
                && ReferenceEquals(locks,active.ProtectedDiscards) && (locks == null || locks.SetEquals(saved))
                && host.inventoryDiscards.SequenceEqual(queue) && disk.Data.SequenceEqual(rows),
                "private one-discard review preserves holdings, locks and queued work on page " + page);
        }
        void StackChoices(Connection who,int page,string first,string second = "",string third = "",string fourth = "",bool smallest = false,bool unlocked = false)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var rows = disk.Data.ToArray();
            var beforeRead = (host.replies.Count,host.recipients.Count,host.inventoryDiscards.Count);
            host.largestChoices.Clear();
            host.smallestChoices.Clear();
            host.unprotectedChoices.Clear();
            var repliesForOrder = unlocked ? host.unprotectedChoices : smallest ? host.smallestChoices : host.largestChoices;
            if (unlocked) host.SendUnprotectedChoices(who,page,nonce);
            else if (smallest)
            {
                host.SendSmallestStackChoices(who,page,Guid.Empty);
                host.SendSmallestStackChoices(who,page,nonce);
                host.SendSmallestStackChoices(who,page,Guid.NewGuid());
            }
            else host.SendLargestStackChoices(who,page,nonce);
            Check((first == null ? repliesForOrder.Count == 0 :
                repliesForOrder.Single() == (who,who.Id,nonce,first,second,third,fourth))
                && host.largestChoices.Count + host.smallestChoices.Count + host.unprotectedChoices.Count == repliesForOrder.Count
                && beforeRead == (host.replies.Count,host.recipients.Count,host.inventoryDiscards.Count)
                && Rpc.Recipient == null && disk.Data.SequenceEqual(rows),"private ordered holdings page " + page);
        }
        void ReclaimChoices(int page,string first,string second = "",string third = "",string fourth = "")
        {
            var old = (host.replies.Count,host.recipients.Count,host.discardResults.Count,host.inventoryDiscards.Count);
            var rows = disk.Data.ToArray();
            var nonce = Guid.NewGuid();
            host.reclaimableChoices.Clear();
            Time.NowDouble += 0.25;
            host.ShowReclaimableStacks(buyer,page,false,nonce);
            Check((first == null ? host.reclaimableChoices.Count == 0 :
                    host.reclaimableChoices.Single() == (buyer,buyer.Id,nonce,first,second,third,fourth))
                && old == (host.replies.Count,host.recipients.Count,host.discardResults.Count,host.inventoryDiscards.Count)
                && Rpc.Recipient == null && disk.Data.SequenceEqual(rows),"private reclaimable choices page " + page);
        }
        FileSystem.Data[settingsPath] = "{}";
        Check(RpConfig.SelectMap("drn.discard") && RpConfig.Current.MaxDiscardUnitsPerAction == 8,
            "pending discard begins on the selected map at the default limit");
        var admittedPolicy = RpConfig.Current;
        var continuity = admittedPolicy.DiscardContinuity;
        Guid PreviewDepleted(int count)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var locks = host.sessions[buyer.Id].ProtectedDiscards;
            var ids = locks.ToArray();
            var prior = (host.replies.Count,host.recipients.Count,disk.Data.Count);
            host.depletedReviewReplies.Clear();
            host.SendDepletedRemoval(buyer,nonce);
            var response = host.depletedReviewReplies.Single();
            Check((response.Filter,response.Recipient,response.Request,response.Count) == (buyer,buyer.Id,nonce,count)
                && (response.Token == Guid.Empty) == (count == 0) && Rpc.Recipient == null
                && prior == (host.replies.Count,host.recipients.Count,disk.Data.Count)
                && ReferenceEquals(locks,host.sessions[buyer.Id].ProtectedDiscards) && locks.SetEquals(ids),
                "private preview counts only zero-quantity locks without removing them");
            return response.Token;
        }
        void ConfirmDepleted(Guid token,string expected,(int Changed,int Remaining)? result = null)
        {
            var rows = disk.Data.ToArray();
            var messages = host.replies.Count;
            if (result is { } counts)
            {
                var nonce = Guid.NewGuid();
                var offset = host.protectionBatches.Count;
                var stage = counts.Changed == 1 ? "removeEmpty" : "beforeRestock";
                var review = host.depletedReviews[buyer.Id];
                var currentProfile = host.Accounts.Get(buyer.Id);
                var sameProfile = ReferenceEquals(review.Profile,currentProfile);
                Check(token == review.Token && ReferenceEquals(Current,host) && currentProfile != null
                    && ReferenceEquals(host.sessions[buyer.Id],review.Admission) && host.CurrentDiscardSession(buyer,review.Admission)
                    && sameProfile == (counts.Changed == 1),stage + " requires the original admission and expected profile revision");
                host.ConfirmPersonalLockReview(buyer,token,false,nonce,unlock:true,depleted:true);
                Check(host.protectionBatches.Count == offset+1
                    && host.protectionBatches[offset] == (buyer,buyer.Id,nonce,counts.Changed,counts.Remaining),
                    $"{stage} expected one private result ({counts.Changed},{counts.Remaining}), received {host.protectionBatches.Count-offset}, same profile {sameProfile}");
            }
            else host.ConfirmDepletedRemoval(buyer,token,false);
            Check((expected == null ? host.replies.Count == messages : host.replies.Count == messages+1
                && host.replies.Last() == host.ReplyStatus(buyer) + expected && host.recipients.Last() == (buyer,buyer.Id))
                && Rpc.Recipient == null && disk.Data.SequenceEqual(rows),"depleted cleanup never spends inventory");
        }
        host.sessions[buyer.Id].ProtectedDiscards = new(StringComparer.Ordinal) { "archive.empty" };
        Guid ReviewHeld(int additions,int available,string tag = null,(string First,string Second,string Third)? quick = null,bool delistedOnly = false,int? maximum = null,int? minimum = null,
            (string First,string Second)? pair = null)
        {
            Time.NowDouble++;
            var nonce = Guid.NewGuid();
            var locks = host.sessions[buyer.Id].ProtectedDiscards;
            var prior = (host.replies.Count,host.recipients.Count,disk.Data.Count);
            host.heldReviews.Clear();
            if (pair is { } selected) host.SendPairProtectionReview(buyer,selected.First,selected.Second,nonce);
            else if (quick is { } slots) host.SendQuickProtectionReview(buyer,slots.First,slots.Second,slots.Third,nonce);
            else host.SendHeldProtectionReview(buyer,nonce,tag,delistedOnly:delistedOnly,maximumQuantity:maximum,minimumQuantity:minimum);
            Check(prior == (host.replies.Count,host.recipients.Count,disk.Data.Count) && Rpc.Recipient == null
                && ReferenceEquals(locks,host.sessions[buyer.Id].ProtectedDiscards),"held review never writes or edits locks");
            if (additions < 0)
            {
                Check(host.heldReviews.Count == 0,"pending discard or invalid scope suppresses the review");
                return Guid.Empty;
            }
            var row = host.heldReviews.Single();
            Check(row == (buyer,buyer.Id,nonce,row.Item4,additions,available)
                && (row.Item4 != Guid.Empty) == (additions > 0 && additions <= available),"private held review exact fit and overflow");
            return row.Item4;
        }
        Guid ReviewUnlock(string tag,int count,(string First,string Second,string Third)? quick = null,bool delistedOnly = false,int? maximum = null,
            (string First,string Second)? pair = null,int? minimum = null)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            var locks = host.sessions[buyer.Id].ProtectedDiscards;
            var prior = (host.replies.Count,host.recipients.Count,host.heldReviews.Count,disk.Data.Count);
            host.unlockReviews.Clear();
            if (pair is { } selected) host.SendPairUnlockReview(buyer,selected.First,selected.Second,nonce);
            else if (quick is { } slots) host.SendQuickUnlockReview(buyer,slots.First,slots.Second,slots.Third,nonce);
            else if (delistedOnly || maximum.HasValue || minimum.HasValue)
                host.SendHeldProtectionReview(buyer,nonce,unlock:true,delistedOnly:delistedOnly,maximumQuantity:maximum,minimumQuantity:minimum);
            else host.SendTaggedUnlockReview(buyer,tag,nonce);
            Check(prior == (host.replies.Count,host.recipients.Count,host.heldReviews.Count,disk.Data.Count)
                && ReferenceEquals(locks,host.sessions[buyer.Id].ProtectedDiscards) && Rpc.Recipient == null,
                "unlock preview leaves inventory, protections and other reply channels intact");
            if (count < 0)
            {
                Check(host.unlockReviews.Count == 0,"pending discard or malformed selection suppresses unlock preview");
                return Guid.Empty;
            }
            var row = host.unlockReviews.Single();
            Check(row == (buyer,buyer.Id,nonce,row.Item4,count) && (row.Item4 == Guid.Empty) == (count == 0),
                "unlock token only for current held matches");
            return row.Item4;
        }
        void ConfirmHeld(Guid token,string expected,bool unlock = false,(int Changed,int Remaining)? result = null)
        {
            var rows = disk.Data.ToArray();
            var messages = host.replies.Count;
            var locks = host.sessions[buyer.Id].ProtectedDiscards;
            var profileBefore = host.Accounts.Get(buyer.Id);
            if (result is { } counts)
            {
                var nonce = Guid.NewGuid();
                var offset = host.protectionBatches.Count;
                host.ConfirmProtectionBatch(buyer,token,unlock,false,nonce);
                Check(host.protectionBatches.Skip(offset).Single() == (buyer,buyer.Id,nonce,counts.Changed,counts.Remaining),
                    "one private batch outcome reports exact applied counts or refusal");
            }
            else if (unlock) host.ConfirmTaggedUnlock(buyer,token,false);
            else host.ConfirmHeldProtection(buyer,token,false);
            Check((expected == null ? host.replies.Count == messages : host.replies.Count == messages+1
                && host.replies.Last() == host.ReplyStatus(buyer) + expected && host.recipients.Last() == (buyer,buyer.Id))
                && (expected?.StartsWith(unlock ? "Protections removed:" : "Protections added:") == true
                    || ReferenceEquals(locks,host.sessions[buyer.Id].ProtectedDiscards))
                && ReferenceEquals(profileBefore,host.Accounts.Get(buyer.Id))
                && Rpc.Recipient == null && disk.Data.SequenceEqual(rows),"one-use held confirmation leaves inventory intact");
        }
        const string changedReview = "Review expired or changed. Check your protections again.";
        var pendingCleanup = PreviewDepleted(1);
        Enqueue(request,2);
        ReviewHeld(-1,0);
        ReviewHeld(-1,0,"fresh");
        ReviewHeld(-1,0,minimum:1);
        ReviewUnlock("fresh",-1);
        ConfirmDepleted(pendingCleanup,"Discard pending. Try again after confirmation.");
        ConfirmDepleted(pendingCleanup,null);
        DepletedPage(1,"");
        Reclaim(1,"Discard pending. Try again after confirmation.");
        ReclaimChoices(1,null);
        StackChoices(buyer,1,null);
        StackChoices(buyer,1,null,smallest:true);
        StackChoices(buyer,1,null,unlocked:true);
        Protection(null,"Discard pending. Try again after confirmation.","archive.empty",single:true);
        Protection(null,"Discard pending. Try again after confirmation.",depletedOnly:true);
        Protection(null,"Discard pending. Try again after confirmation.",pair:"archive.empty");
        PageMasks(null,item);
        PageQuantities(null,item);
        ProtectPage(-1,item);
        Protection(null,"Discard pending. Try again after confirmation.",tag:"fresh");
        Check(host.sessions[buyer.Id].ProtectedDiscards.SetEquals(["archive.empty"]),
            "pending discard keeps depleted protection until explicit retry");
        PreviewProtection("Discard pending. Try again after confirmation.");
        Protection(true,"Discard pending. Try again after confirmation.");
        Protection(null,"Suppression en cours. Réessayez après confirmation.",french:true,all:true);
        Check(host.inventoryDiscards.Count == 1 && disk.Data.Count == before,"protection cannot displace pending discard");
        RealTime.NowDouble += 5;
        host.AdvanceInventoryDiscard();
        Check(host.discardProgress.Single() == (buyer,buyer.Id,request,item,1)
            && host.discardResults.Count == 0 && Rpc.Recipient == null, "private discard progress at five seconds");
        try
        {
            foreach (var reduced in new[] { 4,1 })
            {
                var previousPolicy = RpConfig.Current;
                FileSystem.Data[settingsPath] = "{\"MaxDiscardUnitsPerAction\":" + reduced + "}";
                RpConfig.ReloadCommand(console);
                Check(RpConfig.Current.MaxDiscardUnitsPerAction == reduced && !ReferenceEquals(previousPolicy,RpConfig.Current)
                    && continuity != null && ReferenceEquals(continuity,RpConfig.Current.DiscardContinuity),
                    "only pending work retains identity through successive same-map limit reductions");
            }
            ReadLimit(buyer,1);
            RealTime.NowDouble += 1;
            Enqueue(Guid.NewGuid(),2);
            Enqueue(request,1);
            Check(host.discardProgress.Count == 1, "changed nonce or quantity cannot solicit progress");
            Enqueue(request,2);
            Check(host.discardProgress.Count == 2 && host.discardProgress.Last() == host.discardProgress.First()
                && host.inventoryDiscards.Count == 1 && disk.Data.Count == before+1 && host.discardResults.Count == 0,
                "matching retry retains the original review of two after one debit without restarting");
            host.AdvanceInventoryDiscard();
            Check(host.discardResults.Single() == (buyer,buyer.Id,request,item,2,0)
                && host.discardProgress.Count == 2 && host.inventoryDiscards.Count == 0 && disk.Data.Count == before+2
                && Rpc.Recipient == null, "pending discard completes once under its admitted quantity after a lower cap");
            var remainingProfile = host.Accounts.Get(buyer.Id);
            Send(2,0,0);
            Check(ReferenceEquals(remainingProfile,host.Accounts.Get(buyer.Id)) && disk.Data.Count == before+2,
                "replay after cap reduction cannot debit another unit");
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        Protection(null,"Protections removed: 1 | Session total: 0/64",depletedOnly:true);
        const string pear = "orchardtray.pear";
        var lastPear = host.Accounts.Get(buyer.Id);
        var listOutput = (host.replies.Count,host.recipients.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer),"empty protected list selects the current buyer");
            Time.NowDouble++;
            host.HandleDiscardProtection(buyer,pear,true,false);
        };
        try
        {
            Time.NowDouble++;
            host.ShowProtectedStacks(buyer,1,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && host.replies.Skip(listOutput.Item1).Single() == host.ReplyStatus(buyer) + pear + " | Discard protection for this session: on."
                && host.recipients.Skip(listOutput.Item2).Single() == (buyer,buyer.Id)
                && ReferenceEquals(lastPear,host.Accounts.Get(buyer.Id)) && disk.Data.Count == before+2,
                "only the new protection confirmation survives the obsolete empty list");
        }
        finally { Rpc.OnNextRecipient = null; }
        Protection(null,pear + " × 1",list:true);
        listOutput = (host.replies.Count,host.recipients.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer) && host.profiles.TryDebitItem(buyer.Id,lastPear,pear,Guid.NewGuid()) > 0,
                "ordinary item use depletes the protected stack inside private delivery");
        };
        try
        {
            Time.NowDouble++;
            host.ShowProtectedStacks(buyer,1,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && listOutput == (host.replies.Count,host.recipients.Count)
                && disk.Data.Count == before+3 && disk.Load(account).Balance == lastPear.Balance,
                "depletion suppresses the stale quantity without another debit or balance change");
        }
        finally { Rpc.OnNextRecipient = null; }
        Protection(null,pear + " × 0\nZero quantity? You can still unprotect the item using its exact ID.",list:true);
        CheckDiscardRead(() => host.ShowProtectedStacks(host.owner,1,false,(0,0)),
            pear + " × 0\nZero quantity? You can still unprotect the item using its exact ID.");
        CheckDiscardRead(() => host.ShowProtectedStacks(host.owner,1,true,(1,9999)),
            "Aucune pile protégée dans cette plage de quantités.");
        Protection(null,pear + " × 0\nQuantité zéro : vous pouvez retirer la protection avec l’ID exact.",list:true,french:true);
        Protection(null,"Protections added: 0 | Session total: 1/64",all:true);
        Protection(false,pear + " | Discard protection for this session: off.",pear);
        Protection(null,"No protected items this session.",list:true);

        // Retain depleted IDs while protecting the entire current inventory, even without mounted products.
        const string delisted = "archive.retired";
        Check(host.profiles.TryPurchase(buyer.Id,item,5,10,Guid.NewGuid()),"first held product for bulk protection");
        var priorHeldProfile = ReviewHeld(1,64);
        void RetireQuickSet(Action change)
        {
            Time.NowDouble += 1;
            var before = (host.replies.Count,host.recipients.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"quick set selects current buyer");
                change();
            };
            try
            {
                host.ShowQuickSet(buyer,pear,item,delisted,false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && before == (host.replies.Count,host.recipients.Count),
                    "quick set suppresses superseded owner or quantities");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        var quickAdmission = host.sessions[buyer.Id];
        try
        {
            RetireQuickSet(() => host.sessions[buyer.Id] = new Session
                { Owner = new Connection { Id = buyer.Id, SteamId = buyer.SteamId } });
        }
        finally { host.sessions[buyer.Id] = quickAdmission; }
        RetireQuickSet(() => Check(host.profiles.TryPurchase(buyer.Id,delisted,5,10,Guid.NewGuid()),
            "second held product replaces reviewed profile"));
        ConfirmHeld(priorHeldProfile,changedReview);
        var session = host.sessions[buyer.Id];
        var depleted = Enumerable.Range(1,62).Select(i => $"archive.empty{i}").Append(pear).ToArray();
        session.ProtectedDiscards = new(depleted,StringComparer.Ordinal);
        var beforePair = session.ProtectedDiscards;
        PageQuantities((1,0,1,0),item,pear,delisted,"archive.missing");
        PageQuantities((1,0,0,0),delisted);
        PageQuantities(null,item,pear,item);
        PageQuantities(null,item,"",delisted);
        PageQuantities(null,item,caller:new Connection { Id = buyer.Id, SteamId = buyer.SteamId });
        var appleListing = new ProductDefinition(1,item,"Apple","Fresh fruit");
        var retiredListing = new ProductDefinition(1,delisted,"Book","Archive");
        var unrelatedListing = new ProductDefinition(1,"archive.extra","Extra","Archive");
        Check(ProductCatalog.TryBuild([appleListing],[item],out var onlyApple,out _),"one current listing");
        Check(ProductCatalog.TryBuild([appleListing,retiredListing],[item,delisted],out var relisted,out _),"restored listing");
        Check(ProductCatalog.TryBuild([unrelatedListing],[unrelatedListing.Id],out var neitherListed,out _),"neither holding listed");
        var reviewShop = new DarkRPNext.ShopStartup(host.Scene,onlyApple);
        try
        {
            reviewShop.PickerCatalog = neitherListed;
            ReviewHeld(2,1,delistedOnly:true);
            reviewShop.PickerCatalog = onlyApple;
            var retiredToken = ReviewHeld(1,1,delistedOnly:true);
            reviewShop.PickerCatalog = relisted;
            ConfirmHeld(retiredToken,"Catalog changed. Review your protections again.");
            ReviewHeld(0,1,delistedOnly:true);
            Check(beforePair.SetEquals(depleted),"relisting before confirmation leaves every protection unchanged");
            reviewShop.PickerCatalog = onlyApple;
            var lostCatalog = ReviewHeld(1,1,delistedOnly:true);
            reviewShop.Unavailable = true;
            ConfirmHeld(lostCatalog,null);
            reviewShop.Unavailable = false;
            ConfirmHeld(lostCatalog,null);
            var exactRetired = ReviewHeld(1,1,delistedOnly:true);
            ConfirmHeld(exactRetired,"Protections added: 1 | Session total: 64/64",result:(1,64));
            ConfirmHeld(exactRetired,null,result:(-1,-1));
            Check(session.ProtectedDiscards.SetEquals(depleted.Append(delisted)),
                "only the held unlisted product consumes the final protection slot");
            var retiredRemoval = ReviewUnlock(null,1,delistedOnly:true);
            reviewShop.PickerCatalog = relisted;
            ConfirmHeld(retiredRemoval,"Catalog changed. Review your protections again.",unlock:true,result:(-1,-1));
            ReviewUnlock(null,0,delistedOnly:true);
            Check(session.ProtectedDiscards.SetEquals(depleted.Append(delisted)),"relisting blocks the previously reviewed removal");
            reviewShop.PickerCatalog = onlyApple;
            var removeRetired = ReviewUnlock(null,1,delistedOnly:true);
            ConfirmHeld(removeRetired,"Protections removed: 1 | Session total: 63/64",unlock:true,result:(1,63));
            ConfirmHeld(removeRetired,null,unlock:true);
            Check(session.ProtectedDiscards.SetEquals(depleted),"delisted removal preserves all depleted protections");
        }
        finally
        {
            session.ProtectedDiscards = beforePair;
            reviewShop.Dispose();
        }
        ReviewHeld(2,1);
        ReviewHeld(-1,0,pair:(item,item));
        ReviewHeld(-1,0,pair:(item,pear));
        ReviewHeld(-1,0,pair:(item,"archive.missing"));
        ReviewHeld(2,1,pair:(item,delisted));
        Protection(null,$"Discard protection this session\n1. {pear} × 0 | Protected\n2. {item} × 1 | Unprotected\n3. {delisted} × 1 | Unprotected",
            pear,pair:item,third:delisted,readSet:true);
        Protection(null,"Choose three distinct item IDs.",item,pair:delisted,third:item,readSet:true);
        Check(ReferenceEquals(beforePair,session.ProtectedDiscards) && beforePair.SetEquals(depleted),
            "quick set preserves slot order and depleted locks without protecting live stacks");
        const string tagPath = InventoryLabelsConfig.Path;
        var hadTags = FileSystem.Data.TryGetValue(tagPath,out var priorTags);
        try
        {
            FileSystem.Data[tagPath] = """
                {"orchardtray.apple":{"English":"Crate","Tags":["fresh","fresh-fruit"]},
                 "archive.retired":{"English":"Fruit","Aliases":["Crate"],"Tags":["fresh"]},
                 "orchardtray.pear":{"English":"Pear","Tags":["fresh"]}}
                """;
            var taggedSource = FileSystem.Data[tagPath];
            ReviewHeld(2,1,"fresh");
            foreach (var changed in new[] {
                taggedSource.Replace("fresh-fruit","removed"),
                taggedSource.Replace("[\"fresh\"]","[\"fresh\",\"fresh-fruit\"]"),
                taggedSource.Replace("Pear","Orchard pear") })
            {
                var oneTag = ReviewHeld(1,1,"fresh-fruit");
                FileSystem.Data[tagPath] = changed;
                ConfirmHeld(oneTag,changedReview);
                FileSystem.Data[tagPath] = taggedSource;
            }
            Protection(null,"Invalid inventory tag.",tag:"Fresh");
            Protection(null,"Matching stacks: 0 | Protections added: 0",tag:"fruit");
            Protection(null,"Matching stacks: 0 | Protections added: 0",tag:"crate");
            const string overflowTag = "Matching stacks: 2 | Protections needed: 2 | Free slots: 1 | Limit exceeded. No changes made.";
            void RetireTagSummary(string query,Action change)
            {
                Time.NowDouble += 1;
                var before = (host.replies.Count,host.recipients.Count);
                var journalRows = disk.Data.ToArray();
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,buyer),"tag preview selects the current buyer");
                    change();
                };
                try
                {
                    host.HandleHeldTagProtection(buyer,query,false,false);
                    Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                        && before == (host.replies.Count,host.recipients.Count)
                        && ReferenceEquals(beforePair,session.ProtectedDiscards) && disk.Data.SequenceEqual(journalRows),
                        "superseded tag preview sends no stale total or fallback and changes no locks or journal rows");
                }
                finally { Rpc.OnNextRecipient = null; }
            }
            const string emptyTagPreview = "Matching stacks: 0 | Protections needed: 0 | Free slots: 1";
            Protection(null,emptyTagPreview,tag:"fruit",preview:true);
            try
            {
                RetireTagSummary("fruit",() =>
                {
                    FileSystem.Data[tagPath] = taggedSource.Replace("fresh-fruit","fruit");
                    Check(host.inventoryLabels.TryRefresh(out _),"empty tag becomes a live held match during delivery");
                });
                Protection(null,"Matching stacks: 1 | Protections needed: 1 | Free slots: 1",tag:"fruit",preview:true);
            }
            finally { FileSystem.Data[tagPath] = taggedSource; }
            try
            {
                RetireTagSummary("fresh",() =>
                {
                    Check(beforePair.Remove(pear) && beforePair.Add(item),"one held lock replaces a depleted one at constant total");
                });
                Protection(null,"Matching stacks: 2 | Protections needed: 1 | Free slots: 1",tag:"fresh",preview:true);
            }
            finally { beforePair.Remove(item); beforePair.Add(pear); }
            Protection(null,overflowTag,tag:"fresh",preview:true);
            Protection(null,overflowTag,tag:"fresh");
            Check(ReferenceEquals(beforePair,session.ProtectedDiscards) && beforePair.SetEquals(depleted),
                "exact tags ignore labels, aliases, substrings and depleted stock and refuse a partial lock");
            Protection(null,"Matching stacks: 1 | Protections added: 1",tag:"fresh-fruit");
            Check(session.ProtectedDiscards.SetEquals(depleted.Append(item)),"one exact tag fits the last free slot");
            var roomForTags = session.ProtectedDiscards = new(depleted.Skip(1),StringComparer.Ordinal);
            var allPreview = ReviewHeld(2,2);
            var tagPreview = ReviewHeld(1,2,"fresh-fruit");
            ConfirmHeld(allPreview,null);
            host.AbandonTaggedUnlock(buyer,tagPreview);
            ConfirmHeld(tagPreview,null,unlock:true);
            ConfirmHeld(tagPreview,"Protections added: 1 | Session total: 63/64");
            Check(session.ProtectedDiscards.SetEquals(roomForTags.Append(item)),"latest exact tag adds only its matching held stack");
            session.ProtectedDiscards = roomForTags;
            Protection(null,"Piles correspondantes : 2 | Protections à ajouter : 2 | Places libres : 2",tag:"fresh",preview:true,french:true);
            Check(ReferenceEquals(roomForTags,session.ProtectedDiscards) && roomForTags.SetEquals(depleted.Skip(1)),
                "tag preview keeps every depleted lock without adding any");
            Protection(null,"Piles correspondantes : 2 | Protections ajoutées : 2",tag:"fresh",french:true);
            var taggedLocks = session.ProtectedDiscards;
            Protection(null,"Matching stacks: 2 | Protections added: 0",tag:"fresh");
            Check(!ReferenceEquals(roomForTags,taggedLocks) && ReferenceEquals(taggedLocks,session.ProtectedDiscards)
                && taggedLocks.SetEquals(depleted.Skip(1).Append(item).Append(delisted)),
                "tag protection publishes both held locks once and preserves all depleted locks");
            ReviewUnlock(null,0,("",null,""));
            ReviewUnlock(null,0,(pear,pear,"archive.missing"));
            ReviewUnlock(null,-1,(item,"Bad ID",delisted));
            var priorTagUnlock = ReviewUnlock("fresh",2);
            var quickRemoval = ReviewUnlock(null,1,(delisted,pear,delisted));
            ConfirmHeld(priorTagUnlock,null,unlock:true);
            ConfirmHeld(quickRemoval,"Protections removed: 1 | Session total: 63/64",unlock:true);
            ConfirmHeld(quickRemoval,null,unlock:true);
            Check(session.ProtectedDiscards.SetEquals(roomForTags.Append(item)),
                "quick unlock counts a repeated held ID once and keeps depleted and unselected protections");
            session.ProtectedDiscards = taggedLocks;
            var replacedUnlock = ReviewUnlock("fresh",2);
            ReviewHeld(0,0);
            ConfirmHeld(replacedUnlock,null,unlock:true);
            var expiredUnlock = ReviewUnlock("fresh",2);
            RealTime.NowDouble += 10;
            ConfirmHeld(expiredUnlock,changedReview,unlock:true);
            var relabeled = ReviewUnlock("fresh",2);
            FileSystem.Data[tagPath] = taggedSource.Replace("Pear","Other pear");
            ConfirmHeld(relabeled,changedReview,unlock:true);
            FileSystem.Data[tagPath] = taggedSource;
            var exactUnlock = ReviewUnlock("fresh-fruit",1);
            host.AbandonHeldProtection(buyer,exactUnlock);
            ConfirmHeld(exactUnlock,null);
            ConfirmHeld(exactUnlock,"Protections removed: 1 | Session total: 63/64",unlock:true);
            ConfirmHeld(exactUnlock,null,unlock:true);
            Check(session.ProtectedDiscards.SetEquals(roomForTags.Append(delisted)),
                "exact tag unlock retains other held locks and the depleted pear");
            ReviewUnlock("fresh-fruit",0);
        }
        finally
        {
            session.ProtectedDiscards = beforePair;
            if (hadTags) FileSystem.Data[tagPath] = priorTags;
            else FileSystem.Data.Remove(tagPath);
        }
        Protection(null,"Choose two distinct items you hold.",pair:item);
        Protection(null,"Choose two distinct items you hold.",pair:pear);
        Protection(null,"Choisissez deux objets distincts de votre inventaire.",french:true,pair:"archive.missing");
        Protection(null,"This would exceed the session limit of 64 protections. No changes made.",pair:delisted);
        Check(ReferenceEquals(beforePair,session.ProtectedDiscards) && beforePair.SetEquals(depleted),
            "one free slot never publishes half a pair or drops depleted protections");
        PreviewProtection("Protected held stacks: 0 | Protected units: 0 | Depleted locks: 63\nFree slots: 1/64 | Room to protect all held stacks: no");
        Protection(null,"This would exceed the session limit of 64 protections. Nothing changed.",all:true);
        Check(session.ProtectedDiscards.SetEquals(depleted),"overflow publishes neither new lock and retains depleted IDs");
        Protection(false,"archive.empty1 | Discard protection for this session: off.","archive.empty1");
        PreviewProtection("Piles protégées en stock : 0 | Unités protégées : 0 | Protections sans stock : 62\nPlaces libres : 2/64 | Assez de place pour protéger toutes les piles en stock : oui",true);
        var pairBaseline = session.ProtectedDiscards;
        var exactPair = ReviewHeld(2,2,pair:(delisted,item));
        ConfirmHeld(exactPair,"Protections added: 2 | Session total: 64/64",result:(2,64));
        Check(session.ProtectedDiscards.SetEquals(pairBaseline.Append(item).Append(delisted)),
            "pair confirmation keeps every depleted lock and adds both held IDs");
        ReviewHeld(0,0,pair:(item,delisted));
        session.ProtectedDiscards = pairBaseline;
        var expiredHeld = ReviewHeld(2,2);
        RealTime.NowDouble += 10;
        ConfirmHeld(expiredHeld,changedReview);
        var exactHeld = ReviewHeld(2,2);
        ConfirmHeld(exactHeld,"Protections added: 2 | Session total: 64/64");
        ConfirmHeld(exactHeld,null);
        Check(session.ProtectedDiscards.SetEquals(pairBaseline.Append(item).Append(delisted)),"one exact held union");
        ReviewHeld(0,0);
        session.ProtectedDiscards = pairBaseline;
        Protection(null,"Protections ajoutées : 2 | Déjà protégés : 0",french:true,pair:delisted);
        var protectedPair = session.ProtectedDiscards;
        Protection(null,"Protections added: 0 | Already protected: 2",delisted,pair:item);
        Check(!ReferenceEquals(pairBaseline,protectedPair) && pairBaseline.SetEquals(depleted.Skip(1))
            && ReferenceEquals(protectedPair,session.ProtectedDiscards) && protectedPair.SetEquals(depleted.Skip(1).Append(item).Append(delisted)),
            "exact pair fits once, preserves depleted locks and ignores reverse-order replay");
        ReviewUnlock(null,-1,pair:(item,item));
        ReviewUnlock(null,-1,pair:(item,pear));
        var expiredPair = ReviewUnlock(null,2,pair:(item,delisted));
        RealTime.NowDouble += 10;
        ConfirmHeld(expiredPair,changedReview,unlock:true,result:(-1,-1));
        try
        {
            FileSystem.Data[settingsPath] = """{"NonDiscardableProducts":["orchardtray.apple"]}""";
            RpConfig.ReloadCommand(console);
            PairState(item,item,null);
            PairState(item,"archive.missing",null);
            var unlockPair = ReviewUnlock(null,2,pair:(delisted,item));
            PairState(item,pear,(1,true,true,0,true,false));
            PairState(pear,item,(0,true,false,1,true,true));
            PageMasks((9,11,8),delisted,pear,"archive.missing",item);
            PageMasks((1,3,1),item,pear);
            PageMasks(null,item,"",pear);
            PageMasks(null,item,item);
            ConfirmHeld(unlockPair,"Protections removed: 2 | Session total: 62/64",unlock:true,result:(2,62));
            Check(session.ProtectedDiscards.SetEquals(pairBaseline),"only the two positive personal locks were removed");
            StackState(item,1,serverProtected:true);
            PairState(delisted,item,(1,false,false,1,false,true));
            PageMasks((5,2,1),item,pear,delisted,"archive.missing");
            var maskLocks = session.ProtectedDiscards;
            var maskOffset = host.heldPageMasks.Count;
            Time.NowDouble++;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(viewer == buyer,"page protection answers only the buyer");
                session.ProtectedDiscards = new(maskLocks,StringComparer.Ordinal) { item };
            };
            try
            {
                host.SendHeldPageProtection(buyer,item,pear,delisted,"",Guid.NewGuid());
                Check(!ReferenceEquals(maskLocks,session.ProtectedDiscards) && session.ProtectedDiscards.Contains(item)
                    && host.heldPageMasks.Count == maskOffset && Rpc.Recipient == null,
                    "lock replacement during recipient selection retires the sampled masks");
            }
            finally { Rpc.OnNextRecipient = null; session.ProtectedDiscards = maskLocks; }
            ReviewUnlock(null,0,pair:(item,delisted));
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        session.ProtectedDiscards = pairBaseline;
        Protection(null,"Protections ajoutées : 2 | Total pour cette session : 64/64",french:true,all:true);
        var full = session.ProtectedDiscards;
        Check(full.SetEquals(depleted.Skip(1).Append(item).Append(delisted)),"exact fit includes the depleted pear and delisted stack");
        const string fullSummary = "Protected held stacks: 2 | Protected units: 2 | Depleted locks: 62\nFree slots: 0/64 | Room to protect all held stacks: yes";
        PreviewProtection(fullSummary);
        PreviewProtection(fullSummary);
        Protection(null,"Protections added: 0 | Session total: 64/64",all:true);
        Check(ReferenceEquals(session.ProtectedDiscards,full),"repeat at capacity leaves the protection set untouched");
        void RetireCapacity(Action change)
        {
            var before = (host.capacityReplies.Count,host.replies.Count,host.recipients.Count,disk.Data.Count);
            Time.NowDouble++;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"capacity selects the current owner");
                change();
            };
            try
            {
                host.ShowProtectedSummary(buyer,false,Guid.NewGuid());
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && before == (host.capacityReplies.Count,host.replies.Count,host.recipients.Count,disk.Data.Count),
                    "a stale capacity snapshot cannot reach a replacement or publish old depletion");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        try
        {
            RetireCapacity(() => host.sessions[buyer.Id] = new Session { Owner = buyer, ProtectedDiscards = full });
        }
        finally { host.sessions[buyer.Id] = session; }
        try
        {
            RetireCapacity(() => Check(full.Remove(item) && full.Add("archive.absent"),"swap a held lock for a depleted lock at capacity"));
            ReadCapacity(64,64,63);
        }
        finally { full.Remove("archive.absent"); full.Add(item); }
        ReadCapacity(64,64,62);
        Protection(false,staleProtection,product:"archive.empty10",expectedCount:0,expectedPersonal:true);
        StackState("archive.empty10",0,personal:true);
        StackState("archive.absent",null);
        foreach (var depletedOnly in new[] { false,true })
        {
            var counts = (host.personalLockPages.Count,host.depletedPages.Count,host.replies.Count,disk.Data.Count);
            Time.NowDouble++;
            Rpc.OnNextRecipient = _ => full.Remove("archive.empty10");
            try
            {
                if (depletedOnly) host.SendDepletedLocks(buyer,16,Guid.NewGuid());
                else host.SendPersonalLockChoices(buyer,16,Guid.NewGuid());
                Check(full.Count == 63 && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && counts == (host.personalLockPages.Count,host.depletedPages.Count,host.replies.Count,disk.Data.Count),
                    "removing an earlier lock retires the captured last page without substituting shifted rows");
                if (depletedOnly) DepletedPage(16,pear);
                else LockPage(16,delisted,item,pear);
            }
            finally { Rpc.OnNextRecipient = null; full.Add("archive.empty10"); }
        }
        LockPage(16,"archive.empty9",delisted,item,pear);
        LockPage(16,"archive.empty9",pear,range:(0,0));
        LockPage(1,delisted,item,range:(1,1));
        LockPage(2,"",range:(1,1));
        var beforePicker = disk.Data.Count;
        DepletedPage(1,"archive.empty10\narchive.empty11\narchive.empty12\narchive.empty13");
        DepletedPage(16,"archive.empty9\n" + pear);
        Check(disk.Data.Count == beforePicker && session.ProtectedDiscards.SetEquals(depleted.Skip(1).Append(item).Append(delisted)),
            "picker excludes both positive stacks before paging without removing locks");
        Protection(null,"Protections retirées : 62 | Total pour cette session : 2/64",french:true,depletedOnly:true);
        DepletedPage(1,"");
        Protection(null,"Protections removed: 0 | Session total: 2/64",depletedOnly:true);
        Check(session.ProtectedDiscards.SetEquals([item,delisted]),"cleanup preserves every held lock including the delisted stack");
        PreviewDepleted(0);
        foreach (var emptyAtCapture in new[] { true,false })
        {
            var removalState = (host.depletedReviewReplies.Count,host.replies.Count,disk.Data.Count);
            Time.NowDouble += 0.25;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer),"depletion review selects the buyer");
                if (emptyAtCapture) session.ProtectedDiscards.Add("archive.empty");
                else host.AbandonDepletedRemoval(buyer,host.depletedReviews[buyer.Id].Token);
            };
            try
            {
                host.SendDepletedRemoval(buyer,Guid.NewGuid());
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && !host.depletedReviews.ContainsKey(buyer.Id)
                    && session.ProtectedDiscards.SetEquals([item,delisted,"archive.empty"])
                    && removalState == (host.depletedReviewReplies.Count,host.replies.Count,disk.Data.Count),
                    "neither a superseded empty result nor an abandoned removal leaks a stale review");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        var keepLocks = PreviewDepleted(1);
        host.AbandonDepletedRemoval(buyer,keepLocks);
        ConfirmDepleted(keepLocks,null);

        var replacedSet = PreviewDepleted(1);
        session.ProtectedDiscards = new(session.ProtectedDiscards,StringComparer.Ordinal);
        ConfirmDepleted(replacedSet,changedReview);
        var cleanupClock = RealTime.NowDouble;
        try
        {
            foreach (var offset in new[] { -1,10 })
            {
                RealTime.NowDouble = cleanupClock;
                var timedCleanup = PreviewDepleted(1);
                RealTime.NowDouble += offset;
                ConfirmDepleted(timedCleanup,changedReview);
                ConfirmDepleted(timedCleanup,null);
            }
        }
        finally { RealTime.NowDouble = cleanupClock; }
        var supersededCleanup = PreviewDepleted(1);
        var removeEmpty = PreviewDepleted(1);
        ConfirmDepleted(supersededCleanup,null);
        Check(session.ProtectedDiscards.SetEquals([item,delisted,"archive.empty"]),
            "replaced, expired, rolled-back and superseded reviews preserve all locks");
        ConfirmDepleted(removeEmpty,"Protections removed: 1 | Session total: 2/64",(1,2));
        ConfirmDepleted(removeEmpty,null);
        Check(session.ProtectedDiscards.SetEquals([item,delisted]),"confirmed cleanup preserves both held products");
        session.ProtectedDiscards.Add("archive.empty");
        var supersededTotal = PreviewDepleted(1);
        var cleanupRecipients = host.recipients.Count;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer) && session.ProtectedDiscards.SetEquals([item,delisted]),
                "cleanup commits before its owner receives the remaining count");
            session.ProtectedDiscards.Add(pear);
        };
        try
        {
            ConfirmDepleted(supersededTotal,null);
            Check(Rpc.OnNextRecipient == null && host.recipients.Count == cleanupRecipients
                && session.ProtectedDiscards.SetEquals([item,delisted,pear]),
                "a later lock retires the old total without reversing the cleanup");
        }
        finally { Rpc.OnNextRecipient = null; }
        ConfirmDepleted(supersededTotal,null);
        ConfirmDepleted(PreviewDepleted(1),"Protections removed: 1 | Session total: 2/64");
        Check(session.ProtectedDiscards.SetEquals([item,delisted]),"fresh cleanup removes only the new depleted lock");
        session.ProtectedDiscards.UnionWith([pear,"archive.empty"]);
        DepletedPage(1,"archive.empty\n" + pear);
        var retainedLocks = session.ProtectedDiscards;
        Protection(null,$"Protection contre la suppression pour cette session\n1. {delisted} × 1 | Protégé\n2. archive.missing × 0 | Non protégé\n3. {pear} × 0 | Protégé",
            delisted,french:true,pair:"archive.missing",third:pear,readSet:true);
        Check(ReferenceEquals(retainedLocks,session.ProtectedDiscards) && retainedLocks.SetEquals([item,delisted,pear,"archive.empty"]),
            "French quick set distinguishes two empty slots by their actual protection");
        var lockBaseline = new HashSet<string>(retainedLocks,StringComparer.Ordinal);
        try
        {
            FileSystem.Data[settingsPath] = """{"MaxPersonalInventoryLocks":2}""";
            RpConfig.ReloadCommand(console);
            Check(RpConfig.Current.MaxPersonalInventoryLocks == 2 && ReferenceEquals(retainedLocks,session.ProtectedDiscards)
                && retainedLocks.SetEquals([item,delisted,pear,"archive.empty"]),"lowering the limit keeps held and depleted locks");
            PreviewProtection("Protected held stacks: 2 | Protected units: 2 | Depleted locks: 2\nFree slots: 0/2 | Over limit by 2. Existing locks kept. | Room to protect all held stacks: yes");
            ReadCapacity(4,2,2);
            LockPage(1,"archive.empty",delisted,item,pear);
            LockPage(2,"");
            Protection(null,"Protections added: 0 | Session total: 4/2",all:true);
            Protection(false,protectedOff);
            Protection(true,"Limit: 2 | Over limit by 1. Existing locks kept.");
            Protection(false,delisted + " | Discard protection for this session: off.",delisted);
            Protection(false,pear + " | Discard protection for this session: off.",pear);
            PreviewProtection("Protected held stacks: 0 | Protected units: 0 | Depleted locks: 1\nFree slots: 1/2 | Room to protect all held stacks: no");
            Protection(null,"This would exceed the session limit of 2 protections. Nothing changed.",all:true);
            Check(ReferenceEquals(retainedLocks,session.ProtectedDiscards) && retainedLocks.SetEquals(["archive.empty"]),
                "one slot cannot publish half the held set or evict the remaining depleted lock");
            LockPage(1,"archive.empty");
            ReviewHeld(0,1,quick:(null,"",pear));
            ReviewHeld(2,1,quick:(item,delisted,item));
            var priorQuickLimit = ReviewHeld(1,1,quick:(item,pear,item));
            FileSystem.Data[settingsPath] = """{"MaxPersonalInventoryLocks":1}""";
            RpConfig.ReloadCommand(console);
            ConfirmHeld(priorQuickLimit,changedReview);
            ReviewHeld(1,0,quick:(item,"",null));
            Check(retainedLocks.SetEquals(["archive.empty"]),"lowered cap keeps the depleted lock and retires prior approval");
            FileSystem.Data[settingsPath] = """{"MaxPersonalInventoryLocks":2}""";
            RpConfig.ReloadCommand(console);
            var quickFit = ReviewHeld(1,1,quick:(item,pear,item));
            ConfirmHeld(quickFit,"Protections added: 1 | Session total: 2/2");
            ConfirmHeld(quickFit,null);
            Check(session.ProtectedDiscards.SetEquals(["archive.empty",item]),"quick protection adds one exact held ID without expanding to all");
            Protection(false,protectedOff);
            Protection(null,"Protections removed: 1 | Session total: 0/2",depletedOnly:true);
            Protection(null,"Protections added: 2 | Session total: 2/2",all:true);
            Check(session.ProtectedDiscards.SetEquals([item,delisted]),"explicit cleanup restores room for both held stacks");
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        Check(RpConfig.Current.MaxPersonalInventoryLocks == 64,"restore the original personal lock ceiling");
        var tripleBase = session.ProtectedDiscards = new(depleted.Take(62),StringComparer.Ordinal);
        Protection(null,"Choose three distinct items you hold.",pair:delisted,third:pear);
        Check(ReferenceEquals(session.ProtectedDiscards,tripleBase) && tripleBase.SetEquals(depleted.Take(62)),
            "depleted third selection never publishes the first two locks");
        session.ProtectedDiscards = lockBaseline;
        var beforeRestock = PreviewDepleted(2);
        var beforeRangeReply = (host.personalLockPages.Count,host.replies.Count,host.recipients.Count);
        Time.NowDouble++;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer),"depleted picker selects the current buyer");
            Check(host.profiles.TryPurchase(buyer.Id,pear,5,10,Guid.NewGuid()),"replenish the selected zero-count stack");
        };
        try
        {
            host.ShowProtectedStacks(buyer,1,false,(0,0),Guid.NewGuid());
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && beforeRangeReply == (host.personalLockPages.Count,host.replies.Count,host.recipients.Count)
                && ReferenceEquals(session.ProtectedDiscards,lockBaseline),
                "restocking a depleted stack during delivery retires its picker page without removing a lock");
        }
        finally { Rpc.OnNextRecipient = null; }
        LockPage(1,"archive.empty",range:(0,0));
        ConfirmDepleted(beforeRestock,changedReview,(-1,-1));
        Check(lockBaseline.SetEquals([item,delisted,pear,"archive.empty"]),
            "restocking one reviewed product preserves every lock including the other depleted ID");
        session.ProtectedDiscards = tripleBase;
        Protection(null,"This would exceed the session limit of 64 protections. No changes made.",pair:delisted,third:pear);
        Check(ReferenceEquals(session.ProtectedDiscards,tripleBase) && tripleBase.SetEquals(depleted.Take(62)),
            "two free slots cannot partially protect three live stacks");
        tripleBase.Remove(depleted[0]);
        Protection(null,"Protections ajoutées : 3 | Déjà protégés : 0",french:true,pair:delisted,third:pear);
        Check(session.ProtectedDiscards.Count == 64 && session.ProtectedDiscards.SetEquals(tripleBase.Concat([item,delisted,pear])),
            "exact capacity accepts all three including the delisted stack");
        session.ProtectedDiscards = lockBaseline;
        Check(lockBaseline.SetEquals([item,delisted,pear,"archive.empty"]),"restore the independent pre-limit lock baseline");
        Protection(null,pear + " | Quantité non nulle. Protection inchangée.",pear,french:true,single:true);
        Check(session.ProtectedDiscards.Contains(pear),"replenished stack retains its original protection");
        DepletedPage(1,"archive.empty");
        Protection(null,"archive.empty | Discard protection removed.","archive.empty",single:true);
        Protection(null,"archive.empty | No discard protection to remove.","archive.empty",single:true);
        Protection(null,"archive.empty | Aucune protection à retirer.","archive.empty",french:true,single:true);
        Check(session.ProtectedDiscards.SetEquals([item,delisted,pear]),"repeated single removal leaves all positive locks intact");
        Reclaim(1,"No unprotected stacks fit one discard.");
        Protection(false,pear + " | Discard protection for this session: off.",pear);
        Check(session.ProtectedDiscards.SetEquals([item,delisted]),"ordinary explicit removal still permits held items");
        Reclaim(1,pear + " × 1");
        var oldLowReview = ReviewHeld(1,62,maximum:1);
        Check(host.profiles.TryPurchase(buyer.Id,"archive.z",1,10,Guid.NewGuid()),"add one low stack after review");
        ConfirmHeld(oldLowReview,changedReview);
        void PageQuantities((int A,int B,int C,int D)? expected,string first,string second = "",string third = "",string fourth = "",Connection caller = null)
        {
            caller ??= buyer;
            var nonce = Guid.NewGuid();
            var offset = host.heldPageCounts.Count;
            var profile = host.Accounts.Get(buyer.Id);
            var prior = (host.replies.Count,host.recipients.Count,host.pageProtections.Count);
            var rows = disk.Data.ToArray();
            var active = host.sessions[buyer.Id];
            var locks = active.ProtectedDiscards.ToArray();
            Time.NowDouble++;
            host.SendHeldPageQuantities(caller,first,second,third,fourth,Guid.Empty);
            host.SendHeldPageQuantities(caller,first,second,third,fourth,nonce);
            host.SendHeldPageQuantities(caller,first,second,third,fourth,Guid.NewGuid());
            Check((expected is { } q ? host.heldPageCounts.Skip(offset).Single() == (buyer,buyer.Id,nonce,q.A,q.B,q.C,q.D)
                    : host.heldPageCounts.Count == offset) && Rpc.Recipient == null
                && prior == (host.replies.Count,host.recipients.Count,host.pageProtections.Count)
                && ReferenceEquals(profile,host.Accounts.Get(buyer.Id)) && disk.Data.SequenceEqual(rows)
                && active.ProtectedDiscards.SetEquals(locks),"private held quantities preserve slot order, locks and storage");
        }
        void ProtectPage(int added,string first,string second = "",string third = "",string fourth = "",
            (int A,int B,int C,int D)? reviewed = null)
        {
            var original = host.Accounts.Get(buyer.Id);
            var savedRows = disk.Data.ToArray();
            var active = host.sessions[buyer.Id];
            var locks = active.ProtectedDiscards;
            var before = locks.ToArray();
            var nonce = Guid.NewGuid();
            var offset = host.pageProtections.Count;
            Time.NowDouble++;
            if (reviewed is { } q) host.ProtectReviewedHeldPage(buyer,first,second,third,fourth,q.A,q.B,q.C,q.D,false,nonce);
            else host.ProtectDisplayedPage(buyer,first,second,third,fourth,false,nonce);
            Check(host.pageProtections.Skip(offset).Single() == (buyer,buyer.Id,nonce,added)
                && Rpc.Recipient == null && ReferenceEquals(original,host.Accounts.Get(buyer.Id))
                && disk.Data.SequenceEqual(savedRows) && locks.SetEquals(before)
                && (added > 0 ? active.ProtectedDiscards.SetEquals(before.Concat(new[] {first,second,third,fourth}.Where(id => id != "")))
                    : ReferenceEquals(locks,active.ProtectedDiscards)),
                "displayed page protects only the exact held IDs or leaves every prior lock intact");
        }
        var priorPageLocks = session.ProtectedDiscards;
        try
        {
            session.ProtectedDiscards = new(depleted.Take(61),StringComparer.Ordinal);
            ProtectPage(-1,item,delisted,pear,"archive.z");
            ProtectPage(-1,item,delisted,item);
            ProtectPage(-1,item,"",pear);
            ProtectPage(-1,item,"archive.missing");
            ProtectPage(-1,"");
            session.ProtectedDiscards.Remove(depleted[0]);
            ProtectPage(4,item,delisted,pear,"archive.z");
            ProtectPage(0,item,delisted,pear,"archive.z");
            ProtectPage(0,delisted,item);
            ProtectPage(0,item,delisted,pear,"archive.z",(1,1,1,1));
            ProtectPage(-1,item,delisted,reviewed:(1,1,1,0));
        }
        finally { session.ProtectedDiscards = priorPageLocks; }
        foreach (var retiringUnlock in new[] { false,true })
        {
            Rpc.OnNextRecipient = viewer =>
            {
                var stagedReview = host.heldProtectionReviews[buyer.Id];
                Check(ReferenceEquals(viewer,buyer) && stagedReview.Token != Guid.Empty,"preview is staged for its requester");
                if (retiringUnlock) host.AbandonTaggedUnlock(buyer,stagedReview.Token);
                else host.AbandonHeldProtection(buyer,stagedReview.Token);
            };
            try
            {
                if (retiringUnlock) ReviewUnlock(null,-1,maximum:1);
                else ReviewHeld(-1,0,maximum:1);
                Check(Rpc.OnNextRecipient == null && !host.heldProtectionReviews.ContainsKey(buyer.Id)
                    && priorPageLocks.SetEquals([item,delisted]),"an abandoned preview cannot deliver its token or change locks");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        var staleLowUnlock = ReviewUnlock(null,2,maximum:1);
        Check(host.profiles.TryPurchase(buyer.Id,"archive.b",1,10,Guid.NewGuid()),"fifth one-unit holding splits a tie across pages");
        StackChoices(buyer,1,"archive.b",delisted,"archive.z",item,smallest:true);
        StackChoices(buyer,2,pear,smallest:true);
        ConfirmHeld(staleLowUnlock,changedReview,unlock:true);
        PageQuantities((1,1,1,1),item,delisted,pear,"archive.b");
        var stalePair = ReviewHeld(2,62,pair:(pear,"archive.b"));
        Check(host.profiles.TryPurchase(buyer.Id,"archive.b",1,10,Guid.NewGuid()),"restock second reviewed pair member");
        ConfirmHeld(stalePair,changedReview,result:(-1,-1));
        Check(session.ProtectedDiscards.SetEquals([item,delisted]),"restock refuses the whole pair without adding its first member");
        ProtectPage(-1,item,delisted,pear,"archive.b",(1,1,1,1));
        ProtectPage(-1,item,delisted,pear,"archive.b",(1,1,2,1));
        ProtectPage(-1,pear,"archive.missing",reviewed:(1,1,0,0));
        PageQuantities((1,1,1,2),item,delisted,pear,"archive.b");
        try
        {
            ProtectPage(2,item,delisted,pear,"archive.b",(1,1,1,2));
            ProtectPage(0,item,delisted,pear,"archive.b",(1,1,1,2));
        }
        finally { session.ProtectedDiscards = priorPageLocks; }
        Check(host.profiles.TryPurchase(buyer.Id,"archive.a",1,10,Guid.NewGuid()),"seed unlocked member of a mixed pair");
        var changedUnlocked = ReviewUnlock(null,1,pair:(item,"archive.a"));
        Check(host.profiles.TryPurchase(buyer.Id,"archive.a",1,10,Guid.NewGuid()),"restock the unlocked member only");
        ConfirmHeld(changedUnlocked,changedReview,unlock:true,result:(-1,-1));
        Check(session.ProtectedDiscards.SetEquals([item,delisted]),"changed unlocked member preserves the selected and unrelated lock");
        foreach (var (product,quantity) in new[] { ("archive.c",7), ("archive.d",7) })
            for (var n = 0; n < quantity; n++)
                Check(host.profiles.TryPurchase(buyer.Id,product,1,10,Guid.NewGuid()),"seed one-discard quantity boundary");
        var beforeLow = session.ProtectedDiscards;
        var beforeThreshold = (host.heldReviews.Count,host.replies.Count,disk.Data.Count);
        Time.NowDouble++;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer) && !host.heldProtectionReviews.ContainsKey(buyer.Id)
                && host.profiles.TryPurchase(buyer.Id,"archive.c",1,10,Guid.NewGuid()),
                "restock from seven to eight while the empty high review has no token");
        };
        try
        {
            host.SendHeldProtectionReview(buyer,Guid.NewGuid(),minimumQuantity:8);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && beforeThreshold == (host.heldReviews.Count,host.replies.Count,disk.Data.Count-1)
                && host.Accounts.Get(buyer.Id).Inventory["archive.c"] == 8 && beforeLow.SetEquals([item,delisted]),
                "only the threshold-crossing purchase commits and no stale zero review escapes");
        }
        finally { Rpc.OnNextRecipient = null; }
        ReviewHeld(-1,0,minimum:0);
        ReviewHeld(-1,0,minimum:10000);
        ReviewHeld(-1,0,maximum:8,minimum:8);
        ReviewHeld(0,62,minimum:9999);
        var staleHigh = ReviewHeld(1,62,minimum:8);
        Check(host.profiles.TryPurchase(buyer.Id,"archive.d",1,10,Guid.NewGuid()),"second stack enters the reviewed minimum");
        ConfirmHeld(staleHigh,changedReview,result:(-1,-1));
        var changedHigh = ReviewHeld(2,62,minimum:8);
        Check(host.profiles.TryPurchase(buyer.Id,"archive.d",1,10,Guid.NewGuid()),"quantity changes above the reviewed minimum");
        ConfirmHeld(changedHigh,changedReview);
        ReviewHeld(6,62,minimum:1);
        foreach (var batch in new[] { true,false })
        {
            var reviewed = batch ? ReviewHeld(1,62,pair:(item,"archive.d")) : Guid.Empty;
            var replacement = new Session { Owner = buyer };
            var receiptCountsBeforeSwap = (host.pageProtections.Count,host.protectionBatches.Count,disk.Data.Count);
            var feedback = host.replies.Count;
            Time.NowDouble++;
            Rpc.OnNextRecipient = _ => Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer) && host.replies.Count == feedback+1,
                    "protection receipt follows exactly one current private reply");
                host.sessions[buyer.Id] = replacement;
            };
            try
            {
                if (batch) host.ConfirmProtectionBatch(buyer,reviewed,false,false,Guid.NewGuid());
                else host.ProtectDisplayedPage(buyer,item,"archive.d","","",false,Guid.NewGuid());
                Check(ReferenceEquals(host.sessions[buyer.Id],replacement) && replacement.ProtectedDiscards == null
                    && session.ProtectedDiscards.SetEquals([item,delisted,"archive.d"])
                    && receiptCountsBeforeSwap == (host.pageProtections.Count,host.protectionBatches.Count,disk.Data.Count)
                    && Rpc.Recipient == null && host.replies.Count == feedback+1,
                    "committed protection remains with the original admission without a stale typed receipt");
            }
            finally { Rpc.OnNextRecipient = null; host.sessions[buyer.Id] = session; }
            var committedLocks = session.ProtectedDiscards;
            if (batch) ConfirmHeld(reviewed,null,result:(-1,-1));
            else ProtectPage(0,item,"archive.d");
            Check(ReferenceEquals(committedLocks,session.ProtectedDiscards),"no second protection mutation on replay");
            session.ProtectedDiscards = beforeLow;
        }
        var exactPartial = ReviewHeld(1,62,pair:(item,"archive.d"));
        ConfirmHeld(exactPartial,"Protections added: 1 | Session total: 3/64",result:(1,3));
        Check(session.ProtectedDiscards.SetEquals([item,delisted,"archive.d"]),
            "already protected pair member costs no slot and unrelated lock survives");
        session.ProtectedDiscards = beforeLow;
        var highToken = ReviewHeld(2,62,minimum:8);
        ConfirmHeld(highToken,"Protections added: 2 | Session total: 4/64");
        Check(session.ProtectedDiscards.SetEquals([item,delisted,"archive.c","archive.d"]),
            "exact minimum and higher stacks join the prior locks without protecting smaller quantities");
        session.ProtectedDiscards = beforeLow;
        ReviewHeld(-1,0,maximum:0);
        ReviewHeld(-1,0,maximum:10000);
        ReviewHeld(6,62,maximum:9999);
        ReviewHeld(2,62,maximum:1);
        var lowToken = ReviewHeld(4,62,maximum:2);
        ConfirmHeld(lowToken,"Protections added: 4 | Session total: 6/64");
        Check(session.ProtectedDiscards.SetEquals([item,delisted,pear,"archive.z","archive.a","archive.b"]),
            "inclusive low stock keeps both ties and previous locks without protecting larger stacks");
        var retainedLow = depleted.Take(56).Concat(["archive.c","archive.d"]).ToArray();
        session.ProtectedDiscards.UnionWith(retainedLow);
        Check(session.ProtectedDiscards.Count == 64,"low-stock removal starts with no free protection slots");
        ReviewUnlock(null,-1,maximum:0);
        ReviewUnlock(null,-1,maximum:10000);
        ReviewUnlock(null,8,maximum:9999);
        ReviewUnlock(null,4,maximum:1);
        var releaseLow = ReviewUnlock(null,6,maximum:2);
        ConfirmHeld(releaseLow,"Protections removed: 6 | Session total: 58/64",unlock:true);
        ConfirmHeld(releaseLow,null,unlock:true);
        Check(session.ProtectedDiscards.SetEquals(retainedLow),"low-stock removal preserves depleted locks and both higher quantities");
        CheckDiscardRead(() => host.ShowProtectedStacks(buyer,1,false,(8,9)),"archive.c × 8\narchive.d × 9");
        ReviewUnlock(null,0,minimum:10);
        var highLocks = session.ProtectedDiscards;
        Check(highLocks.Remove("archive.d"),"only the eight-unit high stack remains locked");
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,buyer) && highLocks.Add("archive.d"),
                "the nine-unit stack enters the inclusive unlock range during delivery");
        };
        try
        {
            ReviewUnlock(null,-1,minimum:9);
            Check(Rpc.OnNextRecipient == null && highLocks.SetEquals(retainedLow)
                && !host.heldProtectionReviews.ContainsKey(buyer.Id),
                "a retired empty review cannot return zero or stage a token after a matching lock appears");
        }
        finally { Rpc.OnNextRecipient = null; }
        ReviewUnlock(null,1,minimum:9);
        var obsoleteHigh = ReviewUnlock(null,2,minimum:8);
        Check(session.ProtectedDiscards.SetEquals(retainedLow),"review alone preserves both high stacks and all depleted locks");
        session.ProtectedDiscards.Remove("archive.d");
        ConfirmHeld(obsoleteHigh,changedReview,unlock:true);
        Check(session.ProtectedDiscards.SetEquals(retainedLow.Except(["archive.d"])),
            "a removed high lock retires the entire preview without touching the boundary stack");
        session.ProtectedDiscards.Add("archive.d");
        var releaseHigh = ReviewUnlock(null,2,minimum:8);
        ConfirmHeld(releaseHigh,"Protections removed: 2 | Session total: 56/64",unlock:true);
        Check(session.ProtectedDiscards.SetEquals(depleted.Take(56)),"fresh high unlock preserves all depleted locks");
        session.ProtectedDiscards = beforeLow;
        Reclaim(1,"archive.z × 1\n" + pear + " × 1\narchive.a × 2");
        Reclaim(2,"archive.b × 2\narchive.c × 8",true);
        Reclaim(3,"No stacks on this page.");
        {
            var reclaimProfile = host.Accounts.Get(buyer.Id);
            var reclaimRows = disk.Data.ToArray();
            var reclaimHeld = reclaimProfile.Inventory.ToArray();
            var reclaimQueue = host.inventoryDiscards.ToArray();
            var reclaimOutput = (host.replies.Count,host.recipients.Count,host.reclaimableChoices.Count);
            Time.NowDouble += 0.25;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,buyer) && beforeLow.Add("archive.a"),
                    "an earlier eligible stack becomes protected during private text delivery");
            };
            try
            {
                host.ShowReclaimableStacks(buyer,2,true);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && reclaimOutput == (host.replies.Count,host.recipients.Count,host.reclaimableChoices.Count)
                    && ReferenceEquals(beforeLow,session.ProtectedDiscards) && beforeLow.SetEquals([item,delisted,"archive.a"])
                    && reclaimProfile.Inventory.SequenceEqual(reclaimHeld) && host.inventoryDiscards.SequenceEqual(reclaimQueue)
                    && disk.Data.SequenceEqual(reclaimRows),"superseded reclaim text stays silent without a discard");
                Reclaim(2,"archive.c × 8",true);
            }
            finally { Rpc.OnNextRecipient = null; beforeLow.Remove("archive.a"); }
        }
        ReclaimChoices(1,"archive.z",pear,"archive.a","archive.b");
        StackChoices(buyer,1,"archive.d","archive.c","archive.a","archive.b");
        StackChoices(buyer,2,delisted,"archive.z",item,pear);
        StackChoices(buyer,3,"");
        var unadmittedBuyer = new Connection { Id = buyer.Id, SteamId = buyer.SteamId };
        StackChoices(unadmittedBuyer,1,null);
        StackChoices(buyer,1,delisted,"archive.z",item,pear,smallest:true);
        StackChoices(buyer,2,"archive.a","archive.b","archive.c","archive.d",smallest:true);
        StackChoices(buyer,3,"",smallest:true);
        StackChoices(buyer,0,null,smallest:true);
        StackChoices(unadmittedBuyer,1,null,smallest:true);
        StackChoices(unadmittedBuyer,1,null,unlocked:true);
        StackChoices(buyer,1,"archive.d","archive.c","archive.a","archive.b",unlocked:true);
        foreach (var reclaimOnly in new[] { false,true })
        {
            Rpc.OnNextRecipient = _ => beforeLow.Add("archive.b");
            try
            {
                if (reclaimOnly) ReclaimChoices(2,null);
                else StackChoices(buyer,2,null,unlocked:true);
                Check(Rpc.OnNextRecipient == null && beforeLow.Contains("archive.b"),
                    "locking a skipped holding retires the old filtered second page");
                if (reclaimOnly) ReclaimChoices(2,"");
                else StackChoices(buyer,2,pear,unlocked:true);
                StackChoices(buyer,1,"archive.d","archive.c","archive.a","archive.b");
            }
            finally { Rpc.OnNextRecipient = null; beforeLow.Remove("archive.b"); }
        }
        StackChoices(buyer,2,"archive.z",pear,unlocked:true);
        ReclaimChoices(2,"archive.c");
        try
        {
            FileSystem.Data[settingsPath] = """{"NonDiscardableProducts":["archive.z"]}""";
            RpConfig.ReloadCommand(console);
            // Inspection excludes personal locks only. Server protection and the discard cap still apply to reclaim.
            StackChoices(buyer,2,"archive.z",pear,unlocked:true);
            Check(ReferenceEquals(beforeLow,session.ProtectedDiscards) && beforeLow.SetEquals([item,delisted]),
                "inspection leaves both personal locks untouched");
            ReclaimChoices(1,pear,"archive.a","archive.b","archive.c");
            ReclaimChoices(2,"");
            FileSystem.Data[settingsPath] = """{"MaxDiscardUnitsPerAction":2,"NonDiscardableProducts":["archive.z"]}""";
            RpConfig.ReloadCommand(console);
            ReclaimChoices(1,pear,"archive.a","archive.b");
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        Reclaim(0,"Page invalide.",true);
        var reboundBuyer = new Connection { Id = buyer.Id, SteamId = buyer.SteamId };
        Connection.All.Remove(buyer);
        Connection.All.Add(reboundBuyer);
        try
        {
            Reclaim(1,null);
            Reclaim(1,null,caller:reboundBuyer);
        }
        finally
        {
            Connection.All.Remove(reboundBuyer);
            Connection.All.Add(buyer);
        }
        Reclaim(2,"archive.b × 2\narchive.c × 8");

        var countsRows = disk.Data.ToArray();
        var countsProfile = host.Accounts.Get(buyer.Id);
        var countsRequest = Guid.NewGuid();
        var countsMessages = host.replies.Count;
        Time.NowDouble++;
        host.SendQuickCounts(buyer,"archive.c","archive.empty","archive.b",countsRequest);
        host.SendQuickCounts(buyer,"archive.b","archive.empty","archive.c",Guid.NewGuid());
        Check(host.quickCountReplies.Single() == (buyer,buyer.Id,countsRequest,8,0,2) && Rpc.Recipient == null,
            "one private ordered snapshot distinguishes genuinely absent stock and throttles a second read");
        Time.NowDouble++;
        host.SendQuickCounts(buyer,"archive.b","archive.empty","archive.b",Guid.NewGuid());
        try
        {
            FileSystem.Data[settingsPath] = """{"Modules":{"Inventory":false}}""";
            RpConfig.ReloadCommand(console);
            Time.NowDouble++;
            host.SendQuickCounts(buyer,"archive.c","archive.empty","archive.b",Guid.NewGuid());
            PageMasks(null,"archive.c");
            PageQuantities(null,"archive.c");
            Check(!RpConfig.Current.Enabled("Inventory") && host.quickCountReplies.Count == 1
                && host.replies.Count == countsMessages && Rpc.Recipient == null
                && ReferenceEquals(countsProfile,host.Accounts.Get(buyer.Id)) && disk.Data.SequenceEqual(countsRows),
                "duplicate IDs and unavailable inventory cannot publish false zero counts or alter the profile");
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }

        var partialRequest = Guid.NewGuid();
        var partialStart = host.Accounts.Get(buyer.Id);
        var partialCount = disk.Data.Count;
        host.discardResults.Clear();
        host.discardProgress.Clear();
        host.discardDisabled.Clear();
        Time.NowDouble++;
        host.DiscardInventory(buyer,"archive.c",2,partialRequest.ToString("N"),8);
        RealTime.NowDouble += 5;
        host.AdvanceInventoryDiscard();
        var partialProfile = host.Accounts.Get(buyer.Id);
        var partialRows = disk.Data.ToArray();
        Rules("enabled","Protected stacks are excluded.");
        Rules("activée","Les piles protégées sont exclues.",true);
        Check(host.discardProgress.Single() == (buyer,buyer.Id,partialRequest,"archive.c",1)
            && host.discardResults.Count == 0 && host.discardDisabled.Count == 0 && host.inventoryDiscards.Count == 1
            && partialRows.Length == partialCount + 1 && partialProfile.Sequence == partialStart.Sequence + 1
            && partialProfile.Inventory["archive.c"] == 7 && partialProfile.Balance == partialStart.Balance,
            "one of two units durably removed before the switch changes");
        try
        {
            var beforeDisable = RpConfig.Current.DiscardContinuity;
            FileSystem.Data[settingsPath] = """{"MaxDiscardUnitsPerAction":1,"Modules":{"InventoryDiscard":false}}""";
            RpConfig.ReloadCommand(console);
            Check(!ReferenceEquals(beforeDisable,RpConfig.Current.DiscardContinuity),"disable breaks pending continuity despite a lower cap");
            host.AdvanceInventoryDiscard();
            host.AdvanceInventoryDiscard();
            Check(host.inventoryDiscards.Count == 0 && disk.Data.SequenceEqual(partialRows)
                && host.discardResults.Single() == (buyer,buyer.Id,partialRequest,"archive.c",1,7)
                && host.discardDisabled.Single() == (buyer,buyer.Id,partialRequest,"archive.c",1,7) && Rpc.Recipient == null,
                "disable reports only the committed prefix and one private notice");
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        Time.NowDouble++;
        host.DiscardInventory(buyer,"archive.c",2,partialRequest.ToString("N"),7);
        Check(host.inventoryDiscards.Count == 1,"fresh count reaches the durable receipt check after restoration");
        host.AdvanceInventoryDiscard();
        var partialSaved = disk.Load(account);
        Check(host.inventoryDiscards.Count == 0 && host.discardResults.Count == 2
            && host.discardResults.Last() == (buyer,buyer.Id,partialRequest,"archive.c",0,7)
            && host.discardDisabled.Count == 1 && host.discardProgress.Count == 1 && Rpc.Recipient == null
            && disk.Data.SequenceEqual(partialRows) && partialSaved.Sequence == partialProfile.Sequence
            && partialSaved.Receipt == partialProfile.Receipt && partialSaved.Inventory["archive.c"] == 7
            && partialSaved.Balance == partialStart.Balance && host.Accounts.Get(buyer.Id).Inventory["archive.c"] == 7,
            "replaying the interrupted request after restoration cannot spend another unit");

        var newlyProtected = Guid.NewGuid();
        host.discardResults.Clear();
        host.serverProtectedResults.Clear();
        host.discardDisabled.Clear();
        Time.NowDouble++;
        host.DiscardInventory(buyer,"archive.c",2,newlyProtected.ToString("N"),7);
        host.AdvanceInventoryDiscard();
        var prefixRows = disk.Data.ToArray();
        Check(host.inventoryDiscards.Count == 1 && prefixRows.Length == partialRows.Length + 1
            && disk.Load(account).Inventory["archive.c"] == 6,"one unit committed before operator protection");
        try
        {
            var beforeProtection = RpConfig.Current.DiscardContinuity;
            FileSystem.Data[settingsPath] = """{"MaxDiscardUnitsPerAction":1,"NonDiscardableProducts":["archive.c"]}""";
            RpConfig.ReloadCommand(console);
            Check(!ReferenceEquals(beforeProtection,RpConfig.Current.DiscardContinuity),"new server protection breaks pending continuity");
            host.AdvanceInventoryDiscard();
            Check(host.inventoryDiscards.Count == 0 && host.serverProtectedResults.Single() == (buyer,buyer.Id,newlyProtected,"archive.c",1,6)
                && host.discardResults.Single() == host.serverProtectedResults.Single() && host.discardDisabled.Count == 0
                && Rpc.Recipient == null && disk.Data.SequenceEqual(prefixRows),"new protection retires the suffix with one private prefix receipt");
        }
        finally
        {
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        host.AdvanceInventoryDiscard();
        Check(disk.Data.SequenceEqual(prefixRows) && host.discardResults.Count == 1,"lifting protection cannot resume the retired job");

        var staleAdmission = host.sessions[buyer.Id];
        try
        {
            FileSystem.Data[settingsPath] = "{}";
            Check(RpConfig.SelectMap("drn.discard") && RpConfig.Current.MaxDiscardUnitsPerAction == 8,
                "turnover starts with default settings on the same discard map");
            var baseline = RpConfig.Current;
            var priorReceipt = host.discardResults.Single();
            Time.NowDouble++;
            host.DiscardInventory(buyer,"archive.c",2,Guid.NewGuid().ToString("N"),6);
            Check(host.inventoryDiscards.Count == 1 && ReferenceEquals(host.inventoryDiscards.Peek().Admission,staleAdmission),
                "fresh admission queued before turnover");
            FileSystem.Data[settingsPath] = """{"MaxDiscardUnitsPerAction":1}""";
            RpConfig.ReloadCommand(console);
            Check(RpConfig.Current.MaxDiscardUnitsPerAction == 1 && !ReferenceEquals(baseline,RpConfig.Current)
                && baseline.DiscardContinuity != null && ReferenceEquals(baseline.DiscardContinuity,RpConfig.Current.DiscardContinuity),
                "cap alone preserves the policy token");
            host.sessions[buyer.Id] = new Session { Owner = buyer };
            Check(host.ProfileReady(buyer),"replacement admission is valid for the same connected owner");
            host.AdvanceInventoryDiscard();
            Check(host.inventoryDiscards.Count == 0 && disk.Data.SequenceEqual(prefixRows) && host.discardResults.Single() == priorReceipt,
                "policy continuity cannot authorize an old discard on the next admission");
            host.sessions[buyer.Id] = staleAdmission;
            FileSystem.Data[settingsPath] = "{}";
            RpConfig.ReloadCommand(console);
            void RetireDiscardReply(string phase)
            {
                var nextDiscardAdmission = new Session { Owner = buyer };
                var deliveries = (host.discardProgress.Count,host.discardResults.Count,host.discardDisabled.Count,
                    host.serverProtectedResults.Count,host.replies.Count);
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,buyer),"discard delivery selects original owner " + phase);
                    host.sessions[buyer.Id] = nextDiscardAdmission;
                };
                try
                {
                    host.AdvanceInventoryDiscard();
                    Check(ReferenceEquals(host.sessions[buyer.Id],nextDiscardAdmission) && Rpc.Recipient == null
                        && deliveries == (host.discardProgress.Count,host.discardResults.Count,host.discardDisabled.Count,
                            host.serverProtectedResults.Count,host.replies.Count),
                        "replacement admission receives no stale discard " + phase);
                }
                finally { Rpc.OnNextRecipient = null; host.sessions[buyer.Id] = staleAdmission; }
            }
            Time.NowDouble++;
            host.DiscardInventory(buyer,"archive.c",2,Guid.NewGuid().ToString("N"),6);
            var committedJob = host.inventoryDiscards.Single();
            RealTime.NowDouble += 5;
            RetireDiscardReply("progress");
            Check(ReferenceEquals(host.inventoryDiscards.Single(),committedJob) && committedJob.Removed == 1
                && disk.Data.Count == prefixRows.Length+1 && disk.Load(account).Inventory["archive.c"] == 5,
                "suppressed progress preserves exactly the committed prefix and pending job");
            RetireDiscardReply("completion");
            host.AdvanceInventoryDiscard();
            Check(host.inventoryDiscards.Count == 0 && disk.Data.Count == prefixRows.Length+2
                && disk.Load(account).Inventory["archive.c"] == 4,"lost completion never requeues or repeats a debit");
            Time.NowDouble++;
            host.DiscardInventory(buyer,"archive.c",2,Guid.NewGuid().ToString("N"),4);
            host.AdvanceInventoryDiscard();
            FileSystem.Data[settingsPath] = """{"Modules":{"InventoryDiscard":false}}""";
            RpConfig.ReloadCommand(console);
            RetireDiscardReply("disabled stop");
            host.AdvanceInventoryDiscard();
            Check(host.inventoryDiscards.Count == 0 && disk.Data.Count == prefixRows.Length+3
                && disk.Load(account).Inventory["archive.c"] == 3,"a suppressed stop still ends the job after one debit");
        }
        finally
        {
            host.sessions[buyer.Id] = staleAdmission;
            if (hadSettings) FileSystem.Data[settingsPath] = priorSettings;
            else FileSystem.Data.Remove(settingsPath);
            RpConfig.ReloadCommand(console);
        }
        var stacks = Enumerable.Range(1,64).ToDictionary(i => $"archive.stack{i}",_ => 1);
        stacks["archive.zero"] = 0;
        stacks["invalid item"] = 1;
        var projected = ProjectHeldProtections(host.Accounts.Get(buyer.Id) with { Inventory = stacks },null);
        Check(projected?.Count == 64 && !projected.Contains("archive.zero") && !projected.Contains("invalid item"),
            "exactly 64 positive valid stacks fit independently of malformed and zero rows");
        stacks["archive.stack65"] = 1;
        Check(ProjectHeldProtections(host.Accounts.Get(buyer.Id) with { Inventory = stacks },projected) == null
            && projected.Count == 64 && !projected.Contains("archive.stack65"),
            "a 65th held stack refuses the entire projection without changing the prior set");
        Connection.All.Clear();
        Time.NowDouble = clock;
        RealTime.NowDouble = real;
    }
}

namespace DarkRPNext
{
    // Copy of the enum in Modules/Commerce/Shared/GameManager.InventoryDiscard.cs (Server 83d30ccf), which Civic does not compile.
    // Values are sent; keep them equal to the real ones.
    public enum DrnDiscardRefusal { None = 0, Disabled = 1, Protected = 2, Locked = 3, NotOwned = 4, AmountChanged = 5, OverLimit = 6, Unavailable = 7 }
}
