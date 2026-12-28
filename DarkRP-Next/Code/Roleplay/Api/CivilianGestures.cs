using System;
using System.Collections.Generic;

namespace DarkRPNext.Api;

/// <summary>Shared civilian gesture identifiers and presentation text.</summary>
public static class CivilianGestures
{
	/// <summary>Return the fixed gesture IDs in display order.</summary>
	public static IReadOnlyList<string> GetAll() => Array.AsReadOnly( new[] { "wave", "nod", "cheer", "bow", "shrug", "clap" } );

	/// <summary>Only exact lowercase IDs are supported.</summary>
	public static bool IsSupported( string id ) => GetFallback( id ) is not null;

	/// <summary>Return the localization key, or null for an unsupported ID.</summary>
	public static string GetPhraseKey( string id ) => IsSupported( id ) ? $"drn.gesture.{id}" : null;

	/// <summary>Return the third-person English action, or null for an unsupported ID.</summary>
	public static string GetFallback( string id ) => id switch
	{
		"wave" => "waves",
		"nod" => "nods",
		"cheer" => "cheers",
		"bow" => "bows",
		"shrug" => "shrugs",
		"clap" => "claps",
		_ => null
	};
}
