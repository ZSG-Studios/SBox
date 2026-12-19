/// <summary>A paid revive keeps Medical's spawn at the body instead of the job spawn (OnPlayerRespawning).</summary>
public sealed partial class GameManager
{
	partial void ReviveAtBody( Connection owner, ref bool revive ) => revive = MedicalRevivePending( owner );
}
