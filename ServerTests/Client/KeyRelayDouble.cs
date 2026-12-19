// Double for Code/Roleplay/Client/CityKeyRelay.razor (Razor components aren't compiled in this suite).
// CityOverlay only reads HandledFrame to skip a keyboard arrow already handled through the focused panel;
// checks set it to simulate that route.
using Sandbox.UI;

namespace DarkRPNext.Client
{
	public class CityKeyRelay : Panel
	{
		public static ulong HandledFrame { get; internal set; }
	}
}
