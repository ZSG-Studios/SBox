using System;
using System.Collections.Generic;
using System.Text.Json;
using Sandbox;

namespace DarkRPNext;

/// <summary>One optional free clinic with an optional annex. The caller must verify Enabled and the current map before using Position.</summary>
internal sealed class ClinicConfig
{
	internal const string Path = "darkrp/clinic.json";
	private sealed record AnnexSite( Vector3 Position, string Label, string FrenchLabel, string Directions, string FrenchDirections );
	private sealed record Snapshot( bool Enabled, string MapId, Vector3 Position, int Radius, int HealPoints,
		int CooldownSeconds, string Label, string FrenchLabel, string Directions, string FrenchDirections, AnnexSite Annex = null );

	private static readonly Snapshot defaults = new( false, null, default, 96, 25, 60, "Clinic", "Clinique", null, null );
	private Snapshot current;
	private Snapshot Active => current ?? defaults;

	internal bool Enabled => Active.Enabled;
	internal string MapId => Active.MapId;
	internal Vector3 Position => Active.Position;
	internal int Radius => Active.Radius;
	internal int HealPoints => Active.HealPoints;
	internal int CooldownSeconds => Active.CooldownSeconds;
	internal string GetLabel( bool french ) => french ? Active.FrenchLabel : Active.Label;

	internal string GetDirections( bool french )
	{
		var snapshot = Active;
		return french ? snapshot.FrenchDirections ?? snapshot.Directions : snapshot.Directions;
	}

	private AnnexSite Annex => Active.Enabled ? Active.Annex : null;
	internal bool HasAnnex => Annex is not null;
	internal Vector3 AnnexPosition => Annex?.Position ?? default;
	internal string GetAnnexLabel( bool french ) => french ? Annex?.FrenchLabel : Annex?.Label;

