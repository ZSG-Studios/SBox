using System.Text.Json;
using System.Text.RegularExpressions;

internal static class LocaleChecks
{
	// These views use literal Replace calls, so a format specifier would not work.
	private static readonly Dictionary<string,string> Substitutions = new()
	{
		["drn.ballot.clock"] = "{0}",
		["drn.cityguide.character.favoriteAllowed"] = "{0}",
		["drn.cityguide.character.favoriteDenied"] = "{0}",
		["drn.cityguide.needs.offer"] = "{0}",
		["drn.ballot.submit"] = "{0}",
		["drn.notices.page"] = "{0}{1}",
		["drn.social.roll.nearby"] = "{face}",
		["drn.social.roll.sized"] = "{face}{sides}",
		["drn.report.draft.length"] = "{0}{1}",
		["drn.staff.length"] = "{0}{1}",
		["drn.staff.lowerLimit"] = "{0}{1}",
		["drn.staff.remainingChecked"] = "{0}",
		["drn.staff.remainingLocal"] = "{0}",
		["drn.replies.shownCount"] = "{0}{1}",
		["drn.replies.storedCount"] = "{0}{1}",
		["drn.replies.unread"] = "{0}",
		["drn.replies.read"] = "{0}",
		["drn.replies.readerPage"] = "{0}{1}",
		["drn.replies.rejoinWait"] = "{0}{1}",
		["drn.replies.rejoinCleared"] = "{0}",
		["drn.report.wait"] = "{0}",
		// Store replies (DrnStoreText.Message), filled with string.Format.
		["drn.stores.message.offered"] = "{0}{1}{2}{3}",
		["drn.stores.message.offeredToYou"] = "{0}{1}{2}",
		["drn.stores.message.restockRange"] = "{0}{1}",
		["drn.stores.message.businessCantPay"] = "{0}",
		["drn.stores.message.ordered"] = "{0}{1}{2}{3}",
		["drn.stores.message.bought"] = "{0}{1}{2}{3}",
		["drn.stores.message.priceRange"] = "{0}{1}",
		["drn.stores.message.priceSet"] = "{0}{1}"
	};

	// Keys whose new English text deliberately has no placeholder while the kept translation still does.
	private static readonly HashSet<string> EnglishWithout = ["drn.ballot.submit"];

	internal static Dictionary<string,string> Read( string language )
	{
		var root = Path.Combine( AppContext.BaseDirectory, "Localization", language );
		var result = new Dictionary<string,string>( StringComparer.Ordinal );
		foreach ( var path in Directory.EnumerateFiles( root, "drn*.json" ) )
		{
			var file = Path.GetFileName( path );
			// be343fb: drn_sandbox.json carries DarkRP Next's values for Sandbox-named keys (gameplay limits, freecam, entity spawner); CheckGameplay reads it.
			if ( file == "drn_sandbox.json" ) continue;
			var count = result.Count;
			using var document = JsonDocument.Parse( File.ReadAllText( path ) );
			foreach ( var entry in document.RootElement.EnumerateObject() )
			{
				var key = entry.Name;
				if ( !key.StartsWith( "drn.", StringComparison.Ordinal ) || entry.Value.ValueKind != JsonValueKind.String
					|| string.IsNullOrWhiteSpace( entry.Value.GetString() ) || !result.TryAdd( key, entry.Value.GetString() ) )
					throw new InvalidDataException( $"Invalid, empty or duplicate phrase {language}/{file} {key}" );
				if ( !key.StartsWith( Path.GetFileNameWithoutExtension( file ).Replace( '_', '.' ) + ".", StringComparison.Ordinal ) )
					throw new InvalidDataException( $"Misplaced phrase {language}/{file} {key}" );
			}
			if ( result.Count == count ) throw new InvalidDataException( $"Empty locale {language}/{file}" );
		}
		return result;
	}

	private static string Placeholders( string phrase )
	{
		var tokens = Regex.Matches( phrase, @"\{(?:[0-9]+|face|sides)\}|[{}]" ).Select( match => match.Value );
		return string.Concat( tokens.Order( StringComparer.Ordinal ) );
	}

