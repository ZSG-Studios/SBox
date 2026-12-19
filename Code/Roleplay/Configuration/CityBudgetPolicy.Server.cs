using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// City budget settings (<c>darkrp/city-budget.json</c>): the sales tax and its bounds, the funding the city pays
/// each pay tick when no Mayor has set a budget, the largest line a Mayor may set, and the treasury's one-time
/// opening grant. A budget line targets one business id (drn.hospital) or a whole group (group:medical).
/// </summary>
internal sealed class CityBudgetPolicy
{
	internal static CityBudgetPolicy Defaults { get; } = new();

	internal int SalesTaxPercent { get; private set; } = 0;
	internal int TaxMin { get; private set; } = 0;
	internal int TaxMax { get; private set; } = 20;
	/// <summary>The most one budget line may pay per tick.</summary>
	internal int MaxLinePerTick { get; private set; } = 5000;
	/// <summary>The largest line, or for the rewards line (city.rewards, a daily cap) RewardsDailyCapMax.</summary>
	internal int LineMax( string target ) => target == DrnBusinessRules.RewardsLine ? RewardsDailyCapMax
		: DrnBusinessRules.TryWageLine( target, out _, out _ ) ? MaxSalary : MaxLinePerTick;

	/// <summary>The highest public salary (per pay) a Mayor may give a city department role (lines wage:&lt;department&gt;/&lt;role&gt;).</summary>
	internal int MaxSalary { get; private set; } = 1000;
	/// <summary>Most salary lines a budget may hold (they don't count toward MaxLines).</summary>
	internal int MaxSalaryLines { get; private set; } = 48;

	/// <summary>Lines counted toward MaxLines: funding and the rewards cap, not salaries.</summary>
	internal static int FundingCount( IEnumerable<(string Target, int PerTick)> lines ) =>
		lines.Count( l => !DrnBusinessRules.TryWageLine( l.Target, out _, out _ ) );

	/// <summary>Most lines a budget may hold.</summary>
	internal int MaxLines { get; private set; } = 16;
	/// <summary>Money the treasury opens with, granted once (journaled) the first time it is read.</summary>
	internal int OpeningTreasury { get; private set; } = 25000;
	/// <summary>A Mayor's budget ends with their term; the default applies again until the next one sets theirs.</summary>
	internal bool ResetOnNewMayor { get; private set; } = true;
	/// <summary>Daily cap on rewards the treasury pays (budget line city.rewards) when the budget in force has no such line.</summary>
	internal int RewardsDailyCap { get; private set; } = 2000;
	/// <summary>The highest daily rewards cap a Mayor may set.</summary>
	internal int RewardsDailyCapMax { get; private set; } = 5000;

	internal IReadOnlyList<(string Target, int PerTick)> DefaultLines { get; private set; } = new[]
	{
		("drn.police", 600), ("drn.cityhall", 250), ("drn.hospital", 400), ("drn.ems", 300)
	};

	internal static bool ValidTarget( string target ) =>
		target is not null && (DrnBusinessRules.TryWageLine( target, out var wageBusiness, out var wageRole )
			? BusinessPolicy.ValidId( wageBusiness ) && BusinessPolicy.ValidServiceId( wageRole )
			: target.StartsWith( DrnBusinessRules.GroupPrefix, StringComparison.Ordinal )
				? Enum.TryParse<DrnBusinessGroup>( target[DrnBusinessRules.GroupPrefix.Length..], true, out var g )
					&& Enum.IsDefined( typeof( DrnBusinessGroup ), g ) && target == target.ToLowerInvariant()
				: BusinessPolicy.ValidId( target ));

	internal int ClampTax( int percent ) => Math.Clamp( percent, TaxMin, TaxMax );

	private static int Int( JsonElement value, string name, int min, int max ) =>
		value.ValueKind == JsonValueKind.Number && value.TryGetInt32( out var v ) && v >= min && v <= max ? v
		: throw new JsonException( $"{name} must be an integer from {min} to {max}." );

