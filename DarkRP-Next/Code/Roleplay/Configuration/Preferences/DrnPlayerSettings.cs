using System;
using System.Collections.Generic;
using System.Globalization;
#if !SERVER
using Sandbox;
#endif

namespace DarkRPNext.Client;

public enum DrnApplyResult
{
	/// <summary>Saved and read back. The game now uses the new values.</summary>
	Saved,
	/// <summary>Nothing differed from the saved values.</summary>
	Unchanged,
	/// <summary>Two DarkRP Next shortcuts share a key. Nothing was saved.</summary>
	Conflict,
	/// <summary>The saved record changed outside this draft. The draft was moved onto it; review and apply again.</summary>
	ExternalChange,
	/// <summary>No local player, a different account, or storage failed. Nothing changed.</summary>
	Unavailable,
}

/// <summary>
/// Per-account player settings (drn.ui.settings.v1.&lt;account&gt;). Client only; the server never reads them.
/// Read <see cref="Effective"/> or the typed helpers every frame and include <see cref="Revision"/> in BuildHash.
/// </summary>
public static class DrnPlayerSettings
{
	internal const string Prefix = "drn.ui.settings.v1.";
	internal const string LegacyInventoryPrefix = "drn.ui.inventory-key.v1.";

#if !SERVER
	// The saved record lives on the client only; the server build never reads or writes it.
	private static long account;
	private static DrnSettingsState saved;
	private static string observed;
	private static bool unreadable;
#endif
	private static DrnSettingsDraft preview;
	private static Func<bool> previewAttached;

	/// <summary>Advances when saved or previewed values change.</summary>
	public static int Revision { get; private set; }

	/// <summary>True when the saved record exists but cannot be read. Defaults are in use and nothing overwrites it until the player applies.</summary>
#if SERVER
	public static bool NeedsRepair => false;
#else
	public static bool NeedsRepair => Load() != null && unreadable;
#endif

	/// <summary>The saved values for the local account (read-only before joining, through the local Steam account), or null with neither.</summary>
	public static DrnSettingsState Saved => Load();

	/// <summary>The value the game should use now: the open draft's preview when one is attached, otherwise the saved value.</summary>
	public static string Effective( string id )
	{
		var state = Load();
		if ( preview != null && ReferenceEquals( preview.Saved, state ) && Attached() ) return preview.Value( id );
		return (state ?? DrnSettingsState.Empty).Get( id );
	}

	public static bool Flag( string id ) => Effective( id ) == "on";

	/// <summary>Settings · Appearance "Compact layout": Theme adds drn-compact to menu roots while true. Follows the open draft's preview.</summary>
	public static bool Compact => Flag( "appearance.compact" );

	internal const string FavoritePrefix = "drn.ui.appearance.favorite";

	/// <summary>
	/// The Character page's saved appearance favourite for <paramref name="slot"/> (1 or 2): a preset id, or 0 when empty
	/// or unreadable. Saved per account (<c>drn.ui.appearance.favorite&lt;slot&gt;.v1.&lt;account&gt;</c>) and restored on
	/// every join. The host still validates the tint on Apply.
	/// </summary>
	public static int AppearanceFavorite( int slot )
	{
#if SERVER
		return 0;
#else
		try
		{
			var id = JoinedAccount();
			if ( id <= 0 ) id = MenuAccount();
			if ( slot is not (1 or 2) || id <= 0 ) return 0;
			var text = Game.Cookies.Get( FavoriteKey( slot, id ), (string)null );
			return int.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out var preset )
				&& preset != Appearance.Original && Appearance.Valid( preset ) ? preset : 0;
		}
		catch ( Exception ) { return 0; }
#endif
	}

	/// <summary>
	/// Save favourite <paramref name="slot"/> (1 or 2). <paramref name="preset"/> 0 clears it. False when the slot or preset
	/// is invalid, the player hasn't joined, or storage failed. Advances <see cref="Revision"/> on a change.
	/// </summary>
	public static bool SetAppearanceFavorite( int slot, int preset )
	{
#if SERVER
		return false;
#else
		var id = JoinedAccount();
		if ( slot is not (1 or 2) || id <= 0 || (preset != 0 && (preset == Appearance.Original || !Appearance.Valid( preset ))) ) return false;
		try
		{
			var key = FavoriteKey( slot, id );
			var text = preset.ToString( CultureInfo.InvariantCulture );
			if ( Game.Cookies.Get( key, (string)null ) == text ) return true;
			Game.Cookies.Set( key, text );
			if ( Game.Cookies.Get( key, (string)null ) != text ) return false;
			Revision++;
			return true;
		}
		catch ( Exception ) { return false; }
#endif
	}

