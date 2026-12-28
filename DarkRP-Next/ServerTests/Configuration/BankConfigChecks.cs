using DarkRPNext;
using Sandbox;

/// <summary>
/// Bank and ATM settings (Settings 32deea9): defaults, fee rounding, the zero-means-no-limit rules, ranges, and the
/// map-only Atms list (Position, Yaw and Label rules, the 32 cap, [] versus omitted).
/// </summary>
internal static class BankConfigChecks
{
	static bool Throws( Action action )
	{
		try { action(); return false; }
		catch ( Exception ) { return true; }
	}

	static RpSettings Map( string atmsJson ) => RpSettings.ForMap( "{}", "{\"Atms\":" + atmsJson + "}" );
	static string Atm( string body ) => "[{" + body + "}]";

	internal static void Run( Action<bool, string> check )
	{
		var d = RpSettings.Parse( "{}" );
		check( d.BankEnabled && d.StartingCash == 0 && d.BankDepositFeePercent == 0 && d.BankWithdrawFeePercent == 0
			&& d.BankTransferFeePercent == 0 && d.BankMaxPerTransaction == 0 && d.BankDailyLimit == 0 && d.AtmUseDistance == 96
			&& d.GiveCashDistance == 128,
			"bank defaults: Modules.Bank on, no starting cash, no fees, no limits, ATM use distance 96, give-cash distance 128" );
		// CLAUDE.md b1c65d9 and Settings 0704a2a: a death drops all carried cash by default; bank money never drops.
		check( d.CashDropOnDeathPercent == 100 && d.CashDroppedOnDeath( 237 ) == 237 && d.CashDroppedOnDeath( 0 ) == 0,
			"by default a death drops all carried cash" );

		// Starting loadout (Settings 0704a2a, user decisions a34fd4d and 87c2061): physics gun and tool gun only.
		check( d.StartingLoadoutEnabled && d.StartingLoadout.SequenceEqual( new[] { "weapons/physgun/physgun.prefab", "weapons/toolgun/toolgun.prefab" } ),
			"the default starting loadout is on and is exactly the physics gun then the tool gun" );
		check( RpSettings.Parse( """{"StartingLoadoutEnabled":false}""" ).StartingLoadout is null
			&& RpSettings.Parse( """{"StartingLoadout":[]}""" ).StartingLoadout is { Count: 0 },
			"StartingLoadoutEnabled false gives null (Sandbox's own list); [] gives no starting weapons" );
		check( RpSettings.Parse( """{"StartingLoadout":["weapons/toolgun/toolgun.prefab","weapons/physgun/physgun.prefab"]}""" ).StartingLoadout
			.SequenceEqual( new[] { "weapons/toolgun/toolgun.prefab", "weapons/physgun/physgun.prefab" } ),
			"a configured starting loadout keeps its order (hotbar order)" );
		foreach ( var bad in new[] { "\"/weapons/a.prefab\"", "\"weapons/../a.prefab\"", "\"weapons\\\\a.prefab\"", "\"c:weapons/a.prefab\"", "\"weapons//a.prefab\"",
			"\"weapons/a b.prefab\"", "\"weapons/a.vmdl\"", "\".prefab\"", "\"\"", "1", "\"" + new string( 'a', 114 ) + ".prefab\"" } )
			check( Throws( () => RpSettings.Parse( "{\"StartingLoadout\":[" + bad + "]}" ) ), $"StartingLoadout refuses {bad[..Math.Min( bad.Length, 24 )]}" );
		check( !Throws( () => RpSettings.Parse( "{\"StartingLoadout\":[\"" + new string( 'a', 113 ) + ".prefab\"]}" ) )
			&& Throws( () => RpSettings.Parse( """{"StartingLoadout":["weapons/a.prefab","WEAPONS/A.prefab"]}""" ) )
			&& Throws( () => RpSettings.Parse( "{\"StartingLoadout\":[" + string.Join( ",", Enumerable.Range( 0, 17 ).Select( i => $"\"w/{i}.prefab\"" ) ) + "]}" ) )
			&& !Throws( () => RpSettings.Parse( "{\"StartingLoadout\":[" + string.Join( ",", Enumerable.Range( 0, 16 ).Select( i => $"\"w/{i}.prefab\"" ) ) + "]}" ) )
			&& Throws( () => RpSettings.Parse( """{"StartingLoadoutEnabled":"yes"}""" ) ),
			"StartingLoadout: paths up to 120 characters, unique in any case, at most 16; the switch is a boolean" );
		check( !RpSettings.Parse( """{"Modules":{"Bank":false}}""" ).BankEnabled, "Modules.Bank can be switched off" );

		check( RpSettings.Fee( 101, 10 ) == 10 && RpSettings.Fee( 199, 1 ) == 1 && RpSettings.Fee( 1, 50 ) == 0 && RpSettings.Fee( 100, 50 ) == 50,
			"fees round down" );
		check( RpSettings.Fee( 0, 10 ) == 0 && RpSettings.Fee( -100, 10 ) == 0 && RpSettings.Fee( 100, 0 ) == 0 && RpSettings.Fee( 100, -5 ) == 0,
			"a fee is never negative: zero or negative amount or percent gives 0" );
		check( RpSettings.Fee( int.MaxValue, 50 ) == int.MaxValue / 2 && RpSettings.Fee( int.MaxValue, 100 ) == int.MaxValue,
			"a fee on the largest amount does not overflow" );

		check( d.WithinTransactionLimit( int.MaxValue ) && d.WithinDailyLimit( long.MaxValue / 2, int.MaxValue ),
			"a zero per-transaction or daily limit means no limit" );
		var capped = RpSettings.Parse( """{"BankMaxPerTransaction":500,"BankDailyLimit":1000}""" );
		check( capped.WithinTransactionLimit( 500 ) && !capped.WithinTransactionLimit( 501 ),
			"the per-transaction limit includes its own value and refuses one more" );
		check( capped.WithinDailyLimit( 600, 400 ) && !capped.WithinDailyLimit( 600, 401 ) && !capped.WithinDailyLimit( 1000, 1 ),
			"the daily limit counts what was already spent today" );
		var share = RpSettings.Parse( """{"CashDropOnDeathPercent":25}""" );
		check( share.CashDroppedOnDeath( 103 ) == 25 && share.CashDroppedOnDeath( 0 ) == 0
			&& RpSettings.Parse( """{"CashDropOnDeathPercent":100}""" ).CashDroppedOnDeath( 103 ) == 103
			&& RpSettings.Parse( """{"CashDropOnDeathPercent":0}""" ).CashDroppedOnDeath( 103 ) == 0,
			"the death drop is the configured share of carried cash, rounded down; 100% drops all, 0% drops none" );

		foreach ( var (field, max) in new[] { ("BankDepositFeePercent", 50), ("BankWithdrawFeePercent", 50), ("BankTransferFeePercent", 50),
			("CashDropOnDeathPercent", 100), ("StartingCash", 1_000_000_000), ("BankMaxPerTransaction", 1_000_000_000), ("BankDailyLimit", 1_000_000_000) } )
			check( !Throws( () => RpSettings.Parse( $"{{\"{field}\":{max}}}" ) ) && Throws( () => RpSettings.Parse( $"{{\"{field}\":{max + 1L}}}" ) )
				&& Throws( () => RpSettings.Parse( $"{{\"{field}\":-1}}" ) ), $"{field} accepts 0–{max} and refuses both sides" );
		check( !Throws( () => RpSettings.Parse( """{"AtmUseDistance":48}""" ) ) && !Throws( () => RpSettings.Parse( """{"AtmUseDistance":256}""" ) )
			&& Throws( () => RpSettings.Parse( """{"AtmUseDistance":47}""" ) ) && Throws( () => RpSettings.Parse( """{"AtmUseDistance":257}""" ) ),
			"AtmUseDistance accepts 48–256" );
		check( !Throws( () => RpSettings.Parse( """{"GiveCashDistance":48}""" ) ) && !Throws( () => RpSettings.Parse( """{"GiveCashDistance":512}""" ) )
			&& Throws( () => RpSettings.Parse( """{"GiveCashDistance":47}""" ) ) && Throws( () => RpSettings.Parse( """{"GiveCashDistance":513}""" ) ),
			"GiveCashDistance accepts 48–512" );

		// Atms: map files only.
		check( Throws( () => RpSettings.Parse( """{"Atms":[]}""" ) ), "Atms is refused in the operator file" );
		check( d.ConfiguredAtms is null && RpSettings.ForMap( "{}", "{}" ).ConfiguredAtms is null,
			"leaving Atms out keeps ConfiguredAtms null, so the map's built-in list applies" );
		check( Map( "[]" ).ConfiguredAtms is { Count: 0 } && AtmDefaults.Resolve( Map( "[]" ), "any.map" ).Count == 0,
			"Atms [] means no ATMs on the map, even where a built-in list exists" );
		var one = Map( Atm( "\"Position\":[1,2,3],\"Yaw\":-90,\"Label\":\"  Bank  \"" ) ).ConfiguredAtms;
		check( one is { Count: 1 } && one[0].Position == new Vector3( 1, 2, 3 ) && one[0].Yaw == -90 && one[0].Label == "Bank",
			"an ATM keeps its position and yaw, and its label is trimmed" );
		check( Map( Atm( "\"Position\":[0,0,0],\"Label\":\"   \"" ) ).ConfiguredAtms[0] is { Label: null, Yaw: 0 },
			"a blank label is no label; yaw defaults to 0" );
		check( !Throws( () => Map( Atm( "\"Position\":[1000000,-1000000,0],\"Yaw\":360" ) ) )
			&& Throws( () => Map( Atm( "\"Position\":[1000001,0,0]" ) ) ) && Throws( () => Map( Atm( "\"Position\":[0,0]" ) ) )
			&& Throws( () => Map( Atm( "\"Position\":[0,0,\"1\"]" ) ) ) && Throws( () => Map( Atm( "\"Yaw\":0" ) ) )
			&& Throws( () => Map( Atm( "\"Position\":[0,0,0],\"Yaw\":360.5" ) ) ) && Throws( () => Map( Atm( "\"Position\":[0,0,0],\"Yaw\":-361" ) ) ),
			"Position needs three numbers within ±1000000 and is required; Yaw stays within -360 to 360" );
		check( !Throws( () => Map( Atm( "\"Position\":[0,0,0],\"Label\":\"" + new string( 'x', 32 ) + "\"" ) ) )
			&& Throws( () => Map( Atm( "\"Position\":[0,0,0],\"Label\":\"" + new string( 'x', 33 ) + "\"" ) ) )
			&& Throws( () => Map( Atm( "\"Position\":[0,0,0],\"Label\":\"a\\u0007b\"" ) ) )
			&& Throws( () => Map( Atm( "\"Position\":[0,0,0],\"Colour\":1" ) ) ),
			"a label is at most 32 characters with no control characters; unknown ATM fields are refused" );
		string List( int n ) => "[" + string.Join( ",", Enumerable.Repeat( "{\"Position\":[0,0,0]}", n ) ) + "]";
		check( Map( List( RpSettings.MaxAtms ) ).ConfiguredAtms.Count == 32 && Throws( () => Map( List( RpSettings.MaxAtms + 1 ) ) ),
			"a map lists at most 32 ATMs" );
	}
}
