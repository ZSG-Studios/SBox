using DarkRPNext;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;
using Row = DarkRPNext.Client.DrnRosterModel.Row;
using Scope = DarkRPNext.Client.DrnRosterModel.Scope;
using SortKey = DarkRPNext.Client.DrnRosterModel.SortKey;

static class ScreenChecks
{
	internal static void Run( Action<bool, string> check )
	{
		FullScreen( check );
		Roster( check );
		VoiceAndActions( check );
		Route( check );
		Feed( check );
		BarPreferences( check );
		SwapButton( check );
		TopColumn( check );
		DevDamage( check );
		CueProbe.Check( check );
		DarkRPNext.Client.Boards.PreviewProbe.Check( check );
		DarkRPNext.Client.Rides.HolderChecks.Run( check );
		DarkRPNext.Client.Doors.DoorProbe.Check( check );
	}

	// User, 2026-12-23, three reports: M menu, Q menu, scoreboard and staff screens reach all four screen edges, at
	// every aspect and interface scale. The frame's declared size is worked out for each, so a rim or a cap fails here.
	private static void FullScreen( Action<bool, string> check )
	{
		var ui = Path.Combine( AppContext.BaseDirectory, "ui" );
		var frames = Path.Combine( AppContext.BaseDirectory, "frames" );
		foreach ( var (name, file, frame) in new[]
		{
			("M menu", "DrnMenuShell.razor.scss", ".guide-frame.home-frame"),
			("M menu construction view", "DrnMenuShell.razor.scss", ".guide-frame.construction-guide"),
			("scoreboard", "DrnScoreboard.razor.scss", ".frame"),
			("staff messages", "StaffComposer.razor.scss", ".desk"),
		} )
		{
			var declared = Declarations( File.ReadAllText( Path.Combine( file == "DrnMenuShell.razor.scss" ? frames : ui, file ) ) ).Where( d => d.Selector.EndsWith( frame, StringComparison.Ordinal ) ).ToList();
			check( declared.Any( d => d.Property == "width" ) && declared.Any( d => d.Property == "height" )
				&& !declared.Any( d => d.Property.StartsWith( "margin", StringComparison.Ordinal ) ), $"{name}: the frame declares its size and no margin" );
			foreach ( var (aspect, scale) in new[] { (16f / 9, 0.9f), (16f / 9, 1f), (16f / 9, 1.3f), (4f / 3, 1f), (4f / 3, 1.3f), (16f / 10, 1f),
				(64f / 27, 1f), (64f / 27, 1.3f), (32f / 9, 1f), (32f / 9, 1.3f) } )
			{
				// The screen in the panel's own units.
				float wide = 1080f * aspect / scale, high = 1080f / scale;
				var short_ = declared.Where( d => d.Property is "width" or "max-width" or "height" or "max-height" )
					.Where( d => !Covers( d.Value, d.Property.EndsWith( "width", StringComparison.Ordinal ) ? wide : high ) )
					.Select( d => $"{d.Property}: {d.Value}" ).ToList();
				check( short_.Count == 0, $"{name} reaches all four edges at {aspect:0.00}:1, {scale:0.0}x ({string.Join( ", ", short_ )})" );
			}
		}
		// The backdrops of the other full-screen layers: pinned to all four edges, or 100% both ways.
		foreach ( var (file, selector) in new[]
		{
			("DrnComponents.scss", ".drn-sheet-host"), ("DrnComponents.scss", ".drn-overlay-host"), ("DrnIntro.razor.scss", ".drn-intro"),
			("CivicBallotPanel.razor.scss", "CivicBallotPanel"), ("DrnJoiningView.razor.scss", "DrnJoiningView"), ("DrnStartupView.razor.scss", "DrnStartupView"),
		} )
		{
			var own = Declarations( File.ReadAllText( Path.Combine( frames, file ) ) ).Where( d => d.Selector == selector ).ToList();
			bool Is( string property, string value ) => own.Any( d => d.Property == property && d.Value == value );
			check( Is( "left", "0" ) && Is( "top", "0" ) && Is( "right", "0" ) && Is( "bottom", "0" ) || Is( "width", "100%" ) && Is( "height", "100%" ),
				$"{selector} covers the whole screen" );
		}
		var look = File.ReadAllText( Path.Combine( frames, "DrnMenuLook.cs" ) );
		check( look.Contains( "SpawnMenu .container {{ max-width: 100%; min-width: 1000px; padding: 0px; }}" )
			&& !File.ReadAllText( Path.Combine( frames, "DrnPlayerSettings.Model.cs" ) ).Contains( "( \"appearance.qWidth\"" ), "the Q menu fills the screen" );

		// Only 100%, or a length no screen reaches, fills the screen.
		static bool Covers( string value, float screen ) => value == "100%" ||
			value.EndsWith( "px", StringComparison.Ordinal ) && float.TryParse( value[..^2], out var pixels ) && pixels >= screen * 4;
	}

