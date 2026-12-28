global using Sandbox;
global using Sandbox.UI;
using System.Reflection;
using DarkRPNext;
using DarkRPNext.Client;

var count = 0;
void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }

return GuardedRunner.Run( () =>
{
	JoinChecks.Run( Check );
	StartupChecks.Run( Check );
	IntroChecks.Run( Check );
	Console.WriteLine( $"PASS: {count} startup, joining and introduction checks" );
} );
