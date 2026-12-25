using System;
using System.Linq;
using Sandbox;
using Sandbox.UI;
using Bar = DarkRPNext.Client.DrnBarOptions;

namespace DarkRPNext.Client;

public partial class DrnPreferences
{
	// A stable parent-owned reader, with an optional compare-and-publish callback.
	public sealed record HotbarBinding( Func<Bar.Snapshot> Read,
		Action<Bar.Snapshot, Bar.Values, Action<bool>> Publish = null );

	public HotbarBinding Hotbar { get; set; }
	private HotbarBinding barSource;
	private Bar.Snapshot barSnapshot;
	private Bar barEditor { get; set; }
	private Panel barTrigger { get; set; }
	private Panel barPage { get; set; }
	private Panel barOwner;
	private object barTicket;
	private long barEpoch;
	private bool bindBar, revealBar, enterBar, returnBar;
	private string barNotice;
	private DrnSettings hotbarTab;
	private DrnSettings HotbarParent => Embedded
		? AncestorsAndSelf.OfType<DrnSettings>().FirstOrDefault( page => page.ShowingHotbar ) : null;
	private bool ShowingBar => hotbarOpen || hotbarTab != null || HotbarParent != null;
	private bool HotbarEnglish =>
		string.Equals( Game.Language?.SelectedCode, "en", StringComparison.OrdinalIgnoreCase ) ||
		Game.Language?.SelectedCode?.StartsWith( "en-", StringComparison.OrdinalIgnoreCase ) == true;

	private Bar.Snapshot ReadHotbar()
	{
		if ( !HotbarEnglish || Hotbar?.Read == null || !this.IsValid() || IsDeleting || !IsVisible ||
			!Parent.IsValid() || Parent.IsDeleting || !Parent.IsVisible || CanApply == null ||
			Finished == null || sameSession == null || SessionRetired ) return null;
		try
		{
			var value = Hotbar.Read();
			return value?.Identity != null && value.Revision >= 0 && value.Saved != null &&
				!string.IsNullOrWhiteSpace( value.Saved.Mode ) && value.Saved.Percent > 0 ? value : null;
		}
		catch { return null; }
	}

	private bool BarCurrent( Bar.Snapshot value, long stamp ) =>
		hotbarOpen && (!Embedded || hotbarTab is { ShowingHotbar: true }) &&
		stamp == barEpoch && ReferenceEquals( barOwner, Parent ) &&
		ReferenceEquals( barSource, Hotbar ) && ReferenceEquals( value, barSnapshot ) &&
		Owned( barEditor ) && barEditor.IsVisible && ReferenceEquals( ReadHotbar(), value );

	private void OpenHotbar( Bar.Snapshot snapshot, long stamp, int epoch, int version )
	{
		if ( snapshot == null || stamp != barEpoch || !CanChange( epoch, version ) ||
			!ReferenceEquals( snapshot, barSnapshot ) || !ReferenceEquals( barSource, Hotbar ) ||
			!ReferenceEquals( ReadHotbar(), snapshot ) || !Owned( barTrigger ) ||
			(InputFocus.Next != null && InputFocus.Next != barTrigger) ) return;
		BeginHotbar( (InputFocus.Next ?? InputFocus.Current) == barTrigger );
	}

	private void BeginHotbar( bool focusEditor )
	{
		barOwner = Parent;
		hotbarOpen = bindBar = true;
		revealBar = !Embedded;
		enterBar = focusEditor;
		returnBar = false;
		if ( hotbarTab == null ) barNotice = null;
		cancelHotbar = () =>
		{
			if ( Finished != null && barTicket != null ) return;
			backFrame = Application.FrameCount;
			EndHotbar( Finished != null, null );
			if ( Finished != null ) hotbarTab?.LeaveHotbar();
		};
		focusReturn = null;
		manualReturn = null;
		generation++;
		barEpoch++;
		StateHasChanged();
	}

	private void EndHotbar( bool restoreFocus, string notice )
	{
		if ( !hotbarOpen ) return;
		var focus = InputFocus.Current;
		returnBar = hotbarTab == null && restoreFocus && InputFocus.Next == null &&
			(focus == null || !focus.IsValid() || Owned( focus ));
		hotbarOpen = bindBar = revealBar = enterBar = false;
		barEpoch++;
		generation++;
		barNotice = notice;
		barTicket = null;
		barOwner = null;
		cancelHotbar = null;
		if ( barEditor.IsValid() && !barEditor.IsDeleting ) barEditor.Retire();
		barEditor = null;
		barPage = null;
	}

