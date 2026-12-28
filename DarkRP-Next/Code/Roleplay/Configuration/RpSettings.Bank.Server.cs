using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>One configured ATM: where it stands, which way it faces (yaw in degrees) and an optional short label.</summary>
public sealed record AtmSite( Vector3 Position, float Yaw, string Label );

// Bank and ATM rules. Server owns balances, counters and journals; this only says what operators allowed.
public sealed partial class RpSettings
{
	/// <summary>Most ATMs one map may list.</summary>
	public const int MaxAtms = 32;
	/// <summary>Longest accepted ATM label, after trimming.</summary>
	public const int AtmLabelMaxLength = 32;

	/// <summary>Cash a new profile carries. With Modules.Bank off it is added to <see cref="StartingBalance"/> as the single balance.</summary>
	public int StartingCash => values[nameof( StartingCash )];
	/// <summary>Whole percent (0–50) of an ATM deposit charged as a fee, rounded down. Zero is free.</summary>
	public int BankDepositFeePercent => values[nameof( BankDepositFeePercent )];
	/// <summary>Whole percent (0–50) of an ATM withdrawal charged as a fee, rounded down. Zero is free.</summary>
	public int BankWithdrawFeePercent => values[nameof( BankWithdrawFeePercent )];
	/// <summary>Whole percent (0–50) of a bank transfer charged to the sender on top of the amount, rounded down; the receiver gets the full amount and the fee leaves the economy. Zero is free.</summary>
	public int BankTransferFeePercent => values[nameof( BankTransferFeePercent )];
	/// <summary>Largest single ATM deposit, withdrawal or transfer. Zero is unlimited.</summary>
	public int BankMaxPerTransaction => values[nameof( BankMaxPerTransaction )];
	/// <summary>Withdrawals (without their fee) plus transfers sent (with their fee), per player per UTC day. Deposits do not count. Zero is unlimited.</summary>
	public int BankDailyLimit => values[nameof( BankDailyLimit )];
	/// <summary>Whole percent (0–100) of carried cash dropped on death as a pickup, rounded down. Default 100 (all of it); zero keeps it all. Bank money is never dropped.</summary>
	public int CashDropOnDeathPercent => values[nameof( CashDropOnDeathPercent )];
	/// <summary>Farthest a player may stand from an ATM, in world units, for any ATM request.</summary>
	public int AtmUseDistance => values[nameof( AtmUseDistance )];
	/// <summary>Farthest apart, in world units, two players may be for one to give the other cash.</summary>
	public int GiveCashDistance => values[nameof( GiveCashDistance )];

	/// <summary>True when players have separate cash and bank balances. False falls back to one balance.</summary>
	public bool BankEnabled => Enabled( "Bank" );

	/// <summary>Fee for an ATM action of <paramref name="amount"/> at <paramref name="percent"/>, rounded down. Never negative.</summary>
	public static int Fee( int amount, int percent ) =>
		amount <= 0 || percent <= 0 ? 0 : (int)Math.Min( int.MaxValue, (long)amount * percent / 100 );

	/// <summary>True when <paramref name="amount"/> is within the per-transaction cap (zero means no cap).</summary>
	public bool WithinTransactionLimit( int amount ) => BankMaxPerTransaction == 0 || amount <= BankMaxPerTransaction;

	/// <summary>True when <paramref name="spentToday"/> plus <paramref name="amount"/> stays within the daily cap (zero means no cap).</summary>
	public bool WithinDailyLimit( long spentToday, int amount ) => BankDailyLimit == 0 || spentToday + amount <= BankDailyLimit;

	/// <summary>Cash dropped on death from <paramref name="cash"/>, rounded down.</summary>
	public int CashDroppedOnDeath( int cash ) => Fee( cash, CashDropOnDeathPercent );

	private IReadOnlyList<AtmSite> atms;

	/// <summary>ATMs set by the map file, or null when it names none (use <see cref="AtmDefaults.ForMap"/>). Empty means no ATMs.</summary>
	public IReadOnlyList<AtmSite> ConfiguredAtms => atms;