	internal string GetAnnexDirections( bool french )
	{
		var site = Annex;
		return french ? site?.FrenchDirections ?? site?.Directions : site?.Directions;
	}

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
					error = $"Missing {Path}. Restore it or use {{}} to disable the clinic.";
					return false;
				}
				error = null;
				return true;
			}

			error = $"Cannot read {Path}.";
			var json = data.ReadAllText( Path );
			if ( json is null ) return false;

			error = $"Invalid {Path}. Use one object with unique, exact clinic fields.";
			using var document = JsonDocument.Parse( json );
			if ( document.RootElement.ValueKind != JsonValueKind.Object ) return false;

			var seen = new HashSet<string>( StringComparer.Ordinal );
			bool enabled = defaults.Enabled;
			string map = null, label = null, frenchLabel = null;
			string directions = null, frenchDirections = null;
			Vector3? position = null;
			AnnexSite annex = null;
			int radius = defaults.Radius, heal = defaults.HealPoints, cooldown = defaults.CooldownSeconds;
			foreach ( var field in document.RootElement.EnumerateObject() )
			{
				error = $"Invalid {Path}. Use unique, exact clinic fields.";
				if ( !seen.Add( field.Name ) ) return false;
				switch ( field.Name )
				{
					case nameof( Enabled ):
						error = $"Invalid {Path}. Enabled must be a boolean.";
						enabled = field.Value.GetBoolean();
						break;
					case nameof( MapId ):
						error = $"Invalid {Path}. Use a lowercase package ID or canonical decimal Workshop ID for MapId.";
						map = field.Value.GetString();
						if ( string.IsNullOrEmpty( map ) || RpConfig.NormalizeMapId( map ) != map ) return false;
						break;
					case nameof( Position ):
						error = $"Invalid {Path}. Position requires [x, y, z] with finite coordinates from -1000000 to 1000000.";
						position = ReadPosition( field.Value );
						break;
					case nameof( Annex ):
						error = $"Invalid {Path}. Annex requires Position, Label and FrenchLabel. Optional FrenchDirections requires Directions.";
						annex = ReadAnnex( field.Value );
						break;
					case nameof( Radius ):
						error = $"Invalid {Path}. Radius must be an integer from 1 to 320.";
						radius = PolicyValidation.Integer( field, 1, 320 );
						break;
					case nameof( HealPoints ):
						error = $"Invalid {Path}. HealPoints must be an integer from 1 to 100.";
						heal = PolicyValidation.Integer( field, 1, 100 );
						break;
					case nameof( CooldownSeconds ):
						error = $"Invalid {Path}. CooldownSeconds must be an integer from 1 to 3600.";
						cooldown = PolicyValidation.Integer( field, 1, 3600 );
						break;
					case "Label":
					case "FrenchLabel":
						error = $"Invalid {Path}. Use plain single-line labels of 1 to 48 characters.";
						var text = field.Value.GetString();
						if ( !PolicyValidation.Plain( text, 1, 48 ) ) return false;
						if ( field.Name == "Label" ) label = text;
						else frenchLabel = text;
						break;
					case "Directions":
					case "FrenchDirections":
						error = $"Invalid {Path}. Use plain single-line directions of 1 to 80 characters.";
						var line = field.Value.GetString();
						if ( !PolicyValidation.Plain( line, 1, 80 ) ) return false;
						if ( field.Name == "Directions" ) directions = line;
						else frenchDirections = line;
						break;
					default:
						return false;
				}
			}

			if ( enabled && (map is null || !position.HasValue) )
			{
				error = $"Invalid {Path}. An enabled clinic requires both MapId and Position.";
				return false;
			}

			if ( enabled && annex is not null && annex.Position.Equals( position.Value ) )
			{
				error = $"Invalid {Path}. Annex.Position matches Position at game precision. Move the annex or remove Annex.";
				return false;
			}

			if ( frenchDirections is not null && directions is null )
			{
				error = $"Invalid {Path}. FrenchDirections requires Directions.";
				return false;
			}

			current = new Snapshot( enabled, map, position ?? default, radius, heal, cooldown,
				label ?? defaults.Label, frenchLabel ?? label ?? defaults.FrenchLabel, directions, frenchDirections, annex );
			error = null;
			return true;
		}
		catch ( Exception )
		{
			return false;
		}
	}

	private static AnnexSite ReadAnnex( JsonElement value )
	{
		var seen = new HashSet<string>( StringComparer.Ordinal );
		Vector3? position = null;
		string label = null, frenchLabel = null, directions = null, frenchDirections = null;
		foreach ( var field in value.EnumerateObject() )
		{
			if ( !seen.Add( field.Name ) ) throw new JsonException();
			switch ( field.Name )
			{
				case nameof( Position ): position = ReadPosition( field.Value ); break;
				case "Label": label = field.Value.GetString(); break;
				case "FrenchLabel": frenchLabel = field.Value.GetString(); break;
				case "Directions": directions = field.Value.GetString(); break;
				case "FrenchDirections": frenchDirections = field.Value.GetString(); break;
				default: throw new JsonException();
			}
		}

		if ( !position.HasValue || !PolicyValidation.Plain( label, 1, 48 ) || !PolicyValidation.Plain( frenchLabel, 1, 48 )
			|| (seen.Contains( "Directions" ) && !PolicyValidation.Plain( directions, 1, 80 ))
			|| (seen.Contains( "FrenchDirections" ) && (directions is null || !PolicyValidation.Plain( frenchDirections, 1, 80 ))) )
			throw new JsonException();
		return new AnnexSite( position.Value, label, frenchLabel, directions, frenchDirections );
	}

	private static Vector3 ReadPosition( JsonElement point )
	{
		if ( point.GetArrayLength() != 3 ) throw new JsonException();
		return new Vector3( Coordinate( point[0] ), Coordinate( point[1] ), Coordinate( point[2] ) );
	}

	private static float Coordinate( JsonElement value )
	{
		double number = value.GetDouble();
		if ( !double.IsFinite( number ) || Math.Abs( number ) > 1000000 ) throw new JsonException();
		return (float)number;
	}
}
