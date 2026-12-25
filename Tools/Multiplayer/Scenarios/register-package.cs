// A client at the main menu: makes the players' copy of our package known, as an installed one is, without starting it (Register-Package in Lib.ps1).
// Inactive, so its code is not compiled: a joining client takes the host's.
var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
var type = AppDomain.CurrentDomain.GetAssemblies().Select( a => a.GetType( "Sandbox.Project" ) ).First( t => t is not null );
var project = type.GetMethod( "AddFromFile", flags ).Invoke( null, new object[] { @"@PROJECT@", false } );
var sandbox = type.GetMethod( "FindByIdent", flags, new[] { typeof( string ) } ).Invoke( null, new object[] { "facepunch.sandbox" } );
return $"registered {project is not null}, installed Sandbox known {sandbox is not null}";
