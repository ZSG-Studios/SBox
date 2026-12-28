using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using Sandbox.Platform;
using Row = DarkRPNext.Client.DrnRosterModel.Row;
using Scope = DarkRPNext.Client.DrnRosterModel.Scope;
using SortKey = DarkRPNext.Client.DrnRosterModel.SortKey;

namespace DarkRPNext.Client;

/// <summary>
/// DarkRP Next player roster. Only RosterShortcut mounts and closes it:
/// held while Score is down, pinned after a click or when opened with the toggle.
/// </summary>
public partial class DrnScoreboard
{
	private const string Sheet = "/Roleplay/Client/Interface/Scoreboard/DrnScoreboard.razor.scss";

	private bool open;
	private Scope scope;
	private SortKey sort = SortKey.Job;
	private bool descending;
	private (Guid Id, long Account, Connection Player)? expanded;
	private Connection viewer;
	private readonly HashSet<string> collapsedJobs = new( StringComparer.OrdinalIgnoreCase );
	private Panel styledRoot;
	private Panel listPanel;
	private bool wide;
	// The list's width, in interface units, from which two player rows fit side by side.
	private const float TwoColumnWidth = 1600f;
	private StyleSheet palette;
	private string Query { get; set; } = "";

	public bool IsOpen => open;

	/// <summary>False while Score is held. A click or the toggle pins the roster so release keeps it open.</summary>
	internal bool Pinned { get; set; }

	/// <summary>Raised when the roster wants to close itself (close button). The route owner tears it down.</summary>
	internal Action CloseRequested { get; set; }

	internal void Present( bool pinned )
	{
		if ( !open ) viewer = Connection.Local;
		Pinned = pinned;
		open = true;
		StartPolice();
		StateHasChanged();
	}

	/// <summary>True while one of this roster's own text fields has keyboard focus.</summary>
	internal bool Typing => Owns( InputFocus.Current ) && InputFocus.Current is TextEntry;

	internal bool Owns( Panel focus ) => focus is not null && focus.IsValid() && Panel.IsValid() &&
		focus.AncestorsAndSelf.Contains( Panel );

	/// <summary>Hide immediately so mouse look returns this frame, then destroy the screen.</summary>
	internal void Dismiss()
	{
		if ( !open ) return;
		open = false;
		StopPolice();
		var root = Panel;
		if ( root.IsValid() )
		{
			if ( Owns( InputFocus.Current ) ) InputFocus.Clear( InputFocus.Current );
			root.Style.PointerEvents = PointerEvents.None;
			root.Style.Display = DisplayMode.None;
		}
		if ( GameObject.IsValid() ) GameObject.Destroy();
	}

	protected override void OnTreeBuilt()
	{
		base.OnTreeBuilt();
		var root = Panel;
		if ( !root.IsValid() || ReferenceEquals( styledRoot, root ) ) return;
		styledRoot = root;
		palette = null;
		root.StyleSheet.Load( DrnThemedPanel.ComponentSheet );
		root.StyleSheet.Load( Sheet );
		DrnThemeSheet.Bind( root, ref palette );
	}

