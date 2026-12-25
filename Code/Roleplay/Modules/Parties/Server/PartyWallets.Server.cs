using DarkRPNext;

/// <summary>
/// Carried money of the members of the viewer's own party, for that viewer's party state only: a player in no party, and
/// anyone who left or was kicked, gets nothing. <c>cash</c> answers null for a member whose money must not be shown.
/// </summary>
internal static class PartyWallets
{
	internal static IReadOnlyDictionary<long, int> For( PartyBook book, long viewer, Func<long, int?> cash )
	{
		var wallets = new Dictionary<long, int>();
		foreach ( var member in book.PartyOf( viewer )?.Members ?? Array.Empty<PartyMemberRecord>() )
			if ( cash( member.Account ) is { } amount ) wallets[member.Account] = amount;
		return wallets;
	}
}
