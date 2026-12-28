#if !SERVER
using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using static DarkRPNext.Client.DrnPieceBrowser;

namespace DarkRPNext.Client;

/// <summary>One City build outlet. The route owner refreshes before display and disposes before leaving.</summary>
internal sealed class DrnConstructionHost : IDisposable
{
	private const string Marker = "drn-construction-host";
	private readonly CityOverlay.Audience viewer;
	private readonly Guid visit;
	private readonly Panel[] path;
	private Func<Source> read;
	private Source missing;
	private Panel root, page, card;
	private Label message;
	private Button cancel;
	private DrnConstruction child;
	private DrnPieceBrowser browser;
	private Review ticket;
	private bool closed, refreshing, focusPending;
	private int palette = -1;

	private DrnConstructionHost( Panel parent, CityOverlay.Audience viewer, Guid visit, Func<Source> read )
	{
		this.viewer = viewer;
		this.visit = visit;
		this.read = read;
		if ( read == null ) missing = new Source( viewer, visit, null );
		path = parent.AncestorsAndSelf.ToArray();
	}

	internal static DrnConstructionHost Attach( Panel parent, CityOverlay.Audience viewer, Guid visit, Func<Source> read )
	{
		if ( !parent.IsValid() || parent.IsDeleting || viewer?.IsCurrent != true || visit == Guid.Empty ||
			parent.Children.Any( p => p.IsValid() && !p.IsDeleting && p.HasClass( Marker ) ) ) return null;
		var host = new DrnConstructionHost( parent, viewer, visit, read );
		try
		{
			host.root = parent.AddChild<Panel>( Marker );
			host.root.StyleSheet.Load( "/Roleplay/Client/Interface/Build/DrnBuildHosts.scss" );
			host.page = host.root.AddChild<Panel>();
			host.page.AddClass( "drn-build-fill" );
			host.child = host.page.AddChild<DrnConstruction>();
			host.message = host.root.AddChild<Label>();
			host.message.Tokenize = false;
			host.message.AddClass( "drn-build-message" );
			host.browser = new DrnPieceBrowser( host.child, viewer, visit, host.ReadSource, host.ReviewPiece );
			if ( host.Refresh() ) return host;
		}
		catch { host.Dispose(); throw; }
		host.Dispose();
		return null;
	}

	private bool Attached()
	{
		if ( closed || !viewer.IsCurrent || !root.IsValid() || root.IsDeleting ||
			!page.IsValid() || page.IsDeleting || !ReferenceEquals( page.Parent, root ) ||
			!child.IsValid() || child.IsDeleting || !ReferenceEquals( child.Parent, page ) ) return false;
		var node = root.Parent;
		foreach ( var expected in path )
		{
			if ( !ReferenceEquals( node, expected ) || !node.IsValid() || node.IsDeleting || !node.IsVisible ) return false;
			node = node.Parent;
		}
		return node == null;
	}

	private Source ReadSource()
	{
		if ( !Attached() ) return null;
		// Missing provider cannot grant an entry. A provider returning null retires the route.
		var value = read == null ? missing : read();
		return Attached() && value != null && ReferenceEquals( value.Actor, viewer ) && value.Visit == visit ? value : null;
	}

	internal bool Refresh()
	{
		if ( refreshing || !Attached() ) { Dispose(); return false; }
		refreshing = true;
		try
		{
			var state = browser.Refresh();
			if ( state == State.Retired || !Attached() ) { Dispose(); return false; }
			if ( ticket != null && !browser.IsCurrent( ticket ) )
			{
				EndCard();
				if ( !Attached() ) { Dispose(); return false; }
				state = browser.Refresh();
				if ( state == State.Retired || !Attached() ) { Dispose(); return false; }
			}
			var show = ticket == null && (state == State.Ready || state == State.Empty);
			page.Style.Display = show ? DisplayMode.Flex : DisplayMode.None;
			message.Style.Display = show || ticket != null ? DisplayMode.None : DisplayMode.Flex;
			message.Text = state switch
			{
				State.Missing => read == null ? "No catalogue source is connected." : "Waiting for catalogue approvals.",
				State.Unavailable => "Construction is unavailable for this visit.",
				State.Revoked => "No current approvals. Wait for a new catalogue.",
				_ => ""
			};
			if ( palette != DrnTheme.Revision ) Paint();
			RestoreFocus();
			return true;
		}
		finally { refreshing = false; }
	}

