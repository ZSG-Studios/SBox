using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The DarkRP Next C-menu object card. It sits inside the Sandbox <see cref="ContextMenuHost"/>, which keeps
/// owning the selection set and physgun dragging; hover and click picking come from <see cref="DrnPickLayer"/>
/// because Sandbox's pips (and their wiring and scrubbers) are hidden.
/// Actions come from the same <see cref="ContextMenuAttribute"/> providers as the right-click
/// menu, so the card shows exactly the options those providers offer and every one still goes
/// through its own host-side validation.
/// </summary>
public partial class DrnObjectCard
{
	internal sealed record Row( string Text, string Icon, bool Header, bool Toggle, bool Checked, bool Enabled, Sandbox.UI.Menu Source );

	private readonly List<Row> actions = new();
	private Sandbox.UI.Menu built;
	private GameObject builtFor;
	private RealTimeSince builtAt;
	private int actionRevision;


	private static SpawnMenuHost Host => Game.ActiveScene?.Get<SpawnMenuHost>();

	private static bool Live( GameObject obj ) =>
		obj.IsValid() && !obj.IsDestroyed && obj.Scene == Game.ActiveScene;

	internal int Count => Host?.SelectedObjects.Count( Live ) ?? 0;

	internal bool Hovering => Count == 0 && Hovered.IsValid();

	// Sandbox's pips are hidden, so hover comes from DarkRP Next's own pick layer.
	private GameObject Hovered => Live( DrnPickLayer.Hovered ) ? DrnPickLayer.Hovered : null;

	internal GameObject Target
	{
		get
		{
			var selected = Host?.SelectedObjects.LastOrDefault( Live );
			return selected.IsValid() ? selected : Hovered;
		}
	}

	internal static string Name( GameObject target )
	{
		var name = target.Name;
		if ( string.IsNullOrWhiteSpace( name ) || name.StartsWith( "prop", StringComparison.OrdinalIgnoreCase ) )
		{
			var model = target.GetComponent<Prop>()?.Model?.ResourceName;
			if ( !string.IsNullOrWhiteSpace( model ) ) name = model.Replace( '_', ' ' );
		}
		return string.IsNullOrWhiteSpace( name ) ? "Object" : name;
	}

	// City fixtures and map objects (Protection's city lock). IsCity reads the synced city tag plus the host owner record
	// (337980e), so it is exact on every peer: an editor or listen-server host's own props are never "City".
	internal static bool IsCity( GameObject target ) => DrnCityLock.IsCity( target );

	// Advice only: the host refuses non-admin edits to city objects whatever the card offers.
	private static bool LocalIsAdmin => Connection.Local is { } local && Permissions.Has( local, Permissions.Admin );

	internal static string Owner( GameObject target )
	{
		if ( IsCity( target ) ) return "City";
		var ownable = target.GetComponent<Ownable>();
		// Owner is Connection.Find( id ): null once the owner has left (their builds wait out the disconnect grace window).
		// Only the synced city tag makes something "City" (Protection v2, Release Audit P-15).
		if ( ownable == null ) return "Unowned";
		var owner = ownable.Owner;
		if ( owner == null ) return "Owner offline";
		return owner == Connection.Local ? "You" : owner.DisplayName;
	}

	internal static string State( GameObject target )
	{
		var body = target.GetComponent<Rigidbody>();
		if ( body == null ) return "Static";
		return body.MotionEnabled ? "Unfrozen" : "Frozen";
	}

	/// <summary>
	/// What the local player may do, read from the actions the providers offered. Advice only:
	/// every action is still checked by the host.
	/// </summary>
	internal static string Access( GameObject target, int offered )
	{
		if ( offered == 0 ) return "View only";
		if ( IsCity( target ) ) return "City object";
		var owner = target.GetComponent<Ownable>()?.Owner;
		// Stock providers can offer actions such as Delete without checking a prop grant.
		if ( owner == null ) return "View only";
		return owner == Connection.Local ? "Yours" : "Server checks access";
	}

	internal static string Model( GameObject target ) => target.GetComponent<Prop>()?.Model?.ResourceName;

