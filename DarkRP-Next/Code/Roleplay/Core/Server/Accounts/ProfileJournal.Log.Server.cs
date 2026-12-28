using System.Linq;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Money and item movements: every committed journal row and linked transfer. Replay of saved rows doesn't come
/// through here, only new writes. Accounts names no other module, so the activity log listens to <see cref="Moved"/>.
/// </summary>
internal abstract partial class ProfileJournal
{
	/// <summary>Action, account, other account (0 = none), detail.</summary>
	internal static event System.Action<string, long, long, string> Moved;

	partial void LogRow( Entry entry )
	{
		// The row is already written: a fault here must not fail the payment.
		try { Row( entry ); }
		catch ( System.Exception e ) { Log.Warning( $"[drn.logs] Journal row not logged: {e.Message}" ); }
	}

	partial void LogLinked( LinkedIntent pair )
	{
		try { Linked( pair ); }
		catch ( System.Exception e ) { Log.Warning( $"[drn.logs] Transfer not logged: {e.Message}" ); }
	}

	private static void Row( Entry entry )
	{
		var e = entry;
		var action = e.Version switch
		{
			1 => e.Credit > 0 ? "bank credit" : "account opened",
			2 => "purchase",
			3 => "property payment",
			4 => "item removed",
			5 => $"cash {(CashKinds)(e.CashKind ?? 0)}".ToLowerInvariant(),
			6 => "purchase",
			8 => "items received",
			9 => "processing",
			_ => $"journal v{e.Version}"
		};
		var detail = $"{(e.ProductId is null ? "" : e.ProductId + " ")}{(e.Items is null ? "" : e.Items + " ")}"
			+ $"{(e.Amount is > 0 ? $"amount ${e.Amount} " : "")}{(e.Fee is > 0 ? $"fee ${e.Fee} " : "")}"
			+ $"{(e.Credit > 0 ? $"credit ${e.Credit} " : "")}{(e.Debit is > 0 ? $"debit ${e.Debit} " : "")}"
			+ $"bank ${e.Balance}{(e.Cash is { } cash ? $" cash ${cash}" : "")} receipt {e.Receipt:N}";
		Moved?.Invoke( action, e.Account, 0, detail );
	}

	private static void Linked( LinkedIntent pair )
	{
		if ( pair.Business is { } business )
		{
			var moves = string.Join( ", ", pair.Legs.Select( l => $"{l.Before.Account} {l.Delta:+#;-#;0}{(l.Cash ? " cash" : "")}" ) );
			Moved?.Invoke( "business money", business.Actor, pair.Legs.FirstOrDefault( l => l.Before.Account != business.Actor )?.Before.Account ?? 0,
				$"business {business.Business}, kind {business.Kind}; {moves}; receipt {pair.Receipt:N}" );
			return;
		}
		if ( pair.Pair is not { } transfer ) return;
		var sent = -(long)transfer.Debit.Delta;
		Moved?.Invoke( "transfer", transfer.Debit.Before.Account, transfer.Credit.Before.Account,
			$"${transfer.Credit.Delta}{(transfer.Cash ? " cash" : " bank")}{(sent > transfer.Credit.Delta ? $", fee ${sent - transfer.Credit.Delta}" : "")}; receipt {pair.Receipt:N}" );
	}
}
