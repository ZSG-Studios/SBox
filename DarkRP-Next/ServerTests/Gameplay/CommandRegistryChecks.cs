using DarkRPNext;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		public static partial class Server
		{
			// Stand-in for the staff capability lookup (Rp.Server); the test sets which capabilities a caller holds.
			internal static Func<Connection, string, bool> Capability = ( _, _ ) => false;
			internal static bool HasStaffCapability( Connection caller, string capability ) => Capability( caller, capability );
		}
	}
}

// Addon commands (H2-17): Server v2 44f05354's DrnCommandRegistry run as it is; Addons a934531's Rp.Commands wrapper and the
// host's pacing are pinned by source (the wrapper's public signature needs the engine's Connection).
internal static class CommandRegistryChecks
{
	internal static void Run( Action<bool,string> check, Func<string,string> source )
	{
		var player = new Connection( 76561198000000501 );
		var staff = new Connection( 76561198000000502 );
		DarkRPNext.Api.Rp.Server.Capability = ( caller, capability ) => caller == staff && capability == "drn.staff.kick";
		var calls = 0;
		string Ok( Connection c, IReadOnlyList<string> a ) { calls++; return a.Count == 0 ? null : string.Join( "+", a ); }
		bool Register( string name, string capability, out IDisposable handle, out string error ) =>
			DrnCommandRegistry.TryRegister( name, capability, Ok, out handle, out error );
		var registrations = new List<IDisposable>();
		try
		{
			check( Register( "rp_quayside_valet", null, out var open, out var error ) && error == null && DrnCommandRegistry.IsRegistered( "rp_quayside_valet" ),
				"commands: a lowercase rp_<pack>_<name> registers" );
			registrations.Add( open );
			check( !Register( "rp_quayside_valet", null, out var twin, out error ) && twin == null && error.Contains( "already registered" ),
				"commands: a duplicate name is refused and the first owner keeps it" );
			foreach ( var bad in new[] { null, "", "quayside_valet", "rp_quayside", "rp_Quayside_valet", "rp_quay-side_valet", "rp_quayside_valet ", "rp__valet",
				"rp_quayside_" + new string( 'a', 37 ) } )
				check( !Register( bad, null, out _, out _ ) && !DrnCommandRegistry.IsRegistered( bad ), $"commands: name '{bad}' is refused" );
			foreach ( var gamePack in new[] { "rp_drn_kick", "rp_darkrp_money", "rp_sandbox_spawn" } )
				check( !Register( gamePack, null, out var taken, out error ) && taken == null && error != null && !DrnCommandRegistry.IsRegistered( gamePack ),
					"commands: the registry refuses the reserved pack " + gamePack + " (7c4d845e)" );
			check( Register( "rp_harbor_fee", null, out var harbor, out _ ), "commands: an ordinary pack such as rp_harbor_fee still registers" );
			registrations.Add( harbor );
			check( Register( "rp_q_" + new string( 'a', 43 ), null, out var longest, out _ ), "commands: a 48-character name registers" );
			registrations.Add( longest );
			check( !Register( "rp_quayside_kick", "", out _, out error ) && error.Contains( "null" ), "commands: an empty capability is refused (null means anyone)" );
			check( !DrnCommandRegistry.TryRegister( "rp_quayside_nohandler", null, null, out _, out _ ), "commands: a missing handler is refused" );
			check( Register( "rp_quayside_kick", "drn.staff.kick", out var gated, out _ ), "commands: a staff capability registers" );
			registrations.Add( gated );

			check( DrnCommandRegistry.Dispatch( player, "rp_quayside_unknown", null, null ) == "Unknown command." && DrnCommandRegistry.Dispatch( null, "rp_quayside_valet", null, null ) == "Unknown command."
				&& DrnCommandRegistry.Dispatch( player, "rp_Quayside_valet", null, null ) == "Unknown command." && calls == 0,
				"commands: an unknown name or no caller is refused without running anything" );
			check( DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", null, null ) == "Done." && DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", new[] { "a", "b" }, null ) == "a+b" && calls == 2,
				"commands: the handler's reply goes back, null reads Done." );
			var nine = Enumerable.Repeat( "x", 9 ).ToArray();
			check( DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", nine, null ).StartsWith( "Too many arguments" )
				&& DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", new[] { new string( 'a', 129 ) }, null ).StartsWith( "An argument is too long" )
				&& DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", new[] { "a\nb" }, null ) == "Arguments cannot contain control characters."
				&& DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", new string[] { null }, null ).StartsWith( "An argument is too long" )
				&& DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", Enumerable.Repeat( new string( 'a', 128 ), 5 ).ToArray(), null ) == "The arguments are too long."
				&& calls == 2, "commands: more than 8 arguments, one over 128, control characters or over 512 in total are refused before the handler" );
			check( DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", Enumerable.Repeat( new string( 'a', 128 ), 4 ).ToArray(), null ) != "The arguments are too long." && calls == 3,
				"commands: exactly 512 characters in total run" );
			check( DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", null, _ => false ) == "Slow down." && calls == 3, "commands: a paced-out caller is refused" );
			check( DrnCommandRegistry.Dispatch( player, "rp_quayside_kick", null, null ) == "You do not have permission to run this command." && calls == 3,
				"commands: a caller without the capability is refused" );
			check( DrnCommandRegistry.Dispatch( staff, "rp_quayside_kick", null, null ) == "Done." && calls == 4, "commands: a caller with the capability runs it" );
			DarkRPNext.Api.Rp.Server.Capability = ( _, _ ) => false;
			check( DrnCommandRegistry.Dispatch( staff, "rp_quayside_kick", null, null ) == "You do not have permission to run this command." && calls == 4,
				"commands: the capability is rechecked on every call (a demoted caller is refused)" );
			check( DrnCommandRegistry.TryRegister( "rp_quayside_boom", null, ( _, _ ) => throw new InvalidOperationException( "boom" ), out var boom, out _ )
				&& DrnCommandRegistry.Dispatch( player, "rp_quayside_boom", null, null ) == "Command failed." && Log.Warnings.Any( w => w.Contains( "rp_quayside_boom" ) ),
				"commands: a handler that throws answers Command failed. and is logged" );
			registrations.Add( boom );
			open.Dispose();
			check( !DrnCommandRegistry.IsRegistered( "rp_quayside_valet" ) && DrnCommandRegistry.Dispatch( player, "rp_quayside_valet", null, null ) == "Unknown command.",
				"commands: disposing the registration removes the command" );
			check( Register( "rp_quayside_valet", null, out var again, out _ ), "commands: a disposed name can be registered again" );
			open.Dispose();
			check( DrnCommandRegistry.IsRegistered( "rp_quayside_valet" ), "commands: disposing an old registration twice never removes the new owner" );
			registrations.Add( again );

			var api = source( "Commands.Server" );
			var host = source( "GameManager.AddonCommands.Server" );
			check( api.Contains( "if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu )", StringComparison.Ordinal )
				&& api.Contains( "error = \"Addon commands register only on a dedicated host.\";", StringComparison.Ordinal )
				&& api.Contains( "return DrnCommandRegistry.TryRegister( name, staffCapability,", StringComparison.Ordinal ),
				"commands: Rp.Commands.TryRegister refuses off the dedicated host, then defers to the registry" );
			check( api.IndexOf( "if ( ReservedPack( name ) )", StringComparison.Ordinal ) is > 0 and var reserved && reserved < api.IndexOf( "return DrnCommandRegistry.TryRegister(", StringComparison.Ordinal )
				&& api.Contains( "name.StartsWith( \"rp_drn_\", StringComparison.Ordinal ) || name.StartsWith( \"rp_darkrp_\", StringComparison.Ordinal )", StringComparison.Ordinal )
				&& api.Contains( "name.StartsWith( \"rp_sandbox_\", StringComparison.Ordinal )", StringComparison.Ordinal ),
				"commands: Rp.Commands refuses the reserved drn, darkrp and sandbox packs before registering (Addons e18496d)" );
			check( host.Contains( "if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null ) return;", StringComparison.Ordinal )
				&& host.Contains( "Reply( caller, DrnCommandRegistry.Dispatch( caller, name, arguments, TakeAddonCommandBudget ) );", StringComparison.Ordinal )
				&& host.Contains( "internal const int AddonCommandBurst = 4;", StringComparison.Ordinal ),
				"commands: the host runs requests only on the dedicated host, paced (burst 4), replying privately" );
		}
		finally
		{
			foreach ( var registration in registrations ) registration?.Dispose();
			DarkRPNext.Api.Rp.Server.Capability = ( _, _ ) => false;
		}
	}
}
