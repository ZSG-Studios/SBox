using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

/// <summary>How one item is drawn on a <see cref="DrnItemTile"/>: a texture path (weapon art) or a glyph, and the category tint.</summary>
/// <param name="Image">Texture path such as "ui/drn/weapons/ar_4_icon.png", or null. Pass to <c>DrnItemTile.Image</c>.</param>
/// <param name="Icon">Material Symbols glyph, used when Image is null. Pass to <c>DrnItemTile.Icon</c>.</param>
/// <param name="Tint">Category tint. Pass to <c>DrnItemTile.Tint</c>.</param>
public readonly record struct DrnItemVisual( string Image, string Icon, DrnItemTile.Category Tint );

/// <summary>
/// The one item → tile look mapping for Inventory, Equipment, Shop and the hotbars.
/// Every picture is rendered from the item's real model: weapons in Assets/UI/drn/weapons (upstream Assets/UI/weapons line art
/// as fallback), other items with a model in Assets/UI/drn/items (<see cref="DrnItemModels"/>). Items without a model get their
/// own glyph, tinted by category.
/// Display only: nothing here grants or checks anything.
/// </summary>
public static class DrnItemLook
{
	/// <summary>
	/// Look for a product ID ("goods.apple"). Optional host hints from a browse row win when present:
	/// <paramref name="hostIcon"/> (a texture path or a glyph name) and <paramref name="category"/> (a DrnItemCategories ID).
	/// </summary>
	public static DrnItemVisual Product( string id, string category = null, string hostIcon = null, string weaponPrefab = null )
	{
		var words = DrnItemModels.Words( id );
		var tint = Tint( words, category );
		// Survival's food and drink table names the family outright.
		if ( DrnConsumables.TryGet( id, out var consumable ) )
			tint = consumable.Kind == DrnConsumableKind.Drink ? DrnItemTile.Category.Drink : DrnItemTile.Category.Food;
		if ( !string.IsNullOrWhiteSpace( hostIcon ) )
			return IsPath( hostIcon ) ? new( hostIcon, null, tint ) : new( null, hostIcon, tint );
		// A weapon item names the weapon it gives: its art comes from that prefab (a "pistol" may be a 1911), else from its name.
		weaponPrefab ??= DrnInventoryBrowser.Find( id )?.Weapon;
		if ( !string.IsNullOrWhiteSpace( weaponPrefab ) && Weapon( weaponPrefab ) is { Image: not null } given ) return given;
		var image = WeaponArt( words );
		if ( image != null ) return new( image, null, DrnItemTile.Category.Weapon );
		return ModelArt( words ) is { } art ? new( art, null, tint ) : new( null, Glyph( words, tint ), tint );
	}

	/// <summary>Look for an inventory browse row (uses the host's icon and category when it sends them).</summary>
	public static DrnItemVisual Row( DrnInventoryRow row ) =>
		row == null ? new( null, "help", DrnItemTile.Category.Other ) : Product( row.Id, row.Category, row.Icon, row.Weapon ?? "" );

	/// <summary>
	/// Look for a hotbar shortcut key: "i:product" (item), "g:product" (gear), "w:prefab path" (weapon) or "t:ToolMode" (tool).
	/// Empty or unknown keys get the Other "help" glyph.
	/// </summary>
	public static DrnItemVisual Shortcut( string key )
	{
		if ( string.IsNullOrEmpty( key ) || key.Length < 3 || key[1] != ':' ) return new( null, "help", DrnItemTile.Category.Other );
		var value = key[2..];
		return key[0] switch
		{
			'i' or 'g' => Product( value ),
			'w' => Weapon( value ),
			't' => new( null, "build", DrnItemTile.Category.Tool ),
			_ => new( null, "help", DrnItemTile.Category.Other ),
		};
	}

	/// <summary>Look for a weapon by its prefab path ("weapons/m4a1/m4a1.prefab") or a weapon word ("m4a1", "shotgun").</summary>
	public static DrnItemVisual Weapon( string prefabOrName )
	{
		var file = prefabOrName ?? "";
		var slash = file.LastIndexOfAny( new[] { '/', '\\' } );
		if ( slash >= 0 ) file = file[(slash + 1)..];
		if ( file.EndsWith( ".prefab", StringComparison.OrdinalIgnoreCase ) ) file = file[..^7];
		var name = file.ToLowerInvariant();
		// Keys are carried like a weapon but are a tool with no art: their own glyph, not the generic weapon one.
		if ( name == "keys" ) return new( null, "key", DrnItemTile.Category.Tool );
		var image = WeaponArt( new[] { name } ) ?? ModelArt( new[] { name } );
		return image != null
			? new( image, null, DrnItemTile.Category.Weapon )
			: new( null, "swords", DrnItemTile.Category.Weapon );
	}

