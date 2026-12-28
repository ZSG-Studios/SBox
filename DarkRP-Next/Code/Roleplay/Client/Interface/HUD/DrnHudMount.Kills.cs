#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The kill feed (U6-10). The host turns each player death into one reliable broadcast (GameManager.EliminationReply),
// shown here by DrnEliminations. It belongs to the session, not to a body or a focused window: the victim has no pawn by
// the time the reply is drawn, and a player looking at another window still gets the row. Sandbox's Feed stays
// unmounted, so this is the only route and a death shows once. Top right, below the notice stack, in the upper half.
internal sealed partial class DrnHudMount
{
    private DrnEliminations killView;
    private GameManager killManager;
    private bool killsHeard;
    private long lastKillSerial;

    // Every frame of a session, alive or dead.
    private void DriveKills()
    {
        var layer = Scene.Get<HudLayer>();
        var canvas = layer.IsValid() && layer.Active ? layer.Canvas : null;
        // A scene that still mounts Sandbox's own feed keeps it: a death is never shown twice.
        if ( !canvas.IsValid() || canvas.IsDeleting || Scene.Get<Sandbox.Feed>().IsValid() )
        {
            ReleaseKills();
            return;
        }
        if ( !ReferenceEquals( killManager, GameManager.Current ) ) ReleaseKills();
        if ( killView.IsValid() && !killView.IsDeleting && killView.Parent == canvas ) return;

        RemoveHint( ref killView );
        var visit = GameManager.Current;
        killManager = visit;
        var child = canvas.AddChild<DrnEliminations>();
        if ( !child.Bind( Scene, () => ReferenceEquals( visit, GameManager.Current ) && InSession( Scene, Connection.Local ),
            () => KillBand( canvas ) ) )
        {
            child.Delete( true );
            return;
        }
        killView = child;
        if ( killsHeard ) return;
        killsHeard = true;
        GameManager.EliminationReply += ShowKill;
    }

    private void ShowKill( DrnElimination e )
    {
        // Samples from rp_dev_hud have no host serial and leave the counter alone.
        if ( !killView.IsValid() || killView.IsDeleting || (e.Serial > 0 && e.Serial <= lastKillSerial) ) return;
        if ( e.Serial > 0 ) lastKillSerial = e.Serial;
        var tags = e.Suicide ? $"{e.Tags} suicide" : e.Tags;
        Texture icon = null;
        if ( !string.IsNullOrWhiteSpace( e.Icon ) )
        {
            try { icon = Texture.Load( e.Icon ); }
            catch { icon = null; }
        }
        killView.Present( e.Victim, e.VictimSteamId, e.Attacker, e.AttackerSteamId, tags ?? "", e.ByNpc ? "npc" : "", "", icon );
    }

    private void ReleaseKills()
    {
        if ( killsHeard ) GameManager.EliminationReply -= ShowKill;
        killsHeard = false;
        RemoveHint( ref killView );
        killManager = null;
        lastKillSerial = 0;
    }

    // Below the notice stack and the staff inbox badge, down to the middle of the screen (parent UI units).
    private (float Top, float Bottom) KillBand( Panel canvas )
    {
        var scale = canvas.ScaleFromScreen;
        var rect = canvas.Box.Rect;
        if ( !float.IsFinite( scale ) || scale <= 0 || !float.IsFinite( rect.Top ) ) return default;
        var height = rect.Height * scale;
        var top = (Hud.Margin + Notices.Height + 8f * Hud.Scale) * scale;
        float badgeBottom = 0;
        foreach ( var inbox in Scene.GetAllComponents<StaffInbox>() )
        {
            if ( !inbox.IsValid() || !inbox.Active ) continue;
            var root = inbox.Panel;
            if ( !root.IsValid() || root.IsDeleting ) return default;
            if ( !root.IsVisible || !root.HasChildren ) continue;
            var badge = root.Box.Rect;
            if ( !float.IsFinite( badge.Height ) || badge.Height <= 0 || !float.IsFinite( badge.Bottom ) ) return default;
            badgeBottom = MathF.Max( badgeBottom, (badge.Bottom - rect.Top) * scale );
        }
        if ( badgeBottom > 0 ) top = MathF.Max( top, badgeBottom + 8f );
        var bottom = height * 0.5f;
        return float.IsFinite( top ) && float.IsFinite( bottom ) && top >= 0 && bottom - top >= 36f ? (top, bottom) : default;
    }
}
#endif
