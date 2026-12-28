// Server: hurt one player without taking them down, so care has something to restore.
var found = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == long.Parse( "@ACCOUNT@" ) );
if ( found is null ) return "no player";
((Component.IDamageable)found).OnDamage( new DamageInfo { Damage = float.Parse( "@DAMAGE@" ), Attacker = found.GameObject } );
await Task.Delay( 300 );
return $"health {found.Health}";
