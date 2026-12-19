using Sandbox;

public sealed class AlderYardReader : GameObjectSystem
{
	private bool showing;

	public AlderYardReader( Scene scene ) : base( scene )
	{
		if ( scene == null || scene.IsEditor || (Networking.IsActive && Networking.IsHost) ) return;
		Listen( GameObjectSystem.Stage.StartUpdate, 0, ReadWhileHeld, "Alder Yard print exchange" );
	}

	private void ReadWhileHeld()
	{
		var held = showing;
		showing = false;
		if ( !Networking.IsClient ) return;
		showing = CityExamples.AlderYardPresentation.TryDrawHeld( Scene, "alderyard.prints", this, held );
	}
}
