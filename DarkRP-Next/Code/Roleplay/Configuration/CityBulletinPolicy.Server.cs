using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Operator-authored standing announcement. The host checks Enabled before displaying Message.</summary>
internal sealed class CityBulletinConfig
{
	internal const string Path = "darkrp/city-bulletin.json";

	private sealed record Snapshot( bool Enabled, string Message, string FrenchMessage );
	private Snapshot current;

	internal bool Enabled => current?.Enabled ?? false;
	internal string Message => current?.Message ?? string.Empty;
	internal string FrenchMessage => current?.FrenchMessage ?? string.Empty;
	internal string GetMessage( bool french ) => french && current?.FrenchMessage is string text ? text : Message;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( current is not null )
				{
					error = $"Missing {Path}. Use {{}} to clear the bulletin.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. When Enabled is true, supply Message and optionally FrenchMessage, each one plain line of 1 to 180 characters.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? enabled = null;
			string message = null;
			string frenchMessage = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				switch ( field.Name )
				{
					case nameof( Enabled ) when !enabled.HasValue:
						if ( field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ) return false;
						enabled = field.Value.GetBoolean();
						break;
					case nameof( Message ) when message is null:
						if ( field.Value.ValueKind != JsonValueKind.String ) return false;
						message = field.Value.GetString();
						break;
					case nameof( FrenchMessage ) when frenchMessage is null:
						if ( field.Value.ValueKind != JsonValueKind.String ) return false;
						frenchMessage = field.Value.GetString();
						break;
					default:
						return false;
				}
			}

			bool Valid( string text ) => (enabled != true && string.IsNullOrEmpty( text ))
				|| PolicyValidation.Plain( text, 1, 180 );

			if ( !Valid( message ) || (frenchMessage is not null && !Valid( frenchMessage )) ) return false;

			current = new Snapshot( enabled ?? false, message ?? string.Empty, frenchMessage );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
