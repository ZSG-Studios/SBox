using DarkRPNext;

static class TransferRules
{
	internal static void Run( Action<bool, string> check )
	{
		var a = new AccountPosition( 1, 0, 500, Guid.Empty );
		var b = new AccountPosition( 2, 0, 200, Guid.Empty );
		var receipt = Guid.NewGuid();
		var pair = Transfer.Plan( a, b, 500, receipt );
		check( pair.Valid && pair.Debit.Delta == -500 && pair.Credit.Delta == 500
			&& pair.Debit.After.Balance == 0 && pair.Credit.After.Balance == 700, "balanced full transfer" );
		check( pair.Debit.After.Receipt == receipt && pair.Credit.After.Receipt == receipt
			&& pair.Debit.After.Sequence == 1 && pair.Credit.After.Sequence == 1, "paired receipt" );
		foreach ( int amount in new[] { int.MinValue, -1, 0, 501, int.MaxValue } )
			check( Transfer.Plan( a, b, amount, receipt ) is null, "reject amount " + amount );
		check( Transfer.Plan( a, a with { Balance = 15 }, 1, receipt ) is null, "same account" );
		check( Transfer.Plan( a, b with { Account = 0 }, 1, receipt ) is null, "missing recipient" );
		check( Transfer.Plan( a, b, 1, Guid.Empty ) is null, "empty receipt" );
		check( Transfer.Plan( a, b with { Balance = int.MaxValue }, 1, receipt ) is null, "credit overflow" );
		check( Transfer.Plan( a with { Sequence = int.MaxValue, Receipt = Guid.NewGuid() }, b, 1, receipt ) is null, "sequence overflow" );
		var max = Transfer.Plan( a with { Balance = int.MaxValue }, b with { Balance = 0 }, int.MaxValue, receipt );
		check( max.Valid && max.Credit.After.Balance == int.MaxValue, "maximum legal transfer" );

		var history = new TransferHistory();
		check( !history.Add( pair with { Credit = pair.Credit with { Delta = 499 } } ) && !history.Contains( receipt ), "reject unbalanced pair" );
		check( history.Add( pair ) && !history.Add( pair ), "reject repeated transfer" );
		check( !history.Add( Transfer.Plan( a with { Account = 3 }, b with { Account = 4 }, 1, receipt ) ), "global receipt reuse" );
		check( !history.Add( Transfer.Plan( a, b with { Account = 4 }, 1, Guid.NewGuid() ) ) && history.For( 4 ) is null, "sequence conflict leaves neither leg" );
	}
}
