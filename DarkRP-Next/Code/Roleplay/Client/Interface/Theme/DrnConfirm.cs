using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Confirmation dialog: a small card centred over a scrim, with a title, one detail line and Cancel + the confirm button.
/// <code>
/// DrnConfirm.Open( this, "Sell this house?", "You get $12,500. Keys stop working at once.", "Sell", () => Sell() );
/// </code>
/// Cancel, a click outside, Escape, pad Back, or the source going away closes it without calling <c>confirmed</c>.
/// Keyboard and pad: Up/Down or SlotPrev/SlotNext move between the buttons, Enter or Use presses; a destructive
/// dialog starts on Cancel.
/// The server still checks the action; the dialog only asks the player. For a quick inline check use DrnConfirmRow.
/// </summary>
public sealed class DrnConfirm : DrnOverlayHost
{
	private readonly System.Collections.Generic.List<Panel> buttons = new();
	private int highlighted = -1;

	private DrnConfirm() => AddClass( "drn-scrim" );

	public override void Tick()
	{
		base.Tick();
		if ( !this.IsValid() || IsDeleting ) return;
		highlighted = Navigate( buttons, highlighted, b => { if ( b is DrnButton button ) button.Pressed?.Invoke(); } );
	}

	/// <param name="source">The panel asking (a button or the page); the dialog closes if it goes away.</param>
	/// <param name="title">The question, short: "Fire Alex Mercer?"</param>
	/// <param name="detail">What happens, one or two lines. May be null.</param>
	/// <param name="confirmText">The action, as a verb: "Fire", "Sell", "Leave".</param>
	/// <param name="confirmed">Runs once when the player confirms; the dialog then closes.</param>
	/// <param name="danger">Destructive: red confirm button.</param>
	/// <param name="cancelText">The cancel button text.</param>
	/// <param name="cancelled">Runs when the player cancels or the dialog closes without confirming. May be null.</param>
	public static DrnConfirm Open( Panel source, string title, string detail, string confirmText, Action confirmed,
		bool danger = true, string cancelText = "Cancel", Action cancelled = null )
	{
		var dialog = new DrnConfirm();
		if ( !dialog.Attach( source ) ) { dialog.Delete(); return null; }
		var done = false;
		dialog.Closed = () => { if ( !done ) cancelled?.Invoke(); };

		var card = dialog.Add.Panel( "drn-card drn-dialog" );
		var head = card.Add.Panel( "drn-dialog-head" );
		AddIcon( head, danger ? "warning" : "help", danger ? "drn-icon drn-danger-text" : "drn-icon drn-accent-text" );
		AddText( head, title, "drn-heading" );
		if ( !string.IsNullOrEmpty( detail ) )
		{
			AddText( card, detail, "drn-text drn-muted" );
		}
		var actions = card.Add.Panel( "drn-actions" );
		var cancel = actions.AddChild<DrnButton>();
		cancel.Text = cancelText ?? "Cancel";
		cancel.Variant = DrnButton.Kind.Ghost;
		cancel.Pressed = dialog.Cancel;
		var ok = actions.AddChild<DrnButton>();
		ok.Text = confirmText ?? "Confirm";
		ok.Variant = danger ? DrnButton.Kind.Danger : DrnButton.Kind.Primary;
		ok.Pressed = () =>
		{
			if ( done || !dialog.CurrentDialog ) return;
			done = true;
			dialog.Close();
			confirmed?.Invoke();
		};
		dialog.buttons.Add( cancel );
		dialog.buttons.Add( ok );
		// A destructive dialog starts on Cancel, so a stray Enter or Use never confirms it.
		dialog.highlighted = danger ? 0 : 1;
		dialog.buttons[dialog.highlighted].SetClass( "highlight", true );
		dialog.buttons[dialog.highlighted].Focus();
		return dialog;
	}
}
