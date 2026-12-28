using System;
using System.Collections.Generic;

namespace DarkRPNext;

/// <summary>
/// The real model behind an item word, and the picture rendered from that same model
/// (made by the item icon script). Dropped items without their own model use it, and item tiles show the picture,
/// so a soda looks the same in the world and in the inventory. Official s&amp;box and project models only; an item with
/// no such model keeps its glyph.
/// </summary>
internal static class DrnItemModels
{
	private const string Props = "models/citizen_props/", Clothes = "models/citizen_clothes/", Art = "ui/drn/items/";

	/// <summary>A model and its picture. Worn: a vest cut to the body, rendered by render-vest-icons.py rather than the item renderer.</summary>
	internal sealed record Entry( string Model, string Icon, bool Worn = false );

	// The built-in vests, one picture per tier.
	private static Entry Armor( int level, string tier ) => new( $"models/drn/armor/armor_{level}.vmdl", Art + "vest_" + tier + ".png", true );

	private static Entry Prop( string name, string icon ) => new( Props + name + "01.vmdl", Art + icon + ".png" );

	private static readonly Entry Soda = Prop( "sodacan", "sodacan" ), Coffee = Prop( "coffeemug", "coffeemug" ),
		Chips = Prop( "chippacket", "chippacket" ), Box = Prop( "cardboardbox", "cardboardbox" ),
		Vest = new( Clothes + "vest/tactical_vest/models/tactical_vest.vmdl", Art + "vest.png" );

	internal static readonly IReadOnlyDictionary<string, Entry> ByWord = new Dictionary<string, Entry>( StringComparer.Ordinal )
	{
		["soda"] = Soda, ["cola"] = Soda, ["coffee"] = Coffee, ["tea"] = Coffee,
		["beer"] = Prop( "beertankard", "beertankard" ), ["wine"] = Prop( "wineglass", "wineglass" ),
		["snack"] = Chips, ["chips"] = Chips, ["hotdog"] = Prop( "hotdog", "hotdog" ),
		["icecream"] = Prop( "icecreamcone", "icecream" ), ["newspaper"] = Prop( "newspaper", "newspaper" ), ["coin"] = Prop( "coin", "coin" ),
		["box"] = Box, ["parcel"] = Box, ["package"] = Box, ["crate"] = Prop( "crate", "crate" ),
		["hg1"] = Armor( 1, "hg1" ), ["hg2"] = Armor( 2, "hg2" ),
		["rf1"] = Armor( 3, "rf1" ), ["rf2"] = Armor( 4, "rf2" ), ["rf3"] = Armor( 5, "rf3" ),
		["vest"] = Vest, ["armor"] = Vest, ["armour"] = Vest, ["kevlar"] = Vest,
		["helmet"] = new( Clothes + "hat/tactical_helmet/models/tactical_helmet.vmdl", Art + "helmet.png" ),
		["mask"] = new( Clothes + "hat/gasmask/models/gasmask.vmdl", Art + "gasmask.png" ),
		["baton"] = new( "models/drn/police/baton.vmdl", Art + "baton.png" ),
		["handcuffs"] = new( "models/drn/police/handcuffs.vmdl", Art + "handcuffs.png" ),
		// Our own model.
		["apple"] = new( "models/drn/food/apple.vmdl", Art + "apple.png" ),
	};

	// The world model of each held weapon, by its prefab's file name.
	internal static readonly IReadOnlyDictionary<string, string> ByPrefab = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase )
	{
		["m4a1"] = "weapons/m4a1/w_m4a1.vmdl", ["mp5"] = "weapons/mp5/w_mp5.vmdl", ["shotgun"] = "weapons/shotgun/w_spaghellim4.vmdl",
		["sniper"] = "weapons/m700/w_m700.vmdl", ["usp"] = "weapons/usp/w_usp.vmdl", ["colt1911"] = "weapons/1911/w_1911.vmdl",
		["revolver"] = "weapons/magnum/w_magnum.vmdl", ["rpg"] = "weapons/rpg/w_recoillessrifle.vmdl",
		["crowbar"] = "weapons/crowbar/w_crowbar.vmdl", ["grenade"] = "weapons/grenade/w_he_grenade.vmdl",
		["camera"] = "weapons/camera/camera_film.vmdl", ["physgun"] = "weapons/physgun/w_physgun.vmdl",
		["toolgun"] = "weapons/toolgun/w_toolgun.vmdl",
		["baton"] = "models/drn/police/baton.vmdl", ["handcuffs"] = "models/drn/police/handcuffs.vmdl",
	};

	/// <summary>The model to drop a weapon item as ("weapons/usp/usp.prefab"), or empty when it is not a known weapon.</summary>
	internal static string Held( string prefab )
	{
		if ( string.IsNullOrEmpty( prefab ) ) return "";
		var name = prefab[(prefab.LastIndexOf( '/' ) + 1)..];
		var dot = name.IndexOf( '.' );
		return ByPrefab.TryGetValue( dot < 0 ? name : name[..dot], out var model ) ? model : "";
	}

	/// <summary>Words of a product ID, pack prefix dropped, last word first: "goods.armor_heavy" â†’ ["heavy", "armor"].</summary>
	internal static string[] Words( string id )
	{
		if ( string.IsNullOrWhiteSpace( id ) ) return Array.Empty<string>();
		var dot = id.IndexOf( '.' );
		var words = (dot >= 0 ? id[(dot + 1)..] : id).ToLowerInvariant().Split( new[] { '_', '-', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries );
		Array.Reverse( words );
		return words;
	}

	/// <summary>The entry for the most specific word of a product ID that has one, or null.</summary>
	internal static Entry For( string id )
	{
		foreach ( var word in Words( id ) )
			if ( ByWord.TryGetValue( word, out var entry ) ) return entry;
		return null;
	}
}
