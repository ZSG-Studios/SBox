#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Business NPCs (Places' <see cref="DrnBusinessNpc"/>: clerks, tellers, doctors, greeters…) read like players up close
/// (Business-Plan §5, B-34): this client-only system gives each one a local, unnetworked "drn_npc_plate" child with a
/// WorldPanel and a <see cref="DrnNpcNameplate"/>, at the same head height as a player's plate. NPCs never enter the
/// roster or the kill feed. Scans twice a second; plates of removed NPCs go with their GameObject.
/// </summary>
internal sealed class DrnNpcNameplateMount : GameObjectSystem
{
	internal const string PlateName = "drn_npc_plate";
	private const float HeadHeight = 82f;
	private RealTimeUntil nextScan;

	public DrnNpcNameplateMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		Listen( Stage.StartUpdate, 0, Scan, "DarkRP NPC nameplates" );
	}

	private void Scan()
	{
		if ( nextScan > 0 ) return;
		nextScan = 0.5f;
		foreach ( var npc in Scene.GetAll<DrnBusinessNpc>() )
		{
			if ( !npc.IsValid() || npc.GameObject.IsDestroyed ) continue;
			var host = npc.GameObject;
			if ( host.Children.Exists( c => c.IsValid() && c.Name == PlateName ) ) continue;

			var plate = new GameObject( host, true, PlateName );
			plate.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			plate.LocalPosition = Vector3.Up * HeadHeight;
			var panel = plate.Components.Create<WorldPanel>();
			panel.PanelSize = new Vector2( 1024, 512 );
			panel.RenderScale = 1f;
			panel.Billboard = TextRenderer.BillboardMode.Always;
			var label = plate.Components.Create<DrnNpcNameplate>();
			label.Npc = npc;
		}
	}
}
#endif
