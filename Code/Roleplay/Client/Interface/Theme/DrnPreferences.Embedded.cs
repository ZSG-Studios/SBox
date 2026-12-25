using System;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>
/// Embedded use inside a page that owns Discard and Apply (the Settings page): the colour editor hides its own
/// Reset/Cancel/Apply, lets the page scroll instead of scrolling itself, and the page calls these members.
/// </summary>
public partial class DrnPreferences
{
	private bool embedded;

	/// <summary>Hide the editor's own actions and inner scroll; the host page applies or discards through the members below.</summary>
	public bool Embedded
	{
		get => embedded;
		set { embedded = value; SetClass( "embedded", value ); }
	}

	/// <summary>The colour draft differs from the saved palette (an unreadable or half-typed draft counts as a change).</summary>
	public bool HasChanges => PaletteChanged || (barEditor.IsValid() && barEditor.HasChanges);

	private bool PaletteChanged
	{
		get
		{
			var draft = Draft();
			return draft == null || !draft.Values.SequenceEqual( DrnTheme.Current.Values, StringComparer.OrdinalIgnoreCase );
		}
	}

	/// <summary>The draft can be saved now: readable (contrast passes) and nobody saved newer colours meanwhile.</summary>
	public bool CanApplyChanges => Draft()?.Readable == true && !HasNewerPalette;
	internal bool HasPaletteConflict => HasNewerPalette;

	/// <summary>Save the colour draft. True when saved or when there was nothing to save; false keeps the draft and shows the problem.</summary>
	public bool ApplyChanges()
	{
		// The hotbar publish answers later; a refusal stays on screen in the hotbar editor.
		if ( barEditor.IsValid() ) barEditor.ApplyChanges();
		if ( !PaletteChanged ) return true;
		var draft = Draft();
		if ( draft?.Readable != true || HasNewerPalette ) return false;
		failed = !DrnTheme.TryApply( draft );
		if ( failed ) { edits++; return false; }
		savedRevision = DrnTheme.Revision;
		edits++;
		return true;
	}

	/// <summary>Drop the colour draft and go back to the saved palette, without closing anything.</summary>
	public void DiscardChanges()
	{
		failed = false;
		savedRevision = DrnTheme.Revision;
		Choose( DrnTheme.Current );
		if ( barEditor.IsValid() ) barEditor.DiscardChanges();
	}

	/// <summary>The page's Reset on the Hotbar tab: the hotbar draft goes back to the defaults.</summary>
	public void ResetHotbar()
	{
		if ( barEditor.IsValid() ) barEditor.ResetDefaults();
	}
}
