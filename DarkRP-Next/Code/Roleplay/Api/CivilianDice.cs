using System;
using System.Collections.Generic;
using System.Globalization;

namespace DarkRPNext.Api;

/// <summary>Supported social die commands. The host decides which dice are enabled.</summary>
public static class CivilianDice
{
	private static readonly IReadOnlyList<int> Sizes = Array.AsReadOnly( new[] { 4, 6, 8, 10, 12, 20, 100 } );

	/// <summary>Supported side counts in display order, independent of operator settings.</summary>
	public static IReadOnlyList<int> GetAll() => Sizes;

	public static bool IsSupported( int sides )
	{
		foreach ( var size in Sizes )
			if ( size == sides ) return true;

		return false;
	}

	/// <summary>Format a request without sending it. Unsupported sizes return false and null.</summary>
	public static bool TryGetCommand( int sides, out string command )
	{
		command = IsSupported( sides ) ? "roll " + sides.ToString( CultureInfo.InvariantCulture ) : null;
		return command is not null;
	}
}
