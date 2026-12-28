// Method body for the engine's run_csharp tool (sbox -mcp). Lib.ps1 fills in __LINES__ and runs it on the server or a client.
// Each line is a small expression read by reflection, so a scenario can look at internal state and send the same requests
// the game sends. It never changes the game by itself: only the lines a scenario writes do.
//
//   Type.member.Method(args)   statics; an instance member on a type uses its Current/Instance, else the one in the scene
//   find(Type[,'name end'])    components in the scene      me | scene | conn(A)
//   player(A) kill(A) chat    a player's pawn; full damage to it (server only); the engine's Chat class
//   A B (SteamID as a number)  As Bs (as text)  new (a fresh id)  'text'  123  true false null
//   .count .first .last .at(key) .pick('member') .where('member','text')
//   listen heard               start recording the chat lines this process receives, and read them
//   watch(Type.Event) seen(Type.Event)   record an event the game raises, and read its last arguments
//   at(unix ms)                wait for that moment (races)
//   stand(expr) press(expr)    put the local player beside a component, or press Use on it (clients only)
//   inside(expr)               stand in front of a wall button, on the side it faces
//   .component('Type')        a component on the same object or below it
var lines = new string[] { __LINES__ };
const long steamA = 90071996842377217L, steamB = 90071996842377218L;
var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
	| System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
var invariant = System.Globalization.CultureInfo.InvariantCulture;
var text = ""; var at = 0;

Type FindType( string name )
{
	// A rejoin loads the game assembly again and the old one can stay listed: take the one the scene is running.
	var live = Game.ActiveScene?.GetAllComponents<Player>().FirstOrDefault()?.GetType().Assembly;
	foreach ( var assembly in AppDomain.CurrentDomain.GetAssemblies().Reverse().OrderByDescending( a => a == live ) )
	{
		Type[] types;
		try { types = assembly.GetTypes(); }
		catch ( System.Reflection.ReflectionTypeLoadException e ) { types = e.Types.Where( t => t is not null ).ToArray(); }
		catch { continue; }
		var found = types.FirstOrDefault( t => t.Name == name && !t.IsInterface );
		if ( found is not null ) return found;
	}
	return null;
}

System.Reflection.MemberInfo[] Members( Type type, string name )
{
	for ( var t = type; t is not null; t = t.BaseType )
	{
		var found = t.GetMember( name, flags );
		if ( found.Length > 0 ) return found;
	}
	return new System.Reflection.MemberInfo[0];
}

bool IsStatic( System.Reflection.MemberInfo m ) => m switch
{
	System.Reflection.FieldInfo f => f.IsStatic,
	System.Reflection.PropertyInfo p => (p.GetMethod ?? p.SetMethod).IsStatic,
	System.Reflection.MethodInfo x => x.IsStatic,
	_ => true
};

IEnumerable<Component> Components() => Game.ActiveScene.GetAllObjects( true ).SelectMany( g => g.GetComponents<Component>( true ) );

object Singleton( Type type )
{
	foreach ( var name in new[] { "Current", "Instance" } )
		if ( Members( type, name ).FirstOrDefault() is { } m && IsStatic( m ) )
		{
			var value = m is System.Reflection.PropertyInfo p ? p.GetValue( null ) : ((System.Reflection.FieldInfo)m).GetValue( null );
			if ( value is not null ) return value;
		}
	return Components().FirstOrDefault( c => type.IsInstanceOfType( c ) );
}

object Convert1( object value, Type target )
{
	// A ref or out parameter takes a value of the type it refers to (CreditOnce( ..., false )).
	if ( target.IsByRef ) target = target.GetElementType();
	var type = Nullable.GetUnderlyingType( target ) ?? target;
	if ( value is null || type.IsInstanceOfType( value ) ) return value;
	if ( type.IsEnum ) return value is string s ? Enum.Parse( type, s ) : Enum.ToObject( type, value );
	if ( type == typeof( Guid ) ) return Guid.Parse( value.ToString() );
	if ( type == typeof( string ) ) return System.Convert.ToString( value, invariant );
	if ( value is IConvertible ) return System.Convert.ChangeType( value, type, invariant );
	// A struct with a single-argument constructor, such as JobId( string ).
	var made = type.GetConstructors().FirstOrDefault( c => c.GetParameters().Length == 1 && c.GetParameters()[0].ParameterType.IsInstanceOfType( value ) );
	return made is not null ? made.Invoke( new[] { value } ) : value;
}

