using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Shared local overlay lifetime, focus boundaries and keyboard navigation.</summary>
public abstract partial class CityOverlay : PanelComponent, Component.ISceneStage
{
	internal sealed record Participant( Connection Client, Guid Id, long Account )
	{
		internal string Number => Account.ToString( System.Globalization.CultureInfo.InvariantCulture );
		internal bool Current => Connection.Local is { } self && self.Id != Id && self.SteamId.Value != Account && Online( this );
		internal bool Matches( Connection current ) => ReferenceEquals( Client, current ) &&
			current.Id == Id && current.SteamId.Value == Account && ReferenceEquals( Connection.Find( Id ), current );
	}

	internal sealed record RecipientRow( Participant Target, string Label )
	{
		internal Panel Button { get; set; }
	}
	internal const int RecipientPageSize = 3;
	private protected static bool Online( Participant recipient )
	{
		var actor = recipient.Client;
		if ( !actor.IsActive || actor.IsHost || !recipient.Matches( actor ) ) return false;
		var found = false;
		foreach ( var current in Connection.All )
		{
			if ( current.SteamId.Value != recipient.Account && current.Id != recipient.Id ) continue;
			if ( found || !ReferenceEquals( actor, current ) ) return false;
			found = true;
		}
		return found;
	}

	internal static Participant[] CaptureRecipients( Connection local )
	{
		var roster = Connection.All.ToArray();
		var accounts = roster.GroupBy( c => c.SteamId.Value ).Where( group => group.Count() == 1 )
			.Select( group => group.Key ).ToHashSet();
		return roster.GroupBy( c => c.Id ).Where( group => group.Count() == 1 ).Select( group => group.First() )
			.Where( c => c.IsActive && !c.IsHost && c.Id != local.Id && c.SteamId.Value > 0 &&
				c.SteamId.Value != local.SteamId.Value && accounts.Contains( c.SteamId.Value ) )
			.OrderBy( c => c.SteamId.Value )
			.Select( c => new Participant( c, c.Id, c.SteamId.Value ) ).ToArray();
	}

	// Collision checks use the entire roster even when a local filter shows only one row.
	internal static RecipientRow[] RecipientChoices( Participant[] recipients, Participant[] visible = null )
	{
		var players = visible ?? recipients;
		if ( players.Length == 0 ) return [];

		static string Suffix( string id ) => id.Length > 5 ? id[^5..] : id;

		static RecipientRow Row( Participant player, string suffix )
		{
			var name = new string( (player.Client.DisplayName ?? "").Where( c => !char.IsControl( c ) &&
				char.GetUnicodeCategory( c ) != System.Globalization.UnicodeCategory.Format ).Take( 32 ).ToArray() );
			if ( name.Length > 0 && char.IsHighSurrogate( name[^1] ) ) name = name[..^1];
			return new RecipientRow( player, $"…{suffix}  ·  {name}" );
		}

		if ( players.Length == 1 )
		{
			var player = players[0];
			var id = player.Number;
			var suffix = Suffix( id );
			if ( id.Length > 5 && recipients.Any( other => other != player && other.Number.EndsWith( suffix, StringComparison.Ordinal ) ) )
				suffix = id;
			return [Row( player, suffix )];
		}

		// A null owner means at least two distinct participants share the ending.
		// Five-digit IDs can collide with longer IDs. Shorter IDs always display in full.
		var owners = new Dictionary<string, Participant>( StringComparer.Ordinal );
		foreach ( var other in recipients )
		{
			var id = other.Number;
			if ( id.Length < 5 ) continue;
			var suffix = Suffix( id );
			if ( !owners.TryGetValue( suffix, out var owner ) ) owners.Add( suffix, other );
			else if ( owner != null && owner != other ) owners[suffix] = null;
		}

		var rows = new RecipientRow[players.Length];
		for ( var i = 0; i < players.Length; i++ )
		{
			var player = players[i];
			var id = player.Number;
			var suffix = Suffix( id );
			if ( id.Length > 5 && owners.TryGetValue( suffix, out var owner ) && owner != player )
				suffix = id;
			rows[i] = Row( player, suffix );
		}
		return rows;
	}

	internal static bool MatchesRecipient( Participant player, string term ) =>
		term.Length == 0 || (player.Client.DisplayName ?? "").Contains( term, StringComparison.OrdinalIgnoreCase ) ||
		player.Number.EndsWith( term, StringComparison.Ordinal );

