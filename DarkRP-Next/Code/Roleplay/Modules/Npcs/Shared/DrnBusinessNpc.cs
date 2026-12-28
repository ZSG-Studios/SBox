using Sandbox.Npcs;
using Sandbox.Npcs.Schedules;

namespace DarkRPNext;

/// <summary>
/// The fallback staff NPC for every business (Docs/Business-Plan.md): clerk, doctor, paramedic, mechanic, teller,
/// greeter, dispatcher. It stands at its post facing <see cref="Yaw"/>: it never wanders, flees or fights. When a
/// living player steps up in front of it (within <see cref="GreetDistance"/>), it turns to face them and says its
/// <see cref="Greeting"/> once to that player only (<see cref="Greeted"/>; HUD draws it in our own look-at style, never the
/// engine subtitle panel), again only after <see cref="RegreetSeconds"/>; when they leave it turns back to its post.
/// It takes no damage and refuses the physgun. It is also a city fixture (<c>drn_fixture</c>), so Physics Safety ghosts
/// pushing props and vehicles around it (its <c>ProtectFixtures</c> setting, on by default). Owners add their own <c>IPressable</c> beside it (Stores' counter
/// use, Places' DrnNpcPost). Put it on a prefab with Sandbox's NPC rig (NavMeshAgent, Senses/Navigation/Animation/Speech
/// layers, CitizenNpcAnimator, citizen renderer, NpcOutfits) in place of the rig's own NPC component; Assets ships one
/// prefab per role under <c>prefabs/drn/npc/outfit_&lt;role&gt;.prefab</c>.
/// </summary>
[Title( "DarkRP Next Business NPC" ), Category( "DarkRP Next" ), Icon( "storefront" )]
public sealed class DrnBusinessNpc : BaseNpc
{
	/// <summary>City fixture tag (DrnWorldPickups.FixtureTag).</summary>
	public const string FixtureTag = "drn_fixture";

	/// <summary>The business role this NPC stands in for: a BusinessPolicy NpcOutfit id such as clerk or doctor. Synced, so clients can label the NPC (<see cref="DrnNpcLabels"/>).</summary>
	[Property, Sync( SyncFlags.FromHost )] public string Role { get; set; } = "clerk";

	/// <summary>World yaw in degrees the NPC faces at its post. NaN keeps the rotation it was placed with.</summary>
	[Property] public float Yaw { get; set; } = float.NaN;

	/// <summary>How close (flat distance, world units) a player must come in front of the NPC to be greeted. 0 turns greeting off.</summary>
	[Property, Group( "Customers" )] public float GreetDistance { get; set; } = 180f;

	/// <summary>The line said to a new customer, or null for the role's default (<see cref="DefaultGreeting"/>). Empty says nothing. Up to 96 characters.</summary>
	[Property, Group( "Customers" )] public string Greeting { get; set; }

	/// <summary>Seconds before the same player is greeted again.</summary>
	[Property, Group( "Customers" )] public float RegreetSeconds { get; set; } = 90f;

	/// <summary>Widest angle, in degrees either side of the post's facing, at which a player still counts as "in front".</summary>
	private const float FrontAngle = 100f;
	private const float ScanSeconds = 0.3f;

	private GameObject customer;
	private RealTimeSince sinceScan;
	private readonly Dictionary<Guid, RealTimeSince> greeted = new();

	public override string Faction => Factions.Citizen;

	/// <summary>Default greeting for a role: a short English line, or "" for none.</summary>
	public static string DefaultGreeting( string role ) => role switch
	{
		"greeter" => "Welcome! Ask me if you're looking for somewhere.",
		"teller" => "Hello. How can I help with your account?",
		"permits" => "Hello. Need a permit or licence?",
		"clerk" => "Hi there. Take a look.",
		"mechanic" => "Here for your car?",
		"dispatcher" => "Got parcels waiting, if you're working.",
		"doctor" => "Hello. How are you feeling?",
		"nurse" => "Hi. The doctor can see you.",
		"police_officer" => "Police front desk. How can I help?",
		_ => ""
	};

	// Peaceful and fearless: it never reacts to threats, so it never leaves its post.
	protected override void SetupRelationships() { }

