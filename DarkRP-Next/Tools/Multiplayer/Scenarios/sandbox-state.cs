// Server: what Sandbox's own requests and Blueprint left behind. @MODE@: fixtures | clip | spawner | duplicators | lend | held | take; @WHO@ account, @ID@ a component.
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene;
object Read( object on, string name ) => on?.GetType().GetProperty( name, bf )?.GetValue( on );
IEnumerable<Component> Parts() => scene.GetAllObjects( true ).SelectMany( g => g.GetComponents<Component>( true ) );
Connection Who() => Connection.All.FirstOrDefault( c => c.SteamId.Value.ToString() == "@WHO@" );
if ( mode == "fixtures" )
	// Plain city objects first: a Prop, then whatever has the fewest parts. No doors, which follow their title.
	return string.Join( ",", scene.GetAllObjects( true ).Where( g => g.Tags.Has( "drn_city" ) && !g.Tags.Has( "world" ) && g == g.Root
			&& g.GetComponentInChildren<ModelRenderer>( true ).IsValid() && g.GetBounds().Size.Length < 300
			&& !g.GetComponents<Component>( true ).Any( c => c.GetType().Name.Contains( "Door" ) ) )
		.OrderBy( g => g.GetComponent<Prop>( true ).IsValid() ? 0 : 1 ).ThenBy( g => g.GetComponentsInChildren<Component>( true ).Count() ).Take( 40 ).Select( g => g.Id.ToString() ) );
if ( mode == "clip" )
{
	var type = System.AppDomain.CurrentDomain.GetAssemblies().Reverse().Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == "BlueprintCallers" ); } catch { return null; } } ).First( t => t is not null );
	var session = type.GetMethod( "For", bf ).Invoke( null, new object[] { Who() } );
	var clip = Read( session, "Clip" ); var job = Read( session, "CopyJob" );
	return $"clip={(clip is null ? "none" : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode( clip ).ToString())} done={Read( job, "IsDone" ) ?? "none"} refusal={Read( job, "Refusal" ) ?? "none"}";
}
if ( mode == "spawner" )
{
	var tool = scene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner == Who() )?.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "SpawnerTool" );
	return "holds=" + (Read( Read( tool, "Spawner" ), "Data" ) ?? "nothing");
}
var all = Parts().OfType<DuplicatorTool>().ToArray();
if ( mode == "duplicators" ) return $"count={all.Length} copies={all.Count( d => !string.IsNullOrEmpty( d.CopiedJson ) )}";
if ( mode == "lend" )
{
	var box = new GameObject( true, "drn_test_duplicator" ); var tool = box.Components.Create<DuplicatorTool>( false );
	box.NetworkSpawn( Who() ); await Task.Delay( 1500 );
	return tool.IsValid() ? tool.Id.ToString() : "gone";
}
var one = all.FirstOrDefault( d => d.Id.ToString() == "@ID@" );
if ( mode == "held" ) return $"copy={(one is null ? "no tool" : one.CopiedJson?.Length ?? 0)}";
if ( mode == "take" ) { one?.GameObject.Destroy(); return "taken"; }
return "unknown mode";
