using System;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>Scene-local reader for <c>darkrp/parties.json</c>. Publishes only complete, valid replacements.</summary>
internal sealed class PartyConfig
{
	internal const string Path = "darkrp/parties.json";
	internal PartyPolicy Current { get; private set; } = PartyPolicy.Defaults;

	internal bool TryReload( out string error )
	{
		error = $"Cannot check {Path}.";
		try
		{
			var data = FileSystem.Data;
			if ( !data.FileExists( Path ) )
			{
				if ( Current != PartyPolicy.Defaults )
				{
					error = $"Missing {Path}. Use {{}} to restore defaults.";
					return false;
				}
				error = null;
				return true;
			}
			Current = PartyPolicy.Parse( data.ReadAllText( Path ) );
			error = null;
			return true;
		}
		catch ( JsonException e ) { error = $"Invalid {Path}: {e.Message} Party settings unchanged."; }
		catch ( Exception ) { error = $"Cannot read {Path}. Party settings unchanged."; }
		return false;
	}
}
