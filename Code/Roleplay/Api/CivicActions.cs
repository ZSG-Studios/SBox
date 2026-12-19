#if !SERVER
using System;
using System.Collections.Generic;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

/// <summary>Explicit client actions for polls, elections and city laws.</summary>
public static partial class CivicActions
{
	private static bool CanReadCivicInfo() =>
		Networking.IsActive && !Game.IsOnMenu && Connection.Local is { } local && local.Id != Guid.Empty
		&& CityOverlay.HasLiveRecipient( GameManager.Current, local.Id );

	private static bool TryReadCivicInfo( Action read )
	{
		if ( !CanReadCivicInfo() ) return false;
		read();
		return true;
	}

	/// <summary>Read up to three active law IDs in enactment order, without opening any law.
	/// Dispose on page, language or visit change. A later exact lookup may find a repealed law.</summary>
	public static bool TryRequestLawChoices( int page, Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || page is < 1 or > 9999 || !CanReadCivicInfo() ) return false;
		return new LawChoicesRequest( page, receive ).TrySend( out request );
	}

	private sealed class LawChoicesRequest( int page, Action<IReadOnlyList<string>> receive )
		: InventoryActions.CatalogChoicesRequest( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.LawChoicesReply += ReceiveLaws;
			GameManager.ReadLawChoices( page, token );
		}

		protected override void Unsubscribe() => GameManager.LawChoicesReply -= ReceiveLaws;

		private void ReceiveLaws( Guid token, string first, string second, string third ) =>
			Reply( token, first, second, third, "" );
	}

	/// <summary>Request up to four active law IDs in enactment order. True means the page passed local validation.</summary>
	public static bool TryRequestLawIndex( int page )
	{
		if ( page is < 1 or > int.MaxValue / 4 || !CanReadCivicInfo() ) return false;
		GameManager.BrowseLawIndex( page );
		return true;
	}

	/// <summary>Request an active law by exact namespaced ID. True means local validation passed.</summary>
	public static bool TryRequestLaw( string id )
	{
		if ( !AddonMetadata.ValidId( id ) || !CanReadCivicInfo() ) return false;
		GameManager.ReadLawById( id );
		return true;
	}

	/// <summary>Request one law in enactment order. The host determines whether the page exists.</summary>
	public static bool TryRequestLawPage( int page )
	{
		if ( page < 1 || !CanReadCivicInfo() ) return false;
		GameManager.BrowseLaws( page );
		return true;
	}

	/// <summary>Request the current poll text without submitting a choice.</summary>
	public static void RequestCurrentPoll() => GameManager.Vote();

	/// <summary>Request poll text without casting a vote. True means local dispatch only.</summary>
	public static bool TryRequestCurrentPoll() => TryReadCivicInfo( RequestCurrentPoll );

	/// <summary>Request the latest advisory poll result if it is still available.</summary>
	public static void RequestPollResult() => GameManager.ReadPollResult();

	/// <summary>Request the latest poll result while in play. True means local dispatch only.</summary>
	public static bool TryRequestPollResult() => TryReadCivicInfo( RequestPollResult );

	/// <summary>Request the current election status without changing the caller's nomination.</summary>
	public static void RequestElectionStatus() => GameManager.ReadElectionStatus();

	/// <summary>Request election status while in play. True means local dispatch only.</summary>
	public static bool TryRequestElectionStatus() => TryReadCivicInfo( RequestElectionStatus );

	/// <summary>Explicitly request withdrawal of the caller's own nomination during nominations only.
	/// Invoke only after the player chooses to withdraw, never on menu open or a status read.</summary>
	public static void RequestNominationWithdrawal() => GameManager.WithdrawFromElection();
}
#endif
