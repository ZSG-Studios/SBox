using DarkRPNext.Client;
using DarkRPNext.Api;
using Sandbox.UI;

public enum SyncFlags { FromHost }
public sealed class SyncAttribute(SyncFlags flags) : Attribute { public SyncFlags Flags => flags; }
public readonly record struct Color(float R,float G,float B)
{
    public static Color Black => default;
    public static Color White => new(1,1,1);
    // Like s&box: a string converts implicitly by parsing, and an unparseable one (including null) comes back magenta.
    public static implicit operator Color(string text) => text switch { "white" => White, "black" => Black, _ => new(1,0,1) };
}
namespace Sandbox.UI
{
    public enum DisplayMode { None, Flex }
    public partial class Panel
    {
        public bool Disabled { get; set; }
        // Unstyled controls participate in layout unless explicitly hidden.
        internal static Func<Panel> HiddenByLayout { get; set; }
        private DisplayMode display = DisplayMode.Flex;
        public DisplayMode Display
        {
            get => ReferenceEquals(this,HiddenByLayout?.Invoke()) ? DisplayMode.None : display;
            set => display = value;
        }
        public Color FontColor { get; set; }
        public Color BackgroundColor { get; set; }
    }
}
public partial class Component
{
    protected virtual void OnDisabled() { }
    internal void UpdateAppearance() => OnUpdate();
    internal void DisableAppearance() => OnDisabled();
}
public sealed partial class PlayerData : Component
{
    internal bool Active => !GameObject.IsDestroyed;
    internal static PlayerData RosterEntry { get; set; }
    internal static PlayerData For(Connection owner) => RosterEntry?.Network.Owner == owner ? RosterEntry : null;
}
public sealed partial class Player
{
    internal PlayerData PlayerData { get; init; }
    internal List<int> SubmittedTints { get; } = [];
    internal int VisibleTint { get; } // nothing previews a tint since the editor left (890c721)
    internal bool Tintable { get; set; } = true;
    internal bool HasTintableClothing() => Tintable;
    // Simulate replacing the rendered wardrobe while keeping the same pawn and session.
    private object wardrobe = new();
    internal void ReplaceWardrobe() => wardrobe = new();
    internal Func<bool> CaptureTintWardrobe()
    {
        var saved = wardrobe;
        return () => Tintable && ReferenceEquals(saved,wardrobe);
    }
    internal readonly List<bool> SubmittedLanguages = [];
    internal readonly List<int> ReviewedWorn = [];
    internal Guid AppearanceToken { get; private set; }
    internal void RequestReviewedAppearance(int preset,int expectedWorn,bool french,Guid request)
    {
        if (GameManager.Current?.BeginReviewedAppearance(this,request) != true) return;
        AppearanceToken = request;
        RequestReviewedAppearance(preset,expectedWorn,french);
    }
    internal void RequestReviewedAppearance(int preset,int expectedWorn,bool french)
    {
        ReviewedWorn.Add(expectedWorn);
        RequestAppearanceLocalized(preset,french);
    }
    internal void RequestAppearanceLocalized(int preset,bool french)
    {
        SubmittedLanguages.Add(french);
        SubmittedTints.Add(preset);
    }
    internal void RequestAppearance(int tint) => SubmittedTints.Add(tint);
}

