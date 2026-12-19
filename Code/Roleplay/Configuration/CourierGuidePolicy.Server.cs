using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Private destination indicator only. Route eligibility and rewards are independent.</summary>
internal sealed class CourierGuideConfig
{
	internal const string Path = "darkrp/courier-guide.json";
	private const bool DefaultShowDestination = true;

	// Null until a file is accepted, including an explicit reset with {}.
	private bool? current;
	internal bool ShowDestination => current ?? DefaultShowDestination;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( current.HasValue )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use {{}} or a single ShowDestination boolean.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			bool? candidate = null;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				if ( candidate.HasValue || !field.NameEquals( nameof( ShowDestination ) )
					|| field.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) )
					return false;
				candidate = field.Value.GetBoolean();
			}

			current = candidate ?? DefaultShowDestination;
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
