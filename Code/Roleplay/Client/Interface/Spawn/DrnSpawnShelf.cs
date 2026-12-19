using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>Local favorites and recent catalogue selections. Presentation only; never authorization.</summary>
internal static class DrnSpawnShelf
{
	internal const string FavoritesKey = "drn.ui.spawn.favorites";
	internal const string RecentKey = "drn.ui.spawn.recent";
	internal const int RecentLimit = 24;

	public sealed class Entry
	{
		public string Ident { get; set; }
		public string Title { get; set; }
	}

	private static List<Entry> favorites, recent;
	internal static int Revision { get; private set; }

	internal static IReadOnlyList<Entry> Favorites => favorites ??= Read( FavoritesKey );
	internal static IReadOnlyList<Entry> Recent => recent ??= Read( RecentKey );

	internal static bool IsFavorite( string ident ) =>
		!string.IsNullOrWhiteSpace( ident ) && Favorites.Any( e => e.Ident == ident );

	internal static void ToggleFavorite( string ident, string title )
	{
		if ( string.IsNullOrWhiteSpace( ident ) ) return;
		var list = (List<Entry>)Favorites;
		if ( list.RemoveAll( e => e.Ident == ident ) == 0 ) list.Insert( 0, new Entry { Ident = ident, Title = title } );
		Write( FavoritesKey, list );
	}

	internal static void Remember( string ident, string title )
	{
		if ( string.IsNullOrWhiteSpace( ident ) ) return;
		var list = (List<Entry>)Recent;
		list.RemoveAll( e => e.Ident == ident );
		list.Insert( 0, new Entry { Ident = ident, Title = title } );
		if ( list.Count > RecentLimit ) list.RemoveRange( RecentLimit, list.Count - RecentLimit );
		Write( RecentKey, list );
	}

	private static List<Entry> Read( string key )
	{
		try
		{
			return (Game.Cookies.Get<List<Entry>>( key, null ) ?? new())
				.Where( e => e != null && !string.IsNullOrWhiteSpace( e.Ident ) )
				.GroupBy( e => e.Ident ).Select( g => g.First() ).Take( 200 ).ToList();
		}
		catch { return new(); }
	}

	private static void Write( string key, List<Entry> list )
	{
		Revision++;
		try { Game.Cookies.Set( key, list ); }
		catch { /* Keep the in-memory list for this session. */ }
	}
}
