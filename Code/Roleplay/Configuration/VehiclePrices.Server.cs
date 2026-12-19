using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Server-only vehicle price approvals. Never purchases, grants or spawns vehicles.</summary>
internal sealed class VehiclePrices
{
	internal const string Path = "darkrp/vehicle-prices.json";
	private IReadOnlyDictionary<string, int?> active;
	internal IReadOnlyDictionary<string, int?> AcceptedRules => active;

	/// <summary>
	/// On the server game thread, validate all rules against a complete trusted discovery.
	/// Keep the previous catalog paired with its prices if this refresh fails.
	/// </summary>
	internal bool TryReload( IEnumerable<string> discoveredIds, out string error )
	{
		try
		{
			if ( discoveredIds is null ) throw new InvalidOperationException( "Missing vehicle catalog." );
			var catalog = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var id in discoveredIds )
				if ( !NamespacedId.IsValid( id ) || !catalog.Add( id ) )
					throw new InvalidOperationException( "Invalid or duplicate vehicle catalog ID." );

			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( active is not null )
					throw new InvalidOperationException( "Missing price file. Use {} to clear approvals." );
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path ) ?? throw new InvalidOperationException( "Unreadable vehicle prices." );
			var candidate = Parse( json );
			foreach ( var id in candidate.Keys )
				if ( !catalog.Contains( id ) )
					throw new InvalidOperationException( $"No discovered vehicle {id}." );

			active = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int?>( candidate );
			error = null;
			return true;
		}
		catch ( Exception exception )
		{
			error = $"Cannot load {Path}. {exception.Message}";
			return false;
		}
	}

	private static Dictionary<string, int?> Parse( string json ) =>
		PurchasePriceRules.Parse( json, "vehicle", "pack.vehicle" );

	/// <summary>Check both operator files independently without resolving models or changing approvals.</summary>
	internal static string Preview( string modelId = null )
	{
		if ( modelId != null && !NamespacedId.IsValid( modelId ) )
			return "Invalid vehicle ID. Use the exact lowercase pack.vehicle ID.";

		var summary = PreviewPrices( modelId, out var rules );
		var order = VehicleListingOrder.Preview();
		var accepted = VehiclePriceComparison.Snapshot();
		if ( rules is not null ) summary += " " + VehiclePriceComparison.Describe( rules, modelId, accepted.Prices, accepted.Paused );
		order += accepted.AffordableFirst switch
		{
			true => " Accepted budget order: affordable first.",
			false => " Accepted budget order: default catalog order.",
			null => " Order comparison pending. No accepted order for this scene."
		};
		return summary + "\n" + order;
	}

	private static string PreviewPrices( string modelId, out IReadOnlyDictionary<string, int?> rules )
	{
		rules = null;
		const string unreadable = $"Cannot read {Path}. Check server read access.";
		string json;
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
				return $"Missing {Path}. First load has no prices. Use {{}} to clear existing approvals.";
			json = data.ReadAllText( Path );
			if ( json is null ) return unreadable;
		}
		catch ( Exception )
		{
			return unreadable;
		}

		try
		{
			rules = Parse( json );
			if ( modelId != null )
			{
				var state = !rules.TryGetValue( modelId, out var amount ) ? "unlisted"
					: amount is null ? "explicitly blocked" : $"proposed Price = {amount.Value}";
				return $"Vehicle price dry run valid, not applied — {modelId} ({state}). Vehicle definitions unchecked.";
			}
			var blocked = 0;
			foreach ( var price in rules.Values )
				if ( price is null ) blocked++;
			return $"Vehicle price dry run valid, not applied — {rules.Count - blocked} priced, {blocked} explicitly blocked. "
				+ "Vehicle definitions unchecked.";
		}
		catch ( Exception )
		{
			rules = null;
			return $"Invalid {Path}. Use unique lowercase pack.vehicle IDs with one positive integer Price or Purchasable set to false.";
		}
	}

	/// <summary>Only explicitly priced, exact catalog IDs return a positive amount.</summary>
	internal bool TryGetPrice( string vehicleId, out int price )
	{
		price = 0;
		if ( active is null || vehicleId is null || !active.TryGetValue( vehicleId, out var amount ) || amount is null )
			return false;

		price = amount.Value;
		return true;
	}
}

