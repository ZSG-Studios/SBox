using Sandbox;

public sealed class BellSquareReader : GameObjectSystem
{
	private bool showing;

	public BellSquareReader( Scene scene ) : base( scene )
	{
		if ( scene == null || scene.IsEditor || (Networking.IsActive && Networking.IsHost) ) return;
		Listen( GameObjectSystem.Stage.StartUpdate, 0, ReadWhileHeld, "Bell Square notice" );
	}

	private void ReadWhileHeld()
	{
		var held = showing;
		showing = false;
		if ( !Networking.IsClient ) return;
		showing = DarkRPNext.NoticeboardPresentation.TryDrawHeld( Scene, "bellsquare.club", this, held );
	}
}
