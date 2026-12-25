// Client: the four Circuit keys. @MODE@: read | off | change | default | own | noown | aim | state | guide; @ID@ a Circuit part to aim at.
// own writes keys into Circuit's own two files and makes it read them again, as a player who changed them inside Circuit has.
var mode = "@MODE@";
var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
System.Type Named( string name ) => System.AppDomain.CurrentDomain.GetAssemblies().Reverse()
	.Select( a => { try { return a.GetTypes().FirstOrDefault( t => t.Name == name ); } catch { return null; } } ).FirstOrDefault( t => t is not null ) ?? throw new Exception( "no type " + name );
var help = Named( "CircuitHelpKey" ); var wire = Named( "CircuitWireKeys" );
string Show( object key ) => key as string is { Length: > 0 } k ? k.ToLowerInvariant() : "off";
string Read() => $"help={Show( help.GetMethod( "Current", bf ).Invoke( null, null ) )} " + string.Join( " ", new[] { "keep", "next", "close" }.Select( a => $"{a}={Show( wire.GetMethod( "Current", bf ).Invoke( null, new object[] { a } ) )}" ) );
void Forget() { ((System.Collections.IList)help.GetField( "cache", bf ).GetValue( null )).Clear(); ((System.Collections.IList)wire.GetField( "loaded", bf ).GetValue( null )).Clear(); }
var controls = new[] { DarkRPNext.Client.DrnControl.CircuitHelp, DarkRPNext.Client.DrnControl.CircuitWireKeep, DarkRPNext.Client.DrnControl.CircuitWireNext, DarkRPNext.Client.DrnControl.CircuitWireClose };
string Set( string[] keys )
{
	var draft = DarkRPNext.Client.DrnPlayerSettings.Begin( () => true );
	if ( draft is null ) return "no draft";
	for ( var i = 0; i < 4; i++ )
	{
		var chord = DarkRPNext.Client.DrnChord.Off;
		if ( keys[i] != "off" && !DarkRPNext.Client.DrnChord.TryParse( keys[i], out chord ) ) return "no key " + keys[i];
		draft.SetChord( controls[i], chord );
	}
	return DarkRPNext.Client.DrnPlayerSettings.Apply( draft ).ToString();
}
try
{
	switch ( mode )
	{
		case "off": { var set = Set( new[] { "off", "off", "off", "off" } ); await Task.Delay( 500 ); return $"{Read()} set={set}"; }
		case "default": { var set = Set( new[] { "off", "K", "L", "J" } ); await Task.Delay( 500 ); return $"{Read()} set={set}"; }
		case "change":
		{
			// Letters nothing else uses, found by trying: a key in use elsewhere is turned off, which is right but not this check.
			var free = new List<string>();
			foreach ( var key in "YUINOPGBTZXVRFCEMH".Select( c => c.ToString() ) )
			{
				Set( new[] { key, "off", "off", "off" } );
				if ( DarkRPNext.Client.DrnControls.State( controls[0] ) == DarkRPNext.Client.DrnControlState.Ready ) free.Add( key );
				if ( free.Count == 4 ) break;
			}
			if ( free.Count < 4 ) { var trial = Set( new[] { "Y", "off", "off", "off" } ); var (state, conflict) = DarkRPNext.Client.DrnControls.Explain( controls[0] ); return $"only these letters are free: {string.Join( ",", free )}; Y: set={trial} state={state} conflict={conflict?.Kind} controller={Input.UsingController} saved={DarkRPNext.Client.DrnPlayerSettings.Saved is not null}"; }
			var set = Set( free.ToArray() ); await Task.Delay( 500 );
			return $"{Read()} chosen={string.Join( ",", free ).ToLowerInvariant()} set={set}";
		}
		case "own":
			FileSystem.Data.CreateDirectory( "circuit" );
			FileSystem.Data.WriteAllText( "circuit/help_key.txt", "5" ); FileSystem.Data.WriteAllText( "circuit/wire_keys.txt", "6\n7\n8" );
			Forget(); await Task.Delay( 300 ); return Read() + " own=5,6,7,8";
		case "noown":
			foreach ( var file in new[] { "circuit/help_key.txt", "circuit/wire_keys.txt" } ) if ( FileSystem.Data.FileExists( file ) ) FileSystem.Data.DeleteFile( file );
			Forget(); await Task.Delay( 300 ); return Read();
		case "aim" or "state":
			var me = Player.FindLocalPlayer(); var bag = me.GetComponent<PlayerInventory>();
			if ( mode == "aim" )
			{
				bag.SwitchWeapon( bag.Weapons.First( w => w.GameObject.Name == "toolgun" ) ); await Task.Delay( 700 );
				var gun = me.GameObject.GetComponentsInChildren<Component>( true ).First( c => c.GetType().Name == "Toolgun" );
				gun.GetType().GetMethod( "SetToolMode", bf ).Invoke( gun, new object[] { "CircuitWireTool" } ); await Task.Delay( 1200 );
				if ( Game.ActiveScene.GetAllObjects( true ).FirstOrDefault( g => g.Id.ToString() == "@ID@" ) is not { } part ) return "no such part";
				me.Controller.EyeAngles = Rotation.LookAt( part.GetBounds().Center - me.EyeTransform.Position ).Angles(); await Task.Delay( 900 );
			}
			var tool = me.GameObject.GetComponentsInChildren<Component>( true ).FirstOrDefault( c => c.GetType().Name == "CircuitWireTool" );
			if ( tool is null ) return "no wire tool";
			return $"aimed={(tool.GetType().GetProperty( "Aimed", bf ).GetValue( tool ) as Component).IsValid()} locked={tool.GetType().GetProperty( "Locked", bf ).GetValue( tool )}";
		case "guide": return $"guide={Named( "CircuitHelpPanel" ).GetMethod( "Current", bf ).Invoke( null, null ) is not null}";
		default: return Read();
	}
}
catch ( System.Exception e ) { return "ERR " + (e.InnerException ?? e).Message; }
