using System.Security.Cryptography;
using System.Text;

namespace DarkRPNext;

/// <summary>
/// Titles on units that became part of a whole building: each is released once and what the owner paid goes back to
/// their bank. A title nobody paid for (handed over or written by staff) pays nothing, so it cannot turn into money. The release row records the amount, so the host's startup repair pays it if the credit does not happen.
/// </summary>
internal static class PropertyConversion
{
	internal sealed record Converted( string Group, long Owner, int Paid, int LostGrants );

	/// <summary>Releases the retired titles and pays their owners back. pricePaid turns (account, acquisition transaction)
	/// into what was paid, or null when not on record; credit is Profiles.CreditOnce.</summary>
	internal static List<Converted> Run( PropertyJournal titles, IEnumerable<PropertyKey> retired,
		Func<long, Guid, int?> pricePaid, Func<long, int, Guid, bool> credit )
	{
		var done = new List<Converted>();
		foreach ( var key in retired )
		{
			if ( titles.Find( key ) is not { Owner: long owner } title ) continue;
			var paid = titles.LastAcquisition( key ) is { } bought && bought.Buyer == owner
				? pricePaid( owner, bought.TransactionId ) : null;
			var price = paid ?? 0;
			// From the title being given up, so a second start names the same release and receipt.
			var release = new Guid( SHA256.HashData( Encoding.UTF8.GetBytes( $"drn.building:{key.MapId}:{key.GroupId}:{title.Revision}" ) ).AsSpan( 0, 16 ) );
			var grants = title.Grants.Count;
			// Refused (a purchase in flight, a failed write): left for the next start.
			if ( !titles.ReleaseForConversion( title, release, price ) ) continue;
			if ( price > 0 ) credit( owner, price, release );
			done.Add( new( key.GroupId, owner, price, grants ) );
		}
		return done;
	}
}
