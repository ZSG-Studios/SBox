using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Chat channel hook (PauseReports ruling "Chat wiring"): another module registers a chat command such as "/p" or "/b" and
/// receives the message body when a player sends "/p text". The chat host (GameManager.Chat.Server.cs) has already suppressed
/// the message, checked the profile, the Communication module switch, chat timeouts and the message rules; the handler decides
/// recipients and replies. Never falls through to proximity chat. Dedicated host only.
/// </summary>
internal static class DrnChatChannels
{
	/// <summary>Handle one message: <paramref name="body"/> is the text after the command, trimmed, never empty.</summary>
	internal delegate void Handler( Connection sender, string body );

	private static readonly Dictionary<string, Registration> channels = new( StringComparer.OrdinalIgnoreCase );

	private sealed class Registration : IDisposable
	{
		internal string Command;
		internal Handler Handle;
		public void Dispose()
		{
			if ( Command is not null && channels.TryGetValue( Command, out var current ) && ReferenceEquals( current, this ) )
				channels.Remove( Command );
			Command = null;
		}
	}

	/// <summary>Register <paramref name="command"/> ("/p": a slash and 1–12 letters). Fails when taken or built in.
	/// Dispose the registration on unload.</summary>
	internal static bool TryRegister( string command, Handler handler, out IDisposable registration )
	{
		registration = null;
		if ( handler is null || !ValidCommand( command ) || Reserved( command ) || channels.ContainsKey( command ) ) return false;
		var entry = new Registration { Command = command, Handle = handler };
		channels[command] = entry;
		registration = entry;
		return true;
	}

	/// <summary>The handler for "command body", or false. A bare command with no body is matched with an empty body.</summary>
	internal static bool TryMatch( string text, out Handler handler, out string body )
	{
		handler = null;
		body = null;
		if ( string.IsNullOrEmpty( text ) || text[0] != '/' ) return false;
		var space = text.IndexOf( ' ' );
		var command = space < 0 ? text : text[..space];
		if ( !channels.TryGetValue( command, out var entry ) || entry.Handle is null ) return false;
		handler = entry.Handle;
		body = space < 0 ? "" : text[(space + 1)..].Trim();
		return true;
	}

	private static bool ValidCommand( string command )
	{
		if ( command is null || command.Length < 2 || command.Length > 13 || command[0] != '/' ) return false;
		for ( var i = 1; i < command.Length; i++ ) if ( !char.IsAsciiLetterLower( command[i] ) ) return false;
		return true;
	}

	// The chat host's own commands.
	private static bool Reserved( string command ) => command is "/team" or "/emote" or "/whisper" or "/me" or "/yell" or "/aside" or "/do";
}