	// Keep the opening identities even if another player later joins under the same account.
	private protected sealed class RecipientFilter
	{
		internal TextEntry Entry { get; set; }
		internal Panel ClearButton { get; set; }
		internal string Query { get; private set; } = "";
		private readonly RecipientRow[] roster;
		internal bool HasOnlineRecipient => roster.Any( row => Online( row.Target ) );

		internal RecipientFilter( RecipientRow[] roster )
		{
			this.roster = roster;
		}

		internal bool Refresh( ref RecipientRow[] rows, ref int page, ref int revision )
		{
			if ( !Entry.IsValid() || (Entry.Text ?? "") == Query ) return false;
			Query = Entry.Text ?? "";
			var term = Query.Trim();
			rows = roster.Where( row => MatchesRecipient( row.Target, term ) && Online( row.Target ) ).ToArray();
			page = 0;
			revision++;
			return true;
		}

		internal void Clear( ref RecipientRow[] rows, ref int page, ref int revision )
		{
			if ( !Entry.IsValid() ) return;
			Entry.Text = "";
			Entry.ClearUndoHistory();
			Refresh( ref rows, ref page, ref revision );
			Entry.Focus();
		}

		internal void Release()
		{
			if ( !Entry.IsValid() ) return;
			if ( (InputFocus.Next ?? InputFocus.Current) == Entry ) Entry.Blur();
			Entry.Text = "";
			Entry.ClearUndoHistory();
		}
	}

#if !SERVER
	// The component can acquire a new native root without a new overlay visit.
	private Panel styledRoot;
	private readonly System.Collections.Generic.List<Panel> styledRoots = new();

	private void EnsureOverlaySheet()
	{
		var root = Panel;
		if ( closing || !root.IsValid() || root.IsDeleting || ReferenceEquals( styledRoot, root ) ) return;
		if ( !Scene.IsValid() || Scene.IsDestroyed || !ReferenceEquals( Scene, Game.ActiveScene ) ||
			!ReferenceEquals( ActiveOverlay( Scene ), this ) ) return;

		var path = this switch
		{
			DrnMenuShell _ => "/Roleplay/Client/DrnMenuShell.razor.scss",
			CivicBallotPanel _ => "/Roleplay/Modules/Voting/Client/CivicBallotPanel.razor.scss",
			StaffComposer _ => "/Roleplay/Modules/Moderation/Client/StaffComposer.razor.scss",
			_ => null
		};
		styledRoot = root;
		if ( path == null ) return;
		styledRoots.RemoveAll( previous => !previous.IsValid() || previous.IsDeleting );
		if ( styledRoots.Any( previous => ReferenceEquals( previous, root ) ) ) return;
		styledRoots.Add( root );
		root.StyleSheet.Load( path );
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		EnsureOverlaySheet();
	}
#endif

	private bool closing;
	private protected Panel Sheet { get; set; }
	// No screen returns to the old city guide any more (R-11): every overlay closes back to play.
	private protected bool ReturnsToGuide => false;
	private protected string DismissLabel => ReturnsToGuide ? "Back to guide" : "Close";

	// A recycled recipient ID cannot authorize a previous connection's private text.
	internal sealed record Audience( GameManager Owner, Connection Local, Guid Id )
	{
		internal bool IsBound => ReferenceEquals( Local, Connection.Local ) && HasSession( Owner, Id );
		internal bool IsCurrent => DrnFocus.Has && IsBound;
	}

	// Private UI can outlive the delivery callback while a connection or scene is retiring.
	internal static bool HasLiveRecipient( GameManager owner, Guid recipient ) =>
		DrnFocus.Has && HasSession( owner, recipient );

	internal static bool HasSession( GameManager owner, Guid recipient )
	{
		var scene = Game.ActiveScene;
		// Offline Find and All still include Local while the old scene can be retiring.
		// The editor dev session (rp_dev_session 1) lets the editor host stand in for a client.
		return !Application.IsDedicatedServer && (!Networking.IsHost || DrnDevSession.Active) && scene.IsValid() &&
			!scene.IsDestroyed && !scene.IsEditor && owner != null && owner == GameManager.Current &&
			owner.Scene == scene && Connection.Local is { } local && local.Id == recipient && local.IsActive &&
			ReferenceEquals( Connection.Find( recipient ), local ) && Connection.All.Contains( local );
	}

