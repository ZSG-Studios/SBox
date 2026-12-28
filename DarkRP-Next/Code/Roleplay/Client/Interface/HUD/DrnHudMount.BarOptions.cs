#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

internal sealed partial class DrnHudMount
{
    private readonly BarReaderSlot barReader = new();
    private object displayedBinding;
    private long displayedRevision = -1;

    // The scene parent binds after the mount has acquired its local actor.
    // The returned action belongs to this attachment only.
    internal Action AttachBarDisplay( GameManager owner, Connection local, long steam,
        Func<GameManager, Connection, long, DrnBarOptions.Snapshot> confirmed )
    {
        if ( confirmed == null || !BarOwnerCurrent(owner, local, steam) ) return null;
        var revoke = barReader.Attach(() => BarOwnerCurrent(owner, local, steam)
            ? confirmed(owner, local, steam) : null);
        if ( revoke == null ) return null;
        var mine = barReader.Token;
        return () =>
        {
            if ( !ReferenceEquals(mine, barReader.Token) ) return;
            revoke();
            ResetBarDisplay();
            if ( Attached() )
            {
                ApplyBarLegend(bar, null);
                // Only an eligible HUD update may restore opacity.
            }
        };
    }

    private bool BarOwnerCurrent( GameManager owner, Connection local, long steam ) =>
        steam > 0 && account == steam && local != null && ReferenceEquals(local, recipient) &&
        ReferenceEquals(local, Connection.Local) && local.Id == recipientId && local.SteamId.Value == steam &&
        ReferenceEquals(owner, manager) && ReferenceEquals(owner, GameManager.Current) &&
        InSession(Scene, local) && view.IsValid() && pawn.IsValid() && pawn.Scene == Scene &&
        ReferenceEquals(Player.FindLocalPlayer(), pawn) && ReferenceEquals(pawn.Network.Owner, local);

    internal sealed class BarReaderSlot
    {
        private object token;
        internal object Token => token;
        private object identity;
        private long revision;
        private DrnBarOptions.Values lastSaved;
        private Func<DrnBarOptions.Snapshot> reader;

        internal void Clear()
        {
            token = null;
            identity = null;
            revision = -1;
            lastSaved = null;
            reader = null;
        }

        private static DrnBarOptions.Snapshot Read( Func<DrnBarOptions.Snapshot> source )
        {
            try
            {
                var value = source?.Invoke();
                return value is { Identity: not null, Revision: >= 0 } && ValidBarValues(value.Saved)
                    ? value : null;
            }
            catch (Exception) { return null; }
        }

        internal Action Attach( Func<DrnBarOptions.Snapshot> source )
        {
            var previous = token;
            var initial = Read(source);
            if ( initial == null || !ReferenceEquals(previous, token) ) return null;
            if ( ReferenceEquals(initial.Identity, identity) &&
                 (initial.Revision < revision || (initial.Revision == revision && initial.Saved != lastSaved)) )
                return null;
            var mine = new object();
            token = mine;
            identity = initial.Identity;
            revision = initial.Revision;
            lastSaved = initial.Saved;
            reader = source;
            return () => { if ( ReferenceEquals(mine, token) ) Clear(); };
        }

        internal DrnBarOptions.Snapshot Current()
        {
            var expected = token;
            var value = Read(reader);
            if ( value == null || !ReferenceEquals(expected, token) ||
                 !ReferenceEquals(value.Identity, identity) || value.Revision < revision ||
                 (value.Revision == revision && value.Saved != lastSaved) ) return null;
            revision = value.Revision;
            lastSaved = value.Saved;
            return value;
        }
    }

    private static bool ValidBarValues( DrnBarOptions.Values saved ) =>
        saved is { Percent: 80 or 100 or 150, Mode: "Always" or "On selection" };

    // CORE-3164 hashes these properties and forces both legends during management.
    // No new Present call, tile generation or input ownership change.
    internal static void ApplyBarLegend( DrnWeaponBar target, DrnBarOptions.Values saved )
    {
        var valid = ValidBarValues(saved);
        target.Numbers = !valid || saved.Numbers;
        target.Indicator = !valid || saved.Indicator;
    }

    private int displayedBar = -1;
    private double barRevealedAt;
    private float appliedBarScale;
    private float appliedBarInset, appliedBarRight;
    // The bar's lane holds the full natural row (bottom centre, or beside the vitals card at 4:3) without widening
    // past the screen edges. Hotbar management needs this; the lane's position no longer matters (HUD 0b81aab).
    // The one-piece HUD's layout, in logical px (a test copies from here to AmmoBottom's end).
    // Ten slots and nine gaps.
    internal const float NaturalBarWidth = DrnLayout.Width * BarCell + (DrnLayout.Width - 1) * BarGap;
    internal const float BarCell = 56, SlotHeight = 56, BarGap = 5; // twins: DrnHudSizes, $drn-hud-cell, $drn-card-slot
    // The height band BarPresentation judges the bar against while pickups show.
    internal const float PickupBarCap = SlotHeight + 20;
    // $drn-hud-edge: HUD cards' screen-edge margin. twin: DrnHudSizes.BarEdge
    internal const float BarEdge = 24;