	// A business NPC takes no damage of any kind. Safeguard does the same on a dedicated server; this also holds where
	// its server scripts don't run, and whatever its fixture setting says (Business-Plan §5: invulnerable).
	protected override void OnDamaging( IDamageable.DamageEvent damage ) => damage.Cancelled = true;

	protected override void OnStart()
	{
		base.OnStart();
		GameObject.Tags.Add( FixtureTag );
		GameObject.Tags.Add( "physgun_disabled" ); // Sandbox's physgun refusal tag
		// The engine knocks an NPC down when something shoves or strikes it hard enough for its mass, damage or not. A very
		// heavy body is never that, so no car, prop or push moves it. Walking sets its velocity, so mass doesn't change that.
		if ( GetComponent<Rigidbody>() is { } body && body.IsValid() ) body.MassOverride = 1_000_000f;
		FacePost();
	}

	protected override BaseSchedule SelectSchedule()
	{
		if ( !customer.IsValid() ) FacePost();
		return GetSchedule<IdleSchedule>();
	}

	protected override void Think()
	{
		base.Think();
		if ( IsProxy || sinceScan < ScanSeconds ) return;
		sinceScan = 0;
		var next = NearestCustomer();
		if ( next == customer ) return;
		customer = next;
		if ( customer.IsValid() )
		{
			Animation?.SetLookTarget( customer );
			Greet( customer );
		}
		else
		{
			Animation?.ClearLookTarget();
			FacePost();
		}
	}

	/// <summary>Host only: turn to face <see cref="Yaw"/>. Call after changing it.</summary>
	public void FacePost()
	{
		if ( IsProxy || !float.IsFinite( Yaw ) ) return;
		WorldRotation = Rotation.FromYaw( Yaw );
	}

	// The nearest living player standing in front of the post, close enough to be served.
	private GameObject NearestCustomer()
	{
		if ( !(GreetDistance > 0f) ) return null;
		var at = WorldPosition;
		var facing = (float.IsFinite( Yaw ) ? Rotation.FromYaw( Yaw ) : WorldRotation).Forward.WithZ( 0 ).Normal;
		var cosFront = MathF.Cos( FrontAngle * MathF.PI / 180f );
		GameObject best = null;
		var bestDistance = float.MaxValue;
		foreach ( var player in Scene.GetAll<Player>() )
		{
			if ( !player.IsValid() || !player.Active || player.Health <= 0 ) continue;
			var offset = player.WorldPosition - at;
			if ( MathF.Abs( offset.z ) > 96f ) continue;
			var flat = offset.WithZ( 0 );
			var distance = flat.Length;
			if ( distance > GreetDistance || distance >= bestDistance ) continue;
			if ( distance > 1f && Vector3.Dot( flat / distance, facing ) < cosFront ) continue;
			best = player.GameObject;
			bestDistance = distance;
		}
		return best;
	}

	/// <summary>Client: this NPC greeted the local player with this line. HUD shows it under the NPC's name, up close.</summary>
	public static event Action<DrnBusinessNpc, string> Greeted;

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void SendGreeting( string line )
	{
		if ( Application.IsDedicatedServer || string.IsNullOrWhiteSpace( line ) || line.Length > 96 ) return;
		Greeted?.Invoke( this, line );
	}

	private void Greet( GameObject who )
	{
		var line = Greeting ?? DefaultGreeting( Role );
		if ( string.IsNullOrWhiteSpace( line ) || line.Length > 96 ) return;
		if ( greeted.TryGetValue( who.Id, out var since ) && since < RegreetSeconds ) return;
		greeted[who.Id] = 0;
		if ( greeted.Count > 64 )
			foreach ( var old in greeted.Where( x => x.Value > RegreetSeconds ).Select( x => x.Key ).ToList() ) greeted.Remove( old );
		// Only the greeted player hears it, in DarkRP Next's own look-at style (HUD draws it), never the engine subtitle panel.
		if ( who.Components.Get<Player>()?.Network.Owner is not { } owner || !Connection.All.Contains( owner ) ) return;
		using ( Rpc.FilterInclude( owner ) ) SendGreeting( line );
	}
}
