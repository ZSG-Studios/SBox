using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Client mirror of one server inventory page (GameManager.BrowseInventoryRange / InventoryBrowseReply).
/// Only the reply to the newest request is accepted. Rows are a snapshot for display; actions are checked on the host.
/// </summary>
internal static partial class DrnInventoryBrowser
{
	internal const int PageSize = GameManager.InventoryBrowseMax;
	/// <summary>Category id for the host's equipped filter.</summary>
	internal const string Equipped = "equipped";

	internal static IReadOnlyList<DrnInventoryRow> Rows { get; private set; } = Array.Empty<DrnInventoryRow>();
	internal static IReadOnlyList<string> Categories { get; private set; } = Array.Empty<string>();
	internal static int Offset { get; private set; }
	internal static int Total { get; private set; }
	/// <summary>Host profile sequence of the shown page; -1 before a page or when unavailable.</summary>
	internal static long Revision { get; private set; } = -1;
	internal static string Status { get; private set; } = "";
	internal static string Query { get; private set; } = "";
	internal static string Category { get; private set; } = "";
	internal static DrnInventorySort Sort { get; private set; }
	/// <summary>Advances on every request, reply, timeout and reset. Include it in BuildHash.</summary>
	internal static int Generation { get; private set; }

	internal static bool Busy => pending != Guid.Empty;
	internal static bool Available => Revision >= 0 && !Busy;

	private static Guid pending;
#if !SERVER
	private static GameManager manager;
	private static double deadline, nextRequest;
	private static bool subscribed;
#endif

	/// <summary>Reads one page. Offset snaps to a page boundary. False when a read is pending or the request was not sent.</summary>
	internal static bool Read( int offset, string query, string category, DrnInventorySort sort )
	{
#if SERVER
		return false;
#else
		Ensure();
		if ( Busy || RealTime.NowDouble < nextRequest ) return false;
		query = (query ?? "").Trim();
		if ( query.Length > 64 ) query = query[..64];
		category ??= "";
		offset = Math.Max( 0, offset / PageSize * PageSize );
		var request = Guid.NewGuid();
		var (oldQuery, oldCategory, oldSort) = (Query, Category, Sort);
		// Record the request before sending: a local host (the editor dev session) replies inside the call.
		manager = GameManager.Current;
		pending = request;
		deadline = RealTime.NowDouble + 6;
		nextRequest = RealTime.NowDouble + 0.15;
		Query = query;
		Category = category;
		Sort = sort;
		Generation++;
		if ( !GameManager.BrowseInventoryRange( request, offset, PageSize, query, category, sort ) )
		{
			if ( pending == request ) pending = Guid.Empty;
			(Query, Category, Sort) = (oldQuery, oldCategory, oldSort);
			Status = "Items unavailable · Try again";
			Generation++;
			return false;
		}
		return true;
#endif
	}

	/// <summary>Reads the same filter again.</summary>
	internal static bool Reload() => Read( Offset, Query, Category, Sort );

	/// <summary>Expires a lost reply and forgets pages from an earlier game session.</summary>
	internal static void Tick()
	{
#if !SERVER
		Ensure();
		if ( manager != null && !ReferenceEquals( manager, GameManager.Current ) ) Reset();
		if ( Busy && RealTime.NowDouble >= deadline )
		{
			pending = Guid.Empty;
			Status = "No reply from the server · Reload";
			Generation++;
		}
#endif
	}

	internal static void Reset()
	{
		pending = Guid.Empty;
#if !SERVER
		manager = null;
#endif
		Rows = Array.Empty<DrnInventoryRow>();
		Categories = Array.Empty<string>();
		Offset = Total = 0;
		Revision = -1;
		Status = "";
		Query = Category = "";
		Sort = default;
		Generation++;
	}

	internal static DrnInventoryRow Find( string id )
	{
		foreach ( var row in Rows ) if ( row.Id == id ) return row;
		return null;
	}

	internal static string CategoryLabel( string id ) => id switch
	{
		"" => "All",
		Equipped => "Equipped",
		DrnInventoryFilters.Favorites => "Favorites",
		DrnItemCategories.Weapons => "Weapons",
		DrnItemCategories.Tools => "Tools",
		DrnItemCategories.Consumables => "Consumables",
		DrnItemCategories.Armor => "Armor",
		DrnItemCategories.Gear => "Gear",
		DrnItemCategories.Materials => "Materials",
		DrnItemCategories.Misc => "Other",
		_ => id,
	};

	internal static string CategoryIcon( string id ) => id switch
	{
		"" => "apps",
		Equipped => "verified_user",
		DrnInventoryFilters.Favorites => "star",
		DrnItemCategories.Weapons => "local_fire_department",
		DrnItemCategories.Tools => "handyman",
		DrnItemCategories.Consumables => "restaurant",
		DrnItemCategories.Armor => "shield",
		DrnItemCategories.Gear => "backpack",
		DrnItemCategories.Materials => "category",
		_ => "inventory_2",
	};

#if !SERVER
	private static void Ensure()
	{
		if ( subscribed ) return;
		subscribed = true;
		GameManager.InventoryBrowseReply -= Receive;
		GameManager.InventoryBrowseReply += Receive;
	}

	private static void Receive( Guid request, long revision, int offset, int total, IReadOnlyList<DrnInventoryRow> rows,
		IReadOnlyList<string> categories, string status )
	{
		if ( request == Guid.Empty || request != pending ) return;
		// Editor dev session only (rp_dev_inventory_state): hold keeps the read pending, fail and empty replace the answer.
		if ( DevAnswer( ref revision, ref total, ref rows, ref status ) ) return;
		pending = Guid.Empty;
		Generation++;
		if ( revision < 0 || rows == null )
		{
			Revision = -1;
			Rows = Array.Empty<DrnInventoryRow>();
			Total = 0;
			Status = string.IsNullOrEmpty( status ) ? "Items unavailable · Reload" : status;
			return;
		}
		Revision = revision;
		Offset = Math.Max( 0, offset );
		Total = Math.Max( 0, total );
		Rows = rows;
		Categories = categories ?? Array.Empty<string>();
		Status = status ?? "";
	}
#endif
}