    // The piece as drawn: hud-slim.html. C# twin of $drn-hud-card.
    internal const int CardWidth = 1005, CardHeight = 158;
    // Its distance from the screen bottom; the slot strip's inset from its sides (ten square slots centred) and from its bottom; the strip's
    // height (ten slots, 3, the hotbar marks).
    internal const float PieceBottom = 20, SlotSide = 200, MarksBottom = 4, SlotStripHeight = 63;

    // The interface size scales the whole piece; it is smaller only where the screen is too narrow for that size.
    internal static float PieceScale(float width, float hudScale)
    {
        var wanted = float.IsFinite(hudScale) ? Math.Clamp(hudScale, .45f, 1.6f) : 1f;
        return float.IsFinite(width) && width > PieceBottom * 2 ? Math.Min(wanted, (width - PieceBottom * 2) / CardWidth) : wanted;
    }

    internal static float PieceLeft(float width, float scale) => (width - CardWidth * scale) * .5f;

    /// <summary>The piece's top, measured up from the screen bottom.</summary>
    internal static float PieceTop(float scale) => PieceBottom + CardHeight * scale;

    // The piece's screen is laid out in pixels, the drawing in units of 1080 to the window's height: layout units per
    // drawing unit (1 where that screen is scaled like any other). PieceScale and the rest
    // stay in drawing units; only what is written to the piece's own screen is multiplied by this.
    internal static float PieceFactor(float layoutHigh) => float.IsFinite(layoutHigh) && layoutHigh > 0 ? layoutHigh / 1080f : 1f;

    // Drawing units per screen pixel on the piece's screen.
    internal static float PieceUnit(Panel host) =>
        host.ScaleFromScreen / PieceFactor(host.Box.ClipRect.Height * host.ScaleFromScreen);

    // The space left and right insets count from: inside the border, if the parent has one.
    private static Rect BarArea(Panel parent) => parent.Box.ClipRect;

    // The rectangle is physical, ScaleFromScreen is logical units per screen pixel.
    internal static bool TryBarBounds(float pixelsWide, float pixelsHigh, float unit,
        out float width, out float height)
    {
        width = pixelsWide * unit;
        height = pixelsHigh * unit;
        return float.IsFinite(unit) && unit > 0 && float.IsFinite(width) && float.IsFinite(height) &&
            width >= 429 && height >= (width < NaturalBarWidth ? 308 : 65);
    }

    private float appliedBarAlpha = -1;

    // The chat box (left) and the ammo card (right) sit BarEdge from their screen edges with their bottoms on the piece's
    // bottom line. Where either has no room beside the piece (4:3, a large interface size), both go just above it instead,
    // at one height. A card's canvas can carry the Interface scale, which the piece's does not: grown is how many of
    // the piece's layout units one of the card's takes (width and scale are the piece's).
    internal const float ChatWidth = 421, AmmoColumn = 190, SideGap = 8;

    internal static bool SidesLift( float width, float scale, float chatGrown = 1, float ammoGrown = 1 )
    {
        if ( !float.IsFinite(width) || !float.IsFinite(scale) || scale <= 0 ) return false;
        var room = PieceLeft(width, scale) - SideGap;
        return (BarEdge + ChatWidth) * Grown(chatGrown) > room || (BarEdge + AmmoColumn) * Grown(ammoGrown) > room;
    }

    /// <summary>A side card's bottom, in its own canvas's units.</summary>
    internal static float SideBottom( float scale, bool lift, float grown = 1 ) =>
        MathF.Ceiling((lift && float.IsFinite(scale) && scale > 0 ? PieceTop(scale) + SideGap : PieceBottom) / Grown(grown));

    // The downed card stays where it is unless it would reach the chat box at the sides (4:3 at Interface scale 130);
    // then the mount stands it above the chat. C# twin of $drn-hud-card-wider.
    internal const float DownedWidest = 460;
    internal static bool DownedMeetsChat( float width, float chatGrown = 1, float cardGrown = 1 ) => float.IsFinite(width) &&
        (width - DownedWidest * Grown(cardGrown)) / 2 < (BarEdge + ChatWidth) * Grown(chatGrown) + SideGap;

