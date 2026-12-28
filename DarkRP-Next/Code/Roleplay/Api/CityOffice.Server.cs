namespace DarkRPNext.Api;

/// <summary>The elected Mayor at the moment of the read. <paramref name="Name"/> is empty when they are offline.</summary>
public sealed record CityMayorInfo( long Account, string Name, int TermSecondsLeft );

/// <summary>
/// A city department: a city-owned business that is not a store (Hospital, EMS, Police, City Hall, city services).
/// <paramref name="Head"/> is the appointed head's SteamID64, or 0 when the Mayor heads it themself.
/// </summary>
public sealed record CityDepartmentInfo( string BusinessId, string Name, string HeadRoleId, string HeadRoleName, long Head, string HeadName );

/// <summary>Implemented by Business: who heads each department, and the Mayor's appointments. Register with
/// <see cref="Rp.CityOffice.SetAppointments"/>. Called on the host's game thread only, with the Mayor already checked.</summary>
internal interface ICityAppointments
{
	IEnumerable<CityDepartmentInfo> Departments();
	DrnBusinessRefusal Appoint( long mayor, string businessId, Connection target );
	DrnBusinessRefusal Dismiss( long mayor, string businessId );
}

public static partial class Rp
{
	/// <summary>
	/// The elected Mayor's office, for compiled server modules and addons (Business applies the budget with it, the City
	/// budget page and department heads go through it). Host only: every call answers "no Mayor" or
	/// <see cref="DrnBusinessRefusal.Unavailable"/> elsewhere. The election itself stays in Voting; this only reads the
	/// office holder and routes appointments to Business. Recheck <see cref="IsMayor"/> right before each action.
	/// </summary>
	public static class CityOffice
	{
		private static ICityAppointments appointments;
		private static readonly List<Action<long, long>> observers = new();

		/// <summary>The Mayor in office (SteamID64), or 0 with no Mayor, an ended term, or off the host.</summary>
		public static long MayorAccount( Scene scene ) => CurrentManager( scene )?.CityHead ?? 0;

		/// <summary>Read the Mayor in office. Returns false and null when there is none.</summary>
		public static bool TryGetMayor( Scene scene, out CityMayorInfo mayor )
		{
			mayor = null;
			var manager = CurrentManager( scene );
			var account = manager?.CityHead ?? 0;
			if ( account == 0 ) return false;
			var name = Online( account )?.DisplayName ?? "";
			mayor = new CityMayorInfo( account, name, manager.MayorTermSecondsLeft );
			return true;
		}

		/// <summary>True when <paramref name="actor"/> is connected and is the Mayor in office now.</summary>
		public static bool IsMayor( Connection actor )
		{
			if ( actor is null || !actor.IsActive || !Connection.All.Contains( actor ) ) return false;
			var head = MayorAccount( Game.ActiveScene );
			return head != 0 && actor.SteamId.Value == head;
		}

		/// <summary>
		/// Called on the host's game thread when the Mayor changes: (previous, current), either may be 0. Fires on an
		/// election, the end of a term and the Mayor leaving. Dispose the handle on unload.
		/// </summary>
		public static IDisposable ObserveMayor( Action<long, long> changed )
		{
			ArgumentNullException.ThrowIfNull( changed );
			observers.Add( changed );
			return new Handle( () => observers.Remove( changed ) );
		}

		/// <summary>Every city department and its head. Empty when Business is unavailable.</summary>
		public static IReadOnlyList<CityDepartmentInfo> GetDepartments( Scene scene )
		{
			if ( CurrentManager( scene ) is null || appointments is null ) return Array.Empty<CityDepartmentInfo>();
			try { return Array.AsReadOnly( appointments.Departments().ToArray() ); }
			catch ( Exception e ) { Log.Warning( $"City departments unavailable: {e.Message}" ); return Array.Empty<CityDepartmentInfo>(); }
		}

		/// <summary>
		/// The Mayor appoints <paramref name="target"/> head of a department (its rank 0 role). Business validates the
		/// department, the target and their other memberships. <see cref="DrnBusinessRefusal.NotMayor"/> when
		/// <paramref name="mayor"/> isn't the Mayor in office now.
		/// </summary>
		public static DrnBusinessRefusal Appoint( Connection mayor, string businessId, Connection target )
		{
			if ( CurrentManager( Game.ActiveScene ) is null || appointments is null ) return DrnBusinessRefusal.Unavailable;
			if ( !IsMayor( mayor ) ) return DrnBusinessRefusal.NotMayor;
			if ( target is null || !target.IsActive || !Connection.All.Contains( target ) ) return DrnBusinessRefusal.NotOnline;
			return Guard( () => appointments.Appoint( mayor.SteamId.Value, businessId, target ) );
		}

		/// <summary>The Mayor removes a department's appointed head; the Mayor heads it again.</summary>
		public static DrnBusinessRefusal Dismiss( Connection mayor, string businessId )
		{
			if ( CurrentManager( Game.ActiveScene ) is null || appointments is null ) return DrnBusinessRefusal.Unavailable;
			if ( !IsMayor( mayor ) ) return DrnBusinessRefusal.NotMayor;
			return Guard( () => appointments.Dismiss( mayor.SteamId.Value, businessId ) );
		}

		/// <summary>Business registers its appointments here once. Dispose to unregister.</summary>
		internal static IDisposable SetAppointments( ICityAppointments source )
		{
			ArgumentNullException.ThrowIfNull( source );
			appointments = source;
			return new Handle( () => { if ( ReferenceEquals( appointments, source ) ) appointments = null; } );
		}

		internal static void RaiseMayorChanged( long previous, long current )
		{
			foreach ( var observer in observers.ToArray() )
			{
				try { observer( previous, current ); }
				catch ( Exception e ) { Log.Warning( $"Mayor observer failed: {e.Message}" ); }
			}
		}

		private static DrnBusinessRefusal Guard( Func<DrnBusinessRefusal> act )
		{
			try { return act(); }
			catch ( Exception e ) { Log.Warning( $"City appointment failed: {e.Message}" ); return DrnBusinessRefusal.Unavailable; }
		}

		private static Connection Online( long account ) =>
			Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == account );

		private static GameManager CurrentManager( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene )
				return null;
			return GameManager.Get( scene );
		}

		private sealed class Handle( Action release ) : IDisposable
		{
			private Action pending = release;
			public void Dispose() { pending?.Invoke(); pending = null; }
		}
	}
}

/// <summary>Raises <see cref="Rp.CityOffice.ObserveMayor"/> on the host when the office holder changes, including a
/// term that ends without an event (the office is read live from Voting).</summary>
internal sealed class CityOfficeSystem : GameObjectSystem<CityOfficeSystem>
{
	private long last;

	public CityOfficeSystem( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 4, Advance, "City office" );
	}

	private void Advance()
	{
		if ( !Networking.IsHost || Scene != Game.ActiveScene ) return;
		var now = Rp.CityOffice.MayorAccount( Scene );
		if ( now == last ) return;
		var previous = last;
		last = now;
		Rp.CityOffice.RaiseMayorChanged( previous, now );
	}
}
