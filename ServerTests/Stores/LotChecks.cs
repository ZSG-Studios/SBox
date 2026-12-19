using DarkRPNext;

// Stores c9809791, the car lot display (R-32). DrnStoreLot is pure and runs as it is: bays, width, bollards with the
// entrance gap, and which cars show. The host refresh and the display car build are engine-bound and pinned as source.
static class LotChecks
{
	static string Read( string name ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );

	static string Body( string text, string signature )
	{
		var start = text.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = text.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? text[start..] : text[start..end];
	}

	static bool InOrder( string text, params string[] steps )
	{
		var at = 0;
		foreach ( var step in steps )
		{
			var i = text.IndexOf( step, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + step.Length;
		}
		return true;
	}

	internal static void Run( Action<bool, string> check )
	{
		check( DrnStoreLot.Bay( 0, 1 ) == (-320f, 0f) && DrnStoreLot.Bay( 0, 4 ) == (-320f, 450f) && DrnStoreLot.Bay( 3, 4 ) == (-320f, -450f)
			&& DrnStoreLot.Bay( 1, 3 ) == (-320f, 0f) && DrnStoreLot.Bay( 0, 2 ) == (-320f, 150f),
			"lot: bays park 320 behind the sign, 300 apart, in one row centred on it" );
		check( DrnStoreLot.Bay( -5, 4 ) == DrnStoreLot.Bay( 0, 4 ) && DrnStoreLot.Bay( 9, 4 ) == DrnStoreLot.Bay( 3, 4 )
			&& DrnStoreLot.Bay( 0, 0 ) == (-320f, 0f) && DrnStoreLot.Bay( 0, 99 ) == DrnStoreLot.Bay( 0, 12 ) && DrnStoreLot.Bay( 0, 12 ).Y == 1650f,
			"lot: the bay count is held to 1-12 and the index to the row" );
		check( DrnStoreLot.HalfWidth( 4 ) == 600f && DrnStoreLot.HalfWidth( 1 ) == 150f && DrnStoreLot.HalfWidth( 0 ) == 150f && DrnStoreLot.HalfWidth( 40 ) == 1800f,
			"lot: half width is 150 per bay" );
		var four = DrnStoreLot.Bollards( 4 );
		check( four.All( b => b.X == 90f ) && four.Select( b => b.Y ).SequenceEqual( new[] { 600f, 480f, 360f, 240f, 120f, -120f, -240f, -360f, -480f, -600f } ),
			"lot: bollards stand 90 in front, 120 apart from the left edge to the right, with no bollard where |y| < 120 (4 bays: only 0 is left open)" );
		check( Enumerable.Range( 1, 12 ).All( n => DrnStoreLot.Bollards( n ).All( b => MathF.Abs( b.Y ) >= 120f && MathF.Abs( b.Y ) <= DrnStoreLot.HalfWidth( n ) ) ),
			"lot: for every bay count the entrance stays open and no bollard stands past the row" );
		check( DrnStoreLot.Display( new[] { "a.car", "", "b.car", "a.car", null, "c.car", "d.car" }, 3 ).SequenceEqual( new[] { "a.car", "b.car", "c.car" } )
			&& DrnStoreLot.Display( null, 4 ).Count == 0 && DrnStoreLot.Display( new[] { "a.car", "b.car" }, 0 ).SequenceEqual( new[] { "a.car" } )
			&& DrnStoreLot.Display( Enumerable.Range( 0, 30 ).Select( i => $"c.{i}" ), 99 ).Count == 12,
			"lot: one car per bay, the first distinct non-empty ids in order" );

		var host = Read( "GameManager.StoreLot.Server.cs" );
		check( InOrder( Body( host, "private IReadOnlyList<string> StoreLotListed( StoreSpawn spawn )" ),
				"DrnStoreMode.Staffed => (spawn.Stock?.Stocked ?? Enumerable.Empty<string>()).Where( id => StoreCar( spawn, id ) is not null ),",
				"_ when DrnStoreRules.NpcSells( site.Mode ) => StoreCarIds( spawn ),", "_ => Enumerable.Empty<string>()", "return DrnStoreLot.Display( listed, lot.Bays );" )
			&& DrnStoreRules.NpcSells( DrnStoreMode.City ) && DrnStoreRules.NpcSells( DrnStoreMode.OwnerAway )
			&& !DrnStoreRules.NpcSells( DrnStoreMode.Grace ) && !DrnStoreRules.NpcSells( DrnStoreMode.Closed ) && !DrnStoreRules.NpcSells( DrnStoreMode.Staffed ),
			"lot: staff show their stocked cars the dealer still lists; the NPC shows its priced cars; grace and closed show none" );
		check( host.Contains( "private const float StoreLotRefreshSeconds = 2f;" )
			&& InOrder( Body( host, "private void AdvanceStoreLots()" ), "if ( sinceStoreLots < StoreLotRefreshSeconds ) return;",
				"var key = string.Join( \",\", shown );", "if ( key == spawn.LotShown && spawn.LotCars.All( x => x.IsValid() ) ) continue;", "ClearStoreLotCars( spawn );",
				"DrnStoreLot.Bay( bay, lot.Bays )", "if ( car is null ) continue;" )
			&& Read( "GameManager.Stores.Server.cs" ).Contains( "AdvanceStoreLots();" ),
			"lot: checked every 2 s; rebuilt only when the list changes or a display car is gone" );

		var build = Body( Read( "GameManager.StoreLot.cs" ), "private static GameObject BuildStoreLotCar(" );
		check( Read( "GameManager.StoreLot.cs" ).Contains( "private const string StoreLotFixtureTag = \"drn_fixture\";" )
			&& InOrder( build, "source = GameObject.Clone( prefab, new CloneConfig { Transform = pose, StartEnabled = false } );", "display.Tags.Add( StoreLotFixtureTag );",
				"foreach ( var renderer in source.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )", "child.Tags.Add( StoreLotFixtureTag );",
				"copy.Model = part;", "copy.Tint = renderer.Tint;", "child.Components.Create<ModelCollider>().Model = part;",
				"if ( parts == 0 )", "display.Destroy();", "return null;", "finally", "if ( source.IsValid() ) source.Destroy();" )
			&& !build.Contains( "source.Enabled = true" ) && !build.Contains( "source.NetworkSpawn" )
			&& System.Text.RegularExpressions.Regex.Matches( build, @"Components\.Create<" ).Count == 2,
			"lot: a display car copies only model renderers (model and tint), each with a collider, tagged drn_fixture; the prefab clone is never enabled and always destroyed; no renderers is no car" );
		var dev = Read( "GameManager.Stores.Dev.cs" );
		var tick = dev.IndexOf( "private void DevStoreLotTick(", StringComparison.Ordinal );
		var clear = dev.IndexOf( "private void DevClearStoreLot()", StringComparison.Ordinal );
		bool ClientOnly( int at ) => at > 0 && dev.LastIndexOf( "#if !SERVER", at, StringComparison.Ordinal ) > dev.LastIndexOf( "#endif", at, StringComparison.Ordinal );
		check( ClientOnly( tick ) && ClientOnly( clear ), "lot: the dev lot (DevStoreLotTick, DevClearStoreLot) is client-only" );
	}
}
