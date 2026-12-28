using DarkRPNext;

public sealed partial class GameManager
{
	private readonly ClinicConfig clinic = new();
	private readonly Dictionary<long, double> clinicReadyAt = new();
	private readonly Queue<long> clinicOrder = new();
	private double lastTreatment;
	private bool clinicLoadAttempted;

	private bool ClinicHost() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& OwnsActiveScene() && !Scene.IsEditor && RpConfig.Current?.Enabled( "Characters" ) == true;

	internal bool TryReadClinic( bool french, out string label, out Vector3 position, out int radius )
	{
		label = null;
		position = default;
		radius = 0;
		if ( !ClinicHost() ) return false;
		if ( !clinicLoadAttempted )
		{
			clinicLoadAttempted = true;
			if ( !clinic.TryReload( out var error ) ) { Log.Warning( error ); return false; }
		}
		if ( !clinic.Enabled || !ClinicHost() ) return false;

		MapInstance current = null;
		foreach ( var map in Scene.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsValid() || map.Scene != Scene || !map.Active || !map.UseMapFromLaunch || !map.IsLoaded ) continue;
			if ( current is not null ) return false;
			current = map;
		}
		if ( !ClinicHost() || !current.IsValid() || current.MapName != clinic.MapId
			|| !current.GameObject.IsValid() || current.GameObject.IsDestroyed || !current.GameObject.Active ) return false;

		label = clinic.GetLabel( french );
		position = clinic.Position;
		radius = clinic.Radius;
		return true;
	}

	internal bool TryReadNearestClinic( Vector3 origin, bool french, out string label, out Vector3 position, out int radius )
	{
		if ( TryReadClinic( french, out _, out _, out _ )
			&& TrySelectClinic( origin, french, out var site ) )
		{
			label = site.Label;
			position = site.Position;
			radius = clinic.Radius;
			return true;
		}
		label = null;
		position = default;
		radius = 0;
		return false;
	}

	// Resolve only after TryReadClinic has validated the launch map and loaded both sites.
	private bool TrySelectClinic( Vector3 origin, bool french,
		out (string Label, Vector3 Position, string Directions, double Distance) site )
	{
		site = default;
		var distance = origin.Distance( clinic.Position );
		if ( !double.IsFinite( distance ) || distance < 0 ) return false;
		if ( clinic.HasAnnex )
		{
			var alternate = origin.Distance( clinic.AnnexPosition );
			if ( !double.IsFinite( alternate ) || alternate < 0 ) return false;
			if ( alternate < distance )
			{
				site = (clinic.GetAnnexLabel( french ), clinic.AnnexPosition, clinic.GetAnnexDirections( french ), alternate);
				return true;
			}
		}
		site = (clinic.GetLabel( french ), clinic.Position, clinic.GetDirections( french ), distance);
		return true;
	}

	internal bool TryReadClinicDirections( bool french, out string directions )
	{
		directions = TryReadClinic( french, out _, out _, out _ ) ? clinic.GetDirections( french ) : null;
		return directions is not null;
	}

	internal bool TryReadNearestClinicDirections( Vector3 origin, bool french, out string directions )
	{
		directions = null;
		if ( !TryReadClinic( french, out _, out _, out _ )
			|| !TrySelectClinic( origin, french, out var site ) ) return false;
		directions = site.Directions;
		return directions is not null;
	}

	partial void ClinicDirectory( Connection owner, bool french, ref string message )
	{
		if ( !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		if ( !TryReadClinic( french, out var primary, out _, out _ )
			|| !ProfileReady( owner ) || sessions[owner.Id] != session
			|| !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner ) ) return;

		// At most two sites with 48-character labels and 80-character directions.
		var text = french ? $"Site principal — {primary}" : $"Primary — {primary}";
		if ( clinic.GetDirections( french ) is { Length: > 0 } directions ) text += $" — {directions}";
		if ( clinic.HasAnnex )
		{
			text += (french ? " | Annexe — " : " | Annex — ") + clinic.GetAnnexLabel( french );
			if ( clinic.GetAnnexDirections( french ) is { Length: > 0 } hint ) text += $" — {hint}";
		}
		message = text;
	}

	partial void ClinicCommand( Connection owner, bool treat, bool french, double now, ref string message )
	{
		if ( !double.IsFinite( now ) || now < 0 || !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		var account = owner.SteamId.Value;
		if ( account <= 0 || !TryReadClinic( french, out _, out _, out var radius )
			|| !ProfileReady( owner ) || sessions[owner.Id] != session || owner.SteamId.Value != account
			|| !owner.IsActive || !ReferenceEquals( Connection.Find( owner.Id ), owner ) ) return;

		var player = FindLivePlayer( owner );
		if ( !player.IsValid() || !player.Active || player.Scene != Scene || player.GameObject.IsDestroyed
			|| player.Network.Owner != owner || !IsCurrentPlayerData( player.PlayerData, owner ) ) return;
		var health = player.Health;
		var maximum = player.MaxHealth;
		if ( !TrySelectClinic( player.WorldPosition, french, out var site ) ) return;
		var label = site.Label;
		var distance = site.Distance;
		if ( !float.IsFinite( health ) || !float.IsFinite( maximum ) || health < 1 || health > maximum ) return;

		if ( now < lastTreatment ) return;
		var wait = Math.Max( 0, clinicReadyAt.GetValueOrDefault( account ) - now );
		var next = Math.Min( maximum, health + clinic.HealPoints );
		if ( !treat )
		{
			var gain = next - health;
			message = french ? $"{label} — soin +{gain}, attente {Math.Ceiling( wait )} s."
				: $"{label} — treatment +{gain}, wait {Math.Ceiling( wait )}s.";
			if ( distance > radius )
			{
				message += french ? $" Distance {Math.Ceiling( distance )}, rayon {radius}."
					: $" Distance {Math.Ceiling( distance )}, radius {radius}.";
				if ( site.Directions is { Length: > 0 } directions ) message += $" {directions}";
			}
			else if ( wait == 0 && gain > 0 )
				message += french ? " Soin gratuit avec rp treat fr" : " Free treatment with rp treat";
			return;
		}

		if ( distance > radius )
		{
			message = french ? $"{label} — distance {Math.Ceiling( distance )}, rayon {radius}."
				: $"{label} — distance {Math.Ceiling( distance )}, radius {radius}.";
			return;
		}
		if ( wait > 0 )
		{
			message = french ? $"{label} — réessayez dans {Math.Ceiling( wait )} s."
				: $"{label} — try again in {Math.Ceiling( wait )}s.";
			return;
		}
		if ( health == maximum )
		{
			message = french ? $"{label} — santé maximale." : $"{label} — already at full health.";
			return;
		}

		var deadline = now + clinic.CooldownSeconds;
		if ( !(next > health) || !double.IsFinite( deadline ) || deadline <= now ) return;

		// One immutable cooldown per scene keeps deadlines in successful treatment order.
		// Prune only on a new success so status reads are inert and reconnects keep their deadline.
		while ( clinicOrder.Count > 0 && clinicReadyAt[clinicOrder.Peek()] <= now )
			clinicReadyAt.Remove( clinicOrder.Dequeue() );

		player.Health = next;
		lastTreatment = now;
		clinicReadyAt[account] = deadline;
		clinicOrder.Enqueue( account );
		message = french ? $"{label} — santé après soin {next}/{maximum}."
			: $"{label} — health after treatment {next}/{maximum}.";
	}
}
