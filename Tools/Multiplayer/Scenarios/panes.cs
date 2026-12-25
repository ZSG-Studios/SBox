// What this machine draws for the Downtown windows: the whole city, then the pane named @PANE@.
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var panes = Game.ActiveScene.GetAllObjects( true ).SelectMany( g => g.Components.GetAll<Component>() )
	.Where( x => x.GetType().Name == "DowntownGlass" ).ToList();
ModelRenderer Glass( Component pane ) => pane.GameObject.Components.GetAll().OfType<ModelRenderer>().FirstOrDefault();
// Read by name: the offline compile check does not reference the material type's assembly.
object Read( object from, string property ) => from?.GetType().GetProperty( property )?.GetValue( from );
string Material( Component pane ) => System.IO.Path.GetFileNameWithoutExtension( Read( Read( Glass( pane ), "MaterialOverride" ), "ResourcePath" ) as string ?? "none" );
int Children( Component pane, string name ) => pane.GameObject.Children.Count( c => c.Name == name );
var city = $"panes {panes.Count} beads {panes.Count( p => Children( p, "Window glazing bead" ) == 1 )} cards {panes.Sum( p => Children( p, "Window interior" ) )}"
	+ $" glass {string.Join( ",", panes.GroupBy( Material ).OrderBy( g => g.Key ).Select( g => $"{g.Key}:{g.Count()}" ) )}";
var one = panes.FirstOrDefault( p => p.GameObject.Name.EndsWith( "@PANE@" ) );
if ( one is null ) return city;
var solid = one.GameObject.Components.GetAll().OfType<BoxCollider>().FirstOrDefault();
return city + $" | broken {one.GetType().GetProperty( "IsBroken", bf ).GetValue( one )} drawn {Glass( one )?.Enabled} solid {solid?.Enabled}"
	+ $" glass {Material( one )} bead {Children( one, "Window glazing bead" )} wire {Children( one, "Wire screen" )} laminate {Children( one, "Laminated edge" )}";