#if !SERVER
	private static string FavoriteKey( int slot, long id ) =>
		FavoritePrefix + slot.ToString( CultureInfo.InvariantCulture ) + ".v1." + id.ToString( CultureInfo.InvariantCulture );
#endif

	internal const int MaxGaragePins = 16;
	private const string GaragePinsPrefix = "drn.ui.garage.pins.v1.";

	/// <summary>Vehicle ids the player pinned in the Garage page (per account, at most 16). Empty when unavailable.</summary>
	public static IReadOnlySet<string> GaragePins()
	{
#if SERVER
		return new HashSet<string>();
#else
		try
		{
			var id = JoinedAccount();
			if ( id <= 0 ) return new HashSet<string>();
			var text = Game.Cookies.Get( GaragePinsPrefix + id.ToString( CultureInfo.InvariantCulture ), (string)null );
			var pins = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var pin in (text ?? "").Split( ',', StringSplitOptions.RemoveEmptyEntries ) )
				if ( pins.Count < MaxGaragePins && pin.Length <= 64 ) pins.Add( pin );
			return pins;
		}
		catch ( Exception ) { return new HashSet<string>(); }
#endif
	}

	/// <summary>Pin or unpin a Garage vehicle. False when the player hasn't joined, 16 are already pinned, or storage failed.</summary>
	public static bool SetGaragePinned( string vehicleId, bool pinned )
	{
#if SERVER
		return false;
#else
		var id = JoinedAccount();
		if ( id <= 0 || string.IsNullOrEmpty( vehicleId ) || vehicleId.Length > 64 || vehicleId.Contains( ',' ) ) return false;
		try
		{
			var pins = new HashSet<string>( GaragePins(), StringComparer.Ordinal );
			if ( pinned ? !pins.Add( vehicleId ) : !pins.Remove( vehicleId ) ) return true;
			if ( pins.Count > MaxGaragePins ) return false;
			var key = GaragePinsPrefix + id.ToString( CultureInfo.InvariantCulture );
			var text = string.Join( ",", pins );
			Game.Cookies.Set( key, text );
			if ( Game.Cookies.Get( key, (string)null ) != text ) return false;
			Revision++;
			return true;
		}
		catch ( Exception ) { return false; }
#endif
	}

	public static int Percent( string id ) =>
		int.TryParse( Effective( id ), NumberStyles.None, CultureInfo.InvariantCulture, out var value ) ? value : 100;

	public static DrnChord Chord( DrnControl control )
	{
		var definition = DrnControlCatalog.Find( control );
		return DrnChord.TryParse( Effective( definition.SettingId ), out var chord ) ? chord : definition.Default;
	}

	/// <summary>
	/// Opens a draft for the settings screen. While <paramref name="attached"/> returns true the draft is the live preview.
	/// Opening another draft retires the previous one.
	/// </summary>
	public static DrnSettingsDraft Begin( Func<bool> attached )
	{
		var state = Load();
		if ( state == null || attached == null || !Joined() ) return null;
		preview = new DrnSettingsDraft( state );
		previewAttached = attached;
		Revision++;
		return preview;
	}

	/// <summary>Ends the preview without saving. Saved values are untouched.</summary>
	public static void Cancel( DrnSettingsDraft draft )
	{
		if ( draft == null ) return;
		draft.Discard();
		if ( ReferenceEquals( preview, draft ) ) { preview = null; previewAttached = null; }
		Revision++;
	}

	/// <summary>Validates, checks for outside changes, writes and reads back. Keeps the draft open on any result but Saved.</summary>
	public static DrnApplyResult Apply( DrnSettingsDraft draft )
	{
#if SERVER
		return DrnApplyResult.Unavailable;
#else
		var state = Load();
		if ( draft == null || state == null || !Joined() ) return DrnApplyResult.Unavailable;
		if ( !draft.Dirty ) return DrnApplyResult.Unchanged;
		foreach ( var conflict in draft.Conflicts( null ) )
			if ( conflict.Kind == DrnConflictKind.Duplicate ) return DrnApplyResult.Conflict;

		var key = Key( account );
		try
		{
			// Another client window or a manual edit may have saved since this draft began.
			var current = Game.Cookies.Get( key, (string)null );
			if ( current != observed || !ReferenceEquals( draft.Saved, state ) )
			{
				Reload();
				if ( saved != null ) draft.Rebase( saved );
				Revision++;
				return DrnApplyResult.ExternalChange;
			}

			var revision = state.Revision == long.MaxValue ? 1 : state.Revision + 1;
			var encoded = state.Encode( revision, draft.Proposed() );
			if ( encoded.Length > DrnSettingsState.MaxLength ) return DrnApplyResult.Unavailable;
			Game.Cookies.Set( key, encoded );
			var readBack = Game.Cookies.Get( key, (string)null );
			if ( readBack != encoded || !DrnSettingsState.TryParse( readBack, out var next ) ) return DrnApplyResult.Unavailable;

			saved = next;
			observed = readBack;
			unreadable = false;
			draft.Rebase( next );
			if ( ReferenceEquals( preview, draft ) ) { preview = null; previewAttached = null; }
			Revision++;
			return DrnApplyResult.Saved;
		}
		catch ( Exception )
		{
			Log.Warning( "DarkRP Next settings could not be saved." );
			return DrnApplyResult.Unavailable;
		}
#endif
	}

	/// <summary>Reads the saved record again, for example when the settings screen opens.</summary>
	public static void Refresh()
	{
		if ( Load() == null ) return;
#if !SERVER
		Reload();
		preview?.Rebase( saved );
		Revision++;
#endif
	}

	internal static string Key( long id ) => Prefix + id.ToString( CultureInfo.InvariantCulture );

	// Saving and drafts need a joined player; before joining the record is read-only.