	private static string Controls( string key, string phrase )
	{
		// Compare tokens as a multiset. Prose may reorder controls and use translated key names.
		phrase = phrase.Replace( "Échap", "Esc" ).Replace( "Entrée", "Enter" )
			.Replace( "croix directionnelle", "D-pad" );
		if ( key == "drn.reader.end" ) phrase = Regex.Replace( phrase, @"\bHaut\b", "Up" );
		// F-keys are left out: English no longer names them (no default shortcut uses one), while kept French
		// text may still say F6, which PrivateReplies.WithReplyKeys rewrites to the player's reply keys.
		var pattern = @"\brp(?:_[a-z0-9_]+| [a-z]+)?\b|\b(?:SteamID64|CODE|PgUp|PgDn|Esc|Tab|Left|Right|Up|Down|D-pad)\b|[↑↓]|\[[A-Z]\]";
		// Elsewhere “Enter” is an instruction to type and “A” can be an article.
		if ( key.EndsWith( ".keys", StringComparison.Ordinal ) || key is "drn.cityguide.jobs.pick" or "drn.cityguide.shop.input" )
			pattern += @"|\bEnter\b";
		pattern += key switch
		{
			"drn.cityguide.jobs.keys" => @"|\bA\b",
			"drn.cityguide.shop.input" => @"|\bQ\b",
			"drn.cityguide.pages.keys" or "drn.cityguide.shop.paging" or "drn.cityguide.voting.paging" => @"|\bB\b",
			_ => ""
		};
		return string.Join( " ", Regex.Matches( phrase, pattern ).Select( m => m.Value ).Order( StringComparer.Ordinal ) );
	}

	internal static void CheckGameplay( Action<bool,string> check )
	{
		Dictionary<string,string> ReadGameplay( string language )
		{
			// be343fb: DarkRP Next's keys live in drn_sandbox.json beside the upstream gameplay.json, which ships them in English only.
			var phrases = new Dictionary<string,string>( StringComparer.Ordinal );
			foreach ( var name in new[] { "gameplay.json", "drn_sandbox.json" } )
			{
				var file = Path.Combine( AppContext.BaseDirectory, "Localization", language, name );
				if ( name != "gameplay.json" && !File.Exists( file ) ) continue;
				using var json = JsonDocument.Parse( File.ReadAllText( file ) );
				foreach ( var p in json.RootElement.EnumerateObject() ) phrases[p.Name] = p.Value.GetString();
			}
			return phrases;
		}
		var en = ReadGameplay( "en" );
		var fr = ReadGameplay( "fr" );
		var prior = Game.Language;
		foreach ( var code in new[] { "en", "fr" } )
		{
			var phrases = code == "fr" ? fr : en;
			Game.Language = new( phrases ) { SelectedCode = code };
			foreach ( var key in new[] { "limit.builder", "limit.constraints", "builder.denied", "builder.refused" } )
				check( phrases.TryGetValue( key, out var text ) && !string.IsNullOrWhiteSpace( text )
					&& Placeholders( text ) == "" && LocalizedText.Resolve( "#" + key ) == text
					&& (code == "en" || text != en[key]), "direct gameplay phrase " + code + "/" + key );
			var tokens = Regex.Matches( phrases["limit.reached"], @"\{\w+\}|[{}]" ).Select( m => m.Value ).Order();
			check( tokens.SequenceEqual( ["{category}", "{limit}"] ), "named gameplay limit placeholders " + code );
			foreach ( var kind in new[] { "builder", "constraints" } )
			{
				var result = LocalizedText.Resolve( "#limit.reached", new() { ["category"] = "#limit." + kind, ["limit"] = "12" } );
				var category = kind == "builder" ? (code == "fr" ? "blocs de construction" : "building blocks")
					: (code == "fr" ? "contraintes" : "constraints");
				check( result == (code == "fr" ? "Limite atteinte : " : "Limit reached: ") + category + " (12)",
					"nested gameplay category " + code + "/" + kind );
			}
		}
		Game.Language = prior;
		Console.WriteLine( "Verified four gameplay phrases and named limit substitutions in English and French" );
	}

	internal static void Run( Action<bool,string> check )
	{
		var english = Read( "en" );
		var french = Read( "fr" );
		check( Substitutions.Keys.All( english.ContainsKey ), "missing formatted player phrase" );
		foreach ( var key in english.Keys.Union( french.Keys ) )
		{
			check( english.ContainsKey( key ) && french.ContainsKey( key ), $"missing EN/FR phrase {key}" );
			var left = Controls( key, english[key] );
			var right = Controls( key, french[key] );
			if ( left.Length > 0 || right.Length > 0 )
				check( left == right, $"Command or control mismatch {key} EN '{left}' FR '{right}'" );
			var expected = Substitutions.GetValueOrDefault( key, "" );
			// aefd1f0: the English Vote button dropped its choice number; French keeps its translation. The view's
			// literal Replace is harmless where the placeholder is absent.
			var englishExpected = EnglishWithout.Contains( key ) ? "" : expected;
			check( Placeholders( english[key] ) == englishExpected && Placeholders( french[key] ) == expected,
				$"EN/FR substitutions for {key} expected '{expected}'" );
		}
		foreach ( var suffix in new[] { "property.result", "shop.vendor.privacy", "voting.acceptance", "voting.command" } )
			// "F6" in guide text is rewritten to the player's reply keys (PrivateReplies.WithReplyKeys).
			check( Regex.IsMatch( english["drn.cityguide." + suffix], @"\bF6\b|Read replies" ),
				$"Missing private reply shortcut for {suffix}" );
		Console.WriteLine( $"Verified {english.Count} English/French player phrases" );
	}
}
