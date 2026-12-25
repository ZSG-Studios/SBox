// The old blueprint with Circuit parts that are gone (old-microphone.json, from Buildkit). Wants 3 microphones, a voice gate and a voice speaker.
// @MODE@ parts (server): what stands of player @WHO@'s, and its wires. drawn (client): the same parts as this client has them.
// ghost (client): the models of the preview being held. errors (client): models that are missing, in the whole scene.
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy;
var scene = Game.ActiveScene;
object Read( object on, string name ) => on is null ? null : on.GetType().GetProperty( name, bf )?.GetValue( on ) ?? on.GetType().GetField( name, bf )?.GetValue( on );
bool Is( Component c, string name ) { for ( var t = c.GetType(); t is not null; t = t.BaseType ) if ( t.Name == name ) return true; return false; }
bool Missing( Model model ) => !model.IsValid() || model.IsError;
if ( mode == "errors" )
{
	var bad = scene.GetAllComponents<ModelRenderer>().Where( r => r.Enabled && Missing( r.Model ) ).Select( r => r.GameObject.Name ).ToList();
	return $"errors={bad.Count} [{string.Join( ",", bad.Distinct().Take( 12 ) )}]";
}
if ( mode == "ghost" )
{
	var tool = Player.FindLocalPlayer().GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "BlueprintTool" );
	var ghost = Read( Read( tool, "clipboard" ), "Ghost" );
	object list = null;
	for ( var i = 0; i < 40 && list is null; i++ ) { list = Read( Read( Read( ghost, "spawner" ), "Dupe" ), "PreviewModels" ); if ( list is null ) await Task.Delay( 250 ); }
	if ( list is null ) return "ERR no preview";
	var models = ((System.Collections.IEnumerable)list).Cast<object>().Select( p => Read( p, "Model" ) as Model ).ToList();
	return $"models={models.Count} indicators={models.Count( m => !Missing( m ) && m.Name.Contains( "circuit/field/indicator" ) )} boxes={models.Count( Missing )} red={models.Count( m => !Missing( m ) && m.Name.Contains( "error" ) )} [{string.Join( ",", models.Select( m => Missing( m ) ? "missing" : System.IO.Path.GetFileNameWithoutExtension( m.Name ) ) )}]";
}
var parts = scene.GetAllComponents<Component>().Where( c => Is( c, "CircuitComponent" ) ).ToList();
if ( mode == "parts" )
	parts = parts.Where( c => c.GameObject.Root.GetComponentInChildren<Ownable>( true )?.Owner?.SteamId.Value.ToString() == "@WHO@" ).ToList();
var gone = parts.Where( c => Is( c, "CircuitRemovedPart" ) ).ToList();
var looks = System.AppDomain.CurrentDomain.GetAssemblies().Reverse().Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == "CircuitLooks" ); } catch { return null; } } ).First( t => t is not null );
var names = gone.Select( c => (string)Read( looks.GetMethod( "Metadata", bf ).Invoke( null, new[] { Read( c, "CatalogId" ) } ), "Name" ) ).ToList();
var indicators = gone.Count( c => c.GameObject.GetComponent<ModelRenderer>()?.Model is { } m && !Missing( m ) && m.Name.Contains( "circuit/field/indicator" ) );
var wires = parts.SelectMany( c => ((System.Collections.IEnumerable)Read( c, "Wires" )).Cast<object>().Where( w => (Read( w, "Source" ) as Component).IsValid() )
	.Select( w => $"{Read( w, "Source" ).GetType().Name}.{Read( w, "Output" )}>{c.GetType().Name}.{Read( w, "Input" )}" ) ).OrderBy( w => w ).ToList();
return $"parts={parts.Count} removed={gone.Count} indicators={indicators} named={names.Count( n => n == "Removed" )} typed={gone.Count( c => (string)Read( c, "WireLabel" ) == "Front door" )} constants={parts.Count( c => c.GetType().Name == "CircuitConstant" )} lamps={parts.Count( c => c.GetType().Name == "CircuitLamp" )} wires={wires.Count} [{string.Join( ",", wires )}]";