#if SERVER
	private static bool Joined() => false;
#else
	private static bool Joined() => JoinedAccount() > 0;
#endif

	private static bool Attached()
	{
		try
		{
			if ( previewAttached?.Invoke() == true ) return true;
		}
		catch ( Exception ) { }
		preview = null;
		previewAttached = null;
		Revision++;
		return false;
	}

	private static DrnSettingsState Load()
	{
#if SERVER
		return null;
#else
		var id = JoinedAccount();
		if ( id <= 0 ) id = MenuAccount();
		if ( id <= 0 ) return null;
		if ( id == account && saved != null ) return saved;
		account = id;
		preview = null;
		previewAttached = null;
		Reload();
		Revision++;
		return saved;
#endif
	}

#if !SERVER
	private static long JoinedAccount() => Connection.Local?.SteamId.Value ?? 0;

	// Before joining (main menu, startup, loading) there is no Connection.Local. Read the same per-account record through
	// the local Steam account so high contrast and interface scale apply there too. Read-only: drafts and saving need a join.
	private static long MenuAccount()
	{
		try
		{
			return (long)Sandbox.Utility.Steam.SteamId.Value;
		}
		catch ( Exception )
		{
			return 0;
		}
	}

	private static void Reload()
	{
		saved = DrnSettingsState.Empty;
		observed = null;
		unreadable = false;
		try
		{
			observed = Game.Cookies.Get( Key( account ), (string)null );
			if ( DrnSettingsState.TryParse( observed, out var state ) ) saved = state;
			else unreadable = true;
			if ( observed == null ) saved = MigrateInventoryKey();
		}
		catch ( Exception )
		{
			unreadable = true;
			Log.Warning( "DarkRP Next settings could not be read. Defaults are in use." );
		}
	}

	// The inventory shortcut predates this record. Read it once when no record exists yet.
	private static DrnSettingsState MigrateInventoryKey()
	{
		var legacy = Game.Cookies.Get( LegacyInventoryPrefix + account.ToString( CultureInfo.InvariantCulture ), (string)null );
		if ( legacy is not ("I" or "K") ) return DrnSettingsState.Empty;
		return DrnSettingsState.TryParse( $"1|1|controls.inventory={legacy}", out var state ) ? state : DrnSettingsState.Empty;
	}

#endif
}
