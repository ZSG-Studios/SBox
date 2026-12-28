// Circuit reads its four keys from the game it runs in: ours are the ones chosen in Settings · Controls.
DrnCircuitKeyBinding.Configure( Game.ActiveScene );

public sealed class DrnCircuitKeys : CircuitGameKeys
{
	public override string Get( string id ) => DarkRPNext.Client.DrnAddonKeys.Get( id );
}

public sealed class DrnCircuitKeyBinding : GameObjectSystem
{
	public DrnCircuitKeyBinding( Scene scene ) : base( scene )
	{
		scene.AddHook( GameObjectSystem.Stage.StartUpdate, -91, Begin, "DarkRP", "Circuit keys" );
	}

	// Every frame: another script loading ends stored callbacks.
	void Begin() => Configure( Scene );

	public static void Configure( Scene scene )
	{
		if ( !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene || scene.IsEditor ) return;
		CircuitGameKeyHooks.State().Game = new DrnCircuitKeys();
	}
}
