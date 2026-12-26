//
// Host only. What a copy takes off a serialized object so that one thing Blueprint can't take doesn't refuse the
// whole copy: a fitted door's hardware and other helpers Circuit adds are removed and the object is copied without
// them; a part Blueprint doesn't know or may not copy leaves its whole object out. An uploaded or loaded file is
// not trimmed: it keeps the strict check.
//

using System.Text.Json.Nodes;

/// <summary>
/// Trims a copy to what a paste will take.
/// </summary>
public static class BlueprintTrim
{
	public const int Unchanged = 0;
	public const int Trimmed = 1;
	/// <summary>The object holds a part that can't be copied: leave all of it out.</summary>
	public const int Unfit = 2;

	/// <summary>Circuit's lock and keypad hardware on a door. It is a part, but the door copies without it.</summary>
	public const string DoorDevice = "CircuitDoorDevice";

	/// <summary>
	/// Trims <paramref name="obj"/> and everything under it in place, adding the id of everything removed to
	/// <paramref name="removed"/> for <see cref="Cut"/>.
	/// </summary>
	public static int Trim( JsonObject obj, HashSet<string> removed )
	{
		var result = Unchanged;
		if ( obj["Components"] is JsonArray components )
		{
			for ( var i = components.Count - 1; i >= 0; i-- )
			{
				if ( components[i] is not JsonObject component ) continue;
				var type = component["__type"]?.ToString() ?? "";
				if ( type is "CircuitCableView" or "CircuitWireBridge" or "CircuitWireReceiver" ) continue;

				var part = component["CircuitFormat"] is not null || component["CatalogId"] is not null ||
					type.StartsWith( "Sandbox.Circuit", StringComparison.Ordinal );
				if ( !part && !BlueprintCircuitFormat.IsPart( type ) ) continue;
				if ( part && type != DoorDevice )
				{
					var alone = new JsonObject { ["Components"] = new JsonArray( component.DeepClone() ) };
					if ( BlueprintCircuitFormat.Check( alone ) < 0 ) return Unfit;
					continue;
				}

				Remember( component, removed );
				components.RemoveAt( i );
				result = Trimmed;
			}

			// A cable view only draws the wires of a part on its own object.
			if ( !components.Any( x => x is JsonObject c && c["CircuitFormat"] is not null ) )
			{
				for ( var i = components.Count - 1; i >= 0; i-- )
				{
					if ( components[i] is not JsonObject view || view["__type"]?.ToString() != "CircuitCableView" ) continue;
					Remember( view, removed );
					components.RemoveAt( i );
					result = Trimmed;
				}
			}
		}

		if ( obj["Children"] is not JsonArray children ) return result;
		for ( var i = children.Count - 1; i >= 0; i-- )
		{
			if ( children[i] is not JsonObject child ) continue;
			var status = Trim( child, removed );
			if ( status == Unchanged ) continue;
			result = Trimmed;
			if ( status != Unfit ) continue;
			RememberAll( child, removed );
			children.RemoveAt( i );
		}

		return result;
	}

	static void Remember( JsonObject obj, HashSet<string> removed )
	{
		if ( BlueprintSanitizer.ReadGuid( obj[BlueprintSanitizer.IdKey] ) is { } id ) removed.Add( id );
	}

	static void RememberAll( JsonObject obj, HashSet<string> removed )
	{
		foreach ( var id in BlueprintSanitizer.CollectIds( obj ) ) removed.Add( id );
	}

	/// <summary>
	/// Removes the wires and links that reach anything in <paramref name="removed"/>, and clears other references to it.
	/// </summary>
	public static void Cut( JsonArray objects, HashSet<string> removed )
	{
		foreach ( var node in objects )
		{
			if ( node is not JsonObject obj ) continue;
			if ( obj["Children"] is JsonArray children ) Cut( children, removed );
			if ( obj["Components"] is not JsonArray components ) continue;

			for ( var i = components.Count - 1; i >= 0; i-- )
			{
				if ( components[i] is not JsonObject component ) continue;
				foreach ( var key in new[] { "Wires", "Paths" } )
				{
					if ( component[key] is not JsonArray wires ) continue;
					for ( var w = wires.Count - 1; w >= 0; w-- )
						if ( wires[w] is JsonObject wire && Reaches( wire["Source"], removed ) ) wires.RemoveAt( w );
				}

				var gone = component.Where( x => Reaches( x.Value, removed ) ).Select( x => x.Key ).ToList();
				if ( gone.Count == 0 ) continue;
				if ( (component["__type"]?.ToString() ?? "").EndsWith( "ManualLink" ) ) components.RemoveAt( i );
				else foreach ( var key in gone ) component[key] = null;
			}
		}
	}

	static bool Reaches( JsonNode node, HashSet<string> removed )
	{
		if ( node is not JsonObject obj || obj["_type"]?.ToString() is not ("gameobject" or "component") ) return false;
		return (BlueprintSanitizer.ReadGuid( obj["component_id"] ) is { } component && removed.Contains( component )) ||
			(BlueprintSanitizer.ReadGuid( obj["go"] ) is { } go && removed.Contains( go ));
	}
}
