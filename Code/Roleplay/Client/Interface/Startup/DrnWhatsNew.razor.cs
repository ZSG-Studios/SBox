using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// "What's changed" card for returning players (U4-39). The host sends the server owner's notice (darkrp/changes.json,
/// DrnChangesNotice) once per join; a player who has played before and has not seen that notice id gets one card after
/// spawn (DrnIntroLauncher). A new player gets the introduction instead, and the notice counts as seen. The last seen id
/// is kept per account in <c>drn.ui.changes.v1.&lt;account&gt;</c>, so the card never repeats.
/// </summary>
public sealed partial class DrnWhatsNew
{
	private const string SheetPath = "/Roleplay/Client/Interface/Startup/DrnWhatsNew.razor.scss";
	private const string SeenPrefix = "drn.ui.changes.v1.";

	internal sealed record Notice( string Id, string Date, string[] Lines, string Help );

	private Notice shown;

	/// <summary>The host's notice waiting to be shown, if this player should see it.</summary>
	internal static Notice Pending { get; private set; }

	/// <summary>Set when the introduction opened this join: the next notice is marked seen instead of shown.</summary>
	internal static bool SkipNext { get; private set; }

	// A previous join may have ended before the host replied or before a pending card opened.
	internal static void BeginJoin( bool skipNext )
	{
		Pending = null;
		SkipNext = skipNext;
	}

	private static string SeenKey => Connection.Local is { } local ? SeenPrefix + local.SteamId : null;

	internal static string SeenId
	{
		get { try { return SeenKey is { } key ? Game.Cookies.Get( key, "" ) : ""; } catch { return ""; } }
	}

	private static void MarkSeen( string id )
	{
		if ( string.IsNullOrEmpty( id ) || SeenKey is not { } key ) return;
		try { Game.Cookies.Set( key, id ); }
		catch { /* It can show once more next join. */ }
	}

	/// <summary>The host's answer. An empty id means the server has no notice.</summary>
	internal static void Receive( string id, string date, string lines, string help )
	{
		var skip = SkipNext;
		SkipNext = false;
		if ( string.IsNullOrEmpty( id ) ) return;
		var notice = new Notice( id, date ?? "",
			(lines ?? "").Split( '\n' ).Select( x => x.Trim() ).Where( x => x.Length > 0 ).Take( 3 ).ToArray(),
			string.IsNullOrEmpty( help ) ? "help" : help );
		if ( notice.Lines.Length == 0 ) return;
		if ( skip )
		{
			MarkSeen( id );
			return;
		}
		if ( SeenId != id ) Pending = notice;
	}

	/// <summary>Show the pending notice when no other city panel is up. True once it is open.</summary>
	internal static bool TryShowPending()
	{
		if ( Pending is not { } notice ) return false;
		var overlay = Switch<DrnWhatsNew>( "What's changed", onlyIfIdle: true );
		if ( overlay is null ) return false;
		Pending = null;
		overlay.shown = notice;
		overlay.StateHasChanged();
		return true;
	}

#if !SERVER
	// Editor dev session only: show a sample notice whatever was seen, for Screen Check.
	[ConCmd( "rp_dev_changes", Help = "Editor dev session: show the What's changed card with a sample notice" )]
	private static void DevCommand()
	{
		if ( !DrnDevSession.Active ) return;
		Pending = new Notice( "dev-sample", "19 December", new[]
		{
			"Money is now cash and bank. Your old balance is in the bank; use an ATM to withdraw.",
			"Food, water and stamina matter now: eat, drink and rest.",
			"Inventory and equipment share one page with drag and drop.",
		}, "help" );
		TryShowPending();
	}
#endif

	private protected override bool SessionValid() => !Game.IsOnMenu && Connection.Local != null && shown is not null;

#if !SERVER
	private Sandbox.UI.Panel sheetRoot;

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		if ( Panel.IsValid() && !ReferenceEquals( sheetRoot, Panel ) )
		{
			sheetRoot = Panel;
			Panel.StyleSheet.Load( SheetPath );
		}
	}
#endif

	private protected override void Activate() => Finish();

	private void Finish()
	{
		if ( !CanInteract() ) return;
		if ( shown is { } notice && notice.Id != "dev-sample" ) MarkSeen( notice.Id );
		Close();
	}

	private void OpenHelp()
	{
		if ( !CanInteract() ) return;
		var page = shown?.Help ?? "help";
		Finish();
		if ( !DrnMenu.TryOpenPage( page ) ) DrnMenu.TryOpenPage( "help" );
	}

	// Escape counts as seen: never trap a returning player.
	private protected override bool DismissLayer()
	{
		Finish();
		return true;
	}

	protected override int BuildHash() => HashCode.Combine( shown );
}
