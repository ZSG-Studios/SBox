using DarkRPNext.Api;

namespace DarkRPNext;

internal sealed partial class Profiles
{
	/// <summary>
	/// Admit existing profiles together on the serialized owner thread. No creation or callbacks
	/// during publication. A disconnect during recovery revokes the claim and aborts the batch.
	/// Storage exceptions propagate after releasing the batch's claims.
	/// </summary>
	internal bool TryOpenExisting( (long Account, Guid Session)[] requested )
	{
		if ( requested is not { Length: > 0 and <= 64 } || exclusiveWrite || busy.Count != 0
			|| store is not ProfileJournal journal ) return false;

		var plan = requested.ToArray();
		var accounts = new HashSet<long>();
		var sessions = new HashSet<Guid>();
		foreach ( var (account, session) in plan )
		{
			if ( account <= 0 || session == Guid.Empty || !accounts.Add( account ) || !sessions.Add( session )
				|| IsPropertyBlocked( account ) || owners.ContainsKey( account ) || ready.ContainsKey( session )
				|| owners.ContainsValue( session ) ) return false;
		}

		var staged = new Profile[plan.Length];
		var published = false;
		exclusiveWrite = true;
		try
		{
			foreach ( var (account, session) in plan )
				owners.Add( account, session );

			var loaded = journal.LoadMany( plan.Select( entry => entry.Account ).ToArray() );
			for ( int i = 0; i < plan.Length; i++ )
			{
				var (account, session) = plan[i];
				var profile = loaded[account];
				if ( profile is null || !profile.ValidFor( account ) || IsPropertyBlocked( account )
					|| owners.GetValueOrDefault( account ) != session ) return false;
				staged[i] = profile with { Job = JobId.Citizen };
			}

			for ( int i = 0; i < plan.Length; i++ )
				ready.Add( plan[i].Session, staged[i] );

			published = true;
			return true;
		}
		finally
		{
			if ( !published )
			{
				foreach ( var (account, session) in plan )
					Close( account, session );
			}
			exclusiveWrite = false;
		}
	}
}
