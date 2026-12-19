// Discard reason codes (Server v2 83d30ccf): one DrnDiscardRefusal per short result, picked on the host in a fixed order.
// The host discard path needs sessions and settings, so it is pinned as source; the Client suite runs the receiver.
internal static class DiscardReasonChecks
{
	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var next = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( next < 0 ) return false;
			at = next + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check, Func<string, string> source )
	{
		var host = source( "GameManager.InventoryDiscard.Server" );
		var shared = source( "GameManager.InventoryDiscard" );

		check( InOrder( shared, "public enum DrnDiscardRefusal", "None = 0,", "Disabled = 1,", "Protected = 2,", "Locked = 3,", "NotOwned = 4,",
				"AmountChanged = 5,", "OverLimit = 6,", "Unavailable = 7," ),
			"discard reasons: the sent values never renumber (None 0 to Unavailable 7)" );

		check( InOrder( host, "private void DiscardInventory(", "if ( StopDisabledDiscard( job ) ) return;",
				"var refusal = quantity > DiscardLimit( settings ) ? DrnDiscardRefusal.OverLimit",
				": expectedCount is int reviewed && (reviewed <= 0 || held != reviewed) ? DrnDiscardRefusal.AmountChanged",
				": session.ProtectedDiscards?.Contains( id ) == true ? DrnDiscardRefusal.Locked",
				": held < quantity || held - EquippedUnits( caller, id ) < quantity ? DrnDiscardRefusal.NotOwned",
				": inventoryDiscards.Count >= MaxPendingDiscards || profile.Sequence > int.MaxValue - 1 - quantity ? DrnDiscardRefusal.Unavailable",
				": DrnDiscardRefusal.None;", "if ( refusal != DrnDiscardRefusal.None )", "FinishDiscard( job, refusal );" ),
			"discard reasons: Disabled or Protected first, then one of OverLimit, AmountChanged, Locked, NotOwned, Unavailable, in that order" );

		check( InOrder( host, "private bool StopDisabledDiscard( PendingDiscard job )",
				"var disabled = !settings.Enabled( \"InventoryDiscard\" );", "var serverProtected = !settings.CanDiscardProduct( job.Product );",
				"if ( !disabled && !serverProtected ) return false;",
				"(int)(job.Removed >= job.Quantity ? DrnDiscardRefusal.None : disabled ? DrnDiscardRefusal.Disabled : DrnDiscardRefusal.Protected) );" ),
			"discard reasons: a stopped discard says Disabled (or Protected) only while fewer units were removed than asked" );

		check( InOrder( host, "private void FinishDiscard( PendingDiscard job, DrnDiscardRefusal refusal = DrnDiscardRefusal.None )",
				"if ( refusal == DrnDiscardRefusal.None && job.Removed < job.Quantity ) refusal = DrnDiscardRefusal.AmountChanged;",
				"ReceiveInventoryDiscard( job.Caller.Id, job.Request, job.Product, job.Removed, remaining, (int)refusal );" ),
			"discard reasons: a short result with no reason is sent as AmountChanged, so a short result always has one" );

		check( InOrder( shared, "private void ReceiveInventoryDiscard( Guid recipient, Guid request, string id, int removed, int remaining, int reason = 0 )",
				"|| !Enum.IsDefined( (DrnDiscardRefusal)reason ) ) return;",
				"InventoryDiscardResult?.Invoke( request, id, removed, remaining );",
				"InventoryDiscardOutcome?.Invoke( request, id, removed, remaining, (DrnDiscardRefusal)reason );" ),
			"discard reasons: the client drops an undefined code, and InventoryDiscardOutcome fires right after InventoryDiscardResult" );
	}
}
