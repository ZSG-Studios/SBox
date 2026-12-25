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
	internal sealed record Row( string Text, string Icon, bool Header, bool Toggle, bool Checked, bool Enabled, Sandbox.UI.Menu Source, string Path );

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

	// The stock providers offer Ignite, Break and Delete on anything, and the host accepts them on an object with no
	// owner record, so the card does not offer them there. An owner who is offline still has one: a granted builder
	// keeps the actions and the host decides.
	private static bool Closed( GameObject target ) => !LocalIsAdmin && (IsCity( target ) || target.GetComponent<Ownable>() == null);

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
		var ownable = target.GetComponent<Ownable>();
		// No owner record: only an admin is offered anything (Closed).
		if ( ownable == null ) return "Admin only";
		var owner = ownable.Owner;
		return owner != null && owner == Connection.Local ? "Yours" : "Server checks access";
	}

	// The permission line and its colour, from Access(). Advice only, like Access itself.
	internal static string Permission( string access ) => access switch
	{
		"Yours" => "Yours. You can do everything below.",
		"View only" => "You can look at it, not change it.",
		"City object" => "City property. These are admin actions.",
		"Admin only" => "No owner. These are admin actions.",
		_ => "Not yours. The server checks each action."
	};

	internal static string Tone( string access ) => access switch { "Yours" => "drn-success-text", "View only" => "drn-warning-text", _ => "" };

	internal static string OwnerIcon( string owner ) => owner switch
	{
		"You" => "person", "City" => "location_city", "Unowned" or "Owner offline" => "person_off", _ => "group"
	};

	internal static string Model( GameObject target ) => target.GetComponent<Prop>()?.Model?.ResourceName;

	// UI-Plan section 18 "Object details": the model's own thumbnail. None for an object with no model file.
	internal static string PreviewPath( GameObject target )
	{
		var path = (target.GetComponent<Prop>()?.Model ?? target.GetComponent<ModelRenderer>()?.Model)?.ResourcePath;
		return string.IsNullOrEmpty( path ) ? null : $"thumb:{path}";
	}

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
		// City objects and objects with no owner record: everyone but an admin gets the facts and no actions.
		if ( Closed( target ) ) return;
		built = ContextMenuProviders.Build( target );
		Flatten( built, "" );
	}

	private void Flatten( Sandbox.UI.Menu menu, string path )
	{
		foreach ( var option in menu.Options )
		{
			if ( option == null || option.IsSeparator ) continue;
			if ( option.Options.Count > 0 )
			{
				actions.Add( new Row( option.Text, option.Icon, true, false, false, true, option, path + "/" + option.Text ) );
				Flatten( option, path + "/" + option.Text );
				continue;
			}
			var toggle = option.Toggled != null;
			if ( option.Clicked == null && !toggle ) continue;
			actions.Add( new Row( option.Text, option.Icon, false, toggle, toggle && option.Checked, option.Enabled, option, path + "/" + option.Text ) );
		}
	}

	private void Run( Row row )
	{
		// A provider closes over its original target. A hover or a replacement selection cannot authorize that click.
		if ( !this.IsValid() || IsDeleting || !IsVisible || row?.Source == null || !row.Enabled || row.Header ) return;
		if ( !Live( builtFor ) || !ReferenceEquals( Host?.SelectedObjects.LastOrDefault( Live ), builtFor ) ||
			!actions.Any( current => ReferenceEquals( current, row ) ) || !row.Source.Enabled ||
			Closed( builtFor ) ) return;
		var others = Host.SelectedObjects.Where( o => Live( o ) && !ReferenceEquals( o, builtFor ) && !Closed( o ) )
			.Take( MaxBatch - 1 ).ToArray();
		if ( row.Toggle )
		{
			// Like the stock menu: flip Checked first, since providers read sibling toggles' Checked in their callback.
			row.Source.Checked = !row.Source.Checked;
			row.Source.Toggled?.Invoke( row.Source.Checked );
		}
		else row.Source.Clicked?.Invoke();
		// Driving takes one object, and the host paces share changes, so those two stay on the last one picked.
		if ( row.Path != "/#spawnmenu.inspect.drive" && !row.Path.StartsWith( "/Share prop", StringComparison.Ordinal ) )
			foreach ( var other in others ) Repeat( other, row, row.Toggle && row.Source.Checked );
		// Providers mutate through host requests; rebuild so the card reflects the new state.
		Rebuild();
		StateHasChanged();
	}

	private const int MaxBatch = 32;

	// The same action on another selected object, built by the providers for that object, so each one still goes
	// through its own host check. An object that does not offer it is left alone.
	private static void Repeat( GameObject target, Row row, bool check )
	{
		var menu = ContextMenuProviders.Build( target );
		var found = Find( menu, row.Path, "" );
		if ( found is { Enabled: true } )
		{
			if ( !row.Toggle ) found.Clicked?.Invoke();
			else if ( found.Checked != check )
			{
				found.Checked = check;
				found.Toggled?.Invoke( check );
			}
		}
		menu.Delete( true );
	}

	private static Sandbox.UI.Menu Find( Sandbox.UI.Menu menu, string path, string at )
	{
		foreach ( var option in menu.Options )
		{
			if ( option == null || option.IsSeparator ) continue;
			var here = at + "/" + option.Text;
			if ( here == path && option.Options.Count == 0 ) return option;
			if ( option.Options.Count > 0 && Find( option, path, here ) is { } child ) return child;
		}
		return null;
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
		EndAboveVitals();
		// Changing targets is intentional when linking. Only retire a lost source.
		if ( DrnWireLinks.Pending is { } output && (!output.Component.IsValid() || !Live( output.Component.GameObject )) )
			DrnWireLinks.Cancel();
		if ( Target.IsValid() ) DrnWireLinks.Refresh();
		var target = Count > 0 ? Target : null;
		// Refresh on a selection change, and once a second for state such as frozen or ownership.
		if ( !ReferenceEquals( target, builtFor ) || (target.IsValid() && builtAt > 1f) )
		{
			// A new object starts at the top of its actions; the once-a-second refresh keeps the place.
			if ( !ReferenceEquals( target, builtFor ) )
				foreach ( var list in Descendants.Where( p => p.HasClass( "actions" ) ) ) list.ScrollOffset = 0;
			Rebuild();
			StateHasChanged();
		}
	}

	// The vitals card below stays in view (health): the card ends a gap above it and its actions scroll. With no
	// vitals card on screen the style sheet's own height applies.
	private void EndAboveVitals()
	{
#if !SERVER
		const float gap = 12f;
		var room = DrnPlayerHud.CardTop( Game.ActiveScene, Box.Rect ) is { } top ? (top - Box.Rect.Top) * ScaleFromScreen - gap : 0f;
		Style.MaxHeight = room > 0f ? Length.Pixels( MathF.Floor( room ) ) : null;
#endif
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
		HashCode.Combine( DrnWireLinks.Revision, Target.IsValid() ? DrnWireLinks.Wires( Target ).Count : 0 ) );
}
