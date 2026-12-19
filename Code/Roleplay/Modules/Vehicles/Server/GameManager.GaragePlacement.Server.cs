using DarkRPNext;

public sealed partial class GameManager
{
	private static int GarageParkingLimit( int limit, RpSettings settings ) => settings.ParkingLimit( limit );

	private int ParkedGarageUsage( long account ) => parkedVehicles.Values.Count( p => p.Account == account );

	internal bool HasActiveGarageRoom( long account, int limit, out int slots )
	{
		slots = limit < 0 ? -1 : Math.Max( 0, limit - ActiveGarageUsage( account ) );
		return slots != 0;
	}

	private static bool CountsTowardActiveLimit( FourWheelVehicle car, long account, GarageBindings bindings,
		PropProtection ledger, out bool bound )
	{
		bound = false;
		if ( !car.IsValid() || !car.Active ) return false;
		// A manually or startup-bound car consumes one slot even if the ledger also attributes it.
		bound = bindings?.AssignedTo( car, account ) == true;
		return bound || ledger?.AttributedTo( car.GameObject, account ) == true;
	}

	private int ActiveGarageUsage( long account, FourWheelVehicle exclude = null )
	{
		var bindings = GarageBindings.Get( Scene );
		var ledger = PropProtection.Get( Scene );
		return Scene.GetAllComponents<FourWheelVehicle>().Count( car =>
			!ReferenceEquals( car, exclude ) && CountsTowardActiveLimit( car, account, bindings, ledger, out _ ) );
	}

