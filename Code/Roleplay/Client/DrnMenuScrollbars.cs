using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Keep the menu's scroll controls outside the moving content and its Razor-owned children.</summary>
public sealed class DrnMenuScrollbars : Panel
{
#if !SERVER
	private readonly Dictionary<Panel, Rail> rails = new();
	private RealTimeUntil nextLayout;

	public override void Tick()
	{
		base.Tick();
		if ( !Parent.IsValid() || IsDeleting ) return;
		if ( nextLayout > 0 ) return;
		nextLayout = .1f;

		foreach ( var rail in rails.Values ) rail.Seen = false;
		FindScrollers( Parent );

		foreach ( var pair in rails )
		{
			var rail = pair.Value;
			if ( rail.Seen )
			{
				if ( rail.Parent == null ) rail.Parent = this;
				continue;
			}
			if ( pair.Key.IsValid() ) pair.Key.RemoveClass( "drn-menu-gutter" );
			rail.Delete( true );
			rails.Remove( pair.Key );
		}
	}

	// Walk the existing children without allocating an iterator for every panel.
	// Attach new rails only after this walk, outside the page's Razor tree.
	private void FindScrollers( Panel root )
	{
		for ( int i = 0, count = root.ChildrenCount; i < count; i++ )
		{
			var body = root.GetChild( i, false );
			if ( body == this || !body.IsValid() || body.IsDeleting ) continue;
			if ( body.HasChildren ) FindScrollers( body );
			if ( body.ComputedStyle?.OverflowY != OverflowMode.Scroll || !body.IsVisible ||
				body.HasClass( "drn-scroll-body" ) || body is TextEntry ||
				body.ScrollSize.y <= 1 || body.Box.RectInner.Height <= 1 ) continue;
			if ( !rails.TryGetValue( body, out var rail ) )
			{
				rail = new Rail( body );
				rails.Add( body, rail );
				body.AddClass( "drn-menu-gutter" );
			}
			rail.Seen = true;
		}
	}

	private sealed class Rail : Panel
	{
		private readonly Panel body;
		private readonly Panel thumb;
		private float travel, grab, laidOutOffset;
		private int themeRevision = -1;
		private bool highlighted;
		private (float Top, float Left, float Height) trackBox;
		private (float Top, float Height) gripBox;
		public bool Seen;

		public Rail( Panel body )
		{
			this.body = body;
			AddClass( "drn-menu-rail" );
			thumb = AddChild<Panel>( "drn-menu-grip" );
		}

		public override void Tick()
		{
			base.Tick();
			if ( !body.IsValid() || body.IsDeleting || !body.IsVisible || body.ScrollSize.y <= 1 )
			{
				if ( HasMouseCapture ) SetMouseCapture( false );
				SetClass( "hidden", true );
				return;
			}
			var rect = body.Box.Rect;
			var top = rect.Top;
			var bottom = rect.Bottom;
			for ( var p = body.Parent; p.IsValid() && p != Parent.Parent; p = p.Parent )
			{
				if ( p.ComputedStyle?.OverflowY is null or OverflowMode.Visible ) continue;
				top = MathF.Max( top, p.Box.Rect.Top );
				bottom = MathF.Min( bottom, p.Box.Rect.Bottom );
			}
			var scale = Parent.ScaleFromScreen;
			var height = (bottom - top) * scale - 8;
			SetClass( "hidden", height < 24 );
			if ( height < 24 )
			{
				if ( HasMouseCapture ) SetMouseCapture( false );
				return;
			}
			var y = (top - Parent.Box.Rect.Top) * scale + 4;
			var x = (rect.Right - Parent.Box.Rect.Left) * scale - 12;
			if ( trackBox != (y, x, height) )
			{
				trackBox = (y, x, height);
				Style.Top = y;
				Style.Left = x;
				Style.Height = height;
			}
			var visible = body.Box.RectInner.Height * body.ScaleFromScreen;
			var range = body.ScrollSize.y;
			var length = Math.Clamp( height * visible / (visible + range), 18, height - 4 );
			travel = height - length;
			if ( HasMouseCapture ) Seek();
			// A programmatic scroll can move the grip without updating the children's layout.
			var offset = body.ScrollOffset.y;
			if ( laidOutOffset != offset )
			{
				laidOutOffset = offset;
				body.Style.Dirty();
			}
			var position = travel * Math.Clamp( offset / range, 0, 1 );
			if ( gripBox != (position, length) )
			{
				gripBox = (position, length);
				thumb.Style.Height = length;
				thumb.Style.Top = position;
			}
			var active = HasHovered || HasMouseCapture;
			if ( active == highlighted && themeRevision == DrnTheme.Revision ) return;
			highlighted = active;
			themeRevision = DrnTheme.Revision;
			var theme = DrnTheme.Current;
			thumb.Style.BackgroundColor = Color.Parse( active
				? theme.Accent : DrnTheme.Mix( theme.Panel, theme.Text, 48 ) );
		}

		private void Seek()
		{
			if ( travel <= 0 || !body.IsValid() ) return;
			body.ScrollOffset = new Vector2( body.ScrollOffset.x,
				body.ScrollSize.y * Math.Clamp( (MousePosition.y - grab) / travel, 0, 1 ) );
		}

		protected override void OnMouseDown( MousePanelEvent e )
		{
			if ( e.MouseButton != MouseButtons.Left || !body.IsValid() ) return;
			var offset = MousePosition.y - (thumb.Box.Rect.Top - Box.Rect.Top) * ScaleFromScreen;
			var size = thumb.Box.Rect.Height * ScaleFromScreen;
			grab = offset >= 0 && offset <= size ? offset : size * .5f;
			SetMouseCapture( true );
			Seek();
			e.StopPropagation();
		}

		protected override void OnMouseUp( MousePanelEvent e )
		{
			if ( e.MouseButton != MouseButtons.Left || !HasMouseCapture ) return;
			SetMouseCapture( false );
			e.StopPropagation();
		}

		public override void OnMouseWheel( Vector2 delta )
		{
			if ( body.IsValid() ) body.OnMouseWheel( delta );
		}
	}
#endif
}