	/// <summary>Look for a server category ID alone (category headers, empty equipment slots).</summary>
	public static DrnItemVisual Category( string category ) =>
		new( null, CategoryGlyph( category ), Tint( Array.Empty<string>(), category ) );

	/// <summary>Player-facing name of an equipment slot: "armor" → "Armor".</summary>
	public static string SlotName( string slot ) => slot switch
	{
		DrnEquipmentSlotDefinition.Armor => "Armor",
		DrnEquipmentSlotDefinition.Special => "Special",
		DrnEquipmentSlotDefinition.Job => "Job",
		null or "" => "Slot",
		_ => char.ToUpperInvariant( slot[0] ) + slot[1..],
	};

	/// <summary>Muted glyph for an empty equipment slot ("armor", "special", "job").</summary>
	public static string SlotIcon( string slot ) => slot switch
	{
		DrnEquipmentSlotDefinition.Armor => "shield",
		DrnEquipmentSlotDefinition.Special => "masks",
		DrnEquipmentSlotDefinition.Job => "badge",
		_ => "add",
	};

	// Weapon art by prefab file name or product word. Paths are relative to Assets, as the prefabs use them.
	private static readonly Dictionary<string, string> WeaponImages = new( StringComparer.Ordinal )
	{
		["m4a1"] = "ui/drn/weapons/ar_4_icon.png", ["m4"] = "ui/drn/weapons/ar_4_icon.png", ["rifle"] = "ui/drn/weapons/ar_4_icon.png", ["ar"] = "ui/drn/weapons/ar_4_icon.png",
		["mp5"] = "ui/drn/weapons/sg_5_icon.png", ["smg"] = "ui/drn/weapons/sg_5_icon.png",
		["shotgun"] = "ui/drn/weapons/spaghelli_m4_icon.png",
		["sniper"] = "ui/drn/weapons/m700_icon.png", ["m700"] = "ui/drn/weapons/m700_icon.png",
		["usp"] = "ui/drn/weapons/up_45_icon.png", ["pistol"] = "ui/drn/weapons/up_45_icon.png",
		["colt1911"] = "ui/drn/weapons/heritage__45_icon.png", ["colt"] = "ui/drn/weapons/heritage__45_icon.png", ["1911"] = "ui/drn/weapons/heritage__45_icon.png",
		["revolver"] = "ui/drn/weapons/ironwood__357_icon.png", ["magnum"] = "ui/drn/weapons/ironwood__357_icon.png", ["357"] = "ui/drn/weapons/ironwood__357_icon.png",
		["crowbar"] = "ui/drn/weapons/crowbar_icon.png",
		["knife"] = "ui/weapons/melee/trench_knife_01.png", ["bayonet"] = "ui/weapons/melee/bayonet_01.png",
		["grenade"] = "ui/drn/weapons/grenade_icon.png",
		["rpg"] = "ui/drn/weapons/ashford_r_7_icon.png",
		["fists"] = "ui/drn/weapons/fists_icon.png",
		["camera"] = "ui/drn/weapons/camera_icon.png",
		["physgun"] = "ui/drn/weapons/physgun_icon.png",
		["toolgun"] = "ui/drn/weapons/toolgun_icon.png",
	};

	// DarkRP Next's solid weapon renders live in ui/drn/weapons under the same file names; the upstream line art in
	// ui/weapons stays untouched and is the fallback when a render is missing (the melee folder).
	private const string UpstreamWeapons = "ui/weapons/", SolidWeapons = "ui/drn/weapons/", Renders = "ui/drn/";
	private static readonly Dictionary<string, string> solidCache = new( StringComparer.Ordinal );

	/// <summary>
	/// The texture to pass to a weapon tile: null when DarkRP Next has its own render for this look (so the same weapon looks
	/// the same on every screen), otherwise the weapon's own DisplayIcon.
	/// </summary>
	public static Sandbox.Texture WeaponTexture( DrnItemVisual look, Sandbox.Texture displayIcon ) =>
		look.Image != null && look.Image.StartsWith( Renders, StringComparison.Ordinal ) ? null : displayIcon;

