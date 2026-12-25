// Client aim preview only. The game resolves installed hardware from the current type library.
DrnCircuitPreviewBinding.Configure( Game.ActiveScene );

public sealed class DrnCircuitPreviewBinding : GameObjectSystem
{
	public DrnCircuitPreviewBinding( Scene scene ) : base( scene )
	{
		scene.AddHook( GameObjectSystem.Stage.StartUpdate, -91, Begin, "DarkRP", "Circuit preview" );
	}

	// Every frame: a script load kills the callback below, and the Door tool then threw on each update.
	void Begin()
	{
		if ( Scene != Game.ActiveScene || Scene.IsEditor || Scene.IsDestroyed ) return;
		Configure( Scene );
	}

	public static void Configure( Scene scene )
	{
		if ( !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene ) return;
		if ( !Networking.IsHost )
			CircuitDoorApi.Hooks().Supported = root => DrnCircuitPreview.Supported( root );
	}
}
