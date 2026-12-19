using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Whole-unit salary preview. No transfer or account state.</summary>
internal readonly record struct SalaryBreakdown( int Gross, int Tax, int Net );

/// <summary>One server-owned rate for salary quotes, independent of delivery rewards.</summary>
internal sealed class SalaryTaxPolicy
{
	private const int FullRate = 10_000;

	internal static SalaryTaxPolicy Defaults { get; } = new( 0 );

	private SalaryTaxPolicy( int rateBasisPoints ) => RateBasisPoints = rateBasisPoints;

	internal int RateBasisPoints { get; }

	/// <summary>Round tax down once. Reject negative inputs without returning a usable quote.</summary>
	internal bool TryCalculate( int gross, out SalaryBreakdown result )
	{
		result = default;
		if ( gross < 0 ) return false;

		int tax = (int)((long)gross * RateBasisPoints / FullRate);
		result = new SalaryBreakdown( gross, tax, gross - tax );
		return true;
	}

	internal static SalaryTaxPolicy Parse( string json )
	{
		using var document = JsonDocument.Parse( json );
		if ( document.RootElement.ValueKind != JsonValueKind.Object )
			throw new JsonException( "Expected a salary tax policy object." );

		int? rate = null;
		foreach ( var field in document.RootElement.EnumerateObject() )
		{
			if ( field.Name != nameof( RateBasisPoints ) || rate.HasValue )
				throw new JsonException( "Unknown or repeated salary tax field." );
			rate = PolicyValidation.Integer( field, 0, FullRate );
		}
		return new SalaryTaxPolicy( rate ?? Defaults.RateBasisPoints );
	}
}

/// <summary>Game-thread tax settings. Loading never writes a file or changes a balance.</summary>
internal sealed class SalaryTaxConfig
{
	internal const string Path = "darkrp/salary-tax.json";

	internal SalaryTaxPolicy Current { get; private set; } = SalaryTaxPolicy.Defaults;

	/// <summary>Retain the last validated rate on failure. Load {} to explicitly return to zero.</summary>
	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}. Check server access to the DATA directory.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != SalaryTaxPolicy.Defaults )
				{
					error = $"Missing {Path}. Restore the file or use {{}} to reset tax.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}. Check server read access.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use {{}} or one integer RateBasisPoints from 0 to 10000.";
			Current = SalaryTaxPolicy.Parse( json );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