object Call( object target, Type type, string name, List<object> args )
{
	var candidates = Members( type, name ).OfType<System.Reflection.MethodInfo>()
		.Where( m => m.GetParameters().Length >= args.Count && m.GetParameters().Skip( args.Count ).All( p => p.IsOptional ) )
		.OrderBy( m => m.GetParameters().Length ).ToArray();
	Exception last = null;
	foreach ( var method in candidates )
	{
		object[] values;
		try { values = method.GetParameters().Select( ( p, i ) => i < args.Count ? Convert1( args[i], p.ParameterType ) : p.DefaultValue ).ToArray(); }
		catch ( Exception e ) { last = e; continue; }
		if ( values.Where( ( v, i ) => v is not null && !method.GetParameters()[i].ParameterType.IsByRef && !method.GetParameters()[i].ParameterType.IsInstanceOfType( v ) ).Any() ) continue;
		object self = method.IsStatic ? null : target ?? Singleton( type ) ?? throw new Exception( $"no instance of {type.Name}" );
		return method.Invoke( self, values );
	}
	throw last ?? new Exception( $"no method {type.Name}.{name} taking {args.Count}" );
}

object Member( object target, Type type, string name )
{
	var member = Members( type, name ).FirstOrDefault( m => m is System.Reflection.PropertyInfo or System.Reflection.FieldInfo )
		?? throw new Exception( $"no member {type.Name}.{name}" );
	object self = IsStatic( member ) ? null : target ?? Singleton( type ) ?? throw new Exception( $"no instance of {type.Name}" );
	return member is System.Reflection.PropertyInfo p ? p.GetValue( self ) : ((System.Reflection.FieldInfo)member).GetValue( self );
}

void Skip() { while ( at < text.Length && text[at] == ' ' ) at++; }
bool Take( char c ) { Skip(); if ( at < text.Length && text[at] == c ) { at++; return true; } return false; }
string Word() { Skip(); var from = at; while ( at < text.Length && (char.IsLetterOrDigit( text[at] ) || text[at] == '_') ) at++; if ( from == at ) throw new Exception( $"expected a name at {from}" ); return text[from..at]; }
string Quoted() { var from = at; while ( at < text.Length && text[at] != '\'' ) at++; if ( at >= text.Length ) throw new Exception( "missing quote" ); var value = text[from..at]; at++; return value; }

List<object> Arguments()
{
	var args = new List<object>();
	if ( Take( ')' ) ) return args;
	do args.Add( Expression() ); while ( Take( ',' ) );
	if ( !Take( ')' ) ) throw new Exception( $"expected ) at {at}" );
	return args;
}

object Expression()
{
	Skip();
	if ( Take( '\'' ) ) return Chain( Quoted() );
	if ( at < text.Length && (char.IsDigit( text[at] ) || text[at] == '-') )
	{
		var from = at++;
		while ( at < text.Length && char.IsDigit( text[at] ) ) at++;
		var number = long.Parse( text[from..at], invariant );
		return number is >= int.MinValue and <= int.MaxValue ? (object)(int)number : number;
	}
	var word = Word();
	object value;
	switch ( word )
	{
		case "true": return true;
		case "false": return false;
		case "null": return null;
		case "A": value = steamA; break;
		case "B": value = steamB; break;
		case "As": value = steamA.ToString(); break;
		case "Bs": value = steamB.ToString(); break;
		case "new": value = Guid.NewGuid(); break;
		case "scene": value = Game.ActiveScene; break;
		case "me": value = Player.FindLocalPlayer(); break;
		case "chat": value = typeof( Sandbox.Platform.Chat ); break;
		case "player" or "kill":
			Take( '(' ); var account = System.Convert.ToInt64( Arguments()[0] );
			var found = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => p.Network.Owner?.SteamId.Value == account );
			if ( word == "kill" && found is not null )
			{
				var before = found.Health;
				((Component.IDamageable)found).OnDamage( new DamageInfo { Damage = 1000, Attacker = found.GameObject } );
				value = $"health {before} -> {found.Health}";
			}
			else value = found;
			break;
		case "conn":
			Take( '(' ); var who = Arguments()[0];
			value = Connection.All.FirstOrDefault( c => c.SteamId.Value == System.Convert.ToInt64( who ) );
			break;
		case "find":
			Take( '(' ); var type = Word(); var suffix = Take( ',' ) ? (string)Expression() : null; Take( ')' );
			value = Components().Where( c => c.GetType().Name == type && (suffix is null || c.GameObject.Name.EndsWith( suffix )) ).ToList();
			break;
		default:
			var root = FindType( word ) ?? throw new Exception( $"no type {word}" );
			return Chain( root );
	}
	return Chain( value );
}

