using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		public static partial class Commands
		{
			/// <summary>
			/// Host: register an addon command. <paramref name="name"/> is lowercase <c>rp_&lt;pack&gt;_&lt;name&gt;</c>, up to
			/// 48 characters, one owner; the drn, darkrp and sandbox packs are reserved. <paramref name="staffCapability"/> null lets anyone run it; otherwise the caller needs
			/// that capability on every call. Before <paramref name="run"/>, the host checks the arguments (at most 8, each up
			/// to 128 characters, 512 in total, no control characters) and paces each caller. <paramref name="run"/> returns
			/// the private reply, or null for "Done."; if it throws, the caller gets "Command failed." and it is logged.
			/// Dispose <paramref name="registration"/> on unload. Dedicated host only.
			/// </summary>
			public static bool TryRegister( string name, string staffCapability,
				Func<Connection, IReadOnlyList<string>, string> run, out IDisposable registration, out string error )
			{
				registration = null;
				if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu )
				{
					error = "Addon commands register only on a dedicated host.";
					return false;
				}
				if ( ReservedPack( name ) )
				{
					error = "rp_drn_, rp_darkrp_ and rp_sandbox_ names belong to the game.";
					return false;
				}
				if ( run is null )
				{
					error = "Expected a command handler.";
					return false;
				}
				return DrnCommandRegistry.TryRegister( name, staffCapability, ( caller, arguments ) => run( caller, arguments ),
					out registration, out error );
			}

			// The same reserved packs as addon settings (drn, darkrp, sandbox).
			private static bool ReservedPack( string name ) => name is not null
				&& (name.StartsWith( "rp_drn_", StringComparison.Ordinal ) || name.StartsWith( "rp_darkrp_", StringComparison.Ordinal )
					|| name.StartsWith( "rp_sandbox_", StringComparison.Ordinal ));

			/// <summary>True when a command with this name is registered on the host.</summary>
			public static bool IsRegistered( string name ) => DrnCommandRegistry.IsRegistered( name );
		}
	}
}
