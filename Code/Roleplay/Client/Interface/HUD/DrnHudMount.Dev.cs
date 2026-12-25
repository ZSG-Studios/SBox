#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Editor dev session only (the editor is the host there): forces the HUD states the screen check can't otherwise reach
// without real keys, a weapon or a second player. Each goes through the real path: real damage on the host player,
// a real Sandbox pickup, a real armour value, the real notice stack and the real kill-feed queue.
// DrnDevSession.Active is false on servers and outside the editor, so every subcommand does nothing there.
//   rp_dev_hud hit front|back|left|right   15 damage from that side: damage-direction cue and the health bar
//   rp_dev_hud armour <0-100>              set your armour: the vitals card's Armour row (0: red zero with a rated vest on, no row without one)
//   rp_dev_hud weapon m4a1|mp5|revolver|colt1911   a real pickup: pickup notice, hotbar cell, ammo readout
//   rp_dev_hud notice info|warning|danger  one sample notice of that kind
//   rp_dev_hud job "<name>"                the vitals card shows that job name (no name: your own again)
//   rp_dev_hud kill player|npc|world       one sample kill-feed row (another player, an NPC, or a world death)
//   rp_dev_hud bar 80|100|150              draws the hotbar at that size (no value: your own setting again)
internal sealed partial class DrnHudMount
{
    private static int devBarPercent;

    partial void DevBarSize( ref DrnBarOptions.Values saved )
    {
        if ( devBarPercent == 0 || !DrnDevSession.Active ) return;
        saved = (saved ?? new DrnBarOptions.Values( "Always", true, true, 100 )) with { Percent = devBarPercent };
    }

    [ConCmd( "rp_dev_hud", Help = "Editor dev session: rp_dev_hud hit <side> | armour <n> | weapon <name> | notice <kind> | kill <player|npc|world> | job <name> | bar <size>." )]
    public static void DevHud( string what, string value = "" )
    {
        if ( !DrnDevSession.Active ) return;
        var pawn = Player.FindLocalPlayer();
        var typed = (value ?? "").Trim();
        value = typed.ToLowerInvariant();
        switch ( (what ?? "").Trim().ToLowerInvariant() )
        {
            case "bar":
                devBarPercent = value is "80" or "100" or "150" ? int.Parse( value ) : 0;
                return;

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
                pawn.OnDamage( new DamageInfo( 15, pawn.Scene.Camera?.GameObject, null ) { Origin = from, Position = eye.Position } );
                Log.Info( $"[drn.hud] dev: 15 damage from the {(value == "" ? "front" : value)}." );
                return;

            case "armour":
            case "armor":
                if ( !pawn.IsValid() || !Networking.IsHost ) return;
                pawn.Armour = Math.Clamp( int.TryParse( value, out var a ) ? a : 50, 0, (int)pawn.MaxArmour );
                return;

            case "weapon":
                if ( !pawn.IsValid() || !Networking.IsHost )
                {
                    Log.Warning( "[drn.hud] dev: no weapon given, it needs a live local player on the host." );
                    return;
                }
                var name = value switch { "mp5" => "mp5", "revolver" => "revolver", "colt1911" => "colt1911", _ => "m4a1" };
                var bag = pawn.GetComponent<PlayerInventory>();
                if ( !bag.IsValid() )
                {
                    Log.Warning( $"[drn.hud] dev: no {name} given, the player has no inventory." );
                    return;
                }
                var carried = bag.Weapons.Count();
                if ( !bag.Pickup( $"weapons/{name}/{name}.prefab" ) )
                    Log.Warning( $"[drn.hud] dev: the {name} pickup was refused." );
                else if ( bag.Weapons.Count() == carried )
                    Log.Info( $"[drn.hud] dev: no new {name}, one is already carried (only ammo was added)." );
                return;

            case "job":
                DrnPlayerHud.DevJobName = typed.Length > 0 ? typed : null;
                return;

            case "notice":
                var (kind, text) = value switch
                {
                    "danger" => (DrnNotifyKind.Error, "Sample danger notice: that action was refused."),
                    "warning" => (DrnNotifyKind.Warning, "Sample warning notice: check this first."),
                    "success" => (DrnNotifyKind.Success, "Sample success notice: done."),
                    "money" => (DrnNotifyKind.Money, "+$50 to bank"),
                    _ => (DrnNotifyKind.Info, "Sample notice: something happened."),
                };
                DrnNotify.Show( kind, text, seconds: 5 );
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

    // Editor dev session only; the live path draws it.
    private void QueueDevKill( DrnElimination row )
    {
        if ( DrnDevSession.Active ) ShowKill( row );
    }
}
#endif