public sealed partial class GameManager
{
    internal void DeliverAppearance(Guid recipient,Guid request,bool accepted) =>
        ReceiveReviewedAppearanceResult(recipient,request,accepted);
    internal Guid SavedLooksToken => savedJobLooksRequest;
    internal void DeliverSavedLooks(Guid recipient,Guid nonce,int slot,bool allowed,int wait) =>
        ReceiveSavedJobLooks(recipient,nonce,slot,allowed,wait);
    internal Guid JobLookToken => jobLookRequest;
    internal void DeliverJobLook(Guid recipient,Guid token,bool matches,bool permitted,int wait) =>
        ReceiveJobLookReadiness(recipient,token,matches,permitted,wait);
    internal Guid PaletteStatusToken => tintPaletteStatusRequest;
    internal void DeliverPaletteStatus(Guid recipient,Guid request,int mask,int wait) =>
        ReceiveTintPaletteStatus(recipient,request,mask,wait);
    internal Guid OptionsToken => tintOptionsRequest;
    internal void DeliverTintOptions(Guid recipient,Guid request,int mask) => ReceiveTintOptions(recipient,request,mask);
    internal Guid TintToken => tintReadinessRequest;
    internal Guid PairToken => tintPairRequest;
    internal void DeliverPair(Guid recipient,Guid token,int first,int second,int mask,int wait) =>
        ReceiveTintPairReadiness(recipient,token,first,second,mask,wait);
    internal void DeliverReadiness(Guid recipient,Guid token,int preset,bool allowed,int wait) =>
        ReceiveTintReadiness(recipient,token,preset,allowed,wait);
    internal void ChangeRole(Guid recipient) => ReceiveJobRevision(recipient);
    internal readonly List<(string,int,bool)> UniformApplications = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestCurrentUniformApply(string job,int tint,bool french,bool capture = true) =>
        UniformApplications.Add((job,tint,french));
    internal void DeliverWornCard(Guid nonce,int worn,string job = "drn.citizen") =>
        ReceiveCharacterSnapshot(Connection.Local.Id,nonce,"",job,worn);
    internal readonly List<(string Job,int Choice,int Worn,bool French,Guid Request)> UniformResultsRequested = [];
    internal Action<Guid> DuringUniformSend { get; set; }
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestReviewedUniformResult(string job,int tint,int worn,bool french,Guid request,bool capture = true)
    {
        UniformResultsRequested.Add((job,tint,worn,french,request));
        DuringUniformSend?.Invoke(request);
    }
    internal void DeliverUniformResult(Guid recipient,Guid request,bool accepted) => ReceiveReviewedUniformResult(recipient,request,accepted);
    internal readonly List<(string,int,int,bool)> ReviewedUniformApplications = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestReviewedUniform(string job,int tint,int worn,bool french,bool capture = true) =>
        ReviewedUniformApplications.Add((job,tint,worn,french));
    internal readonly List<(string Job,int Worn,int Chosen,bool French,Guid Request)> PersonalApplications = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestRoleTintResult(string job,int worn,int chosen,bool french,Guid request,bool capture = true) =>
        PersonalApplications.Add((job,worn,chosen,french,request));
    internal void DeliverWear(Guid recipient,Guid request,bool accepted) => ReceiveRoleTintResult(recipient,request,accepted);
    internal readonly List<(string,int,int,bool)> RoleApplications = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void RequestRoleTint(string job,int worn,int chosen,bool french,bool capture = true) =>
        RoleApplications.Add((job,worn,chosen,french));
    internal Guid UniformToken => currentUniformRequest;
    internal void DeliverUniform(Guid recipient,Guid token,int preset) => ReceiveCurrentUniformTint(recipient,token,preset);
}