	private string ChangeGarage( Connection caller, Player player, IReadOnlyDictionary<string, string> models,
		Guid id, bool park, Func<bool> live, bool preview, IReadOnlyList<VehicleModel> catalog, RpSettings settings )
	{
		var account = (long)caller.SteamId;
		parkedVehicles.TryGetValue( id, out var saved );
		if ( park ? saved is not null : saved is null || saved.Account != account || !saved.Vehicle.IsValid() )
			return "blocked";
		var root = park ? Scene.Directory.FindByGuid( id ) : saved.Vehicle.GameObject;
		if ( !root.IsValid() || root.IsDestroyed || root.Id != id || root.Enabled != park ) return "blocked";
		var car = root.GetComponent<FourWheelVehicle>( true );
		if ( !live() || Scene.Directory.FindByGuid( id ) != root ) return "blocked";
		var owned = OwnedVehicle( car, caller, models, out var path, out var model );
		if ( model is null ) return "blocked";
		if ( !owned && GarageBindings.Get( Scene )?.MatchesIdentity( car, account, path, model ) != true )
			return "blocked";

		var pose = root.WorldTransform;
		var members = root.GetAllObjects( false ).ToArray();
		if ( !park && (!ReferenceEquals( saved.Vehicle, car ) || saved.ModelId != model || saved.Path != path || saved.Pose != pose
			|| !saved.Members.SequenceEqual( members )) ) return "blocked";

		if ( GarageBindings.Occupied( root ) ) return "occupied";
		if ( !owned ) return "blocked";
		var distance = player.WorldPosition.Distance( pose.Position );
		if ( !float.IsFinite( distance ) ) return "blocked";
		if ( distance > 256f ) return "too_far";

		var scene = Scene;
		var seat = car.Seat;
		if ( !seat.IsValid() ) return "blocked";
		var seatObject = seat.GameObject;
		var body = root.GetComponent<Rigidbody>( true );

		// Rollback may only toggle the original instance, never another car attached by a callback.
		bool OriginalCar() => ReferenceEquals( Scene, scene ) && scene.IsValid() && !scene.IsDestroyed
			&& root.IsValid() && !root.IsDestroyed && root.Id == id && ReferenceEquals( root.Root, root )
			&& ReferenceEquals( scene.Directory.FindByGuid( id ), root )
			&& car.IsValid() && ReferenceEquals( car.Scene, scene ) && ReferenceEquals( car.GameObject, root )
			&& root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() == 1
			&& ReferenceEquals( root.GetComponent<FourWheelVehicle>( true ), car );

		bool OriginalParts() => ReferenceEquals( car.Seat, seat ) && seat.IsValid() && seat.Enabled
			&& seatObject.IsValid() && !seatObject.IsDestroyed && ReferenceEquals( seat.GameObject, seatObject )
			&& ReferenceEquals( root.GetComponent<Rigidbody>( true ), body )
			&& root.GetAllObjects( false ).SequenceEqual( members );

		bool ApprovalCurrent()
		{
			var listings = VehicleListings.Get( Scene );
			if ( listings is null ) return false;
			if ( !preview ) return ReferenceEquals( models, listings.GarageModels() );
			return listings.InspectGarage( out var current ) is not null && ReferenceEquals( current, catalog );
		}

		// Report motion only after all other parking checks pass. Retrieval still requires a stopped body.
		var moving = false;
		bool ValidState( bool active, ParkedVehicle expected ) => live() && OriginalCar() && OriginalParts()
			&& root.Enabled == active && car.Active == active && (!active || seat.Active) && root.WorldTransform == pose
			&& ReferenceEquals( parkedVehicles.GetValueOrDefault( id ), expected )
			&& player.WorldPosition.Distance( pose.Position ) <= 256f
			&& OwnedVehicle( car, caller, models, out var current, out var currentModel ) && current == path && currentModel == model
			&& GarageBodyValid( car, members, active, out moving ) && (park || !moving);

		bool StillOwned() => ValidState( park, saved );

		string CommitRefusal( ParkedVehicle expected, BBox checkedBounds )
		{
			if ( !ApprovalCurrent() || !ValidState( !park, expected ) ) return "blocked";

			// Count the pending record on park. On retrieval count this car exactly once
			// even if scene enumeration has not yet caught up with the enable callback.
			var liveLimit = LimitsSystem.MaxVehicles;
			var overLimit = park
				? ParkedGarageUsage( account ) > GarageParkingLimit( liveLimit, settings )
				: liveLimit >= 0 && ActiveGarageUsage( account, car ) >= liveLimit;
			if ( !park && (!OriginalCar() || !SameGarageBounds( root.GetBounds(), checkedBounds )) ) return "blocked";
			if ( !ValidState( !park, expected ) || LimitsSystem.MaxVehicles != liveLimit ) return "blocked";
			return overLimit ? "limit" : null;
		}

		if ( !StillOwned() ) return "blocked";
		var limit = LimitsSystem.MaxVehicles;
		if ( park )
		{
			if ( ParkedGarageUsage( account ) >= GarageParkingLimit( limit, settings ) )
				return "limit";
			var bounds = root.GetBounds();
			if ( !ValidGarageBounds( bounds ) || !StillOwned() ) return "blocked";
			var refusal = GarageSpaceRefusal( bounds, root );
			if ( !ApprovalCurrent() || !OriginalCar() ) return "blocked";
			var currentBounds = root.GetBounds();
			if ( !SameGarageBounds( currentBounds, bounds )
				|| !StillOwned() || LimitsSystem.MaxVehicles != limit
				|| ParkedGarageUsage( account ) >= GarageParkingLimit( limit, settings ) ) return "blocked";
			if ( moving ) return "moving";
			if ( refusal is not null ) return refusal;
			if ( preview ) return "park_ready";
			// GetBounds reads enabled components. Pin the last verified active box before disabling.
			var pending = new ParkedVehicle( account, car, model, path, pose, currentBounds, members );
			parkedVehicles.Add( id, pending );
			var committed = false;
			try
			{
				root.Enabled = false;
				if ( CommitRefusal( pending, currentBounds ) is { } parkFailure ) return parkFailure;
				GarageBindings.Get( scene )?.RetireActiveReview( caller, car );
				committed = true;
				return "parked";
			}
			finally
			{
				if ( !committed && ReferenceEquals( parkedVehicles.GetValueOrDefault( id ), pending ) )
				{
					parkedVehicles.Remove( id );
					if ( OriginalCar() && !root.Enabled ) root.Enabled = true;
				}
			}
		}

		var space = GarageSpaceRefusal( saved.Bounds );
		if ( !ApprovalCurrent() || !StillOwned() ) return "blocked";
		if ( space is not null ) return space;

		limit = LimitsSystem.MaxVehicles;
		if ( !HasActiveGarageRoom( account, limit, out _ ) ) return "limit";
		if ( !StillOwned() || LimitsSystem.MaxVehicles != limit ) return "blocked";

		if ( preview ) return "retrieve_ready";

		// Keep the record until the very same object is active. No cloning or arbitrary coordinates.
		try
		{
			root.Enabled = true;
			if ( !ValidState( true, saved ) ) return "blocked";
			var enabledBounds = root.GetBounds();
			if ( !ValidGarageBounds( enabledBounds ) || !ValidState( true, saved ) ) return "blocked";

			// The saved box already passed clearance. Only a different live box needs another sweep.
			var refusal = SameGarageBounds( enabledBounds, saved.Bounds )
				? null : GarageSpaceRefusal( enabledBounds, root );
			if ( CommitRefusal( saved, enabledBounds ) is { } retrieveFailure ) return retrieveFailure;
			if ( refusal is not null ) return refusal;
			parkedVehicles.Remove( id );
			return "retrieved";
		}
		finally
		{
			if ( ReferenceEquals( parkedVehicles.GetValueOrDefault( id ), saved ) && OriginalCar() && root.Enabled )
				root.Enabled = false;
		}
	}