	internal static CityOverlay ActiveOverlay( Scene scene ) =>
		scene.GetAllComponents<CityOverlay>().FirstOrDefault( x => !x.closing );

#if !SERVER
	// A console bind can enter the shell without passing through GuideShortcut.
	private protected static bool CanOpenGuide( Scene scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor ||
			!DrnFocus.Has || Game.IsOnMenu || Game.IsMainMenuVisible ) return false;

		// The console can open the read-only guide without a local connection. Never reuse a retiring session.
		if ( Connection.Local is { } local && ((!Networking.IsActive && !DrnDevSession.Active) ||
			local.Id == Guid.Empty || !HasLiveRecipient( GameManager.Current, local.Id )) ) return false;

		if ( Input.Suppressed || Input.EscapePressed || DrnKeyCapture.HoldsKeys || Input.Pressed( "Chat" ) ||
			PrivateReplies.KeyPressed || SpawnMenuHost.IsOpen || Input.Down( "SpawnMenu" ) ||
			Input.Down( "ToolMenu" ) || Input.Down( "InspectMenu" ) || Inventory.IsOpen || Input.Down( "Score" ) ||
			scene.GetSystem<RosterShortcut>()?.Mounted == true ) return false;

		static bool OtherFocus( Panel focus ) => focus != null && !GuideShortcut.IsShortcutHint( focus );
		return !OtherFocus( InputFocus.Current ) && !OtherFocus( InputFocus.Next ) &&
			!ReportOpen( scene ) && !PrivateReplies.CoversQuote( scene ) &&
			!scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor );
	}
#endif

	internal static bool OwnsOverlayFocus( Scene scene, Panel focus ) =>
		ActiveOverlay( scene )?.OwnsFocus( focus ) == true;

	// Tab can queue a new focus target while Enter or Space still clicks the old button.
	internal static bool LeavingFocus( Panel button ) =>
		button != null && InputFocus.Current == button && InputFocus.Next is { } next && next != button;

	// Validate the destination before replacing the current panel. Destroy can be deferred.
	// Interface scale (Settings · Appearance, 90–130%) applies when a menu opens, like the roster. CityOverlay.Scale.cs.
	static partial void ApplyMenuScale( ScreenPanel screen );

	private protected static T Switch<T>( string title, Func<Scene, bool> available = null, bool onlyIfIdle = false )
		where T : CityOverlay, new()
	{
		var scene = Game.ActiveScene;
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return null;

		var active = ActiveOverlay( scene );
		if ( onlyIfIdle && active != null ) return null;
		if ( active is T )
		{
			active.Close();
			return null;
		}
		if ( available != null && !available( scene ) ) return null;

		if ( active != null && !active.CloseForNavigation() ) return null;
		var overlay = new GameObject( true, title )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
		};
		var screen = overlay.AddComponent<ScreenPanel>();
		screen.ZIndex = 250;
		ApplyMenuScale( screen );
		var child = overlay.AddComponent<T>();
#if !SERVER
		child.EnsureOverlaySheet();