object Chain( object value )
{
	while ( Take( '.' ) )
	{
		var name = Word();
		var called = Take( '(' );
		var args = called ? Arguments() : null;
		// A missing value answers null, but the rest of the chain is still read.
		if ( value is null ) continue;
		if ( value is System.Collections.IEnumerable many && value is not string && value is not Type )
		{
			var items = many.Cast<object>();
			// A member may be a path, such as 'Owner.SteamId'.
			object Pick( object item, string path ) => path.Split( '.' ).Aggregate( item, ( v, m ) => v is null ? null : Member( v, v.GetType(), m ) );
			switch ( name )
			{
				case "count": value = items.Count(); continue;
				case "first": value = items.FirstOrDefault(); continue;
				case "last": value = items.LastOrDefault(); continue;
				case "pick": value = items.Select( i => Pick( i, (string)args[0] ) ).ToList(); continue;
				case "where": value = items.Where( i => Format( Pick( i, (string)args[0] ), 1 ).Contains( System.Convert.ToString( args[1], invariant ) ) ).ToList(); continue;
				case "at":
					value = value is System.Collections.IDictionary map
						? map[Convert1( args[0], map.GetType().GetGenericArguments()[0] )]
						: items.ElementAtOrDefault( System.Convert.ToInt32( args[0] ) );
					continue;
			}
		}
		if ( name == "component" && value is GameObject or Component )
		{
			var holder = value as GameObject ?? ((Component)value).GameObject;
			value = holder.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == (string)args[0] );
			continue;
		}
		var type = value as Type ?? value.GetType();
		var self = value is Type ? null : value;
		value = called ? Call( self, type, name, args ) : Member( self, type, name );
	}
	return value;
}

// SteamId counts as simple so `where('Owner', As)` can match an owner by account.
bool Simple( object v ) => v is string || v is Guid || v is decimal || v.GetType().IsPrimitive || v.GetType().IsEnum || v.GetType().Name == "SteamId";

string Format( object value, int depth )
{
	if ( value is null ) return "null";
	if ( Simple( value ) ) return System.Convert.ToString( value, invariant );
	if ( value is GameObject go ) return go.Name;
	if ( value is Type t ) return t.Name;
	if ( value is System.Collections.IDictionary map )
		return depth > 1 ? $"({map.Count})" : "{" + string.Join( ", ", map.Keys.Cast<object>().Take( 30 ).Select( k => Format( k, depth + 1 ) + " => " + Format( map[k], depth + 1 ) ) ) + "}";
	if ( value is System.Collections.IEnumerable many )
		return depth > 1 ? $"({many.Cast<object>().Count()})" : "[" + string.Join( ", ", many.Cast<object>().Take( 60 ).Select( i => Format( i, depth + 1 ) ) ) + "]";
	var type = value.GetType();
	var name = value is Component c ? $"{type.Name}:{c.GameObject.Name}" : type.Name;
	if ( depth > 1 ) return name;
	var shown = new List<string>();
	foreach ( var m in type.GetMembers( flags & ~System.Reflection.BindingFlags.Static ) )
	{
		if ( m.Name.Contains( '<' ) || m.Name == "EqualityContract" ) continue;
		try
		{
			var v = m is System.Reflection.PropertyInfo p && p.GetIndexParameters().Length == 0 && p.GetMethod is not null ? p.GetValue( value )
				: m is System.Reflection.FieldInfo f ? f.GetValue( value ) : null;
			if ( v is not null ) shown.Add( $"{m.Name}={(Simple( v ) ? Format( v, 2 ) : Format( v, depth + 1 ))}" );
		}
		catch { }
	}
	return name + "{" + string.Join( " ", shown.Take( 40 ) ) + "}";
}

