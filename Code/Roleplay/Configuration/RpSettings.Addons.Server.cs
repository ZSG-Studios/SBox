using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

/// <summary>
/// The addon settings layer: an addon's declared defaults (.drnsettings), then <c>Addons.&lt;pack&gt;.&lt;key&gt;</c> in
/// darkrp/settings.json, then the same in the selected map file. A map sets only the keys it names. Values whose type or range
/// doesn't match the addon's declaration, or for addons that aren't mounted, are ignored and the addon default applies.
/// Addon settings never reach core settings: they are only read through these lookups.
/// </summary>
public sealed partial class RpSettings
{
	internal const int MaxAddonPacks = 64;

	private readonly Dictionary<string, (object Value, AddonSettingSource Source)> addonValues = new( StringComparer.Ordinal );

	private static void ReadAddons( RpSettings result, JsonElement value, bool mapLayer )
	{
		var packs = Fields( value, "Addons" ).ToList();
		if ( packs.Count > MaxAddonPacks ) throw new JsonException( $"Addons accepts up to {MaxAddonPacks} packs." );
		var source = mapLayer ? AddonSettingSource.Map : AddonSettingSource.Operator;
		foreach ( var pack in packs )
		{
			if ( !AddonSettingsCatalog.ValidName( pack.Name ) || AddonSettingsCatalog.Reserved( pack.Name ) )
				throw new JsonException( "Addons requires lowercase addon pack ids other than drn, darkrp and sandbox." );
			var keys = Fields( pack.Value, $"Addons.{pack.Name}" ).ToList();
			if ( keys.Count > AddonSettingsCatalog.MaxPerPack )
				throw new JsonException( $"Addons.{pack.Name} accepts up to {AddonSettingsCatalog.MaxPerPack} settings." );
			foreach ( var key in keys )
			{
				if ( !AddonSettingsCatalog.ValidName( key.Name ) )
					throw new JsonException( $"Addons.{pack.Name} requires lowercase setting keys." );
				object setting = key.Value.ValueKind switch
				{
					JsonValueKind.True or JsonValueKind.False => key.Value.GetBoolean(),
					JsonValueKind.Number when key.Value.TryGetInt32( out var number ) => number,
					JsonValueKind.String when AddonSettingsCatalog.ValidText( key.Value.GetString() ) => key.Value.GetString(),
					_ => throw new JsonException( $"Addons.{pack.Name}.{key.Name} must be true/false, a whole number or one line of text." ),
				};
				result.addonValues[pack.Name + "." + key.Name] = (setting, source);
			}
		}
	}

	/// <summary>The effective value of an addon setting, or false when the addon doesn't declare it.</summary>
	internal bool TryGetAddon( string pack, string key, out AddonSettingValue value )
	{
		value = null;
		if ( AddonSettingsCatalog.Find( pack, key ) is not { } definition ) return false;
		value = new AddonSettingValue( pack, key, definition.Kind, definition.Default, AddonSettingSource.Addon );
		if ( addonValues.TryGetValue( pack + "." + key, out var set ) && Fits( definition, set.Value ) )
			value = value with { Value = set.Value, Source = set.Source };
		return true;
	}

	/// <summary>Every declared addon setting with its effective value and source, by pack then key.</summary>
	internal IReadOnlyList<AddonSettingValue> AddonSettings()
	{
		var list = new List<AddonSettingValue>();
		foreach ( var definition in AddonSettingsCatalog.All.Values.OrderBy( d => d.Pack, StringComparer.Ordinal ).ThenBy( d => d.Key, StringComparer.Ordinal ) )
			if ( TryGetAddon( definition.Pack, definition.Key, out var value ) ) list.Add( value );
		return list.AsReadOnly();
	}

	private static bool Fits( AddonSettingDefinition definition, object value ) => definition.Kind switch
	{
		AddonSettingKind.Bool => value is bool,
		AddonSettingKind.Int => value is int number && number >= definition.Min && number <= definition.Max,
		AddonSettingKind.Text => value is string,
		_ => false,
	};

	private string DescribeAddonValues() =>
		string.Join( ", ", addonValues.OrderBy( v => v.Key, StringComparer.Ordinal ).Select( v => $"{v.Key}={v.Value.Value}" ) );

	private bool SameAddonValues( RpSettings other ) =>
		addonValues.Count == other.addonValues.Count
		&& addonValues.All( v => other.addonValues.TryGetValue( v.Key, out var o ) && Equals( o.Value, v.Value.Value ) );
}