	// Every declaration with the selector of the block that holds it directly.
	private static IEnumerable<(string Selector, string Property, string Value)> Declarations( string scss )
	{
		scss = System.Text.RegularExpressions.Regex.Replace( scss, @"/\*[\s\S]*?\*/|(?<![:\w])//[^\n]*", "" );
		var open = new Stack<string>();
		var text = new System.Text.StringBuilder();
		foreach ( var c in scss )
		{
			if ( c == '{' ) { open.Push( text.ToString().Trim() ); text.Clear(); continue; }
			if ( c is not ';' and not '}' ) { text.Append( c ); continue; }
			var parts = text.ToString().Split( ':', 2 );
			if ( parts.Length == 2 && open.Count > 0 ) yield return (open.Peek(), parts[0].Trim(), parts[1].Trim());
			text.Clear();
			if ( c == '}' && open.Count > 0 ) open.Pop();
		}
	}

	// User decision: nothing sits at the right end outside hotbar management.
	private static void SwapButton( Action<bool, string> check )
	{
		check( !BarProbe.SwapShown( pointer: true, swapping: false, cursor: -1, held: false ), "a cursor alone (the emote wheel) shows no Swap button" );
		check( !BarProbe.SwapShown( false, false, -1, false ), "in play there is no Swap button" );
		check( BarProbe.SwapShown( false, false, 0, true ) && BarProbe.SwapShown( true, false, -1, true ), "holding the manage key shows Swap, with or without a cursor" );
		check( BarProbe.SwapShown( true, true, -1, false ), "a swap already started keeps its Cancel button" );

		var ui = Path.Combine( AppContext.BaseDirectory, "ui" );
		check( File.ReadAllText( Path.Combine( ui, "DrnWeaponBar.razor" ) ).Contains( "@if ( SwapShown( interactive, swapping, cursor, Held ) )" )
			&& File.ReadAllText( Path.Combine( ui, "DrnHudMount.Weapons.cs" ) ).Contains( "bar.Held = live && ManageHeld();" ), "the bar draws Swap by that rule, fed the manage key" );
	}

	// The care offer used to float at a fixed height, over the wanted and custody cards.
	private static void TopColumn( Action<bool, string> check )
	{
		var ui = Path.Combine( AppContext.BaseDirectory, "ui" );
		check( File.ReadAllText( Path.Combine( ui, "DrnHudMount.World.cs" ) ).Contains( "ReconcileHint(ref careOffer, topStack, true);" )
			&& !File.ReadAllText( Path.Combine( ui, "DrnCareOffer.razor.scss" ) ).Contains( "position: absolute" ), "the care offer flows in the top column, under the cards" );
	}