#endif
		return child;
	}

	private protected virtual bool SessionValid() => true;

	internal static bool ReportOpen( Scene scene )
	{
#if !SERVER
		return ReportPanel.IsOpen( scene );
#else
		return false;
#endif
	}

	// Check clicks as well as frame input. A queued click may outlive its session.
	private protected bool CanInteract()
	{
		if ( closing ) return false;
		if ( !DrnFocus.Has || !Scene.IsValid() || Scene != Game.ActiveScene || !SessionValid() )
		{
			Close();
			return false;
		}
		// A report sits above the guide, independent of scene-stage ordering.
		if ( ReportOpen( Scene ) ) return false;
		// Apply the same F6 boundary to delayed button clicks and keyboard shortcuts.
		if ( Scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || (this is DrnMenuShell && reply.CoversEditor) ) ) return false;
		return !DialogOwnsInput() && OwnsFocus( InputFocus.Current ) && OwnsFocus( InputFocus.Next );
	}

	// The dialog may already be gone when this component's stage runs. Remember only its owning visit.
	private ulong? dialogDismissedFrame;

	internal static void DialogDismissed( Panel source )
	{
		var scene = Game.ActiveScene;
		if ( !source.IsValid() || source.IsDeleting || !source.IsVisible || !scene.IsValid() || scene.IsDestroyed ) return;
		var owner = ActiveOverlay( scene );
		if ( owner != null && source.AncestorsAndSelf.Contains( owner.Panel ) )
			owner.dialogDismissedFrame = Application.FrameCount;
	}

	// Theme resolves the actual popup layer and checks that the top dialog belongs to this page.
	private bool DialogOwnsInput() => dialogDismissedFrame == Application.FrameCount ||
		DrnOverlayHost.OwnsInputFor( Panel );

	private bool OwnsFocus( Panel focus ) => focus is null || focus.AncestorsAndSelf.Contains( Panel );

	void Component.ISceneStage.Start()
	{
#if !SERVER
		EnsureOverlaySheet();
#endif
		// Chat can open before its TextEntry appears in Current or Next.
		if ( !CanInteract() || Input.Pressed( "Chat" ) ) return;
		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			if ( !DismissLayer() ) Dismiss();
		}
		else if ( !HandleShortcut() )
		{
			// The engine already routes virtual-cursor clicks and scrolling to the UI. While the cursor is shown,
			// arrow keys reach the focused panel instead; CityKeyRelay handles those and marks the frame.
			if ( CityKeyRelay.HandledFrame + 1 >= Application.FrameCount && !Input.UsingController ) { }
			else if ( Input.Keyboard.Pressed( "LEFTARROW" ) || (Input.UsingController && Input.Pressed( "SlotPrev" )) ) ChangePage( -1 );
			else if ( Input.Keyboard.Pressed( "RIGHTARROW" ) || (Input.UsingController && Input.Pressed( "SlotNext" )) ) ChangePage( 1 );
			else if ( Input.Keyboard.Pressed( "UPARROW" ) ) MoveVertical( -1 );
			else if ( Input.Keyboard.Pressed( "DOWNARROW" ) ) MoveVertical( 1 );
			else if ( InputFocus.Current is null && Input.Keyboard.Pressed( "ENTER" ) ) Activate();
		}
		Input.Suppressed = true;
	}

	private protected virtual bool HandleShortcut() => false;

	/// <summary>Arrow and page keys typed into the overlay's focused panel (see CityKeyRelay). True when handled.</summary>
	private protected virtual bool TypedArrow( string key )
	{
		if ( !CanInteract() ) return false;
		switch ( key )
		{
			case "left": ChangePage( -1 ); return true;
			case "right": ChangePage( 1 ); return true;
			case "up": MoveVertical( -1 ); return true;
			case "down": MoveVertical( 1 ); return true;
			default: return false;
		}
	}
	private protected virtual void ChangePage( int step ) { }
	private protected virtual void Activate() { }

	private protected virtual void MoveVertical( int direction )
	{
		if ( Sheet is null ) return;
		Sheet.ScrollTo( Sheet.ScrollOffset + new Vector2( 0, direction * 72 ) );
	}

	private protected virtual bool DismissLayer() => false;

	private protected void Dismiss()
	{
		if ( !CanInteract() ) return;
		CloseForNavigation();
	}

	// Closing can synchronously retire the session or open another overlay.
	private bool CloseForNavigation()
	{
		var scene = Scene;
		var manager = GameManager.Current;
		var local = Connection.Local;
		// Destruction can change identity without replacing the connection object.
		var recipient = local?.Id;
		var account = local?.SteamId.Value;
		var live = local != null && HasSession( manager, local.Id );
		Close();
		return scene.IsValid() && scene == Game.ActiveScene && !scene.IsDestroyed &&
			ReferenceEquals( manager, GameManager.Current ) && ReferenceEquals( local, Connection.Local ) &&
			local?.Id == recipient && local?.SteamId.Value == account &&
			(!live || HasLiveRecipient( manager, local.Id )) && ActiveOverlay( scene ) == null;
	}

	// A queued handoff to another panel (including chat) takes precedence over our old focus.
	internal static void ReleaseOwnedFocus( Panel root )
	{
		if ( !root.IsValid() ) return;
		var next = InputFocus.Next;
		if ( next != null )
		{
			if ( !next.IsValid() || !next.AncestorsAndSelf.Contains( root ) ) return;
			next.Blur();
		}
		var current = InputFocus.Current;
		if ( InputFocus.Next == null && current.IsValid() && current != next &&
			current.AncestorsAndSelf.Contains( root ) ) current.Blur();
	}

	// A switch, stale scene or submitted request must never reopen the guide.
	private protected virtual void Close()
	{
		if ( closing ) return;
		closing = true;
#if !SERVER
		styledRoot = null;
		styledRoots.Clear();
#endif
		// Destroy is deferred. Retire this entire hit-test tree before another panel can open.
		if ( Panel.IsValid() ) Panel.Style.Display = DisplayMode.None;
		ReleaseOwnedFocus( Panel );
		GameObject.Destroy();
	}
}
