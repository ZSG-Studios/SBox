#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Api
{
	/// <summary>Where an addon HUD element sits. Both are stacks the HUD already keeps clear of vitals and the hotbar;
	/// addon elements go after the game's own cards in that stack.</summary>
	public enum HudAnchor : byte
	{
		/// <summary>The top stack (under the emergency banner, job alert, wanted and custody cards).</summary>
		Top = 1,
		/// <summary>The left stack (under the objective and mail cards).</summary>
		Left = 2,
	}

	/// <summary>An addon page in the city menu's rail. <see cref="Key"/> (<c>pack.id</c>) is its rail id.</summary>
	public sealed record AddonTab( string Pack, string Id, string Title, string Icon, Func<Panel> Create )
	{
		public string Key => $"{Pack}.{Id}";
	}

	/// <summary>An addon HUD element. <see cref="Key"/> is <c>pack.id</c>.</summary>
	public sealed record AddonHudElement( string Pack, string Id, HudAnchor Anchor, Func<Panel> Create )
	{
		public string Key => $"{Pack}.{Id}";
	}

	public static partial class Rp
	{
		public static partial class Ui
		{
			/// <summary>At most this many addon tabs, and this many addon HUD elements, at once.</summary>
			public const int MaxTabs = 8;
			public const int MaxHudElements = 8;

			/// <summary>
			/// Add a page to the city menu's rail. <paramref name="pack"/> and <paramref name="id"/> are lowercase
			/// letters, digits and <c>_</c>, up to 32 characters, starting with a letter; the drn, darkrp and sandbox packs
			/// are reserved. <paramref name="title"/> is one plain line up to 32 characters; <paramref name="icon"/> a
			/// Material icon name. <paramref name="create"/> builds the page body each time the tab opens; the shell puts it
			/// inside its standard page frame. Client only: a page shows information and sends requests the host checks.
			/// Dispose <paramref name="registration"/> to remove the tab.
			/// </summary>
			public static bool TryRegisterTab( string pack, string id, string title, string icon, Func<Panel> create,
				out IDisposable registration, out string error )
			{
				registration = null;
				if ( !ValidKey( pack, id, out error ) ) return false;
				if ( !ValidTitle( title ) ) { error = "The title is one plain line of 1 to 32 characters."; return false; }
				if ( !ValidName( icon ) ) { error = "The icon is a Material icon name (lowercase letters, digits and _)."; return false; }
				if ( create is null ) { error = "Expected a page factory."; return false; }
				var tab = new AddonTab( pack, id, title.Trim(), icon, create );
				return AddonUiRegistry.TryAdd( tab, tab.Key, AddonUiRegistry.Tabs, MaxTabs, out registration, out error );
			}

			/// <summary>
			/// Add an element to the HUD in one of the <see cref="HudAnchor"/> stacks, after the game's own cards. Same
			/// naming rules as <see cref="TryRegisterTab"/>. <paramref name="create"/> builds the panel when the HUD mounts
			/// it; keep it small, it follows the player's HUD scale and visibility. Dispose <paramref name="registration"/>
			/// to remove it.
			/// </summary>
			public static bool TryRegisterHudElement( string pack, string id, HudAnchor anchor, Func<Panel> create,
				out IDisposable registration, out string error )
			{
				registration = null;
				if ( !ValidKey( pack, id, out error ) ) return false;
				if ( anchor is not (HudAnchor.Top or HudAnchor.Left) ) { error = "Unknown HUD anchor."; return false; }
				if ( create is null ) { error = "Expected a panel factory."; return false; }
				var element = new AddonHudElement( pack, id, anchor, create );
				return AddonUiRegistry.TryAdd( element, element.Key, AddonUiRegistry.HudElements, MaxHudElements, out registration, out error );
			}

			/// <summary>Registered addon tabs, in registration order.</summary>
			public static IReadOnlyList<AddonTab> Tabs => AddonUiRegistry.Tabs.Select( x => x.Item ).ToArray();

			/// <summary>Registered addon HUD elements, in registration order.</summary>
			public static IReadOnlyList<AddonHudElement> HudElements => AddonUiRegistry.HudElements.Select( x => x.Item ).ToArray();

			/// <summary>Raised after a tab or HUD element is added or removed. The shell and HUD rebuild from the lists.</summary>
			public static event Action Changed
			{
				add => AddonUiRegistry.Changed += value;
				remove => AddonUiRegistry.Changed -= value;
			}

			private static bool ValidKey( string pack, string id, out string error )
			{
				error = "Pack and id are lowercase letters, digits and _, up to 32 characters, starting with a letter.";
				if ( !ValidName( pack ) || !ValidName( id ) ) return false;
				error = "The drn, darkrp and sandbox packs belong to the game.";
				if ( pack is "drn" or "darkrp" or "sandbox" ) return false;
				error = null;
				return true;
			}

			internal static bool ValidName( string name )
			{
				if ( string.IsNullOrEmpty( name ) || name.Length > 32 || name[0] is < 'a' or > 'z' ) return false;
				foreach ( var c in name )
					if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') ) return false;
				return true;
			}

			private static bool ValidTitle( string title ) =>
				title is not null && title.Trim().Length is > 0 and <= 32
				&& !title.Any( c => char.IsControl( c ) || c is '<' or '>' or '\u2028' or '\u2029' );
		}
	}

	/// <summary>
	/// Client store behind <see cref="Rp.Ui"/>'s addon tabs and HUD elements. The M-menu shell (Client UI) and the HUD read
	/// <see cref="Tabs"/> / <see cref="HudElements"/>, listen to <see cref="Changed"/>, and build panels with
	/// <see cref="TryCreate"/>, which never lets an addon factory throw into them.
	/// </summary>
	internal static class AddonUiRegistry
	{
		internal sealed class Entry<T> : IDisposable
		{
			internal T Item { get; init; }
			internal string Key { get; init; }
			internal List<Entry<T>> Owner { get; init; }

			public void Dispose()
			{
				if ( Owner is null || !Owner.Remove( this ) ) return;
				Raise();
			}
		}

		internal static readonly List<Entry<AddonTab>> Tabs = new();
		internal static readonly List<Entry<AddonHudElement>> HudElements = new();
		internal static event Action Changed;

		internal static bool TryAdd<T>( T item, string key, List<Entry<T>> list, int max, out IDisposable registration, out string error )
		{
			registration = null;
			if ( list.Any( x => x.Key == key ) ) { error = $"{key} is already registered."; return false; }
			if ( list.Count >= max ) { error = $"At most {max} are allowed."; return false; }
			var entry = new Entry<T> { Item = item, Key = key, Owner = list };
			list.Add( entry );
			registration = entry;
			error = null;
			Raise();
			return true;
		}

		/// <summary>Build an addon's panel. Null when the factory throws or returns nothing; the failure is logged once per call.</summary>
		internal static Panel TryCreate( string key, Func<Panel> create )
		{
			try
			{
				return create?.Invoke();
			}
			catch ( Exception e )
			{
				Log.Warning( $"Addon UI {key} failed to build: {e.Message}" );
				return null;
			}
		}

		private static void Raise()
		{
			var handlers = Changed;
			if ( handlers is null ) return;
			foreach ( Action handler in handlers.GetInvocationList() )
			{
				try { handler(); }
				catch ( Exception e ) { Log.Warning( $"Addon UI listener failed: {e.Message}" ); }
			}
		}
	}
}
#endif
