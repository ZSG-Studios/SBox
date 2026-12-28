using System.Reflection;
using System.Runtime.Loader;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	var engine = typeof( Ctx ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First( x => x.Key == "Engine" ).Value;
	if ( !File.Exists( $"{engine}/Sandbox.UI.dll" ) ) throw new Exception( $"no Sandbox.UI.dll in {engine}; set FACEPUNCH_ENGINE" );
	AssemblyLoadContext.Default.Resolving += ( context, name ) => File.Exists( $"{engine}/{name.Name}.dll" ) ? context.LoadFromAssemblyPath( $"{engine}/{name.Name}.dll" ) : null;
	Assembly Load( string name ) => AssemblyLoadContext.Default.LoadFromAssemblyPath( $"{engine}/{name}.dll" );

	// The engine logs a rejected property instead of throwing, so what it prints is collected per sheet.
	var real = Console.Out;
	var log = new StringWriter();
	Console.SetOut( log );

	var root = Path.Combine( AppContext.BaseDirectory, "root" );
	var ui = Load( "Sandbox.UI" );
	var iface = ui.GetType( "Sandbox.UI.IUIContext", true );
	var files = Load( "Sandbox.Filesystem" ).GetTypes().First( t => t.Name == "LocalFileSystem" );
	var any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
	var proxy = typeof( DispatchProxy ).GetMethods().First( m => m.Name == "Create" && m.GetGenericArguments().Length == 2 )
		.MakeGenericMethod( iface, typeof( Ctx ) ).Invoke( null, null );
	((Ctx)proxy).Mount = Activator.CreateInstance( files, any, null, new object[] { root, true }, null );
	var current = ui.GetType( "Sandbox.UI.UIContext", true ).GetField( "GetCurrent", any );
	current.SetValue( null, System.Linq.Expressions.Expression.Lambda( current.FieldType, System.Linq.Expressions.Expression.Constant( proxy, iface ) ).Compile() );
	var parse = ui.GetType( "Sandbox.UI.StyleParser", true ).GetMethod( "ParseSheet", any );

	// Null when the engine took the whole sheet, else what it refused.
	string Refused( string text, string name )
	{
		log.GetStringBuilder().Clear();
		try { parse.Invoke( null, new object[] { text, name, null, false } ); }
		catch ( TargetInvocationException e ) { return e.InnerException.Message; }
		var said = log.ToString().Trim();
		return said.Length == 0 ? null : said;
	}

	var checks = 0;
	var failed = new List<string>();
	void Check( bool pass, string label ) { if ( pass ) checks++; else failed.Add( label ); }

	// The parser must refuse each kind of fault, or a clean run would mean nothing.
	Check( Refused( ".a { width: 10px; }", "/control.scss" ) is null, "control: a good sheet is accepted" );
	foreach ( var bad in new[] { ".a { width: 10px; ", ".a { width: banana; }", ".a { wibble: 1px; }", ".a { width: $nope; }", "@import \"/nope.scss\";" } )
		Check( Refused( bad, "/control.scss" ) is not null, $"control: refused {bad}" );

	// Sandbox's own sheets are upstream files; some are partials that only parse where they are imported.
	var sheets = Directory.GetFiles( Path.Combine( root, "Roleplay" ), "*.scss", SearchOption.AllDirectories ).OrderBy( x => x ).ToList();
	Check( sheets.Count >= 100, $"the project's stylesheets were copied ({sheets.Count})" );
	foreach ( var path in sheets )
	{
		var name = "/" + Path.GetRelativePath( root, path ).Replace( '\\', '/' );
		var refused = Refused( File.ReadAllText( path ), name );
		Check( refused is null, $"{name}: {refused}" );
	}

	Console.SetOut( real );
	if ( failed.Count > 0 ) throw new Exception( $"{failed.Count} stylesheet check(s) failed ({checks} passed):\n" + string.Join( "\n", failed ) );
	Console.WriteLine( $"StyleParse passed {checks} checks ({sheets.Count} sheets)" );
}

public class Ctx : DispatchProxy
{
	public object Mount;
	protected override object Invoke( MethodInfo method, object[] args ) => method.Name == "get_FileMount" ? Mount : null;
}
