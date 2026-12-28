using DarkRPNext;

var rows = DowntownBuildings.Retired.Select( u => $"{u.Id}\t{u.Building}\t{u.Price}" ).ToArray();
// Without a path (Tools/Test-All) it only checks that the list builds.
if ( args.Length > 0 ) File.WriteAllLines( args[0], rows );
Console.WriteLine( $"{rows.Length} retired units, map {DowntownOpenings.MapId}" );
