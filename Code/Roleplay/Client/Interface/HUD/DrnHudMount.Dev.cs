#if !SERVER
using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Editor dev session only (the editor is the host there): forces the HUD states the screen check can't otherwise reach
// without real keys, a weapon or a second player. Each goes through the real path: real damage on the host player,
// a real Sandbox pickup, a real armour value, the real notice stack and the real kill-feed queue.
// DrnDevSession.Active is false on servers and outside the editor, so every subcommand does nothing there.
//   rp_dev_hud hit front|back|left|right   15 damage from that side: damage-direction cue and the health bar
//   rp_dev_hud armour <0-100>              set your armour: the vitals card's Armour row (0 hides it)
//   rp_dev_hud weapon m4a1|mp5|revolver|colt1911   a real pickup: pickup notice, hotbar cell, ammo readout
//   rp_dev_hud notice info|warning|danger  one sample notice of that kind
//   rp_dev_hud kill player|npc|world       one sample kill-feed row (another player, an NPC, or a world death)
internal sealed partial class DrnHudMount
{
    [ConCmd( "rp_dev_hud", Help = "Editor dev session: rp_dev_hud hit <side> | armour <n> | weapon <name> | notice <kind> | kill <player|npc|world>." )]
    public static void DevHud( string what, string value = "" )
    {
        if ( !DrnDevSession.Active ) return;
        var pawn = Player.FindLocalPlayer();
        value = (value ?? "").Trim().ToLowerInvariant();
        switch ( (what ?? "").Trim().ToLowerInvariant() )
        {
            case "hit":
                if ( !pawn.IsValid() || !Networking.IsHost ) return;
                var eye = pawn.EyeTransform;
                var side = value switch
                {
                    "back" => -eye.Forward,
                    "left" => eye.Left,
                    "right" => -eye.Left,
                    _ => eye.Forward,
                };
                var from = eye.Position + side.WithZ( 0 ).Normal * 200f;
                pawn.OnDamage( new DamageInfo( 15, null, null ) { Origin = from, Position = eye.Position } );
                Log.Info( $"[drn.hud] dev: 15 damage from the {(value == "" ? "front" : value)}." );
                return;

            case "armour":
            case "armor":
                if ( !pawn.IsValid() || !Networking.IsHost ) return;
                pawn.Armour = Math.Clamp( int.TryParse( value, out var a ) ? a : 50, 0, (int)pawn.MaxArmour );
                return;

            case "weapon":
                if ( !pawn.IsValid() || !Networking.IsHost ) return;
                var name = value switch { "mp5" => "mp5", "revolver" => "revolver", "colt1911" => "colt1911", _ => "m4a1" };
                var bag = pawn.GetComponent<PlayerInventory>();
                if ( bag.IsValid() && !bag.Pickup( $"weapons/{name}/{name}.prefab" ) )
                    Log.Warning( $"[drn.hud] dev: the {name} pickup was refused." );
                return;

            case "notice":
                var (icon, colour, text) = value switch
                {
                    "danger" => ("block", new Color( 1f, 0.2f, 0.2f ), "Sample danger notice: that action was refused."),
                    "warning" => ("warning", new Color( 1f, 0.85f, 0.2f ), "Sample warning notice: check this first."),
                    _ => ("info", Color.TryParse( DrnTheme.Current?.Accent, out var accent ) ? accent : Color.White, "Sample notice: something happened."),
                };
                Notices.AddNotice( icon, colour, text, 5 );
                return;

            case "kill":
                var me = Connection.Local?.DisplayName ?? "You";
                var row = value switch
                {
                    "npc" => new DrnElimination( 0, me, Connection.Local?.SteamId.Value ?? 0, "Store Guard", 0, true, false,
                        "Pistol", "", "bullet" ),
                    "world" => new DrnElimination( 0, "Test Mate", 0, "", 0, false, false, "", "", "fall" ),
                    _ => new DrnElimination( 0, "Test Mate", 0, me, Connection.Local?.SteamId.Value ?? 0, false, false,
                        "M4A1", "", "bullet head" ),
                };
                var scene = Game.ActiveScene;
                if ( InSession( scene, Connection.Local ) )
                    scene.GetSystem<DrnHudMount>()?.QueueDevKill( row );
                return;

            default:
                Log.Info( "[drn.hud] dev: rp_dev_hud hit <front|back|left|right> | armour <n> | weapon <m4a1|mp5|revolver|colt1911> | notice <info|warning|danger> | kill <player|npc|world>" );
                return;
        }
    }

    // Samples have no host serial. They share the live queue and its expiry, never the serial counter.
    private void QueueDevKill( DrnElimination row )
    {
        if ( !DrnDevSession.Active || !InSession( Scene, recipient ) ||
            !ReferenceEquals( manager, GameManager.Current ) || !ReferenceEquals( recipient, Connection.Local ) ||
            recipient.Id != recipientId || recipient.SteamId.Value != account ||
            !CityOverlay.HasLiveRecipient( manager, recipientId ) ||
            !pawn.IsValid() || !pawn.Active || !pawn.IsLocalPlayer || pawn.GameObject.IsDestroyed || pawn.Scene != Scene ||
            !ReferenceEquals( pawn, Player.FindLocalPlayer() ) || !ReferenceEquals( pawn.Network.Owner, recipient ) ||
            !view.IsValid() || !view.Active || !panel.IsValid() || !panel.Active || !KeepsSlot() ||
            view.GameObject != screen || panel.GameObject != screen ||
            !GamePreferences.DrawHud || !GamePreferences.DrawKillFeed || !Hud.IsVisible( HudElement.KillFeed ) ) return;

        var layer = Scene.Get<HudLayer>();
        if ( !layer.IsValid() || !layer.Active || !ReferenceEquals( layer.Canvas, killCanvas ) ||
            !killCanvas.IsValid() || killCanvas.IsDeleting || !killCanvas.IsVisible ) return;

        if ( pendingKills.Count >= 20 ) pendingKills.Dequeue();
        pendingKills.Enqueue( (row, RealTime.NowDouble) );
    }
}
#endif
