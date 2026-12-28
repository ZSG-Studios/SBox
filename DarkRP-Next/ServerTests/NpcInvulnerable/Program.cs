// B-33. The engine's own reading of these (damage cancel, the physgun tag, knockdown by mass) is seen only in the editor.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}

	var npc = new Npc { Body = new Rigidbody() };
	npc.Start();
	Check( npc.BaseStarted && npc.Faced, "the engine start runs and the NPC faces its post" );
	Check( npc.GameObject.Tags.Contains( "fixture" ), "it is marked as a fixture, so Safeguard protects it" );
	Check( npc.GameObject.Tags.Contains( "physgun_disabled" ), "the physgun refuses it" );
	Check( npc.Body.MassOverride >= 100_000f, "too heavy for a shove or a strike to knock down" );

	foreach ( var amount in new[] { 1f, 100f, 100000f } )
	{
		var hit = new IDamageable.DamageEvent { Damage = amount };
		npc.Hurt( hit );
		Check( hit.Cancelled, $"{amount} damage is cancelled" );
	}

	var bodiless = new Npc();
	bodiless.Start();
	Check( bodiless.GameObject.Tags.Contains( "physgun_disabled" ), "an NPC with no body still starts" );

	Console.WriteLine( $"NpcInvulnerable: {passed} checks passed" );
} );

public sealed partial class Npc
{
	public void Start() => OnStart();
	public void Hurt( IDamageable.DamageEvent damage ) => OnDamaging( damage );
}

public abstract class NpcBase
{
	public const string FixtureTag = "fixture";
	public GameObject GameObject { get; } = new();
	public Rigidbody Body;
	public bool BaseStarted, Faced;
	protected T GetComponent<T>() where T : class => Body as T;
	protected void FacePost() => Faced = true;
	protected virtual void OnStart() => BaseStarted = true;
	protected virtual void OnDamaging( IDamageable.DamageEvent damage ) { }
}

public sealed class GameObject { public HashSet<string> Tags { get; } = new(); }
public sealed class Rigidbody { public float MassOverride; public bool IsValid() => true; }
public static class IDamageable { public sealed class DamageEvent { public float Damage; public bool Cancelled; } }
