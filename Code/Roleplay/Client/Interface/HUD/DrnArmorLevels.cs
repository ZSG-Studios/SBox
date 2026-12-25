namespace DarkRPNext.Client;

/// <summary>A vest's rating as the level shown inside the shield icon, 1 to 5; 0 for none or unknown.</summary>
internal static class DrnArmorLevels
{
	internal static int Of( string tier ) => tier switch
	{
		"HG1" => 1,
		"HG2" => 2,
		"RF1" => 3,
		"RF2" => 4,
		"RF3" => 5,
		_ => 0,
	};
}
