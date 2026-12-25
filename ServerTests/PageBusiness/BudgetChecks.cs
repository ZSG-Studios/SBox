namespace DarkRPNext.Client;

public partial class DrnCityPage
{
	private static DrnCityBudget Budget( bool mayor ) => new( 10_000, 5, 0, 20, 1000, mayor ? 7 : 8, "Sam", false, mayor, 300,
		new[] { new DrnCityBudgetLine( "group:medical", "All medical", 100 ) } );

	private static DrnCityPage Read( bool mayor )
	{
		Sent.All.Clear();
		var page = new DrnCityPage();
		page.OpenBudget();
		page.ReceiveBudget( page.budgetToken, Budget( mayor ) );
		GameTask.Pump();
		return page;
	}

	internal static void CheckBudget( Action<bool, string> check )
	{
		// B-29: read-only for everyone else; the change log is read after the budget.
		var page = Read( false );
		check( page.BudgetState() == DrnPage.Status.Ready && Sent.Count( "budget-log" ) == 1, "budget then log" );
		page.StartBudgetEdit();
		page.SaveBudget();
		check( !page.budgetEditing && Sent.Count( "budget-save" ) == 0, "only the Mayor edits" );
		page.ReceiveBudgetLog( page.budgetLogToken, new[] { new DrnCityBudgetChange( DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 7, "Sam", false, 5, 8,
			new[] { new DrnCityBudgetLineChange( "group:medical", "All medical", 100, 200 ) } ) } );
		check( page.budgetLog.Count == 1 && ChangeTitle( page.budgetLog[0] ) == "Sam changed the budget"
			&& ChangeDetail( page.budgetLog[0] ) == "Sales tax 5 → 8 % · All medical $100 → $200 · just now", "the public log: " + ChangeDetail( page.budgetLog[0] ) );

		page = Read( true );
		page.StartBudgetEdit();
		check( page.budgetEditing && page.taxDraft == "5" && page.budgetTargets.Count == 3, "the editor starts from the current figures, every fundable group listed" );
		foreach ( var bad in new[] { "21", "-1", "x" } )
		{
			page.EditTax( bad );
			page.SaveBudget();
			check( page.TaxError() == "Between 0 and 20 %", $"tax '{bad}' is out of bounds" );
		}
		page.EditTax( "8" );
		page.EditFunding( "group:medical", "1001" );
		page.SaveBudget();
		check( page.FundingError( "group:medical" ) == "Up to $1K" && Sent.Count( "budget-save" ) == 0, "a line over its limit is not sent" );
		page.EditFunding( "group:medical", "200" );
		page.SaveBudget();
		page.SaveBudget();
		var lines = (DrnCityBudgetLine[])Sent.Last( "budget-save" )[1];
		check( Sent.Count( "budget-save" ) == 1 && (int)Sent.Last( "budget-save" )[0] == 8 && lines.Length == 1 && lines[0].PerTick == 200, "one save with the tax and non-zero lines" );
		page.ReceiveBusinessResult( page.budgetSaveToken, DrnBusinessAction.Budget, DrnBusinessRefusal.None, "" );
		check( !page.budgetEditing && DrnNotify.Shown[^1].Title == "Budget saved. It applies from the next pay.", "saved, applies from the next pay" );

		page = Read( true );
		page.StartBudgetEdit();
		page.SaveBudget();
		RealTime.NowDouble += 7;
		page.TickBudget();
		check( page.BudgetStateTitle() == "Budget save unconfirmed" && page.BudgetState() == DrnPage.Status.Error, "a silent host is never shown as saved" );
	}
}