	// The direction cue is drawn only for damage with an instigator that is not the victim.
	private static void DevDamage( Action<bool, string> check ) =>
		check( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "ui", "DrnHudMount.Dev.cs" ) ).Contains( "new DamageInfo( 15, pawn.Scene.Camera?.GameObject, null )" ), "the dev hit names an attacker, so its cue can show" );

	private static Connection Join( long account, string name, string job, float ping, bool staff = false )
	{
		var c = new Connection { SteamId = new SteamId { Value = account }, DisplayName = name, Ping = ping };
		Connection.All.Add( c );
		PlayerData.Rows[c] = new PlayerData
		{
			PublicJobLabel = job, PublicJobId = job == "Citizen" ? "drn.citizen" : job == "Courier" ? "drn.courier" : "addon.job",
			Permissions = staff ? [Permissions.Admin] : [], Kills = 2, Deaths = 1,
		};
		return c;
	}

	// U3-37, U3-40, U6-32, R-59.
	private static void Roster( Action<bool, string> check )
	{
		var me = Connection.Local = Join( 1001, "Zoe", "Citizen", 30, staff: true );
		var sam = Join( 1002, "Sam", "Courier", 90 );
		var friend = Join( 1003, "Amy", "Citizen", 200 );
		var twin = Join( 1004, "Sam", "Citizen", 10 );
		GameManager.LocalParty = new( "Crew" );
		GameManager.Members.Add( 1002 );

		Row[] rows = DrnRosterModel.Snapshot();
		Row Of( Connection c ) => rows.Single( r => ReferenceEquals( r.Player, c ) );
		string Names( DrnRosterModel.Group[] groups ) => string.Join( "/", groups.Select( g => $"{g.Title}:{string.Join( ",", g.Rows.Select( r => r.Name ) )}" ) );
		DrnRosterModel.Group[] Build( string term = "", Scope scope = Scope.Everyone, SortKey sort = SortKey.Job, bool down = false ) =>
			DrnRosterModel.Build( rows, term, scope, sort, down );

		check( Names( Build() ) == "Citizen:Amy,Sam,Zoe/Courier:Sam", "the roster groups by job, names in order" );
		check( Names( Build( sort: SortKey.Ping ) ) == "Citizen:Sam,Zoe,Amy/Courier:Sam", "sorting by ping orders inside each job" );
		check( Names( Build( sort: SortKey.Name, down: true ) ) == "Citizen:Zoe,Sam,Amy/Courier:Sam", "sorting by name can be reversed" );
		check( Names( Build( "cour" ) ) == "Courier:Sam" && Names( Build( "zo" ) ) == "Citizen:Zoe" && Build( "nobody" ).Length == 0,
			"search matches name or job" );
		check( Names( Build( scope: Scope.Staff ) ) == "Citizen:Zoe" && Names( Build( scope: Scope.Friends ) ) == "Citizen:Amy,Zoe",
			"the Staff and Friends tabs filter the rows" );
		check( Of( me ).Staff && Of( me ).Self && !Of( sam ).Staff && Of( friend ).Friend, "rows carry the staff, self and friend marks" );
		check( Of( sam ).Duplicate && Of( twin ).Duplicate && Of( sam ).Tag != Of( twin ).Tag && Of( friend ).Tag == "",
			"two players with one name are told apart by a tag" );
		check( Of( me ).Party && Of( sam ).Party && !Of( twin ).Party, "the party mark is on the local player's own party only" );

		var board = new BoardProbe { viewer = me };
		var picked = Of( twin );
		board.Click( picked );
		board.Header( SortKey.Ping );
		board.scope = Scope.Everyone;
		board.Query = "sam";
		rows = DrnRosterModel.Snapshot();
		check( ReferenceEquals( board.Target( Of( twin ) ), twin ) && board.Target( Of( sam ) ) == null,
			"the selection stays on the same player through sorting, searching and a namesake" );
		board.Header( SortKey.Ping );
		check( board.descending && board.sort == SortKey.Ping, "clicking the same column again reverses it" );

		Connection.All.Remove( twin );
		check( board.Target( picked ) == null, "an action on a row whose player left is refused" );
		var replacement = Join( 1004, "Sam", "Citizen", 10 );
		rows = DrnRosterModel.Snapshot();
		check( board.Target( Of( replacement ) ) == null && board.Target( picked ) == null,
			"a rejoined player is not selected by the old row" );
		board.open = false;
		check( board.Target( Of( sam ) ) == null, "a closed roster acts on nobody" );
		Connection.All.Clear();
		PlayerData.Rows.Clear();
		GameManager.LocalParty = null;
		GameManager.Members.Clear();
	}

	// U3-37 speaking marker; U3-38 mute mark and who each row action reaches.
	private static void VoiceAndActions( Action<bool, string> check )
	{
		var me = Connection.Local = Join( 2001, "Zoe", "Citizen", 30, staff: true );
		var sam = Join( 2002, "Sam", "Courier", 90 );
		var amy = Join( 2003, "Amy", "Citizen", 40 );
		VoiceChat.Muted.Add( amy.Id );
		VoiceChat.Muted.Add( me.Id );
		Row[] rows = DrnRosterModel.Snapshot();
		Row Of( Connection c ) => rows.Single( r => ReferenceEquals( r.Player, c ) );
		check( Of( amy ).Muted && !Of( sam ).Muted && !Of( me ).Muted, "the mute mark follows the player card's mute, never on the own row" );

		var probe = new SpeakerProbe();
		global::Player Pawn( Connection owner, float played, bool local = false )
		{
			var pawn = new global::Player { Network = new( owner ), IsLocalPlayer = local };
			pawn.GameObject.Components.Voice = new SpeakerProbe.Voice { LastPlayed = played };
			probe.Scene.All.Add( pawn );
			return pawn;
		}
		Pawn( me, 0, local: true );
		var talking = Pawn( sam, 0.1f );
		Pawn( amy, 2 );
		RealTime.NowDouble = 100;
		probe.Sample();
		check( probe.Heard( Of( sam ) ) && !probe.Heard( Of( amy ) ) && !probe.Heard( Of( me ) ), "only another player heard in the last half second shows as speaking" );
		talking.GameObject.Components.Voice.LastPlayed = 3;
		RealTime.NowDouble = 100.05;
		probe.Sample();
		check( probe.Heard( Of( sam ) ), "voices are sampled at most ten times a second" );
		RealTime.NowDouble = 100.2;
		probe.Sample();
		check( !probe.Heard( Of( sam ) ), "the speaking mark clears when the voice stops" );

		var board = new BoardProbe { viewer = me };
		Game.Overlay.Cards.Clear();
		board.Card( Of( amy ) );
		check( Game.Overlay.Cards.Count == 0, "a row that is not selected opens no player card" );
		board.Click( Of( amy ) );
		board.Card( Of( amy ) );
		check( Game.Overlay.Cards.Count == 1 && Game.Overlay.Cards[0].Value == 2003, "the mute button opens the selected player's card" );

		DrnStaffSanctions.Allowed = false;
		board.Punish( Of( amy ), DrnSanctionKind.Mute );
		check( DrnStaffSanctions.Opened.Count == 0, "a sanction without the capability opens nothing" );
		DrnStaffSanctions.Allowed = true;
		board.Punish( Of( me ), DrnSanctionKind.Mute );
		check( DrnStaffSanctions.Opened.Count == 0, "nobody sanctions themselves" );
		board.Punish( Of( amy ), DrnSanctionKind.Mute );
		check( DrnStaffSanctions.Opened.SequenceEqual( new[] { amy.Id.ToString() } ), "a staff mute targets the selected connection" );

		board.ReportRow( Of( me ) );
		check( DrnReportsPage.Forms.Count == 0 && board.open, "nobody reports themselves" );
		board.ReportRow( Of( amy ) );
		check( DrnReportsPage.Forms.SequenceEqual( new[] { 2003L } ) && !board.open, "Report closes the roster and opens the form on that player" );

		DrnStaffSanctions.Allowed = false;
		VoiceChat.Muted.Clear();
		Connection.All.Clear();
		PlayerData.Rows.Clear();
	}

	// U3-39.
	private static void Route( Action<bool, string> check )
	{
		var route = new RouteProbe();
		route.Frame( pressed: true, held: true );
		check( route.Mounted && !route.board.Pinned, "pressing Tab opens the roster unpinned" );
		route.Frame( held: true );
		route.Frame( held: true );
		check( route.Mounted && route.Mounts == 1, "holding Tab keeps the one roster" );
		route.Frame();
		check( !route.Mounted, "releasing Tab closes it" );

		route.Frame( pressed: true, held: true );
		route.board.Pinned = true;
		route.Frame();
		check( route.Mounted, "a click pins it past the release" );
		route.Frame( pressed: true, held: true );
		check( !route.Mounted, "Tab closes a pinned roster" );

		route.Frame( toggle: true );
		check( route.Mounted && route.board.Pinned, "the toggle key opens it pinned" );
		route.Frame();
		route.Frame( escape: true );
		check( !route.Mounted && !Input.EscapePressed, "Esc closes it and is consumed" );
		route.Frame( command: true );
		check( route.Mounted && route.board.Pinned, "rp_roster opens it pinned" );

		var search = new TextEntry();
		route.board.Field = search;
		InputFocus.Current = search;
		route.board.Typing = true;
		route.Frame( toggle: true );
		check( route.Mounted, "the toggle letter typed into the roster's search does not close it" );
		InputFocus.Current = null;
		route.board.Typing = false;
		route.Cover = "inventory";
		route.Frame();
		check( !route.Mounted, "another menu closes it" );
		route.Frame( pressed: true, held: true );
		check( !route.Mounted, "and it never opens over one" );
		route.Cover = null;
		InputFocus.Current = new TextEntry();
		route.Frame( pressed: true, held: true );
		route.Frame( toggle: true );
		check( !route.Mounted, "keys typed into chat do not open it" );
		InputFocus.Current = null;
		check( route.Scene.Boards.Count( b => b.IsOpen ) == 0, "no roster is left mounted" );
	}

	// U3-45, U6-10.
	private static void Feed( Action<bool, string> check )
	{
		var scene = Game.ActiveScene = new Scene();
		var me = Connection.Local = new Connection { SteamId = new SteamId { Value = 1001 }, DisplayName = "Zoe" };
		Connection.All.Add( me );
		var root = new Panel();
		root.Box.Rect = new Rect { Width = 1920, Height = 1080 };
		var feed = root.AddChild<DrnEliminations>();
		var visit = true;
		check( feed.Bind( scene, () => visit, () => (100f, 500f) ), "the kill feed binds to the local visit" );
		void Kill( string victim, string attacker, long by, string tags = "", string attackerTags = "" ) =>
			feed.Present( victim, 2000, attacker, by, tags, attackerTags, "", null );
		string Read( Panel row ) => string.Join( " ", row.Children.OfType<Label>().Select( l => l.Text ) );

		Kill( "Sam", "Zoe", 1001, "head" );
		check( feed.Children.Count == 1 && Read( feed.Children[0] ) == "Zoe → · Headshot Sam", "one death draws one row" );
		feed.Tick();
		feed.Tick();
		check( feed.Children.Count == 1, "later frames never repeat a row" );
		check( feed.Children[0].Style.Text.Contains( "border-left-color: a" ), "your own kill is marked" );
		for ( var i = 0; i < 6; i++ ) Kill( $"V{i}", "Store Guard", 0, "", "npc" );
		check( feed.Children.Count == 5 && Read( feed.Children[4] ) == "NPC · Store Guard → V5", "at most five rows, oldest dropped" );
		RealTime.NowDouble += 7.1;
		feed.Tick();
		check( feed.Children.Count == 0, "rows go after seven seconds" );
		scene.Components.Add( new DrnBusinessNpc { DisplayName = "Teller" } );
		feed.Present( "Teller", 0, "Zoe", 1001, "", "", "npc", null );
		check( feed.Children.Count == 0, "a business NPC never appears in the feed" );
		Kill( "Zoe", null, 0, "fall" );
		check( Read( feed.Children[0] ) == "Fall Zoe", "a fall has no attacker" );
		GamePreferences.DrawKillFeed = false;
		feed.Tick();
		check( feed.Children.Count == 0, "turning the kill feed off clears it" );
		GamePreferences.DrawKillFeed = true;
		Kill( "Sam", "Zoe", 1001 );
		visit = false;
		feed.Tick();
		Kill( "Sam", "Zoe", 1001 );
		check( feed.Children.Count == 0, "rows end with the visit and a retired feed stays empty" );
		Connection.All.Clear();
	}

	// U2-32.
	private static void BarPreferences( Action<bool, string> check )
	{
		DrnBarOptions.Values Saved( string mode, int percent = 100, bool numbers = true, bool indicator = true ) => new( mode, numbers, indicator, percent );
		(float Scale, float Alpha) Show( DrnBarOptions.Values saved, bool managing = false, double since = 0 ) =>
			BarProbe.BarPresentation( saved, 1920, 1080, managing, since );

		check( Show( null ) == (1f, 1f) && Show( Saved( "Always" ), since: 60 ) == (1f, 1f), "Always: full size, never fades" );
		check( Show( Saved( "Compact" ) ) == (1f, 1f), "the removed Compact mode draws as Always" );
		check( Show( Saved( "On selection" ), since: 1 ).Alpha == 1f && Show( Saved( "On selection" ), since: 1.625 ).Alpha == 0.5f
			&& Show( Saved( "On selection" ), since: 2 ).Alpha == 0f, "On selection shows, then fades out by 1.75 s" );
		check( Show( Saved( "On selection", 80 ), managing: true, since: 60 ) == (1f, 1f), "managing the bar always shows it at full size" );
		check( Show( Saved( "Always", 80 ) ).Scale == 0.8f && Show( Saved( "Always", 150 ) ).Scale > 1f, "the scale setting resizes it" );
		check( Show( Saved( "Always", 37 ) ) == (1f, 1f), "an unknown saved value falls back to the default" );

		var bar = new DrnWeaponBar();
		BarProbe.ApplyBarLegend( bar, Saved( "Always", numbers: false ) );
		check( !bar.Numbers && bar.Indicator, "the number labels can be turned off alone" );
		BarProbe.ApplyBarLegend( bar, Saved( "Always", indicator: false ) );
		check( bar.Numbers && !bar.Indicator, "the bar indicator can be turned off alone" );
		BarProbe.ApplyBarLegend( bar, null );
		check( bar.Numbers && bar.Indicator, "without saved choices both show" );
	}
}

