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
    private static readonly Queue<DrnElimination> pendingKills = new();
    private static long lastKillSerial;
    private static bool killsHeard;
    private EliminationSink killSink;

    private static void QueueKill( DrnElimination e )
    {
        if ( e.Serial <= lastKillSerial ) return;
        lastKillSerial = e.Serial;
        if ( pendingKills.Count >= 20 ) pendingKills.Dequeue();
        pendingKills.Enqueue( e );
    }

    // Once per load; removing first keeps a hotload from adding the handler twice.
    private static void HearKills()
    {
        if ( killsHeard ) return;
        killsHeard = true;
        GameManager.EliminationReply -= QueueKill;
        GameManager.EliminationReply += QueueKill;
    }

    // Called from UpdateWorldHints before UpdateEliminations: opens the route for this visit, then presents queued rows.
    private void DriveKills( Panel canvas )
    {
        HearKills();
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
            var e = pendingKills.Dequeue();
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