	private void Rebuild()
	{
		var target = Count > 0 ? Target : null;
		built?.Delete( true );
		built = null;
		builtFor = target;
		builtAt = 0;
		// Even identical labels and counts now have new provider callbacks.
		actionRevision++;
		actions.Clear();
		if ( !target.IsValid() ) return;
		// City objects: only admins may tool or move them, so everyone else gets the facts and no actions.
		if ( IsCity( target ) && !LocalIsAdmin ) return;
		built = ContextMenuProviders.Build( target );
		Flatten( built, null );
	}

	private void Flatten( Sandbox.UI.Menu menu, string group )
	{
		foreach ( var option in menu.Options )
		{
			if ( option == null || option.IsSeparator ) continue;
			if ( option.Options.Count > 0 )
			{
				actions.Add( new Row( option.Text, option.Icon, true, false, false, true, option ) );
				Flatten( option, option.Text );
				continue;
			}
			var toggle = option.Toggled != null;
			if ( option.Clicked == null && !toggle ) continue;
			actions.Add( new Row( option.Text, option.Icon, false, toggle, toggle && option.Checked, option.Enabled, option ) );
		}
	}

	private void Run( Row row )
	{
		// A provider closes over its original target. A hover or a replacement selection cannot authorize that click.
		if ( !this.IsValid() || IsDeleting || !IsVisible || row?.Source == null || !row.Enabled || row.Header ) return;
		if ( !Live( builtFor ) || !ReferenceEquals( Host?.SelectedObjects.LastOrDefault( Live ), builtFor ) ||
			!actions.Any( current => ReferenceEquals( current, row ) ) || !row.Source.Enabled ||
			(IsCity( builtFor ) && !LocalIsAdmin) ) return;
		if ( row.Toggle )
		{
			// Like the stock menu: flip Checked first, since providers read sibling toggles' Checked in their callback.
			row.Source.Checked = !row.Source.Checked;
			row.Source.Toggled?.Invoke( row.Source.Checked );
		}
		else row.Source.Clicked?.Invoke();
		// Providers mutate through host requests; rebuild so the card reflects the new state.
		Rebuild();
		StateHasChanged();
	}

	private DrnWireMarkers markers;

	// The wiring endpoint layer sits beside the card in the ContextMenuHost, full size and click-through.
	private void MountMarkers()
	{
		if ( markers.IsValid() && !markers.IsDeleting && markers.Parent == Parent ) return;
		markers?.Delete( true );
		markers = null;
		if ( !Parent.IsValid() ) return;
		markers = Parent.AddChild<DrnWireMarkers>();
		try { markers.StyleSheet.Load( "/Roleplay/Client/Interface/Spawn/DrnObjectCard.razor.scss" ); }
		catch ( Exception ) { Log.Warning( "DarkRP Next wire markers could not load their stylesheet." ); }
	}

	public override void Tick()
	{
		base.Tick();
		MountMarkers();
		// Changing targets is intentional when linking. Only retire a lost source.
		if ( DrnWireLinks.Pending is { } output && (!output.Component.IsValid() || !Live( output.Component.GameObject )) )
			DrnWireLinks.Cancel();
		if ( Target.IsValid() ) DrnWireLinks.Refresh();
		var target = Count > 0 ? Target : null;
		// Refresh on a selection change, and once a second for state such as frozen or ownership.
		if ( !ReferenceEquals( target, builtFor ) || (target.IsValid() && builtAt > 1f) )
		{
			Rebuild();
			StateHasChanged();
		}
	}

	// Card clicks must never reach the world selection behind it.
	protected override void OnMouseDown( MousePanelEvent e )
	{
		e.StopPropagation();
		base.OnMouseDown( e );
	}

	public override void OnDeleted()
	{
		built?.Delete( true );
		built = null;
		markers?.Delete( true );
		markers = null;
		DrnWireLinks.Cancel();
		base.OnDeleted();
	}

	private void Touch() => StateHasChanged();

	protected override int BuildHash() => HashCode.Combine( Target, Count, Hovering, actions.Count,
		actionRevision, DrnTheme.Revision, Target.IsValid() ? State( Target ) + Owner( Target ) : "",
		HashCode.Combine( DrnWireLinks.Revision, DrnWireLinks.Recent, Target.IsValid() ? DrnWireLinks.Wires( Target ).Count : 0 ) );
}