namespace DarkRPNext.Client
{
// Stand-ins for the damage cue's clock and admission; the state, Prune, Offer and sector rule are the game's own.
internal sealed partial class CueProbe
{
	static class Application { internal static ulong FrameCount = 7; }
	static class Time { internal static double NowDouble; }

	private Ticket live;
	private bool admitted = true;

	private bool Eligible( out Ticket ticket, out float yaw )
	{
		ticket = live with { Life = Guid.Empty };
		yaw = 0;
		return admitted;
	}

	// U6-11: damage indicators bound to the local victim's current life, drawn once.
	internal static void Check( Action<bool, string> check )
	{
		var cue = new CueProbe();
		var ticket = new Ticket( Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), Application.FrameCount );
		void Begin( Ticket next ) { cue.live = next; cue.current = next; cue.lastTime = Time.NowDouble; }
		Time.NowDouble = 10;
		Begin( ticket );
		cue.started = 10;

		cue.Offer( ticket, 10, 90f );
		cue.Offer( ticket, 10, 90f );
		check( cue.count == 1, "two hits from one direction draw one cue" );
		cue.Offer( ticket, 10, -90f );
		cue.Offer( ticket, 10, null );
		check( cue.count == 3, "each other direction, and a hit with none, has its own cue" );

		cue.Offer( ticket with { Life = Guid.NewGuid() }, 10, 45f );
		cue.Offer( ticket with { Frame = ticket.Frame - 1 }, 10, 45f );
		cue.Offer( ticket, 9, 45f );
		cue.Offer( ticket, 11, 45f );
		check( cue.count == 3, "a hit for another life or frame, from before this life or from the future is dropped" );

