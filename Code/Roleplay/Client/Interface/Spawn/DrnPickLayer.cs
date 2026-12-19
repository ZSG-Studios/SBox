using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The C-menu pick surface that replaces Sandbox's pips. It sits under the <see cref="DrnObjectCard"/> inside
/// <see cref="ContextMenuHost"/>, traces the object under the mouse, and turns a left click into the host's own
/// selection (Run adds to it). Clicks still bubble to the host, so physgun dragging and freezing work unchanged.
/// Selection is presentation only: every action on it is checked by the host.
/// </summary>
public sealed class DrnPickLayer : Panel
{
	private const float Reach = 5000f;

	/// <summary>The object under the mouse while C is open and the pointer is over the world, not the card.</summary>
	internal static GameObject Hovered { get; private set; }

	private bool pickPending;
	private GameObject pick;
	private GameObject[] keep = [];

	public DrnPickLayer()
	{
		AddClass( "drn-pick-layer" );
	}

	public override void Tick()
	{
		base.Tick();
		Hovered = HasHovered && InspectCursor.IsOpen && !InspectCursor.IsDragging ? Trace() : null;

		// The host clears its selection on every world click (it finds no pip); restore it, then add the pick.
		if ( !pickPending ) return;
		pickPending = false;
		var host = this.Scene?.Get<SpawnMenuHost>();
		if ( host is null ) return;
		foreach ( var kept in keep ) if ( kept.IsValid() ) host.SelectObject( kept );
		host.SelectObject( pick );
		keep = [];
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		if ( e.MouseButton == MouseButtons.Left )
		{
			pick = Trace();
			var host = this.Scene?.Get<SpawnMenuHost>();
			keep = Input.Down( "run" ) && host is not null ? host.SelectedObjects.Where( o => o.IsValid() ).ToArray() : [];
			pickPending = true;
		}
		// Not stopped: ContextMenuHost still starts the physgun drag or requests a freeze.
		base.OnMouseDown( e );
	}

	public override void OnDeleted()
	{
		Hovered = null;
		base.OnDeleted();
	}

	private GameObject Trace()
	{
		var scene = this.Scene;
		if ( scene is null || !scene.Camera.IsValid() ) return null;
		var trace = scene.Trace.Ray( InspectCursor.Ray, Reach );
		var self = Player.FindLocalPlayer()?.GameObject;
		if ( self.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( self );
		var hit = trace.Run();
		return hit.Hit && hit.GameObject.IsValid() ? Inspector.GetSelectableRoot( hit.GameObject ) : null;
	}
}
