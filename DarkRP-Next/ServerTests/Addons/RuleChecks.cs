namespace DarkRPNext
{
	using CityExamples;

	public static class RuleChecks
	{
		public static void Example( string boardId )
		{
			var rules = new DenyRuleRegistry<NoticeRead>();
			Check( MarketNoticeRule.TryRegister( rules, out var handle ), "Example registration" );
			Check( !MarketNoticeRule.TryRegister( rules, out _ ), "Example duplicate" );
			var updating = new NoticeRead( boardId, true );
			Check( rules.Evaluate( updating ) == new RuleDenial( "quayside.market_update", false ), "Market update" );
			var ready = updating with { MarketBeingUpdated = false };
			Check( rules.Evaluate( ready ) is null, "Finished update" );
			Check( rules.Evaluate( updating with { BoardId = "library.returns" } ) is null, "Other board" );
			Check( rules.TryRegister( "city.closed", 200, _ => true, out var closed ), "Second rule" );
			Check( rules.Evaluate( ready ) == new RuleDenial( "city.closed", false ), "Abstention cannot bypass veto" );
			closed.Dispose();
			handle.Dispose();
			Check( rules.Evaluate( updating ) is null, "Example unload" );
		}

		private static void Check( bool ok, string name )
		{
			if ( !ok ) throw new Exception( name );
		}

		public static void Run()
		{
			var rules = new DenyRuleRegistry<int>();
			Check( rules.Evaluate( 1 ) is null, "Empty registry" );
			foreach ( var id in new[] { null, "", "missing", "a.B", "a.b.c", "a.1", "a." + new string( 'a', 33 ) } )
				Check( !rules.TryRegister( id, 0, _ => true, out var invalid ) && invalid is null, "Invalid ID" );
			Check( !rules.TryRegister( "demo.rule", 0, null, out _ ), "Missing callback" );

			foreach ( var reverse in new[] { false, true } )
			{
				var calls = new List<string>();
				var handles = new List<IDisposable>();
				var entries = new[] { ("x.last", int.MaxValue), ("x.b", 5), ("x.a", 5), ("x.first", int.MinValue) };
				foreach ( var (id, order) in reverse ? entries.Reverse() : entries )
				{
					Check( rules.TryRegister( id, order, value => {
						calls.Add( id );
						return id == "x.b" && value == 42;
					}, out var handle ), "Registration" );
					handles.Add( handle );
				}
				Check( !rules.TryRegister( "x.b", -1, _ => false, out var duplicate ) && duplicate is null, "Duplicate" );
				Check( rules.Evaluate( 42 ) == new RuleDenial( "x.b", false ), "First veto" );
				Check( string.Join( ",", calls ) == "x.first,x.a,x.b", "Order or short circuit" );
				calls.Clear();
				Check( rules.Evaluate( 0 ) is null && calls.Count == 4, "Abstention" );
				foreach ( var handle in handles ) handle.Dispose();
			}

			Check( rules.TryRegister( "x.fail", 0, _ => throw new Exception( "private detail" ), out var fault ), "Fault setup" );
			Check( rules.TryRegister( "x.later", 1, _ => true, out var later ), "Later setup" );
			Check( rules.Evaluate( 0 ) == new RuleDenial( "x.fail", true ), "Fault must veto" );
			fault.Dispose();
			Check( rules.Evaluate( 0 ) == new RuleDenial( "x.later", false ), "Revocation" );
			Check( rules.TryRegister( "x.first", 0, _ => { later.Dispose(); return false; }, out var first ), "Snapshot setup" );
			Check( rules.Evaluate( 0 ) == new RuleDenial( "x.later", false ) && rules.Evaluate( 0 ) is null, "Snapshot boundary" );
			first.Dispose();

			int callsAfterReload = 0;
			IDisposable stale = null;
			for ( int i = 0; i < 32; i++ )
			{
				Check( rules.TryRegister( "demo.reload", 0, _ => { callsAfterReload++; return true; }, out var active ), "Reload" );
				stale?.Dispose();
				Check( rules.Evaluate( 0 ) == new RuleDenial( "demo.reload", false ), "Stale handle" );
				active.Dispose();
				Check( rules.Evaluate( 0 ) is null && callsAfterReload == i + 1, "Leaked callback" );
				stale = active;
			}
		}
	}
}