internal static class AppearanceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        // Begin a new simulated input frame after the report fixture consumed Escape.
        Input.Suppressed = false;
        var scene = Game.ActiveScene = new();
        var manager = GameManager.Current = new();
        var palette = AppearancePresets.GetAll();
        check(palette.Select(p => p.Id).SequenceEqual(new[] { 0,1,2,3,5,6,7,8,9,10,12,13,14 })
            && palette[0] == new AppearancePreset(0,"original",0),"legacy clothing order precedes the second palette");
        foreach (var invalid in new[] { 4,11,15 })
            check(!AppearancePresets.TryGet(invalid,out var missing) && missing == default
                && !AppearancePresets.TryGetPair(invalid,out var strong,out var subtle) && strong == default && subtle == default,
                $"reserved tint {invalid} has neither strength");
        foreach (var unpaired in new[] { -1,0,4,11,15,999 })
            check(!AppearancePresets.TryGetPairedStrength(unpaired,out var absentStrength) && absentStrength == default,
                $"original or unsupported tint {unpaired} has no paired strength");
        foreach (var (hue,key) in new[] { (1,"sky_blue"),(2,"sage"),(3,"terracotta"),(8,"plum"),(9,"amber"),(10,"rose") })
            foreach (var tint in new[] { hue,hue+4 })
                check(AppearancePresets.TryGetPair(tint,out var fullTint,out var lightTint)
                    && fullTint == new AppearancePreset(hue,key,1f) && lightTint == new AppearancePreset(hue+4,key,0.5f)
                    && AppearancePresets.TryGetPairedStrength(tint,out var opposite)
                    && opposite == (tint == hue ? lightTint : fullTint)
                    && AppearancePresets.TryGetPairedStrength(opposite.Id,out var roundTrip) && roundTrip.Id == tint,
                    $"both strengths resolve from tint {tint}");
        var local = Connection.Local = new(606);
        Connection.All = [local];
        InputFocus.Current = InputFocus.Next = null;
        var data = new PlayerData { GameObject = new(true,"Data"), ClothingPreset = 2 };
        data.Network.Owner = local;
        PlayerData.RosterEntry = data;
        var pawn = Player.Local = new() { Owner = local, PlayerData = data, GameObject = new(true,"Pawn") };
        var priorLanguage = Game.Language;
        Game.Language = new(LocaleChecks.Read("en")) { SelectedCode = "en" };
        var palettes = new List<(Guid,int)>();
        void CaptureOptions(Guid request,int mask) => palettes.Add((request,mask));
        GameManager.TintOptionsReply += CaptureOptions;
        try
        {
            var retiredPalette = Guid.NewGuid();
            GameManager.RequestTintOptions(retiredPalette);
            Connection.Local = new Connection(606) { Id = local.Id };
            Connection.All = [Connection.Local];
            manager.DeliverTintOptions(local.Id,retiredPalette,1);
            Connection.Local = local;
            Connection.All = [local];
            var currentPalette = Guid.NewGuid();
            GameManager.RequestTintOptions(currentPalette);
            manager.DeliverTintOptions(local.Id,retiredPalette,1);
            manager.DeliverTintOptions(Guid.NewGuid(),currentPalette,1);
            check(palettes.Count == 0,"same-ID replacement, expired request and foreign audience cannot receive a palette");
            manager.DeliverTintOptions(local.Id,currentPalette,1);
            manager.DeliverTintOptions(local.Id,currentPalette,3);
            check(palettes.Single() == (currentPalette,1) && pawn.SubmittedTints.Count == 0 && data.ClothingPreset == 2,
                "original-only palette reaches the current owner once without applying it");
        }
        finally
        {
            GameManager.TintOptionsReply -= CaptureOptions;
            Connection.Local = local;
            Connection.All = [local];
        }
        var guideReceipts = new DiscardReceipts(scene);
        scene.ReceiptSystem = guideReceipts;
        try
        {
            var paletteAnswers = new List<(string Ids,int Wait)>();
            void CapturePaletteStatus(IReadOnlyList<AppearancePreset> allowed,int wait) =>
                paletteAnswers.Add((string.Join(",",allowed.Select(p => p.Id)),wait));
            check(AppearancePresets.TryRequestPaletteStatus(CapturePaletteStatus,out var oldStatus),
                "combined palette request starts outside the editor");
            var obsoleteStatus = manager.PaletteStatusToken;
            pawn.ReplaceWardrobe();
            check(AppearancePresets.TryRequestPaletteStatus(CapturePaletteStatus,out var liveStatus),
                "new outfit can replace the pending status");
            var currentStatus = manager.PaletteStatusToken;
            oldStatus.Dispose();
            manager.DeliverPaletteStatus(local.Id,obsoleteStatus,1,0);
            manager.DeliverPaletteStatus(Guid.NewGuid(),currentStatus,1,0);
            check(currentStatus != Guid.Empty && currentStatus != obsoleteStatus && paletteAnswers.Count == 0,
                "retired outfit and foreign delivery cannot answer the new status");
            manager.DeliverPaletteStatus(local.Id,currentStatus,33,250);
            manager.DeliverPaletteStatus(local.Id,currentStatus,1,0);
            liveStatus.Dispose();
            check(paletteAnswers.Single() == ("0,5",250) && pawn.SubmittedTints.Count == 0 && data.ClothingPreset == 2,
                "one combined answer includes Original and the allowed light tint without applying");
            var uniforms = new List<AppearancePreset?>();
            Guid RequestUniform(bool french,out IDisposable visit)
            {
                check(JobActions.TryRequestCurrentUniformTint(french,uniforms.Add,out visit)
                    && visit != null && manager.UniformToken != Guid.Empty,"request a typed current uniform");
                return manager.UniformToken;
            }
            var retiredToken = RequestUniform(false,out var oldVisit);
            var freshToken = RequestUniform(true,out var freshVisit);
            oldVisit.Dispose();
            manager.DeliverUniform(local.Id,retiredToken,1);
            manager.DeliverUniform(Guid.NewGuid(),freshToken,2);
            manager.DeliverUniform(local.Id,freshToken,4);
            check(retiredToken != freshToken && uniforms.Count == 0,"wrong recipient, old visit and reserved tint cannot answer");
            manager.DeliverUniform(local.Id,freshToken,12);
            manager.DeliverUniform(local.Id,freshToken,2);
            freshVisit.Dispose();
            check(uniforms.Count == 1 && uniforms[0] == new AppearancePreset(12,"plum",0.5f),
                "only one matching current uniform arrives");
            var priorRole = RequestUniform(false,out var roleVisit);
            manager.ChangeRole(local.Id);
            manager.ChangeRole(local.Id);
            manager.DeliverUniform(local.Id,priorRole,2);
            roleVisit.Dispose();
            check(uniforms.Count == 1,"return to the original role cannot revive an earlier uniform request");
            var unavailableToken = RequestUniform(false,out var unavailableVisit);
            manager.DeliverUniform(local.Id,unavailableToken,0);
            unavailableVisit.Dispose();
            var cancelledToken = RequestUniform(false,out var cancelledVisit);
            cancelledVisit.Dispose();
            manager.DeliverUniform(local.Id,cancelledToken,1);
            var rejoinToken = RequestUniform(true,out var rejoinVisit);
            Connection.Local = new Connection(606) { Id = local.Id };
            Connection.All = [Connection.Local];
            manager.DeliverUniform(local.Id,rejoinToken,1);
            rejoinVisit.Dispose();
            Connection.Local = local;
            Connection.All = [local];
            check(uniforms.Count == 2 && uniforms[1] == null && data.ClothingPreset == 2
                && data.FavoriteTint() == 0 && pawn.SubmittedTints.Count == 0,
                "unavailable delivers null and disposed or replaced visits stay silent without applying a tint");
            // Retired 2026-12-18 (a80a20d): DrnMenuShell.CheckUniformOwnership (Wear current uniform on the old Jobs topic).
        }
        finally { guideReceipts.Dispose(); scene.ReceiptSystem = null; }
        // Retired c3cce13 and 1aa4e19: the old appearance editor overlay checks that stood here (preview, wear, compare, saved
        // and personal job looks, uniform, recall, focus and Escape). rp_appearance, DrnMenuShell's appearance routes and
        // AppearancePresets open the Character page's Appearance card (DrnAppearanceCard, c880043). See CityHelpRetirement.md.
        scene.Retiring.Clear();
        var savedNow = RealTime.NowDouble;
        void CloseMenu()
        {
            DrnMenuShell.Toggle();
            scene.Retiring.Clear();
        }
        string OpenedRail(Func<bool> open)
        {
            if (!open() || scene.Guide is not { } menu) return null;
            var rail = DrnMenuShell.RailAfterRoute(menu);
            CloseMenu();
            return scene.Guide == null ? rail : "still open";
        }
        try
        {
            RealTime.NowDouble = 500;
            DrnAppearanceCard.ClearForChecks();
            check(!DrnAppearanceCard.TryOpen(4) && !DrnAppearanceCard.TryOpen(99) && !DrnAppearanceCard.TryOpen(-1)
                && DrnAppearanceCard.PrefillForChecks == null && scene.Guide == null, "the Appearance card refuses an unsupported tint");
            InputFocus.Next = new TextEntry();
            check(!DrnAppearanceCard.TryOpen(2) && DrnAppearanceCard.PrefillForChecks == null && scene.Guide == null,
                "a blocked open keeps no tint prefill");
            InputFocus.Next = null;
            check(OpenedRail(() => DrnAppearanceCard.TryOpen(2) && DrnAppearanceCard.PrefillForChecks == 2) == "character",
                "the Appearance card opens the Character rail page and keeps the tint only after a successful open");
            check(new DrnAppearanceCard().TakeForChecks() == 2 && DrnAppearanceCard.PrefillForChecks == null
                && new DrnAppearanceCard().TakeForChecks() == null, "the tint prefill is taken once");
            check(OpenedRail(() => DrnAppearanceCard.TryOpen(6)) == "character", "a second tinted open reaches Character");
            RealTime.NowDouble += 3.5;
            check(new DrnAppearanceCard().TakeForChecks() == null && DrnAppearanceCard.PrefillForChecks == null,
                "a tint prefill older than 3 s is dropped");
            check(OpenedRail(() => DrnAppearanceCard.TryOpen()) == "character" && new DrnAppearanceCard().TakeForChecks() == null,
                "an untinted open picks nothing");
            check(OpenedRail(() => { AppearanceCommand.Open(); return scene.Guide != null; }) == "character",
                "rp_appearance (AppearanceCommand.Open, 890c721) opens the Character page");
            check(OpenedRail(AppearancePresets.TryOpenEditor) == "character", "AppearancePresets.TryOpenEditor opens the Character page");
            check(OpenedRail(() => AppearancePresets.TryPreview(2)) == "character" && new DrnAppearanceCard().TakeForChecks() == 2,
                "AppearancePresets.TryPreview opens the Character page with that tint picked");
            check(!AppearancePresets.TryPreview(4) && scene.Guide == null, "AppearancePresets.TryPreview refuses an unsupported tint");
            check(pawn.SubmittedTints.Count == 0 && data.ClothingPreset == 2 && pawn.VisibleTint == 0,
                "opening the Appearance card changes nothing until Apply");
        }
        finally
        {
            RealTime.NowDouble = savedNow;
            DrnAppearanceCard.ClearForChecks();
            InputFocus.Next = null;
        }
        var audience = new CityOverlay.Audience(manager,local,local.Id);
        data.KeepFavoriteTint(audience,2,true);
        data.DisableAppearance();
        check(data.FavoriteTint() == 0 && data.FavoriteTint(true) == 0,"disabled character data forgets both preferences");
        data.KeepFavoriteTint(audience,6);
        data.Network.Owner = new Connection(607);
        data.UpdateAppearance();
        data.Network.Owner = local;
        check(data.FavoriteTint() == 0,"owner turnover cannot restore an old favorite");
        data.KeepFavoriteTint(audience,6);
        data.KeepFavoriteTint(audience,2,true);
        Connection.Local = new Connection(606) { Id = local.Id };
        Connection.All = [Connection.Local];
        data.UpdateAppearance();
        Connection.Local = local;
        Connection.All = [local];
        check(data.FavoriteTint() == 0 && data.FavoriteTint(true) == 0,
            "same-ID reconnect retires both preferences");
        PlayerData.RosterEntry = null;
        Game.Language = priorLanguage;
        Player.Local = null;
    }
}
namespace DarkRPNext.Client
{
    // DrnAppearanceCard.Open.cs is compiled alone here (the razor half is not): reach its prefill for checks.
    public partial class DrnAppearanceCard
    {
        internal static int? PrefillForChecks => prefill;
        internal static void ClearForChecks() => prefill = null;
        internal int? TakeForChecks()
        {
            TakePrefill();
            return wantedTint;
        }
    }
}