	// Follow palette, contrast and reduced-motion changes while open.
	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( !open ) return;
		if ( Panel.IsValid() ) DrnThemeSheet.Bind( Panel, ref palette );
		// Read every frame, so a resized window or a new interface scale is picked up.
		wide = listPanel.IsValid() && listPanel.Box.Rect.Width * listPanel.ScaleFromScreen >= TwoColumnWidth;
		TickPolice();
	}

	protected override void OnDisabled()
	{
		open = false;
		StopPolice();
	}

	private void Pin() => Pinned = true;
	private void Close()
	{
		if ( open ) CloseRequested?.Invoke();
	}

	// The configured server name (Settings), then the host's lobby name unless blank or the inherited Sandbox default, then DarkRP Next.
	private static string ServerTitle => GameManager.ServerName is { Length: > 0 } configured ? configured : Networking.ServerName is { } name && !string.IsNullOrWhiteSpace( name ) &&
		!name.Trim().Equals( "Sandbox", StringComparison.OrdinalIgnoreCase ) ? name.Trim() : "DarkRP Next";

	// One subtitle line under the server name: who is online.
	private static string Summary( Row[] rows )
	{
		var staff = rows.Count( r => r.Staff );
		var online = $"{DrnFormat.Count( rows.Length, "player" )} online";
		var wanted = rows.Count( r => WantedFor( r ) is not null );
		if ( staff > 0 ) online += $" · {staff} staff";
		return wanted > 0 ? $"{online} · {wanted} wanted" : online;
	}

	private string Header( string title, SortKey key ) => sort != key ? title : title + (descending ? " ↓" : " ↑");

	// The scope tabs carry their counts, so the header needs no separate badge.
	private static DrnTabs.Tab[] ScopeTabs( Row[] rows ) => new DrnTabs.Tab[]
	{
		new( nameof( Scope.Everyone ), "Everyone", "groups", Count: rows.Length ),
		new( nameof( Scope.Staff ), "Staff", "shield_person", Count: rows.Count( r => r.Staff ) ),
		new( nameof( Scope.Friends ), "Friends", "favorite", Count: rows.Count( r => r.Friend ) ),
	};

	private static string JobText( Row row ) => row.JobOrder == int.MaxValue ? "—" : row.Job;

	private static string Score( Row row ) => row.Kills.HasValue ? $"{row.Kills.Value} / {row.Deaths ?? 0}" : "—";

	// The second line of the job cell: a business job reads "Hospital · Doctor", so the role goes under the business.
	private static string JobTitle( Row row ) => JobText( row ).Split( " · " )[0];
	private static string JobRole( Row row ) => JobText( row ).Split( " · ", 2 ) is { Length: 2 } parts ? parts[1] : null;

	// Public facts about a player as words under the name, the most urgent first.
	private IEnumerable<(string Text, string Tone, string Tip)> StatusWords( Row row )
	{
		if ( WantedFor( row ) is { } warrant ) yield return ("Wanted", "drn-danger-text", WantedLine( warrant ));
		if ( row.Staff ) yield return ("Staff", "drn-accent-text", null);
		if ( row.Party ) yield return ("Party", "drn-success-text", PartyTip);
		if ( row.Friend ) yield return ("Friend", "drn-success-text", null);
		if ( row.Away ) yield return ("Away", "drn-muted", null);
	}

	private static string PingTone( int ping ) =>
		ping >= 150 ? "drn-danger-text" : ping >= 80 ? "drn-warning-text" : "drn-success-text";

	private static string PingIcon( int ping ) =>
		ping >= 150 ? "signal_cellular_alt_1_bar" : ping >= 80 ? "signal_cellular_alt_2_bar" : "signal_cellular_alt";

	private string EmptyLabel( int total, string term ) =>
		total == 0 ? "No players online yet"
		: term.Length > 0 ? $"No players match “{term}”"
		: scope == Scope.Staff ? "No staff online" : "No friends online";

	private void SortBy( SortKey key )
	{
		descending = sort == key && !descending;
		sort = key;
	}

	private void SetScope( string id )
	{
		if ( Enum.TryParse<Scope>( id, out var value ) ) scope = value;
	}

	private void ResetView()
	{
		scope = Scope.Everyone;
		Query = "";
	}

	private void ToggleGroup( string title )
	{
		if ( !collapsedJobs.Remove( title ) ) collapsedJobs.Add( title );
	}

	private bool IsExpanded( Row row ) => expanded is { } e && e.Id == row.Id && e.Account == row.Account &&
		ReferenceEquals( e.Player, row.Player );

	private bool ViewerCurrent => ReferenceEquals( viewer, Connection.Local ) && DrnRosterModel.Active( viewer );
	private bool ActionsOpen => open && ViewerCurrent && Panel.IsValid() && !Panel.IsDeleting;

	// The card defaults to the viewer when the expanded row is filtered out.
	private Connection ActionTarget( Row row ) =>
		ActionsOpen && (row.Self || IsExpanded( row )) ? Current( row ) : null;

	// Right-click a row: the same actions as the card, at the pointer (Theme's context menu). Picking one selects the row.
	private void RowMenu( Row row )
	{
		if ( !ActionsOpen || Current( row ) is null || DrnMenuPopup.OpenAtMouse( Panel ) is not { } menu ) return;
		expanded = (row.Id, row.Account, row.Player);
		menu.AddHeading( row.Name );
		if ( row.Individual )
		{
			menu.AddItem( "Steam profile", "badge", () => Profile( row ) );
			menu.AddItem( "Copy Steam ID", "content_copy", () => CopyId( row ) );
		}
		if ( !row.Self && row.Account > 0 ) menu.AddItem( "Report player", "flag", () => Report( row ) );
		if ( !row.Self && AnySanction )
		{
			menu.AddDivider();
			if ( CanSanction( DrnSanctionKind.Warn ) ) menu.AddItem( "Warn", "report", () => Sanction( row, DrnSanctionKind.Warn ) );
			if ( CanSanction( DrnSanctionKind.Mute ) ) menu.AddItem( "Staff mute", "comments_disabled", () => Sanction( row, DrnSanctionKind.Mute ) );
			if ( CanSanction( DrnSanctionKind.Kick ) ) menu.AddItem( "Kick", "person_remove", () => Sanction( row, DrnSanctionKind.Kick ), danger: true );
			if ( CanSanction( DrnSanctionKind.Ban ) ) menu.AddItem( "Ban", "gavel", () => Sanction( row, DrnSanctionKind.Ban ), danger: true );
		}
	}

	// The party tag's tooltip names the party (only the local player's own party is known here).
	private static string PartyTip => DrnRosterModel.PartyName is { } name ? $"Party: {name}" : "Party";

	private void Expand( Row row )
	{
		if ( !ActionsOpen ) return;
		expanded = IsExpanded( row ) ? null : (row.Id, row.Account, row.Player);
	}

	/// <summary>The exact connection behind a row, or null if it left or was replaced since render.</summary>
	private static Connection Current( Row row ) =>
		DrnRosterModel.Live( row.Player ) && row.Player.Id == row.Id && row.Player.SteamId.Value == row.Account ? row.Player : null;

	private void Profile( Row row ) => ActionTarget( row )?.FriendInfo.OpenInOverlay();

	// Games cannot mute directly. The Steam player card owns the mute control.
	private void PlayerCard( Row row )
	{
		if ( ActionTarget( row ) is { } c ) Game.Overlay.ShowPlayerCard( c.SteamId );
	}

	private void CopyId( Row row )
	{
		if ( ActionTarget( row ) is not { } c ) return;
		Clipboard.SetText( c.SteamId.ToString() );
		DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Success, $"Copied {row.Name}'s Steam ID", key: "copy-id", icon: "content_copy", seconds: 4 );
	}

	// Report this player: the roster closes and the M menu opens on Reports with them chosen.
	private void Report( Row row )
	{
		if ( row.Self || row.Account <= 0 || ActionTarget( row ) is null ) return;
		var (account, name) = (row.Account, row.Name);
		Close();
		if ( ViewerCurrent && Current( row ) is not null ) DrnReportsPage.OpenForm( account, name );
	}

	// Staff: the roster closes and the M menu opens on the Reports queue (the queue checks report access).
	private void ReportsQueue()
	{
		if ( !ActionsOpen || !DrnRosterModel.ViewerIsStaff ) return;
		Close();
		if ( ViewerCurrent && DrnRosterModel.ViewerIsStaff ) DrnReportsPage.OpenQueue();
	}

	// Staff actions: the host's RPCs recheck the caller's permission before acting.
	// Staff sanctions (Staff Admin 318f294): the dialog asks for a reason and a length, the host checks rank and
	// capability, audits it and enforces timed bans at join. A departed row must never become an offline sanction.
	private static bool CanSanction( DrnSanctionKind kind ) => DrnStaffSanctions.Can( kind );

	private static bool AnySanction => CanSanction( DrnSanctionKind.Warn ) || CanSanction( DrnSanctionKind.Mute ) ||
		CanSanction( DrnSanctionKind.Kick ) || CanSanction( DrnSanctionKind.Ban );

	private static int SanctionMask => (CanSanction( DrnSanctionKind.Warn ) ? 1 : 0) | (CanSanction( DrnSanctionKind.Mute ) ? 2 : 0) |
		(CanSanction( DrnSanctionKind.Kick ) ? 4 : 0) | (CanSanction( DrnSanctionKind.Ban ) ? 8 : 0);

	private void Sanction( Row row, DrnSanctionKind kind )
	{
		if ( row.Self || ActionTarget( row ) is not { } target || !CanSanction( kind ) ) return;
		DrnStaffSanctions.Open( Panel, target.Id.ToString(), row.Name, kind, ( ok, message ) =>
		{
			if ( !ok || !ActionsOpen || !IsExpanded( row ) ) return;
			// A successful removal can precede its reply. Never apply it to a replacement.
			var removal = kind is DrnSanctionKind.Kick or DrnSanctionKind.Ban;
			if ( Current( row ) is null && (!removal || Connection.Find( row.Id ) is not null) ) return;
			if ( !string.IsNullOrWhiteSpace( message ) ) DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Info, message.Trim(), icon: "gavel", seconds: 5 );
			if ( removal ) expanded = null;
			StateHasChanged();
		} );
	}

	// Remote voice playback, sampled at most ten times a second.
	private readonly HashSet<Guid> speakers = new();
	private double nextVoiceSample;

	private bool Speaking( Row row ) => !row.Self && speakers.Contains( row.Id );

	private void SampleVoice()
	{
		if ( RealTime.NowDouble < nextVoiceSample ) return;
		nextVoiceSample = RealTime.NowDouble + 0.1;
		speakers.Clear();
		foreach ( var pawn in Scene.GetAll<global::Player>() )
		{
			if ( !pawn.IsValid() || pawn.IsLocalPlayer || pawn.Network.Owner is not { IsActive: true } owner ) continue;
			var voice = pawn.GameObject.Components.GetInDescendantsOrSelf<Voice>();
			if ( voice.IsValid() && voice.LastPlayed < 0.5f ) speakers.Add( owner.Id );
		}
	}

	protected override int BuildHash()
	{
		if ( !open ) return 0;
		SampleVoice();
		int sum = 0, count = 0;
		foreach ( var c in Connection.All )
		{
			if ( !DrnRosterModel.Active( c ) ) continue;
			count++;
			sum = unchecked( sum + HashCode.Combine( HashCode.Combine( c, c.Id, c.SteamId.Value ), c.DisplayName, c.Ping.CeilToInt() / 5,
				VoiceChat.IsMuted( c ), speakers.Contains( c.Id ), DrnRosterModel.IsStaff( c ), DrnRosterJobs.For( c ).Title,
				DrnRosterModel.InMyParty( c.SteamId.Value, ReferenceEquals( c, Connection.Local ) ) )
				+ HashCode.Combine( PlayerData.For( c )?.Kills, PlayerData.For( c )?.Deaths ) );
		}
		return HashCode.Combine( HashCode.Combine( count, sum, DrnRosterJobs.For( Connection.Local ).Title, DrnRosterModel.ViewerIsStaff, DrnRosterModel.PreviewCount ),
			Query, scope, sort, descending, expanded, HashCode.Combine( Pinned, collapsedJobs.Count, DrnTheme.Revision, ServerTitle, PoliceHash(), DrnRosterModel.PartyName, DrnActivities.Revision, SanctionMask ), wide );
	}
}