	private static string Solid( string path )
	{
		if ( !path.StartsWith( UpstreamWeapons, StringComparison.Ordinal ) ) return path;
		if ( solidCache.TryGetValue( path, out var known ) ) return known;
		var solid = SolidWeapons + path[UpstreamWeapons.Length..];
		var chosen = Sandbox.FileSystem.Mounted.FileExists( solid ) ? solid : path;
		solidCache[path] = chosen;
		return chosen;
	}

	// The render of this item's model, when it has one and the picture is there. A more specific word that names something
	// else stops the search, so an "armor_license" stays a license.
	private static string ModelArt( string[] words )
	{
		foreach ( var word in words )
		{
			if ( DrnItemModels.ByWord.TryGetValue( word, out var entry ) )
				return Sandbox.FileSystem.Mounted.FileExists( entry.Icon ) ? entry.Icon : null;
			if ( Glyphs.ContainsKey( word ) ) break;
		}
		return null;
	}

	// One glyph per item word; the first matching word wins. All are Material Symbols names in the engine font.
	private static readonly Dictionary<string, string> Glyphs = new( StringComparer.Ordinal )
	{
		["apple"] = "nutrition", ["pear"] = "nutrition", ["fruit"] = "nutrition",
		["bread"] = "bakery_dining", ["sandwich"] = "lunch_dining", ["burger"] = "lunch_dining", ["meal"] = "lunch_dining",
		["pizza"] = "local_pizza", ["cookie"] = "cookie", ["snack"] = "cookie", ["egg"] = "egg", ["fish"] = "set_meal",
		["icecream"] = "icecream", ["food"] = "restaurant",
		["water"] = "water_full", ["juice"] = "blender", ["soda"] = "local_drink", ["drink"] = "local_drink",
		["coffee"] = "local_cafe", ["tea"] = "local_cafe", ["beer"] = "sports_bar", ["wine"] = "liquor",
		["medkit"] = "medical_services", ["firstaid"] = "medical_services", ["bandage"] = "healing", ["medicine"] = "medication",
		["pills"] = "pill", ["pill"] = "pill", ["syringe"] = "vaccines", ["health"] = "health_and_safety",
		["vest"] = "shield", ["armor"] = "shield", ["armour"] = "shield", ["kevlar"] = "shield", ["helmet"] = "security",
		["mask"] = "masks", ["backpack"] = "backpack", ["bag"] = "backpack", ["clothes"] = "checkroom", ["outfit"] = "apparel",
		["radio"] = "radio", ["phone"] = "call", ["flashlight"] = "flashlight_on", ["battery"] = "bolt",
		["lockpick"] = "lock_open", ["key"] = "key", ["keys"] = "key", ["wrench"] = "build", ["tool"] = "handyman",
		["tools"] = "handyman", ["hammer"] = "hardware", ["toolkit"] = "construction", ["ammo"] = "bolt",
		["notebook"] = "menu_book", ["book"] = "menu_book", ["letter"] = "mail", ["postcard"] = "mail", ["document"] = "description",
		["license"] = "badge", ["bookmark"] = "bookmark", ["box"] = "package_2", ["crate"] = "package_2", ["parcel"] = "package_2",
		["toy"] = "toys_and_games",
	};

