using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>Use Current on RP elements only. Include Revision in each consumer's BuildHash.</summary>
public static class DrnTheme
{
	/// <summary>Type sizes for inline styles built in C#; mirror $drn-type-* in DrnTokens.scss.</summary>
	public const int TypeCaption = 13, TypeLabel = 14, TypeBody = 16;

	private const string CookieKey = "drn.ui.v1";
	public static readonly Palette Default = new( "#161415", "#252122", "#373032", "#FFF6E8", "#FF972E", "#C6DE86", "#FFCA68", "#FF8585" );
	public static readonly Palette Gray = new( "#ACACAC", "#C5C5C5", "#E1E1E1", "#15131B", "#6528CE", "#00482D", "#5C3600", "#790C22" );
	public static readonly Palette Dawn = new( "#C3BD9A", "#E0CF8F", "#E6CD81", "#282313", "#2C2CFF", "#005132", "#633900", "#830F24" );

	private static Palette current;
	public static Palette Current => current ??= Load();
	internal static bool NeedsRepair { get; private set; }
	public static int Revision { get; private set; }

	// Accent and status are fills or indicators. Use Ink for text over those fills.
	public sealed record Palette( string Background, string Panel, string Raised, string Text,
		string Accent, string Success, string Warning, string Danger )
	{
		internal string[] Values => new[] { Background, Panel, Raised, Text, Accent, Success, Warning, Danger };
		internal bool Valid => Values.All( IsHex );
		public double TextContrast => Math.Min( Ratio( Text, Background ), Math.Min( Ratio( Text, Panel ), Ratio( Text, Raised ) ) );
		public double IndicatorContrast => Values.Skip( 4 ).Min( c =>
			Math.Min( Ratio( c, Background ), Math.Min( Ratio( c, Panel ), Ratio( c, Raised ) ) ) );
		public bool Readable => Valid && TextContrast >= 4.5 && IndicatorContrast >= 3;
		public string AccentInk => Ink( Accent );
		public string AccentHover => Mix( Accent, AccentInk == "#000000" ? "#FFFFFF" : "#000000", 12 );
		public string AccentPressed => Mix( Accent, AccentInk == "#000000" ? "#FFFFFF" : "#000000", 22 );

		// Derived tokens. They are never saved, so v1 palettes keep working unchanged.
		/// <summary>Secondary text: Text faded toward Panel while staying readable (4.5:1) on Panel and Raised.</summary>
		public string Muted => Fade( Text, Panel, Raised );
		/// <summary>Hairlines, dividers and resting tile borders.</summary>
		public string Line => Mix( Raised, Text, 18 );
		/// <summary>Hover fill for neutral controls and rows.</summary>
		public string Hover => Mix( Raised, Text, 10 );
		/// <summary>Quiet accent tint for selected rows and tabs; Text stays readable on it.</summary>
		public string Selected => Mix( Raised, Accent, 22 );
		public string SuccessInk => Ink( Success );
		public string WarningInk => Ink( Warning );
		public string DangerInk => Ink( Danger );
		/// <summary>Background at 82% opacity for modal scrims.</summary>
		public string Scrim => $"rgba({Channel( Background, 1 )}, {Channel( Background, 3 )}, {Channel( Background, 5 )}, 0.82)";

		private static string Fade( string text, string panel, string raised )
		{
			for ( var percent = 32; percent > 0; percent -= 4 )
			{
				var candidate = Mix( text, panel, percent );
				if ( Ratio( candidate, panel ) >= 4.5 && Ratio( candidate, raised ) >= 4.5 ) return candidate;
			}
			return text;
		}
	}

	internal static bool IsHex( string value ) => value is { Length: 7 } && value[0] == '#' &&
		value.Skip( 1 ).All( c => "0123456789ABCDEFabcdef".Contains( c ) );

