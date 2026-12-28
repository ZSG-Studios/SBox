// Server: 20 damage to A, enough to wear armour without killing. Used by 63-equipment.
var pawn = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == 90071996842377217L );
if ( pawn is null ) return "no pawn";
((Component.IDamageable)pawn).OnDamage( new DamageInfo { Damage = 20, Attacker = pawn.GameObject } );
return $"armour {pawn.Armour} health {pawn.Health}";