		Time.NowDouble = 14;
		cue.Prune( Time.NowDouble );
		check( cue.count == 0, "a cue lasts three seconds" );

		cue.Offer( ticket, 14, 0f );
		cue.admitted = false;
		cue.Offer( ticket, 14, 180f );
		check( cue.count == 0 && cue.current is null, "once the screen or victim no longer admits it, every cue is retired" );

		check( Sector( 0, 0 ) == 0 && Sector( 0, -90 ) == 2 && Sector( 0, 180 ) == 4 && Sector( 0, 90 ) == 6, "ahead, right, behind and left of the view land top, right, bottom and left" );
		check( Sector( 90, 90 ) == 0 && Sector( 90, 0 ) == 2, "the direction follows the view as it turns" );
	}
}
}

// Stand-ins for a noticeboard and what the player looks at; the preview's two rules are the game's own.
namespace DarkRPNext.Client.Boards
{
	internal class Component
	{
		internal GameObject GameObject;
	}

	internal sealed class GameObject
	{
		internal DrnBulletinBoard Board;
		internal T GetComponentInParent<T>( bool includeDisabled ) where T : class => Board as T;
	}

	internal sealed partial class DrnBulletinBoard : Component
	{
		internal string Preview = "";
	}

	internal static partial class PreviewProbe
	{
		private static bool IsValid( this DrnBulletinBoard board ) => board is not null;