	internal static Palette Parse( string[] v ) => v is { Length: 8 } && v.All( IsHex )
		? new( v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7] ) : null;

	private static int Channel( string hex, int index ) => Convert.ToInt32( hex.Substring( index, 2 ), 16 );

	internal static string Mix( string a, string b, int percent )
	{
		int Blend( int i ) => (Channel( a, i ) * (100 - percent) + Channel( b, i ) * percent) / 100;
		return $"#{Blend( 1 ):X2}{Blend( 3 ):X2}{Blend( 5 ):X2}";
	}

	private static double Luminance( string hex )
	{
		double Linear( int i )
		{
			var c = Channel( hex, i ) / 255.0;
			return c <= 0.04045 ? c / 12.92 : Math.Pow( (c + 0.055) / 1.055, 2.4 );
		}
		return 0.2126 * Linear( 1 ) + 0.7152 * Linear( 3 ) + 0.0722 * Linear( 5 );
	}

	internal static double Ratio( string a, string b )
	{
		var x = Luminance( a ) + 0.05;
		var y = Luminance( b ) + 0.05;
		return Math.Max( x, y ) / Math.Min( x, y );
	}

	/// <summary>A palette colour lightened until it reads on the fixed dark shade of the start screen.</summary>
	public static string OnDark( string hex )
	{
		var shade = Luminance( Default.Background ) + 0.05;
		var colour = hex;
		for ( var percent = 10; percent <= 100 && (Luminance( colour ) + 0.05) / shade < 4.5; percent += 10 )
			colour = Mix( hex, "#FFFFFF", percent );
		return colour;
	}

	public static string Ink( string fill ) => Luminance( fill ) > 0.1791287847 ? "#000000" : "#FFFFFF";

#if !SERVER
	// v1 is exactly eight #RRGGBB fields and seven separators.
	private static Palette ReadSaved( out bool missing )
	{
		var raw = Game.Cookies.Get( CookieKey, string.Empty );
		missing = string.IsNullOrEmpty( raw );
		return raw is { Length: 63 } && Parse( raw.Split( '|' ) ) is { Readable: true } saved
			? saved : null;
	}

	private static void Save( Palette value ) =>
		Game.Cookies.Set( CookieKey, string.Join( "|", value.Values ) );
#endif

	/// <summary>Read once per menu or joining view mount without initializing the live palette.</summary>
	public static Palette ReadMenuPalette()
	{
#if !SERVER
		try { return ReadSaved( out _ ) ?? Default; }
		catch ( Exception ) { return Default; }
#else
		return Default;
#endif
	}

	private static Palette Load()
	{
#if !SERVER
		try
		{
			var saved = ReadSaved( out var missing );
			NeedsRepair = !missing && saved == null;
			if ( saved != null ) return saved;
		}
		catch ( Exception )
		{
			NeedsRepair = true;
			Log.Warning( "Could not read local DarkRP Next preferences." );
		}
#endif
		return Default;
	}

	/// <summary>Editor checks (rp_dev_look): show a palette without writing the cookie. <see cref="EndPreview"/> rereads the saved one.</summary>
	internal static void PreviewUnsaved( Palette palette )
	{
		if ( palette is not { Readable: true } ) return;
		current = palette;
		Revision++;
	}

	internal static void EndPreview()
	{
		current = null;
		Revision++;
	}

	public static bool TryApply( Palette palette )
	{
#if !SERVER
		if ( palette is not { Readable: true } ) return false;

		// Pin the active palette before changing the cookie so a failed
		// readback cannot replace the in-memory colors.
		var previous = Current;
		try
		{
			Save( palette );
			if ( ReadSaved( out _ ) == palette )
			{
				NeedsRepair = false;
				current = palette;
				Revision++;
				return true;
			}
		}
		catch ( Exception ) { Log.Warning( "Could not verify local DarkRP Next preferences." ); }

		// A failed load gave us no verified value to restore. Never write the
		// fallback over an unreadable cookie as an automatic rollback.
		if ( NeedsRepair ) return false;

		try
		{
			if ( ReadSaved( out _ ) == previous ) return false;
		}
		catch ( Exception ) { /* Attempt rollback even if the cookie cannot be read. */ }

		try { Save( previous ); }
		catch ( Exception ) { Log.Warning( "Could not restore local DarkRP Next preferences." ); }
#endif
		return false;
	}
}