	private static AtmSite ReadAtm( JsonElement entry, int index )
	{
		var where = $"Atms[{index}]";
		if ( entry.ValueKind != JsonValueKind.Object ) throw new JsonException( $"{where} must be an object." );
		Vector3? position = null;
		float yaw = 0;
		string label = null;
		foreach ( var field in Fields( entry, where ) )
		{
			switch ( field.Name )
			{
				case "Position":
					if ( field.Value.ValueKind != JsonValueKind.Array || field.Value.GetArrayLength() != 3 )
						throw new JsonException( $"{where}.Position must be [x, y, z]." );
					var axes = new float[3];
					var i = 0;
					foreach ( var axis in field.Value.EnumerateArray() )
					{
						if ( axis.ValueKind != JsonValueKind.Number || !axis.TryGetDouble( out var value )
							|| !double.IsFinite( value ) || Math.Abs( value ) > 1_000_000 )
							throw new JsonException( $"{where}.Position needs finite numbers from -1000000 to 1000000." );
						axes[i++] = (float)value;
					}
					position = new Vector3( axes[0], axes[1], axes[2] );
					break;
				case "Yaw":
					if ( field.Value.ValueKind != JsonValueKind.Number || !field.Value.TryGetDouble( out var degrees )
						|| !double.IsFinite( degrees ) || degrees < -360 || degrees > 360 )
						throw new JsonException( $"{where}.Yaw must be a number from -360 to 360." );
					yaw = (float)degrees;
					break;
				case "Label":
					if ( field.Value.ValueKind == JsonValueKind.Null ) { label = null; break; }
					if ( field.Value.ValueKind != JsonValueKind.String ) throw new JsonException( $"{where}.Label must be a string." );
					label = field.Value.GetString().Trim();
					if ( label.Length > AtmLabelMaxLength )
						throw new JsonException( $"{where}.Label must be at most {AtmLabelMaxLength} characters." );
					foreach ( var c in label )
						if ( char.IsControl( c ) ) throw new JsonException( $"{where}.Label must not contain control characters." );
					if ( label.Length == 0 ) label = null;
					break;
				default:
					throw new JsonException( $"Unknown field {where}.{field.Name}." );
			}
		}
		if ( position is null ) throw new JsonException( $"{where} requires Position." );
		return new AtmSite( position.Value, yaw, label );
	}

	private static IReadOnlyList<AtmSite> ReadAtms( JsonElement value, bool mapLayer )
	{
		if ( !mapLayer )
			throw new JsonException( "Atms belongs in a map file (darkrp/maps/<map>.json), not settings.json." );
		if ( value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaxAtms )
			throw new JsonException( $"Atms must be an array of up to {MaxAtms} ATMs." );
		var list = new List<AtmSite>();
		foreach ( var entry in value.EnumerateArray() ) list.Add( ReadAtm( entry, list.Count ) );
		return list.AsReadOnly();
	}

	private static bool SameAtms( IReadOnlyList<AtmSite> a, IReadOnlyList<AtmSite> b )
	{
		if ( a is null || b is null ) return a is null && b is null;
		if ( a.Count != b.Count ) return false;
		for ( var i = 0; i < a.Count; i++ )
			if ( a[i] != b[i] ) return false;
		return true;
	}

	private static string DescribeAtms( IReadOnlyList<AtmSite> list ) => list is null ? "map default" : list.Count.ToString();

	internal string DescribeBank()
	{
		static string Cap( int value ) => value == 0 ? "unlimited" : value.ToString();
		var mode = BankEnabled ? "cash and bank" : "single balance (Modules.Bank disabled)";
		return $"Active bank policy · {mode}"
			+ $"\nStartingCash = {StartingCash} · StartingBalance (bank) = {StartingBalance}"
			+ $"\nFees · deposit {BankDepositFeePercent}% · withdraw {BankWithdrawFeePercent}% · transfer {BankTransferFeePercent}%"
			+ $"\nBankMaxPerTransaction = {Cap( BankMaxPerTransaction )} · BankDailyLimit = {Cap( BankDailyLimit )}"
			+ $"\nCashDropOnDeathPercent = {CashDropOnDeathPercent} · AtmUseDistance = {AtmUseDistance} · GiveCashDistance = {GiveCashDistance}"
			+ $"\nAtms = {DescribeAtms( atms )}";
	}
}

/// <summary>Built-in ATM positions for known maps, used when a map file has no "Atms" list.</summary>
public static class AtmDefaults
{
	private static readonly Dictionary<string, AtmSite[]> maps = new( StringComparer.Ordinal )
	{
		// Street ATMs from Downtown's R1 survey (Docs/Downtown/Sites.md, ad3b2a95): yaw is the wall's outward normal. Jobs Office
		// is still "check" there (moved in after a deep trace, not re-measured). The bank's own ATM belongs to the teller (Places & NPCs).
		["thieves.rpdowntown3t"] = new[]
		{
			new AtmSite( new Vector3( -1832, 461, 0 ), 90, "Parker Hardware" ),
			new AtmSite( new Vector3( -3320, 2557, 0 ), -90, "Ammonation" ),
			new AtmSite( new Vector3( -784, 461, -1 ), 90, "Corner Shop" ),
			new AtmSite( new Vector3( 672, 1885, 0 ), 90, "Jobs Office" ),
			new AtmSite( new Vector3( -2462, 1322, 0 ), -90, "Spawn Corner" ),
		}
	};

	/// <summary>The built-in list for a normalized map ID, or an empty list for unknown maps.</summary>
	public static IReadOnlyList<AtmSite> ForMap( string mapId ) =>
		mapId is not null && maps.TryGetValue( mapId, out var list ) ? Array.AsReadOnly( list ) : Array.Empty<AtmSite>();

	/// <summary>The map file's list when it has one, otherwise the built-in list for the map.</summary>
	public static IReadOnlyList<AtmSite> Resolve( RpSettings settings, string mapId ) =>
		settings?.ConfiguredAtms ?? ForMap( mapId );
}