	private void BindHotbar()
	{
		var snapshot = barSnapshot;
		var stamp = barEpoch;
		var writer = barSource.Publish;
		bindBar = false;
		bool Current( Bar.Snapshot expected ) => BarCurrent( expected, stamp );
		void Publish( Bar.Snapshot expected, Bar.Values proposed, Action<bool> done )
		{
			if ( barTicket != null || !Current( expected ) || writer == null ||
				CanApply?.Invoke() != true || InputFocus.Next is TextEntry )
			{
				done( false );
				return;
			}
			var ticket = barTicket = new object();
			void Reply( bool accepted )
			{
				if ( stamp != barEpoch || !ReferenceEquals( ticket, barTicket ) ) return;
				barTicket = null;
				var next = ReadHotbar();
				if ( !ReferenceEquals( barSource, Hotbar ) || !ReferenceEquals( barOwner, Parent ) ||
					!ReferenceEquals( next, expected ) )
				{
					var confirmed = accepted && next != null && ReferenceEquals( barSource, Hotbar ) &&
						ReferenceEquals( barOwner, Parent ) && ReferenceEquals( next.Identity, expected.Identity ) &&
						next.Revision > expected.Revision && next.Saved == proposed;
					EndHotbar( confirmed, confirmed ? null : BarChangedNotice );
					if ( confirmed )
					{
						barSnapshot = next;
						DrnNotify.Show( DrnNotifyKind.Success, "Hotbar settings saved.", key: "hotbar-settings" );
					}
					return;
				}
				// No authoritative new snapshot means no confirmed publication.
				done( false );
			}
			try { writer( expected, proposed, Reply ); }
			catch { Reply( false ); }
		}
		barEditor.Open( snapshot, Current, writer == null ? null : Publish, expected =>
		{
			if ( Current( expected ) ) EndHotbar( true, null );
		} );
	}

	private string BarChangedNotice => hotbarTab == null
		? "Hotbar settings changed. Reopen to review." : "Hotbar settings changed. Review the current values.";

	public override void Tick()
	{
		base.Tick();
		// Appearance and Hotbar share this editor so switching tabs keeps the palette draft.
		var tab = HotbarParent;
		if ( !ReferenceEquals( tab, hotbarTab ) )
		{
			EndHotbar( false, null );
			hotbarTab = tab;
			barNotice = null;
			barEpoch++;
		}
		var next = ReadHotbar();
		var changed = !ReferenceEquals( barSource, Hotbar ) || !ReferenceEquals( next, barSnapshot );
		if ( changed || (hotbarOpen && !ReferenceEquals( barOwner, Parent )) )
		{
			var replaced = hotbarOpen || barNotice != null;
			returnBar = false;
			EndHotbar( false, null );
			barNotice = replaced && next != null && ReferenceEquals( barSource, Hotbar ) &&
				ReferenceEquals( barSnapshot?.Identity, next.Identity ) ? BarChangedNotice : null;
			barSource = Hotbar;
			barSnapshot = next;
			barEpoch++;
		}
		if ( hotbarTab != null && !hotbarOpen && next != null )
			BeginHotbar( false );
		if ( hotbarOpen && Owned( barEditor ) && barEditor.IsVisible )
		{
			if ( bindBar ) BindHotbar();
			if ( revealBar && Owned( barPage ) && barPage.Box.Rect.Height > 0 && Owned( fieldScroll ) )
			{
				revealBar = false;
				if ( !fieldScroll.IsDragScrolling && InputFocus.Next == null )
					fieldScroll.ScrollIntoView( barPage.Box.Rect );
			}
			if ( enterBar && !revealBar )
			{
				var focus = InputFocus.Next ?? InputFocus.Current;
				if ( focus.IsValid() && !focus.IsDeleting && focus != barTrigger ) enterBar = false;
				else
				{
					var first = barEditor.Descendants.OfType<Button>().FirstOrDefault( p => p.IsVisible && !p.IsDeleting );
					if ( first.IsValid() && first.Box.Rect.Height > 0 )
					{
						enterBar = false;
						if ( DarkRPNext.DrnFocus.Has && InputFocus.Next == null && CanApply?.Invoke() == true ) first.Focus();
					}
				}
			}
		}
		if ( returnBar && !hotbarOpen && Owned( barTrigger ) && barTrigger.IsVisible && barTrigger.Box.Rect.Height > 0 )
		{
			returnBar = false;
			if ( !DarkRPNext.DrnFocus.Has || next == null || CanApply?.Invoke() != true || InputFocus.Next != null ||
				(InputFocus.Current.IsValid() && !InputFocus.Current.IsDeleting && InputFocus.Current != barTrigger) ) return;
			if ( barTrigger.Focus() && Owned( fieldScroll ) ) fieldScroll.ScrollIntoView( barTrigger.Box.Rect );
		}
	}

	public override void OnDeleted()
	{
		EndHotbar( false, null );
		Hotbar = barSource = null;
		barSnapshot = null;
		base.OnDeleted();
	}
}
