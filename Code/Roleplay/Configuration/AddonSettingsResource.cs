using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext
{
	/// <summary>
	/// An addon's own settings and their defaults (the addon layer: defaults → addons → operator → map). Server owners
	/// override them under <c>Addons.&lt;pack&gt;.&lt;key&gt;</c> in darkrp/settings.json or a map file. Addon settings live in
	/// their own namespace, so an addon can never change a core DarkRP Next setting. Read them with
	/// <c>Rp.Settings.TryGetAddonInt/Bool/String</c>.
	/// </summary>
	[AssetType( Name = "City RP Addon Settings", Extension = "drnsettings", Flags = AssetTypeFlags.NoEmbedding )]
	public sealed class AddonSettingsResource : GameResource
	{
		public int SchemaVersion { get; set; } = 1;

		/// <summary>The addon's pack id (lowercase, like "harbor"). "drn" and "darkrp" are reserved for core settings.</summary>
		public string Pack { get; set; }

		public List<AddonSettingEntry> Settings { get; set; } = new();
	}

	public enum AddonSettingKind { Bool, Int, Text }

	/// <summary>One addon setting. Int uses Min..Max; Text is one plain line of up to 256 characters.</summary>
	public sealed class AddonSettingEntry
	{
		public string Key { get; set; }
		public AddonSettingKind Kind { get; set; }
		public bool DefaultBool { get; set; }
		public int DefaultInt { get; set; }
		public int Min { get; set; }
		public int Max { get; set; } = 100;
		public string DefaultText { get; set; } = "";
	}

	/// <summary>Validated, immutable copy of one declared addon setting.</summary>
	public sealed record AddonSettingDefinition( string Pack, string Key, AddonSettingKind Kind, object Default, int Min, int Max );

	/// <summary>Where an addon setting's effective value came from.</summary>
	public enum AddonSettingSource { Addon, Operator, Map }

	/// <summary>One effective addon setting, for status and the staff page.</summary>
	public sealed record AddonSettingValue( string Pack, string Key, AddonSettingKind Kind, object Value, AddonSettingSource Source );

	/// <summary>Declared addon settings from mounted .drnsettings resources, re-read at most every 10 s.</summary>
	public static class AddonSettingsCatalog
	{
		internal const int MaxTextLength = 256;
		internal const int MaxPerPack = 64;
		private static readonly string[] reserved = { "drn", "darkrp", "sandbox" };

		private static IReadOnlyDictionary<string, AddonSettingDefinition> cached = new Dictionary<string, AddonSettingDefinition>();
		private static RealTimeUntil refresh;

		/// <summary>Every valid declaration keyed "pack.key". A pack declared twice, or with any invalid entry, is left out whole.</summary>
		public static IReadOnlyDictionary<string, AddonSettingDefinition> All
		{
			get
			{
				if ( !refresh ) return cached;
				refresh = 10f;
				try { cached = Build( ResourceLibrary.GetAll<AddonSettingsResource>() ); }
				catch ( Exception error ) { Log.Warning( $"[drn.settings] addon settings unreadable: {error.Message}" ); }
				return cached;
			}
		}

		public static AddonSettingDefinition Find( string pack, string key ) =>
			pack is null || key is null ? null : All.GetValueOrDefault( pack + "." + key );

		internal static IReadOnlyDictionary<string, AddonSettingDefinition> Build( IEnumerable<AddonSettingsResource> resources )
		{
			var result = new Dictionary<string, AddonSettingDefinition>( StringComparer.Ordinal );
			var packs = new Dictionary<string, int>( StringComparer.Ordinal );
			var list = new List<AddonSettingsResource>();
			foreach ( var resource in resources )
			{
				if ( resource?.Pack is null ) continue;
				packs[resource.Pack] = packs.GetValueOrDefault( resource.Pack ) + 1;
				list.Add( resource );
			}
			foreach ( var resource in list )
			{
				if ( packs[resource.Pack] > 1 )
				{
					Log.Warning( $"[drn.settings] addon settings for \"{resource.Pack}\" are declared by more than one addon; none are used." );
					continue;
				}
				if ( !TryDefine( resource, out var definitions, out var error ) )
				{
					Log.Warning( $"[drn.settings] addon settings for \"{resource.Pack}\" ignored: {error}" );
					continue;
				}
				foreach ( var definition in definitions ) result[definition.Pack + "." + definition.Key] = definition;
			}
			return result;
		}

		internal static bool TryDefine( AddonSettingsResource resource, out List<AddonSettingDefinition> definitions, out string error )
		{
			definitions = new List<AddonSettingDefinition>();
			error = null;
			if ( resource.SchemaVersion != 1 ) { error = "SchemaVersion must be 1."; return false; }
			if ( !ValidName( resource.Pack ) || Array.IndexOf( reserved, resource.Pack ) >= 0 ) { error = "Pack must be a lowercase id and not drn, darkrp or sandbox."; return false; }
			var entries = resource.Settings ?? new List<AddonSettingEntry>();
			if ( entries.Count > MaxPerPack ) { error = $"At most {MaxPerPack} settings."; return false; }
			var keys = new HashSet<string>( StringComparer.Ordinal );
			foreach ( var entry in entries )
			{
				if ( entry is null || !ValidName( entry.Key ) || !keys.Add( entry.Key ) ) { error = "Keys must be unique lowercase ids."; return false; }
				object fallback;
				switch ( entry.Kind )
				{
					case AddonSettingKind.Bool: fallback = entry.DefaultBool; break;
					case AddonSettingKind.Int:
						if ( entry.Min > entry.Max || entry.DefaultInt < entry.Min || entry.DefaultInt > entry.Max ) { error = $"{entry.Key}: DefaultInt must be within Min..Max."; return false; }
						fallback = entry.DefaultInt;
						break;
					case AddonSettingKind.Text:
						if ( !ValidText( entry.DefaultText ) ) { error = $"{entry.Key}: DefaultText must be one plain line of up to {MaxTextLength} characters."; return false; }
						fallback = entry.DefaultText;
						break;
					default: error = $"{entry.Key}: unknown Kind."; return false;
				}
				definitions.Add( new AddonSettingDefinition( resource.Pack, entry.Key, entry.Kind, fallback, entry.Min, entry.Max ) );
			}
			return true;
		}

		/// <summary>Core namespaces an addon can never declare or be given values under.</summary>
		internal static bool Reserved( string pack ) => Array.IndexOf( reserved, pack ) >= 0;

		/// <summary>A lowercase letter, then up to 31 lowercase letters, digits or underscores.</summary>
		internal static bool ValidName( string name )
		{
			if ( string.IsNullOrEmpty( name ) || name.Length > 32 || name[0] is < 'a' or > 'z' ) return false;
			foreach ( var c in name )
				if ( c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') ) return false;
			return true;
		}

		internal static bool ValidText( string text )
		{
			if ( text is null || text.Length > MaxTextLength ) return false;
			foreach ( var c in text )
				if ( char.IsControl( c ) ) return false;
			return true;
		}
	}
}
