using System.Threading.Tasks;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Mounts the content of the official Sandbox from this server's own s&amp;box install while the first scene loads
/// (Docs/Team/Sandbox-Move.md, section 6, way D). The engine then has every joining client mount its own copy before the city
/// loads, so we neither ship nor send those files. Content only: a mount never loads Sandbox's code.
/// Until it is done nobody can join. If it fails, the server says why, blocks every save and closes.
/// </summary>
internal sealed class DrnSandboxContent : GameObjectSystem<DrnSandboxContent>, ISceneStartup, ISceneLoadingEvents, Component.INetworkListener
{
	private const string Ident = "facepunch.sandbox";

	// One file of each kind the city can't do without: the first is found through the mount, the second in the folder
	// the engine itself reads (the server's .sbox/cloud, filled by Tools/Ops/Get-SandboxAssets.ps1 -Into Cloud).
	private const string ProofPrefab = "prefabs/engine/player.prefab";
	private const string ProofModel = "models/construction/robotics/claw_guide.vmdl";

	private static Task<string> mounting;
	private static bool ready;
	private static bool closing;

	public DrnSandboxContent( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostPreInitialize( SceneFile scene )
	{
		// The earliest point our code has in a scene load. The load waits for it below.
		if ( Application.IsDedicatedServer ) mounting ??= Mount();
	}

	async Task ISceneLoadingEvents.OnLoad( Scene scene, SceneLoadOptions options )
	{
		if ( ready || mounting is null ) return;
		var fault = await mounting;
		if ( fault is null )
		{
			if ( !ready ) Log.Info( "Sandbox content mounted from the s&box install." );
			ready = true;
			return;
		}
		if ( !closing )
		{
			closing = true;
			Log.Error( $"The server is closing: {fault}" );
			DrnWriterLock.Block( "Sandbox's content is missing, so the city did not load. See the server log." );
			Game.Close();
		}
		// Ends this load as failed, so nothing that waits for a loaded city starts.
		throw new Component.SceneLoadException( fault );
	}

	bool Component.INetworkListener.AcceptConnection( Connection channel, ref string reason )
	{
		if ( ready || !Application.IsDedicatedServer ) return true;
		reason = "The server is still starting. Please reconnect in a moment.";
		return false;
	}

	/// <summary>Null when everything is there, else what is wrong and what to do about it.</summary>
	private static async Task<string> Mount()
	{
		try
		{
			if ( await Package.MountAsync( Ident, false ) is null )
				return $"{Ident} could not be mounted. Check that s&box is installed completely on this machine (addons/sandbox).";
			if ( ResourceLibrary.Get<PrefabFile>( ProofPrefab ) is null )
				return $"{Ident} is mounted but has no {ProofPrefab}. This s&box version does not fit this release of DarkRP Next.";
			if ( Model.Load( ProofModel ) is not { IsError: false } )
				return $"The model {ProofModel} does not load. Run Tools/Ops/Get-SandboxAssets.ps1 -Into Cloud.";
			return null;
		}
		catch ( Exception e )
		{
			return $"{Ident} could not be mounted: {e.Message}";
		}
	}
}
