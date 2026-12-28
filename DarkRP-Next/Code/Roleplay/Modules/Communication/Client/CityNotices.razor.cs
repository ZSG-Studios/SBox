namespace DarkRPNext.Client;

/// <summary>
/// Retired: the old CityNotices window is now City › Notices on the M menu (UI City, DrnCityPage, 284e293).
/// Only the entry points stay, so rp_notices, the city guide and the public API keep working; each opens the
/// Notices tab. Never mounted.
/// </summary>
public partial class CityNotices : CityOverlay
{
	[ConCmd( "rp_notices", Help = "Open the city notices (M menu › City › Notices)." )]
	public static void Toggle() => Open();

	internal static void Open() => DrnCityPage.OpenNotices();

	// The Notices tab always shows the seat and volunteer rows.
	internal static void OpenAttendance() => DrnCityPage.OpenNotices();
}