		// C-07: noticeboard previews on look-at.
		internal static void Check( Action<bool, string> check )
		{
			var board = new DrnBulletinBoard { Preview = "Lost cat\n  Room to rent \n\n \nThird\nFourth" };
			var post = new Component { GameObject = new GameObject { Board = board } };
			check( BoardPreview( board ).SequenceEqual( ["Lost cat", "Room to rent"] ), "blank lines take none of the three places from the newest titles, trimmed" );
			board.Preview = "One\nTwo\nThree\nFour";
			check( BoardPreview( post ).SequenceEqual( ["One", "Two", "Three"] ), "no more than three, also when a part of the board is looked at" );
			board.Preview = "";
			check( BoardPreview( board ).Length == 0 && BoardPreview( new Component { GameObject = new GameObject() } ).Length == 0, "an empty board and anything else show none" );
		}
	}
}

// Stand-ins for HUD panels; which of a holder's children the ride card has to clear is the game's own rule.
namespace DarkRPNext.Client.Rides
{
	internal sealed class Panel
	{
		internal readonly List<Panel> Children = new();
		internal bool IsVisible = true, IsDeleting = false, Valid = true;
		internal (( float Width, float Height ) Rect, int None) Box;
		internal bool IsValid() => Valid;
	}

	internal static class HolderChecks
	{
		// U3-51: the full-canvas crosshair and the empty top column refused the ride card every frame.
		internal static void Run( Action<bool, string> check )
		{
			Panel Face( float w, float h, bool visible = true )
			{
				var face = new Panel { IsVisible = visible };
				face.Box.Rect = (w, h);
				return face;
			}

			var asked = new List<Panel>();
			bool Refuse( Panel face ) { asked.Add( face ); return false; }
			var holder = new Panel();
			check( HolderProbe.HolderClear( holder, Refuse ), "an empty holder covers nothing" );
			holder.Children.Add( Face( 0, 0 ) );
			holder.Children.Add( Face( 200, 0 ) );
			holder.Children.Add( Face( 200, 40, visible: false ) );
			check( HolderProbe.HolderClear( holder, Refuse ) && asked.Count == 0, "hidden and empty zero-sized children cover nothing" );
			var collapsed = Face( 0, 0 );
			collapsed.Children.Add( Face( 6, 6 ) );
			var outer = new Panel();
			outer.Children.Add( collapsed );
			check( !HolderProbe.HolderClear( outer, Refuse ) && asked.Count == 1, "what overflows a zero-sized panel still counts" );
			asked.Clear();
			holder.Children.Add( Face( 6, 6 ) );
			check( !HolderProbe.HolderClear( holder, Refuse ) && asked.Count == 1, "a painted child is judged by its own box" );
			check( HolderProbe.HolderClear( holder, _ => true ), "painted children beside the card leave room" );
		}
	}
}

