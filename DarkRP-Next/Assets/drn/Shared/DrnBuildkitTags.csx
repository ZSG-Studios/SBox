// Both peers use DarkRP's existing fixture and drop tags. DarkRP retains pickup lifetime and inventory.
if ( !SafeguardGhostSettings.Configure( "drn_ghost", "drn_pickup", "drn_fixture", "drn_fixture_pass",
	"player", "playercontroller", true, 0.45f ) )
{
	var tags = SafeguardGhostSettings.Current();
	if ( tags.Ghost != "drn_ghost" || tags.Pickup != "drn_pickup" || tags.Fixture != "drn_fixture" )
		Log.Warning( "Safeguard collision settings were locked before DarkRP tags were configured." );
}
