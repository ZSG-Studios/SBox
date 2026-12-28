using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Addon command registry (H2-17, wrapped by Addons as Rp.Commands). An addon registers a lowercase command name
/// "rp_&lt;pack&gt;_&lt;name&gt;" with an optional staff capability and a handler; its own [ConCmd] of the same name forwards the
/// arguments through GameManager.SendAddonCommand. The host checks, in order: a known name, the argument caps, the caller's
/// pace, and the staff capability (rechecked on every call), then runs the handler and sends its reply privately to the
/// caller. A handler that throws is logged and answered "Command failed." Dedicated host only.
/// </summary>
internal static partial class DrnCommandRegistry
{
	internal const int MaxArguments = 8;
	internal const int MaxArgumentLength = 128;
	internal const int MaxTotalLength = 512;
	internal const int MaxNameLength = 48;

	/// <summary>Run one command. Return the private reply, or null for none.</summary>
	internal delegate string Handler( Connection caller, IReadOnlyList<string> arguments );

	static partial void LogCommand( Connection caller, string name, IReadOnlyList<string> arguments );
	private static readonly Regex NamePattern = new( "^rp_[a-z0-9]+_[a-z0-9_]+$", RegexOptions.CultureInvariant );
	private static readonly Dictionary<string, Registration> commands = new( StringComparer.Ordinal );

	private sealed class Registration : IDisposable
	{
		internal string Name;
		internal string Capability;
		internal Handler Run;
		public void Dispose()
		{
			if ( Name is not null && commands.TryGetValue( Name, out var current ) && ReferenceEquals( current, this ) )
				commands.Remove( Name );
			Name = null;
		}
	}

	internal static bool ValidName( string name ) =>
		name is { Length: > 0 and <= MaxNameLength } && NamePattern.IsMatch( name );

	/// <summary>Names kept for DarkRP Next and Sandbox themselves; no addon may register them.</summary>
	internal static bool Reserved( string name ) =>
		name.StartsWith( "rp_drn_", StringComparison.Ordinal ) || name.StartsWith( "rp_darkrp_", StringComparison.Ordinal )
		|| name.StartsWith( "rp_sandbox_", StringComparison.Ordinal );

	/// <summary>Register <paramref name="name"/>. <paramref name="staffCapability"/> null means anyone may run it. Fails when the
	/// name is invalid or taken. Dispose the registration on unload.</summary>
	internal static bool TryRegister( string name, string staffCapability, Handler run, out IDisposable registration, out string error )
	{
		registration = null;
		error = null;
		if ( run is null ) { error = "A handler is required."; return false; }
		if ( !ValidName( name ) ) { error = "Command names are lowercase rp_<pack>_<name>, at most 48 characters."; return false; }
		if ( Reserved( name ) ) { error = "rp_drn_, rp_darkrp_ and rp_sandbox_ names are reserved."; return false; }
		if ( staffCapability is not null && staffCapability.Length == 0 ) { error = "Use null for a command anyone may run."; return false; }
		if ( commands.ContainsKey( name ) ) { error = $"{name} is already registered."; return false; }
		var entry = new Registration { Name = name, Capability = staffCapability, Run = run };
		commands[name] = entry;
		registration = entry;
		return true;
	}

	internal static bool IsRegistered( string name ) => name is not null && commands.ContainsKey( name );

	/// <summary>Validate and run one request. Returns the reply to send privately (never null).</summary>
	internal static string Dispatch( Connection caller, string name, IReadOnlyList<string> arguments, Func<Connection, bool> paced )
	{
		if ( caller is null || !ValidName( name ) || !commands.TryGetValue( name, out var entry ) || entry.Run is null )
			return "Unknown command.";
		arguments ??= Array.Empty<string>();
		if ( arguments.Count > MaxArguments ) return $"Too many arguments (at most {MaxArguments}).";
		var total = 0;
		foreach ( var argument in arguments )
		{
			if ( argument is null || argument.Length > MaxArgumentLength ) return $"An argument is too long (at most {MaxArgumentLength} characters).";
			foreach ( var c in argument ) if ( char.IsControl( c ) ) return "Arguments cannot contain control characters.";
			total += argument.Length;
		}
		if ( total > MaxTotalLength ) return "The arguments are too long.";
		LogCommand( caller, name, arguments );
		if ( paced is not null && !paced( caller ) ) return "Slow down.";
		if ( entry.Capability is { } capability && !DarkRPNext.Api.Rp.Server.HasStaffCapability( caller, capability ) )
			return "You do not have permission to run this command.";
		try
		{
			var reply = entry.Run( caller, arguments );
			return string.IsNullOrEmpty( reply ) ? "Done." : reply;
		}
		catch ( Exception e )
		{
			Log.Warning( $"Addon command {name} failed: {e.Message}" );
			return "Command failed.";
		}
	}
}
