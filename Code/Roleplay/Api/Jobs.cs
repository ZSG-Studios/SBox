namespace DarkRPNext.Api;

/// <summary>Built-in session job identifiers.</summary>
public enum JobId { Citizen = 1, Courier = 2 }

/// <summary>Display information for a selectable job.</summary>
public sealed record JobInfo( JobId Id, string Name, string Description );

/// <summary>Public roleplay entry points.</summary>
public static partial class Rp
{
	/// <summary>Built-in jobs in menu order. Availability is decided by the server.</summary>
	public static partial class Jobs
	{
		/// <summary>Canonical content ID for a built-in role, or null for an unknown value.</summary>
		public static string GetCanonicalId( JobId id ) => id switch
		{
			JobId.Citizen => "drn.citizen",
			JobId.Courier => "drn.courier",
			_ => null
		};

		/// <summary>Enumerates the built-in jobs in menu order.</summary>
		public static IEnumerable<JobInfo> GetAll()
		{
			yield return new( JobId.Citizen, "Citizen", "Leave courier work and cancel your route." );
			yield return new( JobId.Courier, "Courier", "Mark a destination and deliver a parcel." );
		}
	}
}
