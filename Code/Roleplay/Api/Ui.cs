#if !SERVER
namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		/// <summary>
		/// Client UI entry points for addons. Opening a page only shows it; every action on it is still a request the host
		/// checks. The page openers in <see cref="CityGuide"/> stay available.
		/// </summary>
		public static partial class Ui
		{
			/// <summary>
			/// Open the city menu (M) on a rail page by its id, for example inventory, jobs, shop, property, garage, city,
			/// payments, business, services, character, help or settings (the menu's current list). False when another menu,
			/// report form or text field is open, or the id is unknown.
			/// </summary>
			public static bool TryOpenPage( string page ) => CityGuide.TryOpenPage( page );
		}
	}
}
#endif
