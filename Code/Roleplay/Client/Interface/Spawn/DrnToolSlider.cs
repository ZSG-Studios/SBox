using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// A number setting: a themed track to click or drag, with the value beside it. <see cref="Changed"/> follows the
/// drag; <see cref="Released"/> fires once when the mouse lets go, so the owner saves then.
/// </summary>
public sealed class DrnToolSlider : DrnThemedPanel
{
	[Parameter] public float Min { get; set; }
	[Parameter] public float Max { get; set; } = 1f;
	[Parameter] public float Step { get; set; }
	[Parameter] public float Value { get; set; }
	[Parameter] public Action<float> Changed { get; set; }
	[Parameter] public Action Released { get; set; }

	private readonly Panel track;
	private readonly Panel fill;
	private readonly Panel knob;
	private readonly Label number;

	public DrnToolSlider()
	{
		AddClass( "drn-tool-slider" );
		var rail = AddChild<Panel>( "rail" );
		track = rail.AddChild<Panel>( "drn-progress" );
		fill = track.AddChild<Panel>( "drn-progress-fill" );
		knob = rail.AddChild<Panel>( "knob drn-accent-bar" );
		number = AddChild<Label>( "drn-label" );
		number.Tokenize = false;
	}

	public override void Tick()
	{
		base.Tick();
		if ( HasMouseCapture ) Seek();
		var at = Length.Percent( DrnToolValues.Fraction( Value, Min, Max ) * 100f );
		fill.Style.Width = at;
		knob.Style.Left = at;
		number.Text = DrnToolValues.Text( Value, Step );
	}

	private void Seek()
	{
		var rect = track.Box.Rect;
		if ( rect.Width <= 0f ) return;
		var next = DrnToolValues.At( (Mouse.Position.x - rect.Left) / rect.Width, Min, Max, Step );
		if ( next == Value ) return;
		Value = next;
		Changed?.Invoke( next );
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		SetMouseCapture( true );
		Seek();
		e.StopPropagation();
	}

	protected override void OnMouseUp( MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( e.MouseButton != MouseButtons.Left || !HasMouseCapture ) return;
		SetMouseCapture( false );
		Released?.Invoke();
		e.StopPropagation();
	}
}
