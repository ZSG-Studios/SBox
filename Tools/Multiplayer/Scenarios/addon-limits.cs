// Server: the add-on limits' old saved text (get, or old: replace it in memory, as the Extender's console command did)
// or one staff change (set). Used by 94-addon-limits.
// By name: it is only in the server's build, and the offline check compiles against a client's.
var type = typeof( Player ).Assembly.GetTypes().First( t => t.Name == "DrnAddonLimits" );
var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var old = type.GetProperty( "ExtenderSettings", flags );
if ( "@MODE@" == "old" ) old.SetValue( null, "@TEXT@" );
if ( "@MODE@" == "set" )
{
	var args = new object[] { "@ID@", "@TEXT@", null, null, null };
	return $"{type.GetMethod( "TrySet", flags ).Invoke( null, args )} {args[4]}";
}
return $"text:{old.GetValue( null )}";