	private void ReviewPiece( Review selected )
	{
		if ( !Attached() || ticket != null || !browser.IsCurrent( selected ) || !Attached() ) return;
		var entry = child.Entries.FirstOrDefault( x => x.Id == selected.Piece.Id );
		if ( entry == null || !entry.Permitted || entry.Available != true ) { Dispose(); return; }
		ticket = selected;
		CityOverlay.ReleaseOwnedFocus( page );
		if ( !Attached() || !browser.IsCurrent( selected ) || !Attached() ) { EndCard(); return; }
		page.Style.Display = DisplayMode.None;
		card = root.AddChild<Panel>( "recipe-review" );
		card.AddClass( "drn-build-review" );
		var body = card.AddChild<Panel>();
		body.AddClass( "drn-build-review-body" );
		foreach ( var text in new[] { "Recipe review", entry.Name, entry.Id, entry.Category,
			entry.Description, "Read only. Nothing has been placed." } )
		{
			var line = body.AddChild<Label>();
			line.Tokenize = false;
			line.Text = text;
			line.Style.Set( "min-width:0;flex-shrink:0;white-space:normal;word-break:break-word;pointer-events:none;" );
		}
		cancel = card.AddChild<Button>();
		cancel.Text = "Cancel review";
		var button = cancel;
		button.AddEventListener( "onclick", () => CancelReview( selected, button ) );
		Paint();
		focusPending = true;
	}

	private void CancelReview( Review selected, Button button )
	{
		if ( !ReferenceEquals( selected, ticket ) || !ReferenceEquals( button, cancel ) ||
			!button.IsValid() || button.IsDeleting || !button.IsVisible || CityOverlay.LeavingFocus( button ) ||
			(InputFocus.Next ?? InputFocus.Current) is { } focus && focus != button ) return;
		if ( !Refresh() || !ReferenceEquals( selected, ticket ) ) return;
		browser.EndReview( selected );
		if ( closed ) return;
		EndCard();
		focusPending = true;
		Refresh();
	}

	private void RestoreFocus()
	{
		if ( !focusPending ) return;
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( focus.IsValid() && !focus.IsDeleting ) { focusPending = false; return; }
		Panel target = cancel;
		if ( ticket == null )
			target = child.Descendants.FirstOrDefault( p => p.HasClass( "actions" ) )?.Children.FirstOrDefault();
		if ( target.IsValid() && !target.IsDeleting && target.IsVisible && target.Box.Rect.Height > 0 )
			focusPending = !target.Focus();
	}

	private void Paint()
	{
		var colors = DrnTheme.Current;
		palette = DrnTheme.Revision;
		root.AddClass( "drn-build-host" );
		root.Style.Set( $"background-color:{colors.Panel};color:{colors.Text};" );

		if ( cancel.IsValid() )
			{ cancel.AddClass( "drn-build-cancel" ); cancel.Style.Set( $"background-color:{colors.Accent};color:{colors.AccentInk};" ); }
	}

	private void EndCard()
	{
		var old = card;
		card = null;
		cancel = null;
		ticket = null;
		focusPending = false;
		if ( !old.IsValid() || old.IsDeleting ) return;
		CityOverlay.ReleaseOwnedFocus( old );
		if ( old.IsValid() && !old.IsDeleting ) old.Delete( true );
	}

	public void Dispose()
	{
		if ( closed ) return;
		closed = true;
		read = null;
		missing = null;
		ticket = null;
		browser?.Retire();
		if ( !root.IsValid() || root.IsDeleting ) return;
		CityOverlay.ReleaseOwnedFocus( root );
		if ( root.IsValid() && !root.IsDeleting ) root.Delete( true );
	}
}
#endif
