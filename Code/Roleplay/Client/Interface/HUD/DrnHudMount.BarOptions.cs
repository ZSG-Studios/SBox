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
        saved is { Percent: 80 or 100 or 150, Mode: "Always" or "Compact" or "On selection" };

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
    private bool barLaneFits = true;
    // Ten cells and the swap cell with their gaps, plus the dots column.
    internal const float NaturalBarWidth = (DrnLayout.Width + 1) * (BarCell + BarGap) + BarDots;
    // DrnWeaponBar.razor.scss: 86-unit cells 4 apart and the 20-unit hotbar dots column (after NaturalBarWidth,
    // so QA's BarLane.g.cs extract, which starts at NaturalBarWidth, carries them). 11 x 90 + 20 = 1010.
    internal const float BarCell = 86, BarGap = 4, BarDots = 20; // twins: DrnHudSizes, $drn-hud-cell
    // While pickups show, the bar is limited to this height band (its natural cell plus 20), so it never shrinks below 100%.
    internal const float PickupBarCap = BarCell + 20;
    // $drn-hud-edge: the vitals card and the bottom bar share this screen-edge margin and keep it between them.
    internal const float BarEdge = 24; // twin: DrnHudSizes.BarEdge
    // Slots stay readable: the bar is never shrunk below this just to make room.
    internal const float MinimumBarScale = .85f;

    // The bar's lane as left/right insets. Bottom centre when that clears the vitals card (260 units at
    // the HUD scale, bottom left). On narrower screens (4:3 at 1024) it centres in the space right of
    // the card instead of shrinking. Too narrow for even that: centre on the screen as before.
    // barWidth is the bar as drawn (its size setting applied), so a 150% bar that would reach the card moves beside it.
    internal static (float Left, float Right) BarLane(float width, float cardScale, float barWidth = NaturalBarWidth)
    {
        var card = 2 * BarEdge + 260 * cardScale;
        if ( (width - Math.Max(barWidth, NaturalBarWidth)) * .5f >= card ) return (0, 0);
        if ( width - card - BarEdge >= NaturalBarWidth * MinimumBarScale ) return (card, BarEdge);
        return (0, 0);
    }

    // The bar never scales wider than its lane: a scale limit capped to lane / NaturalBarWidth for any real lane.
    internal static float FitLane(float limit, float lane) =>
        float.IsFinite(lane) && lane > 0 ? Math.Min(limit, lane / NaturalBarWidth) : limit;

    // Box.Rect is physical, ScaleFromScreen is logical units per screen pixel.
    internal static bool TryBarBounds(float pixelsWide, float pixelsHigh, float unit,
        out float width, out float height)
    {
        width = pixelsWide * unit;
        height = pixelsHigh * unit;
        return float.IsFinite(unit) && unit > 0 && float.IsFinite(width) && float.IsFinite(height) &&
            width >= 429 && height >= (width < NaturalBarWidth ? 308 : 65);
    }

    private float appliedBarAlpha = -1;

    // DrnAmmo.razor.scss: the ammo card's width plus a gutter, and its resting height above the screen edge.
    internal const float AmmoColumn = 190 + 8, AmmoRest = 75;
    // The ammo card sits bottom right. When the bar as drawn reaches under that column (a 4:3 lane, or a 150% bar
    // moved beside the vitals card) the card lifts to just above the bar, so the two never overlap.
    internal static float AmmoBottom( float width, float left, float right, float scale )
    {
        if ( !float.IsFinite(width) || !float.IsFinite(scale) || scale <= 0 ) return AmmoRest;
        var barRight = (left + width - right) * .5f + NaturalBarWidth * scale * .5f;
        return barRight > width - BarEdge - AmmoColumn ? MathF.Ceiling(BarEdge + BarCell * scale + 8) : AmmoRest;
    }
    private float appliedAmmoBottom = -1;
    private DrnAmmo liftedAmmo;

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
        DrnBarOptions.Values saved, float width, float height, bool managing, double elapsed, bool pickupLane = false,
        float lane = float.PositiveInfinity )
    {
        // Ten cells, one swap, a single-digit badge with padding, gaps and two margins.
        const float rail = (DrnLayout.Width + 2) * (BarCell + BarGap);
        if ( !TryBarBounds(width, height, 1, out _, out _) )
            return (0, 0);
        if ( !ValidBarValues(saved) ) saved = null;
        float desired = (saved?.Percent ?? 100) / 100f;
        if ( managing ) desired = Math.Max(1f, desired);
        else if ( saved?.Mode == "Compact" ) desired = Math.Max(.8f, desired * .85f);
        // Reserve the guide's 20% line; while pickups show, keep the bar at its natural height or less.
        var bottom = Math.Min(height, Math.Max(PickupBarCap, height * .2f));
        if ( pickupLane ) bottom = Math.Min(bottom, PickupBarCap);
        float limit = Math.Min((width - 20) / rail, (bottom - 20) / BarCell);
        // Fit the lane (beside the vitals card, BarLane keeps that at MinimumBarScale or more), also when a size
        // setting above 100% would make the bar wider than the lane.
        limit = FitLane(limit, lane);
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
        var rect = parent.Box.Rect;
        var unit = parent.ScaleFromScreen;
        if (!TryBarBounds(rect.Width, rect.Height, unit, out var width, out var height))
        {
            DetachBar();
            return;
        }
        var saved = snapshot?.Saved;
        // The bar's own size first (no lane), so the lane can make room for a bar wider than natural.
        var drawn = BarPresentation(saved, width, height, managing, 0).Scale;
        var (laneLeft, laneRight) = BarLane(width, DrnPlayerHud.SettingScale, NaturalBarWidth * Math.Max(1f, drawn));
        var lane = width - laneLeft - laneRight;
        // The row never shrinks: widen a narrower lane evenly around its centre and let the scale fit it.
        var widen = lane < NaturalBarWidth ? MathF.Ceiling((NaturalBarWidth - lane) * .5f) : 0;
        var left = laneLeft - widen;
        var right = laneRight - widen;
        barLaneFits = widen == 0;
        var (scale, alpha) = BarPresentation(saved, width, height,
            managing, RealTime.NowDouble - barRevealedAt, inventory.PickupNotices.Any(
                row => row != null && float.IsFinite(row.ExpiresAt) && row.ExpiresAt > RealTime.Now ), lane);
        if ( (scale != appliedBarScale || left != appliedBarInset || right != appliedBarRight) && scale > 0 )
        {
            bar.Style.Set(FormattableString.Invariant(
                $"position:absolute;left:{left}px;right:{right}px;bottom:{BarEdge}px;height:{BarCell}px;justify-content:center;pointer-events:none;transform-origin:50% 100%;transform:scale({scale:0.###});"));
            appliedBarInset = left;
            appliedBarRight = right;
            appliedBarScale = scale;
            appliedBarAlpha = -1;
        }
        if ( scale > 0 && ammo.IsValid() && !ammo.IsDeleting )
        {
            var lift = AmmoBottom(width, left, right, scale);
            if ( lift != appliedAmmoBottom || !ReferenceEquals(liftedAmmo, ammo) )
            {
                ammo.Style.Bottom = Length.Pixels(lift);
                appliedAmmoBottom = lift;
                liftedAmmo = ammo;
            }
        }
        if ( alpha == appliedBarAlpha ) return;
        bar.Style.Opacity = alpha;
        appliedBarAlpha = alpha;
    }
}
#endif
