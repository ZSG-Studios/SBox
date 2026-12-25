// Server: one player hurts another, so the log has damage and a death with a killer. A health's worth ten times over kills.
Player Of( string account ) => Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == long.Parse( account ) );
var from = Of( "@ATTACKER@" ); var to = Of( "@VICTIM@" );
if ( from is null || to is null ) return "no player";
((Component.IDamageable)to).OnDamage( new DamageInfo { Damage = float.Parse( "@DAMAGE@" ), Attacker = from.GameObject } );
await Task.Delay( 300 );
return $"health {to.Health}";