// Stand-ins for a door object and Property's shared summary; which one the label reads is the game's own rule.
namespace DarkRPNext.Client.Doors
{
	internal sealed record DrnPropertySummary( GameObject GameObject, string DoorKey, string GroupId,
		string Ownership, string OwnerName, long OwnerSteamId, string PropertyTitle, int Price, bool Locked );

	internal sealed class GameObject
	{
		internal PropertyDoorInteraction Native;
		internal PropertyDoorMarker Marker;
		internal Bag Components => new( this );
		internal readonly record struct Bag( GameObject Of )
		{
			internal T Get<T>() where T : class => (object)Of.Native as T ?? (typeof( T ) == typeof( PropertyDoorMarker ) ? Of.Marker as T : null);
		}
	}

	internal sealed class PropertyDoorInteraction
	{
		internal bool Active = true, Locked = false;
		internal string Ownership = "city", OwnerName = "", PropertyTitle = "Town Hall";
		internal long OwnerSteamId = 0;
		internal int Price = 0;
	}

	internal sealed class PropertyDoorMarker { internal bool Active = true; }

	internal static class DrnPropertyDoors
	{
		internal static DrnPropertySummary Row;
		internal static bool TryGetSummary( GameObject target, out DrnPropertySummary summary ) => (summary = Row) is not null;
	}

