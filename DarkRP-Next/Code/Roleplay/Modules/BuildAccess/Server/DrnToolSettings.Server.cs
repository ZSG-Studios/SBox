using System.Text.Json.Nodes;

namespace DarkRPNext;

/// <summary>
/// Host revalidation of tool settings. Presets, cookies and the settings panel all end up as owner-synced
/// tool properties or as a configuration string inside a placement RPC, so the host checks the values it
/// is about to use, whatever restored them. Rules: numbers and vectors finite, a clamped [Range] respected,
/// enums defined, text bounded. An unclamped [Range] is a UI hint the panel lets players exceed, so it is not
/// enforced here.
/// </summary>
internal static class DrnToolSettings
{
	internal const int MaxText = 512;

	/// <summary>A sign's whole design is one JSON setting. The addon reads no longer text either, and its host cuts
	/// every line to the city's limit (DrnAddonTools).</summary>
	internal const int MaxSignDesign = 24000;

	/// <summary>True when every [Property] setting currently on <paramref name="tool"/> is usable.</summary>
	internal static bool Valid( ToolMode tool )
	{
		if ( !tool.IsValid() ) return false;
		var type = Game.TypeLibrary.GetType( tool.GetType() );
		if ( type is null ) return false;
		foreach ( var property in type.Properties )
		{
			if ( property.IsStatic || !property.CanRead || !property.HasAttribute<PropertyAttribute>() ) continue;
			object value;
			try { value = property.GetValue( tool ); }
			catch ( Exception ) { return false; }
			if ( value is string design && property.Name == "Design" && tool.GetType().Name == "SignTool" )
			{
				if ( design.Length > MaxSignDesign ) return false;
				continue;
			}
			if ( !Usable( value, property.GetCustomAttribute<RangeAttribute>() ) ) return false;
		}
		return true;
	}

	/// <summary>
	/// True when a placement configuration (see ToolMode.WriteConfiguration) is well formed and every value it
	/// sets on <paramref name="entityType"/>'s client-editable properties is usable. Keys the entity does not
	/// expose are ignored, as ApplyConfiguration ignores them.
	/// </summary>
	internal static bool ValidConfiguration( Type entityType, string configuration )
	{
		if ( string.IsNullOrEmpty( configuration ) ) return true;
		if ( entityType is null || configuration.Length > 16 * 1024 ) return false;
		var type = Game.TypeLibrary.GetType( entityType );
		if ( type is null ) return false;
		try
		{
			if ( JsonNode.Parse( configuration ) is not JsonObject json ) return false;
			foreach ( var property in type.Properties )
			{
				if ( !property.CanWrite || !property.HasAttribute<ClientEditableAttribute>()
					|| !json.TryGetPropertyValue( property.Name, out var node ) ) continue;
				if ( !Usable( Json.FromNode( node, property.PropertyType ), property.GetCustomAttribute<RangeAttribute>() ) )
					return false;
			}
			return true;
		}
		catch ( Exception )
		{
			// Malformed JSON or a value that cannot become the property type establishes nothing.
			return false;
		}
	}

	/// <summary>
	/// True when every client-editable property on every component under <paramref name="root"/> holds a usable
	/// value: the post-placement form of <see cref="ValidConfiguration"/>, for objects an upstream tool already
	/// configured from its RPC string (see DrnPlacementAudit).
	/// </summary>
	internal static bool ValidState( GameObject root )
	{
		if ( !root.IsValid() ) return false;
		foreach ( var go in root.GetAllObjects( false ) )
		{
			foreach ( var component in go.Components.GetAll() )
			{
				var type = Game.TypeLibrary.GetType( component.GetType() );
				if ( type is null ) continue;
				foreach ( var property in type.Properties )
				{
					if ( property.IsStatic || !property.CanRead || !property.HasAttribute<ClientEditableAttribute>() ) continue;
					object value;
					try { value = property.GetValue( component ); }
					catch ( Exception ) { return false; }
					if ( !Usable( value, property.GetCustomAttribute<RangeAttribute>() ) ) return false;
				}
			}
		}
		return true;
	}

	internal static bool Usable( object value, RangeAttribute range ) => value switch
	{
		float f => Within( f, range ),
		double d => Within( d, range ),
		int i => Within( i, range ),
		long l => Within( l, range ),
		Color c => Finite( c.r, c.g, c.b, c.a ),
		Vector2 v => Finite( v.x, v.y ),
		Vector3 v => Finite( v.x, v.y, v.z ),
		Angles a => Finite( a.pitch, a.yaw, a.roll ),
		Rotation r => Finite( r.x, r.y, r.z, r.w ),
		string s => s.Length <= MaxText,
		Enum e => e.GetType().IsDefined( typeof( FlagsAttribute ), false ) || Enum.IsDefined( e.GetType(), e ),
		_ => true
	};

	private static bool Within( double value, RangeAttribute range ) =>
		double.IsFinite( value ) && (range is not { Clamped: true } || !float.IsFinite( range.Min )
			|| !float.IsFinite( range.Max ) || (value >= range.Min - 1e-4 && value <= range.Max + 1e-4));

	private static bool Finite( params float[] values ) => values.All( float.IsFinite );
}