const string heardKey = "drn.multiplayer.heard";
var results = new List<string>();
foreach ( var line in lines )
{
	text = line; at = 0;
	try
	{
		if ( line == "listen" )
		{
			if ( AppDomain.CurrentDomain.GetData( heardKey ) is null )
			{
				var heard = new List<string>();
				var chat = typeof( Sandbox.Platform.Chat );
				var add = chat.GetEvent( "OnMessage", flags );
				var parameter = add.EventHandlerType.GetMethod( "Invoke" ).GetParameters()[0].ParameterType;
				Action<object> record = e => heard.Add( $"{Format( Member( e, e.GetType(), "Message" ), 1 )}" );
				var argument = System.Linq.Expressions.Expression.Parameter( parameter );
				var handler = System.Linq.Expressions.Expression.Lambda( add.EventHandlerType,
					System.Linq.Expressions.Expression.Invoke( System.Linq.Expressions.Expression.Constant( record ), argument ), argument ).Compile();
				add.GetAddMethod( true ).Invoke( null, new object[] { handler } );
				AppDomain.CurrentDomain.SetData( heardKey, heard );
			}
			((List<string>)AppDomain.CurrentDomain.GetData( heardKey )).Clear();
			results.Add( "listening" );
		}
		else if ( line == "heard" )
			results.Add( AppDomain.CurrentDomain.GetData( heardKey ) is List<string> heard ? "[" + string.Join( " | ", heard ) + "]" : "not listening" );
		else if ( line.StartsWith( "at(" ) )
		{
			// Wait for a shared wall-clock moment, so two clients act together.
			var wait = long.Parse( line[3..].TrimEnd( ')' ), invariant ) - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
			if ( wait > 0 ) await Task.Delay( (int)wait );
			results.Add( wait > 0 ? "on time" : $"late by {-wait} ms" );
		}
		else if ( line.StartsWith( "watch(" ) )
		{
			// watch(Type.Event) records what the host sends back; seen(Type.Event) reads the last one.
			var name = line[6..].TrimEnd( ')' ).Split( '.' );
			// Each join loads the game assembly again, with new events: a sink kept by name alone stays on the old one.
			var eventType = FindType( name[0] ) ?? throw new Exception( "no such event" );
			var key = "drn.multiplayer." + name[0] + "." + name[1] + "." + eventType.Assembly.GetHashCode();
			if ( AppDomain.CurrentDomain.GetData( key ) is not List<string> calls )
			{
				calls = new List<string>();
				var add = eventType.GetEvent( name[1], flags ) ?? throw new Exception( "no such event" );
				var parameters = add.EventHandlerType.GetMethod( "Invoke" ).GetParameters()
					.Select( p => System.Linq.Expressions.Expression.Parameter( p.ParameterType ) ).ToArray();
				var sink = calls;
				Action<object[]> record = values => sink.Add( string.Join( " ~ ", values.Select( v => Format( v, 1 ) ) ) );
				var handler = System.Linq.Expressions.Expression.Lambda( add.EventHandlerType,
					System.Linq.Expressions.Expression.Invoke( System.Linq.Expressions.Expression.Constant( record ),
						System.Linq.Expressions.Expression.NewArrayInit( typeof( object ), parameters.Select( p => System.Linq.Expressions.Expression.Convert( p, typeof( object ) ) ) ) ),
					parameters ).Compile();
				add.GetAddMethod( true ).Invoke( null, new object[] { handler } );
				AppDomain.CurrentDomain.SetData( key, calls );
			}
			calls.Clear();
			results.Add( "watching" );
		}
		else if ( line.StartsWith( "seen(" ) )
		{
			var name = line[5..].TrimEnd( ')' );
			var key = "drn.multiplayer." + name + "." + FindType( name.Split( '.' )[0] )?.Assembly.GetHashCode();
			results.Add( AppDomain.CurrentDomain.GetData( key ) is List<string> calls ? calls.LastOrDefault() ?? "nothing" : "not watching" );
		}
		else if ( line.StartsWith( "press(" ) )
		{
			// Use on a pressable, as the game calls it for a player standing there (clients only).
			at = 6; var target = Expression(); var pressed = (target is System.Collections.IEnumerable list ? list.Cast<object>().FirstOrDefault() : target) as Component;
			if ( pressed is not Component.IPressable usable ) throw new Exception( "nothing to press" );
			var use = new Component.IPressable.Event( Player.FindLocalPlayer().Controller );
			var can = usable.CanPress( use ); var did = can && usable.Press( use );
			await Task.Delay( 200 ); usable.Release( use );
			results.Add( $"can={can} pressed={did}" );
		}
		else if ( line.StartsWith( "inside(" ) )
		{
			// On the floor 50 units along the way a wall button faces, looking back at it.
			at = 7; var target = Expression(); var button = (target is System.Collections.IEnumerable list ? list.Cast<object>().FirstOrDefault() : target) as Component
				?? throw new Exception( "nothing to stand inside of" );
			var me = Player.FindLocalPlayer(); var from = button.WorldPosition + button.WorldRotation.Forward.WithZ( 0 ).Normal * 50;
			var ground = Game.ActiveScene.Trace.Ray( from, from + Vector3.Down * 150 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
			if ( ground.Hit ) { me.WorldPosition = ground.HitPosition + Vector3.Up * 2; me.Controller.EyeAngles = Rotation.LookAt( button.WorldPosition - (me.WorldPosition + Vector3.Up * 64) ).Angles(); }
			await Task.Delay( 700 );
			results.Add( ground.Hit ? $"inside, {me.WorldPosition.Distance( button.WorldPosition ):0} units away" : "no floor" );
		}
		else if ( line.StartsWith( "stand(" ) )
		{
			at = 6; var target = Expression(); var component = (target is System.Collections.IEnumerable list ? list.Cast<object>().FirstOrDefault() : target) as Component
				?? throw new Exception( "nothing to stand beside" );
			var me = Player.FindLocalPlayer(); var scene = Game.ActiveScene; var middle = component.GameObject.GetBounds().Center; var placed = false;
			// First a spot that can see the target within reach, as the server's door and NPC traces need; any free spot otherwise.
			bool Related( GameObject hit ) => hit is not null && (hit == component.GameObject || hit.IsDescendant( component.GameObject ) || component.GameObject.IsDescendant( hit ));
			foreach ( var (distance, sight) in new[] { 60f, 45f, 75f, 90f }.Select( d => (d, true) ).Concat( new[] { 60f, 75f, 50f, 100f }.Select( d => (d, false) ) ) )
			{
				for ( var yaw = 0; yaw < 360 && !placed; yaw += 20 )
				{
					var from = middle + Rotation.FromYaw( yaw ).Forward * distance;
					var ground = scene.Trace.Ray( from, from + Vector3.Down * 150 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
					if ( !ground.Hit || ground.StartedSolid ) continue;
					var room = scene.Trace.Box( new BBox( new Vector3( -15, -15, 4 ), new Vector3( 15, 15, 70 ) ), ground.HitPosition, ground.HitPosition + Vector3.Up )
						.IgnoreGameObjectHierarchy( me.GameObject ).Run();
					if ( room.Hit || room.StartedSolid ) continue;
					var eye = ground.HitPosition + Vector3.Up * 66;
					var seen = scene.Trace.Ray( eye, eye + (middle - eye).Normal * 105 ).IgnoreGameObjectHierarchy( me.GameObject ).Run();
					if ( sight && !(seen.Hit && Related( seen.GameObject )) ) continue;
					me.WorldPosition = ground.HitPosition + Vector3.Up * 2;
					me.Controller.EyeAngles = Rotation.LookAt( middle - (me.WorldPosition + Vector3.Up * 64) ).Angles();
					placed = true;
				}
				if ( placed ) break;
			}
			await Task.Delay( 700 );
			results.Add( placed ? $"standing {me.WorldPosition.Distance( middle ):0} units away" : "no spot" );
		}
		else
		{
			var value = Expression();
			if ( value is System.Threading.Tasks.Task task ) { await task; value = task.GetType().GetProperty( "Result" )?.GetValue( task ); }
			Skip();
			if ( at < text.Length ) throw new Exception( $"unread text at {at}" );
			results.Add( Format( value, 0 ) );
		}
	}
	catch ( Exception e )
	{
		var inner = e is System.Reflection.TargetInvocationException { InnerException: { } i } ? i : e;
		results.Add( "ERR: " + inner.Message );
	}
}
return string.Join( "\n", results.Select( r => r.Replace( "\r", "" ).Replace( "\n", " " ) ) );
