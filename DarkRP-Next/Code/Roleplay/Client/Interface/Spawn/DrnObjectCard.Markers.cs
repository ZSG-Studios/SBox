using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Wiring endpoint markers in C (U3-23): a small Theme chip over each wirable object that matters right now (the
/// selected or hovered one, the object a pending link starts from, and the far ends of the selected object's wires),
/// naming its outputs and inputs; plus a dotted preview from the pending output to the cursor. Display only: it takes
/// no mouse input, so picking stays with DrnPickLayer. Added beside the card by <see cref="DrnObjectCard"/>.
/// </summary>
internal sealed class DrnWireMarkers : Panel
{
	private const int PreviewDots = 14;
	private readonly Dictionary<GameObject, Marker> markers = new();
	private readonly List<Panel> dots = new();

	private sealed class Marker
	{
		public Panel Chip;
		public Label Text;
		public IconPanel Icon;
	}

	public DrnWireMarkers()
	{
		AddClass( "drn-wire-markers" );
		Style.PointerEvents = PointerEvents.None;
	}

	public override void Tick()
	{
		base.Tick();
		var camera = this.Scene?.Camera;
		var wanted = camera.IsValid() && DrnWireLinks.Allowed && InspectCursor.IsOpen ? Wanted().ToList() : [];

		foreach ( var gone in markers.Keys.Where( k => !wanted.Contains( k ) ).ToList() )
		{
			markers[gone].Chip.Delete( true );
			markers.Remove( gone );
		}

		var viewport = Box.Rect.Size;
		Vector2? from = null;
		foreach ( var target in wanted )
		{
			if ( !markers.TryGetValue( target, out var marker ) )
			{
				marker = new Marker { Chip = AddChild<Panel>( "drn-wire-marker drn-surface" ) };
				marker.Icon = marker.Chip.AddChild<IconPanel>( "drn-icon" );
				marker.Icon.Text = "cable";
				marker.Text = marker.Chip.AddChild<Label>( "drn-caption" );
				markers[target] = marker;
			}
			var at = Project( camera, target );
			marker.Chip.Style.Display = at is null ? DisplayMode.None : DisplayMode.Flex;
			if ( at is not { } point ) continue;
			marker.Chip.Style.Left = Length.Pixels( point.x );
			marker.Chip.Style.Top = Length.Pixels( point.y );
			marker.Text.Text = Describe( target );
			// The pending link's start: accent icon (Theme's runtime colour), nothing resizes.
			marker.Icon.SetClass( "drn-accent-text", target == DrnWireLinks.PendingRoot );
			if ( target == DrnWireLinks.PendingRoot ) from = point;
		}

		Preview( from, viewport );
	}

	/// <summary>The objects worth a marker: selected or hovered, the pending link's start, and the selected object's wire ends.</summary>
	private static IEnumerable<GameObject> Wanted()
	{
		var seen = new HashSet<GameObject>();
		IEnumerable<GameObject> Candidates()
		{
			var host = Game.ActiveScene?.Get<SpawnMenuHost>();
			if ( host is not null )
				foreach ( var selected in host.SelectedObjects.Where( o => o.IsValid() ) ) yield return selected.Root;
			if ( DrnPickLayer.Hovered is { } hovered && hovered.IsValid() ) yield return hovered.Root;
			if ( DrnWireLinks.PendingRoot is { } pending && pending.IsValid() ) yield return pending;
			var last = host?.SelectedObjects.LastOrDefault( o => o.IsValid() );
			if ( last.IsValid() )
				foreach ( var wire in DrnWireLinks.Wires( last ) )
				{
					if ( wire.Info.Source.IsValid() ) yield return wire.Info.Source.GameObject.Root;
					if ( wire.Info.Target.IsValid() ) yield return wire.Info.Target.GameObject.Root;
				}
		}
		foreach ( var go in Candidates() )
			if ( go.IsValid() && seen.Add( go ) && DrnWireLinks.HasPorts( go ) ) yield return go;
	}

	private static string Describe( GameObject target )
	{
		var outputs = DrnWireLinks.Outputs( target ).Select( p => p.Description.Title ).Select( t => LocalizedText.Resolve( t ) ).Distinct().ToList();
		var inputs = DrnWireLinks.Inputs( target ).Select( p => p.Description.Title ).Select( t => LocalizedText.Resolve( t ) ).Distinct().ToList();
		var parts = new List<string>();
		if ( outputs.Count > 0 ) parts.Add( "Out: " + string.Join( ", ", outputs.Take( 3 ) ) + (outputs.Count > 3 ? "…" : "") );
		if ( inputs.Count > 0 ) parts.Add( "In: " + string.Join( ", ", inputs.Take( 3 ) ) + (inputs.Count > 3 ? "…" : "") );
		return string.Join( " · ", parts );
	}

	private Vector2? Project( CameraComponent camera, GameObject target )
	{
		Vector3 centre;
		try { centre = target.GetBounds().Center; }
		catch ( Exception ) { centre = target.WorldPosition; }
		var pixels = camera.PointToScreenPixels( centre, out var behind );
		if ( behind ) return null;
		var point = pixels * ScaleFromScreen;
		return new Rect( Vector2.Zero, Box.Rect.Size ).IsInside( point ) ? point : null;
	}

	/// <summary>Dots from the pending output's marker to the cursor while a link waits for its other end.</summary>
	private void Preview( Vector2? from, Vector2 viewport )
	{
		var show = from is not null && DrnWireLinks.Pending is not null;
		while ( dots.Count < PreviewDots ) dots.Add( AddChild<Panel>( "drn-wire-dot drn-accent-bar" ) );
		var to = Mouse.Position * ScaleFromScreen;
		for ( var i = 0; i < dots.Count; i++ )
		{
			var dot = dots[i];
			dot.Style.Display = show ? DisplayMode.Flex : DisplayMode.None;
			if ( !show ) continue;
			var t = (i + 1f) / (dots.Count + 1f);
			var point = Vector2.Lerp( from.Value, to, t );
			dot.Style.Left = Length.Pixels( point.x );
			dot.Style.Top = Length.Pixels( point.y );
		}
	}
}