    internal static float Grown( float grown ) => float.IsFinite(grown) && grown > 0 ? grown : 1;

    // Editor dev session (DrnHudMount.Dev.cs): shows another hotbar size without touching the player's settings.
    partial void DevBarSize(ref DrnBarOptions.Values saved);

    private void ResetBarDisplay()
    {
        displayedBinding = null;
        displayedRevision = -1;
        displayedBar = -1;
        barRevealedAt = 0;
        appliedBarScale = 0;
        appliedBarAlpha = -1;
    }

    private void RevealBar() => barRevealedAt = RealTime.NowDouble;

    internal static (float Scale, float Alpha) BarPresentation(
        DrnBarOptions.Values saved, float width, float height, bool managing, double elapsed, bool pickupLane = false )
    {
        // Ten cells, one swap, a single-digit badge with padding, gaps and two margins.
        const float rail = (DrnLayout.Width + 2) * (BarCell + BarGap);
        if ( !TryBarBounds(width, height, 1, out _, out _) )
            return (0, 0);
        if ( !ValidBarValues(saved) ) saved = null;
        float desired = (saved?.Percent ?? 100) / 100f;
        if ( managing ) desired = Math.Max(1f, desired);
        // Reserve the guide's 20% line; while pickups show, keep the bar at its natural height or less.
        var bottom = Math.Min(height, Math.Max(PickupBarCap, height * .2f));
        if ( pickupLane ) bottom = Math.Min(bottom, PickupBarCap);
        float limit = Math.Min((width - 20) / rail, (bottom - 20) / SlotHeight);
        float scale = MathF.Floor(Math.Min(desired, limit) * 1000f) / 1000f;
        float alpha = !managing && saved?.Mode == "On selection" && double.IsFinite(elapsed)
            ? (float)Math.Clamp((1.75 - elapsed) / .25, 0, 1) : 1f;
        return (scale, alpha);
    }

    private void UpdateBarDisplay( Panel parent, bool managing )
    {
        var target = bar;
        var snapshot = barReader.Current();
        if ( !ReferenceEquals(target, bar) || !Attached() || !ReferenceEquals(parent, bar.Parent) ) return;
        if ( snapshot != null && !BarOwnerCurrent(manager, recipient, account) ) snapshot = null;
        if ( !ReferenceEquals(displayedBinding, barReader.Token) ||
             displayedRevision != (snapshot?.Revision ?? -1) )
        {
            ApplyBarLegend(target, snapshot?.Saved);
            displayedBinding = barReader.Token;
            displayedRevision = snapshot?.Revision ?? -1;
            appliedBarScale = 0;
            appliedBarAlpha = -1;
            RevealBar();
        }
        var rect = BarArea(parent);
        var unit = PieceUnit(parent);
        if (!TryBarBounds(rect.Width, rect.Height, unit, out var width, out var height))
        {
            DetachBar();
            return;
        }
        var saved = snapshot?.Saved;
        DevBarSize( ref saved );
        // The saved choices decide whether the slots show ("On selection"); the size is the whole piece's.
        var (shows, alpha) = BarPresentation(saved, width, height,
            managing, RealTime.NowDouble - barRevealedAt, inventory.PickupNotices.Any(
                row => row != null && float.IsFinite(row.ExpiresAt) && row.ExpiresAt > RealTime.Now ));
        // Menus that cover the piece cover its slots.
        if ( DrnPlayerHud.MenuCovers(Scene) ) alpha = 0;
        var piece = view.DrawnScale(width);
        var scale = shows > 0 ? piece : 0;
        var factor = parent.ScaleFromScreen / unit;
        // From where the card really stands (DrnPlayerHud rounds it), then whole pixels too.
        var left = MathF.Round(MathF.Round(PieceLeft(width, piece) * factor) + SlotSide * piece * factor);
        var bottom = MathF.Round(MathF.Round(PieceBottom * factor) + MarksBottom * piece * factor);
        if ( (scale != appliedBarScale || left != appliedBarInset || bottom != appliedBarRight) && scale > 0 )
        {
            bar.Style.Set(FormattableString.Invariant(
                $"position:absolute;left:{left}px;width:{NaturalBarWidth}px;bottom:{bottom}px;height:{SlotStripHeight}px;justify-content:center;pointer-events:none;transform-origin:0% 100%;transform:scale({scale * factor:0.###});"));
            appliedBarInset = left;
            appliedBarRight = bottom;
            appliedBarScale = scale;
            appliedBarAlpha = -1;
        }
        if ( alpha == appliedBarAlpha ) return;
        bar.Style.Opacity = alpha;
        appliedBarAlpha = alpha;
    }
}
#endif
