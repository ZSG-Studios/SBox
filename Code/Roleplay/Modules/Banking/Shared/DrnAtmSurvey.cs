namespace DarkRPNext;

/// <summary>
/// The surveyed street ATM sites on thieves.rpdowntown3t (Downtown R1, Docs/Downtown/Sites.md, ad3b2a95), for the editor dev
/// session only: the live list is Settings' <c>AtmDefaults</c> (server-only), and this copy must stay equal to it (a test checks that).
/// Yaw is the wall's outward normal; the server spawns each ATM with <c>Rotation.FromYaw( yaw )</c> at the position.
/// </summary>
public static class DrnAtmSurvey
{
	public const string MapId = "thieves.rpdowntown3t";

	public static readonly (Vector3 Position, float Yaw, string Label)[] Downtown =
	{
		(new Vector3( -1832, 461, 0 ), 90, "Parker Hardware"),
		(new Vector3( -3320, 2557, 0 ), -90, "Ammonation"),
		(new Vector3( -784, 461, -1 ), 90, "Corner Shop"),
		(new Vector3( 672, 1885, 0 ), 90, "Jobs Office"),
		(new Vector3( -2462, 1322, 0 ), -90, "Spawn Corner"),
	};
}