	private static readonly Dictionary<string, DrnItemTile.Category> WordTints = new( StringComparer.Ordinal )
	{
		["apple"] = DrnItemTile.Category.Food, ["pear"] = DrnItemTile.Category.Food, ["fruit"] = DrnItemTile.Category.Food,
		["bread"] = DrnItemTile.Category.Food, ["sandwich"] = DrnItemTile.Category.Food, ["burger"] = DrnItemTile.Category.Food,
		["meal"] = DrnItemTile.Category.Food, ["pizza"] = DrnItemTile.Category.Food, ["cookie"] = DrnItemTile.Category.Food,
		["snack"] = DrnItemTile.Category.Food, ["egg"] = DrnItemTile.Category.Food, ["fish"] = DrnItemTile.Category.Food,
		["icecream"] = DrnItemTile.Category.Food, ["food"] = DrnItemTile.Category.Food,
		["water"] = DrnItemTile.Category.Drink, ["juice"] = DrnItemTile.Category.Drink, ["soda"] = DrnItemTile.Category.Drink,
		["drink"] = DrnItemTile.Category.Drink, ["coffee"] = DrnItemTile.Category.Drink, ["tea"] = DrnItemTile.Category.Drink,
		["beer"] = DrnItemTile.Category.Drink, ["wine"] = DrnItemTile.Category.Drink,
		["medkit"] = DrnItemTile.Category.Medical, ["firstaid"] = DrnItemTile.Category.Medical, ["bandage"] = DrnItemTile.Category.Medical,
		["medicine"] = DrnItemTile.Category.Medical, ["pills"] = DrnItemTile.Category.Medical, ["pill"] = DrnItemTile.Category.Medical,
		["syringe"] = DrnItemTile.Category.Medical, ["health"] = DrnItemTile.Category.Medical,
		["vest"] = DrnItemTile.Category.Armor, ["armor"] = DrnItemTile.Category.Armor, ["armour"] = DrnItemTile.Category.Armor,
		["kevlar"] = DrnItemTile.Category.Armor, ["helmet"] = DrnItemTile.Category.Armor,
		["mask"] = DrnItemTile.Category.Gear, ["backpack"] = DrnItemTile.Category.Gear, ["bag"] = DrnItemTile.Category.Gear,
		["clothes"] = DrnItemTile.Category.Gear, ["outfit"] = DrnItemTile.Category.Gear, ["radio"] = DrnItemTile.Category.Gear,
		["phone"] = DrnItemTile.Category.Gear, ["flashlight"] = DrnItemTile.Category.Gear,
		["lockpick"] = DrnItemTile.Category.Tool, ["key"] = DrnItemTile.Category.Tool, ["keys"] = DrnItemTile.Category.Tool,
		["wrench"] = DrnItemTile.Category.Tool, ["tool"] = DrnItemTile.Category.Tool, ["tools"] = DrnItemTile.Category.Tool,
		["hammer"] = DrnItemTile.Category.Tool, ["toolkit"] = DrnItemTile.Category.Tool, ["crowbar"] = DrnItemTile.Category.Tool,
		["ammo"] = DrnItemTile.Category.Weapon,
	};

	private static string WeaponArt( string[] words )
	{
		foreach ( var word in words )
			if ( WeaponImages.TryGetValue( word, out var image ) ) return Solid( image );
		return null;
	}

	// Words win over the server category, so a medkit filed under "misc" still reads as Medical.
	private static DrnItemTile.Category Tint( string[] words, string category )
	{
		foreach ( var word in words )
		{
			if ( WordTints.TryGetValue( word, out var tint ) ) return tint;
			if ( WeaponImages.ContainsKey( word ) ) return DrnItemTile.Category.Weapon;
		}
		return category switch
		{
			DrnItemCategories.Weapons => DrnItemTile.Category.Weapon,
			DrnItemCategories.Tools => DrnItemTile.Category.Tool,
			DrnItemCategories.Consumables => DrnItemTile.Category.Food,
			DrnItemCategories.Armor => DrnItemTile.Category.Armor,
			DrnItemCategories.Gear => DrnItemTile.Category.Gear,
			_ => DrnItemTile.Category.Other,
		};
	}

	private static string Glyph( string[] words, DrnItemTile.Category tint )
	{
		foreach ( var word in words )
			if ( Glyphs.TryGetValue( word, out var glyph ) ) return glyph;
		return tint switch
		{
			DrnItemTile.Category.Food => "restaurant",
			DrnItemTile.Category.Drink => "local_drink",
			DrnItemTile.Category.Medical => "medical_services",
			DrnItemTile.Category.Armor => "shield",
			DrnItemTile.Category.Weapon => "swords",
			DrnItemTile.Category.Tool => "handyman",
			DrnItemTile.Category.Gear => "backpack",
			_ => "inventory_2",
		};
	}

	private static string CategoryGlyph( string category ) => category switch
	{
		DrnItemCategories.Weapons => "swords",
		DrnItemCategories.Tools => "handyman",
		DrnItemCategories.Consumables => "restaurant",
		DrnItemCategories.Armor => "shield",
		DrnItemCategories.Gear => "backpack",
		DrnItemCategories.Materials => "category",
		_ => "inventory_2",
	};

	private static bool IsPath( string icon ) => icon.Contains( '/' ) || icon.Contains( '.' );
}
