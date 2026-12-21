#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// The kill feed's producer side (U6-10). The host turns each player death into one reliable broadcast
// (GameManager.EliminationReply, Server APIs 9ad300d); this queues the rows and hands them to Scoreboard's
// DrnEliminations through the one elimination route (DrnHudMount.Eliminations.cs). Sandbox's Feed stays unmounted, so
// this is the only route and a death shows once. The feed sits top right, below the notice stack, in the upper half.
internal sealed partial class DrnHudMount
{
    private readonly Queue<(DrnElimination Event, double Received)> pendingKills = new();
    private long lastKillSerial;
    private Panel killCanvas;
    private EliminationSink killSink;

    private void QueueKill( DrnElimination e )
    {
        if ( e.Serial <= lastKillSerial || !InSession( Scene, recipient ) ||
            !ReferenceEquals( manager, GameManager.Current ) || !ReferenceEquals( recipient, Connection.Local ) ||
            recipient.Id != recipientId || recipient.SteamId.Value != account ||
            !CityOverlay.HasLiveRecipient( manager, recipientId ) || !killCanvas.IsValid() ||
            killCanvas.IsDeleting || !killCanvas.IsVisible || !GamePreferences.DrawHud ||
            !GamePreferences.DrawKillFeed || !Hud.IsVisible( HudElement.KillFeed ) ) return;
        lastKillSerial = e.Serial;
        if ( pendingKills.Count >= 20 ) pendingKills.Dequeue();
        pendingKills.Enqueue( (e, RealTime.NowDouble) );
    }

    partial void ReleaseKills()
    {
        if ( killCanvas is not null ) GameManager.EliminationReply -= QueueKill;
        killCanvas = null;
        pendingKills.Clear();
        killSink = null;
        lastKillSerial = 0;
    }

    // Subscribe only for the mounted HUD. A replacement canvas cannot inherit unpresented rows.
    private void DriveKills( Panel canvas )
    {
        if ( !ReferenceEquals( killCanvas, canvas ) )
        {
            if ( killCanvas is not null ) ReleaseEliminations();
            killCanvas = canvas;
            GameManager.EliminationReply += QueueKill;
        }
        if ( pendingKills.Count == 0 ) return;
        if ( killSink == null || !ReferenceEquals( killSink, eliminationSink ) )
        {
            var visit = GameManager.Current;
            var route = new EliminationRoute( recipient, pawn, canvas, visit, Players: true, Npcs: true,
                OwnsBoth: v => v != null && ReferenceEquals( v, GameManager.Current ), ClearBand: KillBand );
            killSink = OpenEliminations( route );
            if ( killSink == null )
            {
                // Not ours to show right now (hidden HUD, kill feed off, menu teardown): drop rather than replay late.
                pendingKills.Clear();
                return;
            }
        }
        while ( pendingKills.Count > 0 )
        {
            var (e, received) = pendingKills.Dequeue();
            // A stalled frame must not resurrect an event past the seven-second display lifetime.
            var age = RealTime.NowDouble - received;
            if ( !(age >= 0 && age < 7) ) continue;
            var tags = e.Suicide ? $"{e.Tags} suicide" : e.Tags;
            Texture icon = null;
            if ( !string.IsNullOrWhiteSpace( e.Icon ) )
            {
                try { icon = Texture.Load( e.Icon ); }
                catch { icon = null; }
            }
            killSink?.Invoke( e.Victim, e.VictimSteamId, e.Attacker, e.AttackerSteamId, tags ?? "",
                e.ByNpc ? "npc" : "", "", icon );
        }
    }

    // Below the notice stack, down to the middle of the screen (parent UI units).
    private static (float Top, float Bottom) KillBand( Panel canvas )
    {
        var scale = canvas.ScaleFromScreen;
        var height = canvas.Box.Rect.Height * scale;
        var top = (Hud.Margin + Notices.Height + 8f * Hud.Scale) * scale;
        if ( !float.IsFinite( top ) || !float.IsFinite( height ) || height <= 0 ) return default;
        return (MathF.Max( 0, top ), height * 0.5f);
    }
}
#endif
