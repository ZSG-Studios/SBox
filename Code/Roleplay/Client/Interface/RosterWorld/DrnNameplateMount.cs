#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Players see only DarkRP Next nameplates. The inherited player prefab carries Sandbox's
/// <see cref="Sandbox.UI.Nameplate"/> on its "World" WorldPanel; this system disables it at
/// StartUpdate (before any component Update) and puts a <see cref="DrnNameplate"/> on the same
/// WorldPanel for the same player. The prefab itself is not edited.
/// </summary>
internal sealed class DrnNameplateMount : GameObjectSystem
{
	public DrnNameplateMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		Listen( Stage.StartUpdate, -1, Replace, "DarkRP nameplates" );
	}

	private void Replace()
	{
		foreach ( var stock in Scene.GetAll<global::Sandbox.UI.Nameplate>() )
		{
			if ( !stock.IsValid() || stock.GameObject.IsDestroyed ) continue;
			var player = stock.Player;
			if ( stock.Enabled ) stock.Enabled = false;
			if ( !player.IsValid() ) continue;
			var plate = stock.GameObject.Components.Get<DrnNameplate>( FindMode.EverythingInSelf );
			if ( plate == null )
			{
				plate = stock.GameObject.Components.Create<DrnNameplate>( false );
				plate.Flags |= ComponentFlags.NotSaved | ComponentFlags.NotNetworked;
				plate.Player = player;
				plate.Enabled = true;
			}
			else if ( !ReferenceEquals( plate.Player, player ) ) plate.Player = player;
		}
	}
}
#endif