	internal static CityBudgetPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object ) throw new JsonException( "Expected a city budget object." );
		var p = new CityBudgetPolicy();
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var f in document.RootElement.EnumerateObject() )
		{
			if ( !seen.Add( f.Name ) ) throw new JsonException( $"Duplicate field {f.Name}." );
			switch ( f.Name )
			{
				case nameof( SalesTaxPercent ): p.SalesTaxPercent = Int( f.Value, f.Name, 0, 100 ); break;
				case nameof( TaxMin ): p.TaxMin = Int( f.Value, f.Name, 0, 100 ); break;
				case nameof( TaxMax ): p.TaxMax = Int( f.Value, f.Name, 0, 100 ); break;
				case nameof( MaxLinePerTick ): p.MaxLinePerTick = Int( f.Value, f.Name, 0, DrnBusinessRules.MaxAmount ); break;
				case nameof( MaxLines ): p.MaxLines = Int( f.Value, f.Name, 0, 64 ); break;
				case nameof( MaxSalary ): p.MaxSalary = Int( f.Value, f.Name, 0, 100_000 ); break;
				case nameof( MaxSalaryLines ): p.MaxSalaryLines = Int( f.Value, f.Name, 0, 256 ); break;
				case nameof( RewardsDailyCap ): p.RewardsDailyCap = Int( f.Value, f.Name, 0, DrnBusinessRules.MaxAmount ); break;
				case nameof( RewardsDailyCapMax ): p.RewardsDailyCapMax = Int( f.Value, f.Name, 0, DrnBusinessRules.MaxAmount ); break;
				case nameof( OpeningTreasury ): p.OpeningTreasury = Int( f.Value, f.Name, 0, DrnBusinessRules.MaxAmount ); break;
				case nameof( ResetOnNewMayor ):
					p.ResetOnNewMayor = f.Value.ValueKind is JsonValueKind.True or JsonValueKind.False ? f.Value.GetBoolean()
						: throw new JsonException( "ResetOnNewMayor must be a boolean." );
					break;
				case nameof( DefaultLines ):
					if ( f.Value.ValueKind != JsonValueKind.Object ) throw new JsonException( "DefaultLines maps a business id or group:<name> to an amount per tick." );
					var lines = new List<(string, int)>();
					foreach ( var line in f.Value.EnumerateObject() )
					{
						if ( !ValidTarget( line.Name ) || lines.Any( l => l.Item1 == line.Name ) )
							throw new JsonException( $"Budget target {line.Name} must be a business id, group:store|medical|service|government, city.rewards or wage:<department id>/<role id>, once." );
						lines.Add( (line.Name, Int( line.Value, line.Name, 0, DrnBusinessRules.MaxAmount )) );
					}
					p.DefaultLines = lines;
					break;
				default: throw new JsonException( $"Unknown city budget field {f.Name}." );
			}
		}
		if ( p.TaxMin > p.TaxMax || p.SalesTaxPercent < p.TaxMin || p.SalesTaxPercent > p.TaxMax )
			throw new JsonException( "Need TaxMin <= SalesTaxPercent <= TaxMax." );
		if ( FundingCount( p.DefaultLines ) > p.MaxLines || p.DefaultLines.Count - FundingCount( p.DefaultLines ) > p.MaxSalaryLines )
			throw new JsonException( "More DefaultLines than MaxLines (funding) or MaxSalaryLines (wage: lines)." );
		if ( p.DefaultLines.Any( l => DrnBusinessRules.TryWageLine( l.Target, out _, out _ ) && l.PerTick > p.MaxSalary ) )
			throw new JsonException( "A wage: line in DefaultLines can't exceed MaxSalary." );
		if ( p.RewardsDailyCap > p.RewardsDailyCapMax || p.DefaultLines.Any( l => l.Target == DrnBusinessRules.RewardsLine && l.PerTick > p.RewardsDailyCapMax ) )
			throw new JsonException( "The rewards cap (RewardsDailyCap, or a city.rewards line) can't exceed RewardsDailyCapMax." );
		return p;
	}
}

/// <summary>Scene-local reader for <c>darkrp/city-budget.json</c>.</summary>
internal sealed class CityBudgetConfig
{
	internal const string Path = "darkrp/city-budget.json";
	internal CityBudgetPolicy Current { get; private set; } = CityBudgetPolicy.Defaults;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != CityBudgetPolicy.Defaults )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}
			Current = CityBudgetPolicy.Parse( data.ReadAllText( Path ) );
			error = null;
			return true;
		}
		catch ( JsonException e ) { error = $"Invalid {Path}: {e.Message} City budget settings unchanged."; }
		catch ( Exception ) { error = $"Cannot read {Path}. City budget settings unchanged."; }
		return false;
	}
}
