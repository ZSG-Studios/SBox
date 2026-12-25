// Protection's step 9: a physgun grab of a dropped item or cash, as both players. @ID@ object, @A@ @B@ accounts.
var go = Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" );
if ( go is null ) return "no such object";
var lines = "guarded=" + go.GetComponents<IPhysgunEvent>().Any();
foreach ( var (name, account) in new[] { ("a", "@A@"), ("b", "@B@") } )
{
	var e = new IPhysgunEvent.GrabEvent { Grabber = Connection.All.FirstOrDefault( c => c.SteamId.Value.ToString() == account ) };
	foreach ( var listener in go.GetComponents<IPhysgunEvent>() ) listener.OnPhysgunGrab( e );
	lines += $" {name}Refused={e.Cancelled}";
}
return lines;
