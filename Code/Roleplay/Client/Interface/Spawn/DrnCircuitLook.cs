using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Our look on the Circuit add-on's Q tab, whose files are not ours: <c>DrnCircuitLook.scss</c> for its paddings and
/// group headings, and its search field moved into the same box as the other Q searches (icon, rounded, a hint).
/// The add-on keeps its own text entry, so searching works as before.
/// </summary>
internal sealed class DrnCircuitLook : DrnThemedPanel
{
	private const string Sheet = "/Roleplay/Client/Interface/Spawn/DrnCircuitLook.scss";
	private TextEntry entry;

	public DrnCircuitLook()
	{
		AddClass( "drn-search" );
		AddClass( "drn-circuit-search" );
		AddChild<IconPanel>( "drn-icon drn-search-icon" ).Text = "search";
		// Above the list wherever it sits among the add-on's children.
		Style.Order = -1;
	}

	/// <summary>Cheap once done: call every frame the Q menu is open, since the add-on can rebuild its tab.</summary>
	internal static void Apply( Panel menu )
	{
		if ( menu.Descendants.FirstOrDefault( p => p.HasClass( "circuit-tab" ) ) is not { } tab ) return;
		if ( tab.Descendants.OfType<TextEntry>().FirstOrDefault( e => e.HasClass( "ct-filter" ) ) is not { } filter ) return;
		if ( filter.Parent is DrnCircuitLook || filter.Parent is not { } rail ) return;

		tab.Id = "drn-circuit";
		tab.StyleSheet.Load( Sheet );
		var box = rail.AddChild<DrnCircuitLook>();
		box.entry = filter;
		filter.Parent = box;
		// The add-on sizes the field inline for a column; here it shares a row with the icon.
		filter.Style.Width = null;
		filter.Style.FlexGrow = 1;
		filter.Style.FlexShrink = 1;
		filter.Placeholder = "Search circuit";
	}

	public override void Tick()
	{
		base.Tick();
		SetClass( "focused", entry.IsValid() && ReferenceEquals( InputFocus.Current, entry ) );
	}
}
