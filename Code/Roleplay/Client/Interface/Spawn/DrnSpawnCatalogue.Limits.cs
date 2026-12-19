using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// What a catalogue tile costs against the player's building limits, read from Sandbox's own
/// <see cref="LimitsSystem"/> (maximums) and <see cref="PlayerData.SpawnCounts"/> (host-synced counts). Limits are only
/// enforced in multiplayer, so nothing shows in a single-player or editor session. Presentation only: the host checks
/// every placement and sends the refusal reason.
/// </summary>
public partial class DrnSpawnCatalogue
{
	internal sealed record LimitUse( string Category, string Label, int Used, int Max )
	{
		internal bool Full => Used >= Max;
		internal string Text => $"{Used} of {Max} {Label}";
	}

	private const string PropLimit = "#limit.props", BuilderLimit = "#limit.builder", EntityLimit = "#limit.entities", LightLimit = "#limit.lights";

#if !SERVER
	private static bool LimitsShown => LimitsSystem.Multiplayer || DevLimitsOn;
#else
	private static bool LimitsShown => LimitsSystem.Multiplayer;
#endif

	private static LimitUse Use( string category )
	{
		if ( category == null || !LimitsShown ) return null;
#if !SERVER
		if ( DevLimitsOn ) return DevUse( category );
#endif
		int max;
		try { max = LimitsSystem.All.Where( l => l.Category == category ).Select( l => (int?)l.Max ).FirstOrDefault() ?? -1; }
		catch { return null; }
		if ( max < 0 ) return null; // Unlimited.
		var used = 0;
		try { used = PlayerData.For( Connection.Local )?.SpawnCounts?.GetValueOrDefault( category ) ?? 0; } catch { }
		string label;
		try { label = LocalizedText.Resolve( category ); } catch { label = null; }
		return new LimitUse( category, string.IsNullOrWhiteSpace( label ) ? category.TrimStart( '#' ) : label, used, max );
	}

	// The main limit a tile counts against. A prop model can also count as explosive or ragdoll; the host's check covers those.
	private static string LimitCategory( Item item )
	{
		if ( item == null ) return null;
		if ( item.Builder ) return BuilderLimit;
		if ( item.Ident.StartsWith( "prop:", StringComparison.Ordinal ) || item.Ident.StartsWith( "mount:", StringComparison.Ordinal ) ) return PropLimit;
		if ( item.Ident.StartsWith( "entity:", StringComparison.Ordinal ) )
			return item.Ident.Contains( "/lights/", StringComparison.OrdinalIgnoreCase ) ? LightLimit : EntityLimit;
		return null;
	}

	/// <summary>The limits the current tab's items count against, for the one line above the grid.</summary>
	private IReadOnlyList<LimitUse> TabLimits()
	{
		if ( !LimitsShown ) return Array.Empty<LimitUse>();
		var categories = section == "props" ? new[] { PropLimit, BuilderLimit } : section == "entities" ? new[] { EntityLimit, LightLimit } : Array.Empty<string>();
		return categories.Select( Use ).Where( u => u != null ).ToList();
	}

	private static string LimitLine( IReadOnlyList<LimitUse> uses ) =>
		uses.Count == 0 ? null : "Your limits: " + string.Join( " · ", uses.Select( u => u.Text ) );

	/// <summary>
	/// Why this tile can't be placed right now, or null. Building off comes first; then Sandbox's own client-side
	/// limit prediction, asked only while one of this tab's limits is full so a grid of hundreds stays cheap.
	/// </summary>
	private static string LockReason( Item item, bool noBuilding, bool anyFull )
	{
		if ( noBuilding ) return OffReason;
		if ( !anyFull || item == null ) return null;
		bool fits;
#if !SERVER
		if ( DevLimitsOn ) fits = Use( LimitCategory( item ) ) is not { Full: true };
		else
#endif
		try { fits = LimitsSystem.CanSpawn( item.Ident ); } catch { fits = true; }
		if ( fits ) return null;
		var use = Use( LimitCategory( item ) );
		return use is { Full: true } ? $"Limit reached: {use.Text}" : "Limit reached";
	}

	// Building off, real or the dev preview (rp_dev_spawn_building_off).
#if !SERVER
	private static bool NoBuildingNow => DrnSpawnTools.NoBuilding || DevBuildingOff;
#else
	private static bool NoBuildingNow => DrnSpawnTools.NoBuilding;
#endif
	private static string OffReason => DrnSpawnTools.NoBuilding ? DrnSpawnTools.Unavailable : "Building is off right now";

	private static string TileTooltip( Item item, string lockReason )
	{
		if ( lockReason != null ) return $"{item.Title} · {lockReason}";
		var use = Use( LimitCategory( item ) );
		return use == null ? item.Title : $"{item.Title} · uses 1 of your {use.Label} ({use.Used} of {use.Max})";
	}

	// ── Details pane (the item under the pointer) ───────────────────────────

	private Item pointed;

	private void Point( Item item )
	{
		if ( item == null || ReferenceEquals( item, pointed ) || item.Ident == pointed?.Ident ) return;
		pointed = item;
		StateHasChanged();
	}

	private static string DetailGroup( Item item )
	{
		if ( item.Builder ) return string.IsNullOrWhiteSpace( item.Group ) ? "Building shape" : $"Building shape · {item.Group}";
		if ( item.Ident.StartsWith( "entity:", StringComparison.Ordinal ) ) return $"Entity · {GroupTitle( item.Group )}";
		return string.IsNullOrWhiteSpace( item.Group ) ? "Prop" : $"Prop · {item.Group}";
	}

	private static string Requirement( bool noBuilding ) =>
		noBuilding ? OffReason : "Building on. The city checks ownership, model rules and limits when you place it.";

	private static string LimitFact( Item item )
	{
		var use = Use( LimitCategory( item ) );
		if ( use != null ) return $"Uses 1 of your {use.Label}: {use.Used} of {use.Max} used.";
		return LimitsShown ? "No limit for this kind of item." : "No limits in this session.";
	}

	// Redraws the grid when a count changes (a placement, an undo, a cleanup).
	private static int LimitsRevision()
	{
#if !SERVER
		if ( DevLimitsOn || DevBuildingOff ) return DevRevision;
#endif
		if ( !LimitsShown ) return 0;
		try
		{
			var counts = PlayerData.For( Connection.Local )?.SpawnCounts;
			if ( counts == null ) return 0;
			var hash = new HashCode();
			foreach ( var pair in counts ) { hash.Add( pair.Key ); hash.Add( pair.Value ); }
			foreach ( var limit in LimitsSystem.All ) hash.Add( limit.Max );
			return hash.ToHashCode();
		}
		catch { return 0; }
	}
}