internal static partial class VehiclePriceComparison
{
	static partial void ReadPublished( ref IReadOnlyDictionary<string, int?> baseline, ref bool paused, ref bool? affordableFirst );

	internal static (IReadOnlyDictionary<string, int?> Prices, bool Paused, bool? AffordableFirst) Snapshot()
	{
		IReadOnlyDictionary<string, int?> baseline = null;
		var paused = false;
		bool? affordableFirst = null;
		try { ReadPublished( ref baseline, ref paused, ref affordableFirst ); }
		catch ( Exception ) { return default; }
		return (baseline, paused, affordableFirst);
	}

	internal static string Describe( IReadOnlyDictionary<string, int?> proposed, string modelId,
		IReadOnlyDictionary<string, int?> baseline, bool paused )
	{
		if ( baseline is null ) return "Comparison pending. No accepted vehicle prices for this scene.";
		var source = paused ? "Retained prices (listings paused)." : "Loaded prices.";
		if ( modelId is not null )
		{
			var had = baseline.TryGetValue( modelId, out var before );
			var has = proposed.TryGetValue( modelId, out var after );
			var change = had != has ? (has ? "added" : "removed") : before == after ? "unchanged" : "changed";
			static string Rule( bool present, int? amount ) => !present ? "omitted"
				: amount is null ? "explicitly blocked" : $"Price = {amount.Value}";
			return $"{source} Override {change} · {Rule( had, before )} -> {Rule( has, after )}.";
		}

		var added = 0;
		var changed = 0;
		foreach ( var pair in proposed )
		{
			if ( !baseline.TryGetValue( pair.Key, out var price ) ) added++;
			else if ( price != pair.Value ) changed++;
		}
		var removed = baseline.Count - (proposed.Count - added);
		return $"{source} Override keys added = {added}, changed = {changed}, removed = {removed}.";
	}
}

public static partial class RpConfig
{
	static partial void DiagnoseVehicles( string modelId )
	{
		var scene = Game.ActiveScene;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !scene.IsValid() || scene.IsDestroyed ) return;
		var result = VehiclePrices.Preview( modelId );
		if ( ReferenceEquals( scene, Game.ActiveScene ) && scene.IsValid() && !scene.IsDestroyed )
			Log.Info( result );
	}
}

/// <summary>Optional presentation preference, independent of vehicle price approval.</summary>
internal sealed class VehicleListingOrder
{
	internal const string Path = "darkrp/vehicle-listings.json";
	private bool? current;
	internal bool? AcceptedOrder => current;
	internal bool AffordableFirst => current ?? false;

	internal static string Preview()
	{
		if ( !TryRead( out var proposed, out var error ) )
			return $"Vehicle budget order unchanged. {error}";
		if ( !proposed.HasValue )
			return $"Missing {Path}. First load uses default catalog order. Use {{}} to reset a previous order.";
		return proposed.Value
			? "Proposed vehicle budget order: affordable first (AffordableFirst = true), lowest price then model ID."
			: "Proposed vehicle budget order: default catalog order (AffordableFirst = false).";
	}

	internal bool TryReload( out string error )
	{
		if ( !TryRead( out var proposed, out error ) ) return false;
		if ( !proposed.HasValue )
		{
			if ( !current.HasValue ) return true;
			error = $"Missing {Path}. Use {{}} to restore defaults.";
			return false;
		}
		current = proposed;
		return true;
	}

	// A missing file has no candidate. An explicit empty object proposes the default order.
	private static bool TryRead( out bool? proposed, out string error )
	{
		proposed = null;
		error = $"Cannot read {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				error = null;
				return true;
			}

			var json = data.ReadAllText( Path );
			if ( json is null ) return false;
			error = $"Invalid {Path}. Use {{}} or a single AffordableFirst boolean.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? candidate = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				if ( candidate.HasValue || !field.NameEquals( nameof( AffordableFirst ) )
					|| field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
					return false;
				candidate = field.Value.GetBoolean();
			}

			proposed = candidate ?? false;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