	internal static partial class DoorProbe
	{
		private static bool IsValid( this object part ) => part is not null;

		// U3-46, U3-53: Downtown doors carry a marker and a published status, never a PropertyDoorInteraction.
		internal static void Check( Action<bool, string> check )
		{
			var door = new GameObject { Native = new PropertyDoorInteraction() };
			check( Summary( door ) is { PropertyTitle: "Town Hall", Ownership: "city" }, "a native property door is read from itself" );
			var downtown = new GameObject { Marker = new PropertyDoorMarker() };
			DrnPropertyDoors.Row = new( downtown, "d1", "g1", "for-sale", "", 0, "Loft", 4000, true );
			check( Summary( downtown ) is { PropertyTitle: "Loft", Price: 4000, Locked: true }, "a Downtown door shows its property's summary" );
			check( Summary( new GameObject() ) is null, "anything that is not a property door has no label" );
			downtown.Marker.Active = false;
			check( Summary( downtown ) is null, "nor does a switched-off marker" );
		}
	}
}

// The pawn as the roster's voice sampler sees it.
public sealed class Player
{
	public sealed record Link( Sandbox.Connection Owner );
	public sealed class Bag
	{
		internal DarkRPNext.Client.SpeakerProbe.Voice Voice;
		public T GetInDescendantsOrSelf<T>() where T : class => Voice as T;
	}
	public sealed class Body { public readonly Bag Components = new(); }
	public Link Network;
	public bool IsLocalPlayer;
	public readonly Body GameObject = new();
	public bool IsValid() => true;
}