	private bool GarageBodyReady( FourWheelVehicle vehicle, GameObject[] members, bool active ) =>
		GarageBodyValid( vehicle, members, active, out var moving ) && !moving;

	private bool GarageBodyValid( FourWheelVehicle vehicle, GameObject[] members, bool active, out bool moving )
	{
		moving = false;
		var root = vehicle.GameObject;
		var body = root.GetComponent<Rigidbody>( true );
		if ( !vehicle.Enabled || !vehicle.Seat.IsValid() || vehicle.Seat.GameObject.Root != root
			|| !body.IsValid() || !body.Enabled || !root.WorldPosition.IsFinite || !root.WorldRotation.IsFinite
			|| root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() != 1
			|| root.GetComponentsInChildren<Rigidbody>( true ).Count() != 1
			|| GarageBindings.Occupied( root )
			|| root.GetComponentsInChildren<Joint>( true ).Any() ) return false;

		if ( members.Any( go => !go.IsValid() || go.IsDestroyed || go.Root != root || go.IsProxy ) ) return false;
		if ( !active ) return true;
		if ( !vehicle.Active || !body.Active || body.Joints.Any()
			|| root.GetComponentsInChildren<Collider>().Any( collider => collider.Joints.Any() ) ) return false;

		var linear = body.Velocity.Length;
		var angular = body.AngularVelocity.Length;
		if ( !float.IsFinite( linear ) || !float.IsFinite( angular ) ) return false;
		moving = linear > 1f || angular > 0.05f;
		return true;
	}

	private static bool SameGarageBounds( BBox current, BBox expected ) =>
		ValidGarageBounds( current ) && current.Center.Equals( expected.Center ) && current.Size.Equals( expected.Size )
		&& current.Mins.Equals( expected.Mins );

	private static bool ValidGarageBounds( BBox bounds ) =>
		bounds.Center.IsFinite && bounds.Size.IsFinite && bounds.Size.x > 0 && bounds.Size.y > 0
		&& bounds.Size.z > 0 && bounds.Size.Length <= 1024 && bounds.Mins.IsFinite;

	private string GarageSupportRefusal( BBox bounds, GameObject activeRoot )
	{
		var bottom = bounds.Center.WithZ( bounds.Mins.z );
		var ray = Scene.Trace.Ray( bottom + Vector3.Up * 4, bottom - Vector3.Up * 32 ).WithoutTags( "trigger" );
		// Test the support that will remain once the entire car is inactive.
		if ( activeRoot is not null ) ray = ray.IgnoreGameObjectHierarchy( activeRoot );
		var floor = ray.Run();
		if ( floor.StartedSolid ) return "obstructed";
		if ( !floor.Hit ) return "no_floor";
		if ( !floor.EndPosition.IsFinite || !float.IsFinite( floor.Normal.z ) ) return "blocked";
		return floor.Normal.z < 0.8f ? "steep_ground" : null;
	}

	private string GarageSpaceRefusal( BBox bounds, GameObject activeRoot = null )
	{
		if ( !ValidGarageBounds( bounds ) ) return "blocked";
		var support = GarageSupportRefusal( bounds, activeRoot );
		if ( support is not null ) return support;
		var center = bounds.Center;
		var hull = BBox.FromPositionAndSize( Vector3.Zero, bounds.Size );
		// Sweep up from the actual pose, never down into the supporting floor.
		var sweep = Scene.Trace.Box( hull, center, center + Vector3.Up ).WithoutTags( "trigger" );
		if ( activeRoot is not null ) sweep = sweep.IgnoreGameObjectHierarchy( activeRoot );
		var clearance = sweep.Run();
		return clearance.StartedSolid || clearance.Hit ? "obstructed" : null;
	}
}

namespace DarkRPNext
{
	internal static partial class GarageLimitPreview
	{
		static partial void Sample( ref int? limit ) => limit = LimitsSystem.MaxVehicles;
	}
}
