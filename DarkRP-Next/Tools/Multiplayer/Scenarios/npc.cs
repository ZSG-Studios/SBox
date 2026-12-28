// Server: hit the first business NPC hard and shove it, then report whether it is still there and where.
var npc = Game.ActiveScene.GetAllObjects( true ).SelectMany( g => g.Components.GetAll<Component>() ).FirstOrDefault( x => x.GetType().Name == "DrnBusinessNpc" );
if ( npc is null ) return "no business NPC";
var before = npc.WorldPosition;
foreach ( var target in npc.GameObject.Components.GetAll<Component.IDamageable>().ToArray() )
	target.OnDamage( new DamageInfo( 10000f, npc.GameObject, null ) );
var body = npc.GameObject.Components.Get<Rigidbody>();
if ( body.IsValid() ) body.ApplyImpulse( new Vector3( 800, 0, 200 ) * 90f );
await Task.Delay( 3000 );
return npc.IsValid() ? $"alive moved {npc.WorldPosition.Distance( before ):0}" : "removed";
