using System.Linq;

namespace DarkRPNext;

/// <summary>
/// The built-in mailboxes and bulletin boards of the downtown map (Docs/Downtown/Sites.md). Communication places these
/// when <c>darkrp/communication.json</c> names no "Sites" list for the map; a file list for the map replaces them.
/// Handed to Communication through <see cref="DrnCommsBuiltInSites"/> when a scene is created.
/// Positions were measured offline against the saved collision mesh and still need one look in game.
/// </summary>
internal sealed class DowntownCommsSites : GameObjectSystem<DowntownCommsSites>
{
	public DowntownCommsSites( Scene scene ) : base( scene ) => DrnCommsBuiltInSites.Source = BuiltIn;

	internal static DrnCommsSiteList BuiltIn( string map ) => ForMap( SceneMap( map ) );

#if !SERVER
#if SANDBOX
	// Communication's editor stand-in calls every map "dev"; ask the scene which map it is.
	private static string SceneMap( string map ) => map != "dev" || !DrnDevSession.Active ? map
		: Game.ActiveScene?.GetAllComponents<MapInstance>().FirstOrDefault( m => m.IsValid() && m.Active )?.MapName ?? map;
#else
	private static string SceneMap( string map ) => map;
#endif
#else
	private static string SceneMap( string map ) => map;
#endif

	private static DrnCommsSiteList ForMap( string map ) =>
		!string.Equals( map, "thieves.rpdowntown3t", StringComparison.OrdinalIgnoreCase ) ? null : new DrnCommsSiteList
		{
			Map = map,
			Mailboxes = new()
			{
				Site( "", "Bank mailbox", 312, -1267, 0, 90 ),
				Site( "", "Jobs office mailbox", 339, 1925, 0, 90 ),
				Site( "", "City Hall mailbox", 667, -2286, 0, 180 ),
				Site( "", "Spawn mailbox", -1952, 1146, 32, 0 )
			},
			Boards = new()
			{
				Site( "cityhall", "City Hall board", 935, -2170, 0, 180 ),
				Site( "jobs", "Jobs office board", 559, 1750, 0, 180 ),
				Site( "spawn", "Spawn board", -1931, 1310, 32, 0 )
			}
		};

	private static DrnCommsSite Site( string id, string label, double x, double y, double z, double yaw ) =>
		new() { Id = id, Label = label, Position = [x, y, z], Yaw = yaw };
}
