using Sandbox;

public sealed class PineStepsReader : GameObjectSystem
{
	public PineStepsReader( Scene scene ) : base( scene )
	{
		if ( scene == null || scene.IsEditor || (Networking.IsActive && Networking.IsHost) ) return;
		Listen( GameObjectSystem.Stage.StartUpdate, 0, ReadWhileHeld, "Pine Steps notice" );
	}

	private void ReadWhileHeld()
	{
		if ( !Networking.IsClient ) return;
		var scene = Scene;
		if ( scene == null || scene != Game.ActiveScene || !scene.IsValid()
			|| scene.GetSystem<PineStepsReader>() != this ) return;

		// The shared preview checks focus and F8 before accepting this frame's request.
		DarkRPNext.NoticeboardPresentation.DrawHeldPreview( scene, "pinesteps.garden", this );
	}
}
