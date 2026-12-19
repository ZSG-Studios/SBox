using Sandbox;
using Sandbox.UI;
using System.Linq;

namespace DarkRPNext.Client;

public sealed partial class PrivateReplies
{
	// The live palette sheet for the drn-* classes the reader uses (no inline colours).
	private StyleSheet palette;
	private Panel replyRoot;
	private Panel styledList;
	private int replyLayoutRevision;
	private bool hiddenByReader;

	private static bool LiveRoot( Panel panel ) => panel.IsValid() && !panel.IsDeleting;

	private void PrepareReplyRoot()
	{
		var root = Panel;
		if ( ReferenceEquals( root, replyRoot ) || !LiveRoot( root ) ) return;
		if ( replyRoot != null )
		{
			// Invalidate actions captured by the previous tree even if the audience is unchanged.
			RetireReplyRoot();
			revision++;
			previewGeneration++;
			list = null;
			OpenButton = BackButton = ClearButton = null;
			lastFocus = null;
			focusBack = expanded;
		}
		replyRoot = root;
		hiddenByReader = false;
		root.Style.PointerEvents = PointerEvents.None;
		try
		{
			root.StyleSheet.Load( DrnThemedPanel.ComponentSheet );
			root.StyleSheet.Load( "/Roleplay/Client/PrivateReplies.razor.scss" );
		}
		catch ( System.Exception ) { Log.Warning( "Private replies could not load their stylesheet." ); }
		palette = null;
		DrnThemeSheet.Bind( root, ref palette );
	}

	partial void CheckReplyRoot( ref bool available )
	{
		available = Active && LiveRoot( replyRoot ) && ReferenceEquals( replyRoot, Panel ) &&
			replyRoot.IsVisible && replyRoot.Style.Display != DisplayMode.None &&
			replyRoot.Box.Rect.Width > 0 && replyRoot.Box.Rect.Height > 0;
	}

	protected override void OnDisabled()
	{
		Collapse();
		revision++;
		previewGeneration++;
		RetireReplyRoot();
		base.OnDisabled();
	}

	partial void RetireReplyRoot()
	{
		styledList = null;
		if ( !LiveRoot( replyRoot ) ) return;
		if ( !hiddenByReader )
		{
			hiddenByReader = true;
			replyLayoutRevision++;
			previewGeneration++;
		}
		replyRoot.Style.Display = DisplayMode.None;
		CityOverlay.ReleaseOwnedFocus( replyRoot );
	}

	protected override void OnTreeBuilt()
	{
		base.OnTreeBuilt();
		PrepareReplyRoot();
		// BuildHash includes DrnTheme.Revision, so a palette or contrast change rebuilds and rebinds here.
		if ( LiveRoot( replyRoot ) ) DrnThemeSheet.Bind( replyRoot, ref palette );
		if ( !LiveRoot( replyRoot ) || !ReferenceEquals( replyRoot, Panel ) ) return;
		if ( !Active || !Current() || (!expanded && entries.Count == 0) )
		{
			RetireReplyRoot();
			return;
		}
		if ( hiddenByReader )
		{
			hiddenByReader = false;
			replyRoot.Style.Display = DisplayMode.Flex;
		}
		if ( !expanded || !LiveRoot( list ) || ReferenceEquals( styledList, list ) ||
			!list.AncestorsAndSelf.Contains( replyRoot ) ) return;
		// Keep the original revision-keyed scroll owner. Never reset its scroll offset.
		styledList = list;
		list.Style.Set( "min-height:0;flex-shrink:1;flex-grow:1;flex-direction:column;overflow-y:scroll;overflow-x:hidden;" );
		foreach ( var row in list.Children )
		{
			if ( !LiveRoot( row ) || !row.HasClass( "receipt" ) ) continue;
			row.Style.Set( "flex-direction:column;flex-shrink:0;min-width:0;max-width:100%;" );
		}
	}
}
