using Sandbox.UI;

namespace DarkRPNext.Client;

// Retired cb41460: the JobPicker finder checks (search, filters, choices); Jobs is the rail page.

public partial class DrnMenuShell
{
	private static void CheckTopicLabels( DrnMenuShell guide, TextEntry finder, Action<bool,string> check )
	{
		var razor = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.razor" ) );
		// Retired e2f965e: the old topic shortcut labels ([J] Jobs, [N] Notices) left DrnMenuShell.razor.
		// Retired e2f965e: the old topic browser rows (topic-{index} keys, SelectVisibleResult) left DrnMenuShell.razor.
		var topics = razor.Split( "<div class=\"guide-frame drn-surface\">", StringSplitOptions.None );
		check( topics.Length == 2 && topics[0].Contains( "home-frame" ), "distinct home and topic frames" );
		// One rail of primary destinations (52bdaeb, a80a20d): each entry opens HomeAction with its own index and label,
		// and the open shell page's entry is highlighted.
		check( topics[0].Contains( "@foreach ( var route in RailOrder )" )
			&& topics[0].Contains( """@key=@route class="@(ShellActive( ShellId( route ) ) ? "drn-btn primary" : englishHome && homeTrail == route ? "drn-btn ghost home-origin" : "drn-btn ghost")" @ref="homeTiles[route]" @onclick=@(() => { if ( homeStamp == controlsRevision ) HomeAction( homeVisit, route, homeLanguage ); })>""" )
			&& topics[0].Contains( "<label>@RailLabel( route, englishHome )</label>" )
			&& topics[0].Contains( """class="@(ShellActive( "help" ) ? "drn-btn primary all-topics" : englishHome && homeTrail == 9 ? "drn-btn ghost all-topics home-origin" : "drn-btn ghost all-topics")" @ref="homeTiles[9]" @onclick=@(() => { if ( homeStamp == controlsRevision ) HomeAction( homeVisit, 9, homeLanguage ); })>""" )
			&& topics[0].Contains( "<label>@RailLabel( 9, englishHome )</label>" )
			&& DrnMenuShell.RailOrder.Distinct().Count() == DrnMenuShell.RailOrder.Length
			&& new[] { 0, 1, 2 }.All( DrnMenuShell.RailOrder.Contains ) && !DrnMenuShell.RailOrder.Contains( 9 ),
			"the rail opens Jobs, Inventory and Shop by their original indices with Help separate and the open page highlighted" );
		static bool HomeOrder( string markup, params string[] parts )
		{
			var offset = 0;
			foreach ( var part in parts )
			{
				var at = markup.IndexOf( part, offset, StringComparison.Ordinal );
				if ( at < 0 ) return false;
				offset = at + part.Length;
			}
			return true;
		}
		// a80a20d: the private-reply note is gone; Shortcuts lives on the shell's Help page.
		check( topics[0].Contains( "var homeStamp = controlsRevision;" ) /* d69816f: help entries live on the Help page */
			&& !topics[0].Contains( "reply-note" )
			&& HomeOrder( topics[0], """class="@(ShowProfileName ? "profile-rail show-name drn-card" : "profile-rail drn-card")">""",
				"""<div class="home-nav" @ref="homeRail">""", "<label>@RailLabel( 9, englishHome )</label>", "</button>", "@ref=\"colorButton\"", "</button>", "</div>",
				"""<div class="drn-divider reply-rule"></div>""", """<button class="home-close drn-btn ghost" @ref="homeCloseButton" """.TrimEnd(),
				"""<div class="@(openPage != null || shownColors != null || DrnMenuPageHost.Exists( "home" ) ? "dashboard shell-content" : "dashboard")">""" ),
			"the profile rail holds navigation, Help and Settings, then Close, before the shell content" );
		// Client UI 0cdc0dd retired the fallback Home body (heading, stats cards, Quick actions grid, staff tile): with no
		// page open and no settings shown, Home is UI Home's DrnHomePage through DrnMenuPageHost "home", and nothing else.
		check( topics[0].Contains( "<DrnMenuPageHost @key=@(\"home\") PageId=\"home\" Navigate=@navigate />" )
			&& !topics[0].Contains( "quickTiles" ) && !topics[0].Contains( "homeTiles[7]" ) && !topics[0].Contains( "class=\"home-stats\"" )
			&& !topics[0].Contains( "Quick actions" ) && !topics[0].Contains( "<div class=\"home-staff\">" )
			&& HomeOrder( topics[0], "else if ( openPage != null )", "<DrnMenuPageHost @key=@openPage PageId=@openPage", "else",
				"<DrnMenuPageHost @key=@(\"home\") PageId=\"home\" Navigate=@navigate />" ),
			"Home renders only the Home page host: no fallback heading, stats, quick grid or staff tile" );
		// The rail entries and All topics are the only HomeAction callers left.
		check( topics[0].Split( "HomeAction(", StringSplitOptions.None ).Length == 3
			&& topics[0].Contains( "@ref=\"homeTiles[route]\"" ) && topics[0].Contains( "@ref=\"homeTiles[9]\"" ),
			"rail and All topics are the only HomeAction callers" );
		check( topics[0].Contains( """class="@(shownColors != null ? "drn-btn primary rail-settings active" : "drn-btn ghost rail-settings")" @ref="colorButton" @onclick=@(() => { if ( homeStamp == controlsRevision ) ToggleColors( homeVisit, shownColors, homeLanguage ); })""" )
			&& topics[0].Contains( """homeFrench ? "Couleurs de l’interface" : englishHome ? "Settings" : "Interface colors" """.TrimEnd() )
			&& topics[0].Contains( "var shownColors = editingColors;" )
			&& topics[0].Contains( "canApply = () => CanApplyColors( homeVisit, shownColors, canApply );" )
			&& topics[0].Contains( "System.Action<bool> finishColors = _ => FinishColors( homeVisit, shownColors, canApply );" )
			&& topics[0].Contains( "@if ( shownColors != null )" )
			&& topics[0].Contains( """<DrnPreferences @key=@shownColors @ref="shownColors.Editor" Embedded=@true CanApply=@canApply Finished=@finishColors Hotbar=@BarPreferencesFor(homeVisit,shownColors) />""" ),
			"the current home visit exposes the localized theme editor independently of navigation" );
		// Inspect declared constraints only. The linked panel doubles do not perform native text layout.
		var styles = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.razor.scss" ) );
		string Rule( string selector, string source = null )
		{
			var pattern = @"(?m)^\s*" + System.Text.RegularExpressions.Regex.Escape( selector ) + @"\s*\{([^{}]*)";
			return System.Text.RegularExpressions.Regex.Match( source ?? styles, pattern ).Groups[1].Value;
		}
		bool Fits( string rules, string property, int viewport )
		{
			var match = System.Text.RegularExpressions.Regex.Match( rules,
				@"(?:^|;)\s*" + property + @"\s*:\s*([0-9.]+)(%|px)\s*;" );
			if ( !match.Success || !double.TryParse( match.Groups[1].Value, System.Globalization.NumberStyles.AllowDecimalPoint,
				System.Globalization.CultureInfo.InvariantCulture, out var value ) ) return false;
			return value > 0 && (match.Groups[2].Value == "%" ? value * viewport / 100 : value) <= viewport;
		}
		var drnSurface = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnSurface.scss" ) );
		check( styles.Contains( "@import \"/Roleplay/Client/Interface/Theme/DrnSurface.scss\";" ) && styles.Contains( "DrnMenuShell {" )
			&& styles.Contains( "@include drn-" ) && styles.Contains( "$drn-" )
			&& drnSurface.Contains( "@mixin drn-button" ) && drnSurface.Contains( "&:focus { @include drn-focus;" ),
			"city guide uses the shared scoped theme and visible keyboard treatment" );
		// ReportDesk is deleted (Scoreboard, after 20edc55); its sheet becomes ReportPanel.scss and no longer has a desk surface.
		foreach ( var (surface, container) in new[] { ("StaffComposer",".desk") } )
		{
			var skin = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, surface + ".razor.scss" ) );
			var bounds = Rule( container, skin );
			var scrollBody = Rule( ".sheet", skin );
			// 3c83d69 (StaffComposer): tokens plus Theme's component sheet, no DrnSurface mixins.
				var themed = skin.Contains( "@import \"/Roleplay/Client/Interface/Theme/DrnTokens.scss\";" )
					&& File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "StaffComposer.Theme.cs" ) )
						.Contains( "StyleSheet.Load( DrnThemedPanel.ComponentSheet );" );
				check( skin.Contains( surface + " {" ) && themed && skin.Contains( "word-break: break-word" )
				&& Fits( bounds, "max-width", 1280 ) && (Fits( bounds, "height", 720 ) || Fits( bounds, "max-height", 720 ))
				&& (surface is "JobPicker"
					? scrollBody.Contains( surface == "JobPicker" ? "min-height: 96px;" : "min-height: 80px;" )
						&& scrollBody.Contains( "flex-basis: 0;" ) && scrollBody.Contains( "flex-shrink: 0;" )
						&& (surface != "JobPicker" || skin.Contains( "min-height: 56px;" ))
					: scrollBody.Contains( "min-height: 0" ))
				&& scrollBody.Contains( "overflow-y: scroll" ),
				surface + " uses scoped DarkRP Next controls, wrapping and a bounded scroll area at 1280x720" );
		}
		var badgeStyle = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "StaffInbox.razor.scss" ) );
		check( Rule( "StaffInbox", badgeStyle ).Contains( "pointer-events: none" )
			&& Rule( ".badge", badgeStyle ).Contains( "pointer-events: none" )
			&& Rule( "label", badgeStyle ).Contains( "word-break: break-word" )
			&& !badgeStyle.Contains( "pointer-events: all" ), "long staff alerts wrap without taking the gameplay pointer" );
		var callbackSource = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.Callbacks.cs" ) );
		// Retired cb41460: HomeJobGuidance (the Jobs status route through the JobPicker phrase) was removed.
		var hudSource = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnPlayerHud.razor.cs" ) );
		var hudMarkup = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnPlayerHud.razor" ) );
		var liveStart = hudSource.IndexOf( "private Readout? ReadLocal()", StringComparison.Ordinal );
		var liveEnd = hudSource.IndexOf( "protected override void OnDisabled()", StringComparison.Ordinal );
		var liveCard = liveStart >= 0 && liveEnd > liveStart ? hudSource[liveStart..liveEnd] : string.Empty;
		check( liveCard.Contains( "if ( !TryLocalPawn( out var player, out var local ) || player.Health == 0 ) return null;" )
			// HUD 2ecd722: on duty for a business the job line is the duty title ("Role · Business"), else the city job.
			&& liveCard.Contains( "var duty = ReadDuty();" ) && liveCard.Contains( "local.DisplayName.Trim(), duty ?? GameManager.LocalJobTitle, (int)player.Health" )
			&& liveCard.Contains( "OnDuty: duty != null" )
			&& hudSource.Contains( "player.Scene == Scene && player.Health >= 0 && player.MaxHealth > 0 && ReferenceEquals( player.Network.Owner, local )" )
			&& hudSource.Contains( "downed = TryLocalPawn( out var pawn, out var owner ) && pawn.Health == 0 ? DeathCard( pawn, owner ) : null;" )
			&& hudSource.Contains( "shown = ReadLocal();" )
			&& hudSource.Contains( "HashCode.Combine( shown, downed, HudScale, DrnTheme.Revision, mountRevision, CurrentViewport() )" )
			&& System.Text.RegularExpressions.Regex.IsMatch( hudSource,
				@"OnDisabled\(\)\s*\{\s*downed = null;\s*shown = null;\s*rendered = null;\s*mountRevision\+\+;\s*base.OnDisabled\(\);" ),
			"the HUD refreshes the local title and retires live, downed and rendered snapshots on disable" );
		check( hudSource.Contains( "internal bool Ready => Width > 0 && Height > 0 && Scale > 0 &&" )
			&& hudSource.Contains( "float.IsFinite( Width ) && float.IsFinite( Height ) && float.IsFinite( Scale );" )
			&& hudSource.Contains( "MeasureViewport( ref viewport );" )
			&& hudSource.Contains( "CurrentViewport() is { Ready: false } ||" )
			&& hudSource.Contains( "!GamePreferences.DrawHud || (GamePreferences.HiddenHud & HudElement.Vitals) != 0 ||" )
			// 454fd59: the hotbar may stay while a held camera hides the vitals card (hotbarOnly checks the
			// inventory mask instead); every vitals-card read in this file keeps the vitals mask.
			&& hudSource.Contains( "(player.HiddenHud & (hotbarOnly ? HudElement.Inventory : HudElement.Vitals)) == 0;" )
			&& hudSource.Contains( "private bool TryLocalPawn( out Player player, out Connection local, bool hotbarOnly = false )" )
			&& System.Text.RegularExpressions.Regex.Matches( hudSource, @"TryLocalPawn\( out var \w+, out var \w+ \)" ).Count >= 3
			&& !System.Text.RegularExpressions.Regex.IsMatch( hudSource, @"TryLocalPawn\([^)]*hotbarOnly\s*:" ) && !hudSource.Contains( "TryLocalPawn( out player, out local, true" ),
			"unusable viewport measurements and either vitals mask prevent a local HUD card" );
		// 0cdc0dd: Home's amounts moved to UI Home's DrnHomePage; it keeps the HUD privacy choices (unknown choices hide both).
		var homePage = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnHomePage.razor" ) ).ReplaceLineEndings( "\n" );
		var homeCode = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnHomePage.razor.cs" ) ).ReplaceLineEndings( "\n" );
		check( homeCode.Contains( "var display = DrnHudChoices.Current?.Display ?? (DrnHudChoices.Option.HideWallet | DrnHudChoices.Option.HideSalary);" )
			&& homeCode.Contains( "(display & DrnHudChoices.Option.HideWallet) != 0, (display & DrnHudChoices.Option.HideSalary) != 0," )
			&& homePage.IndexOf( "if ( !info.MoneyHidden )", StringComparison.Ordinal ) is >= 0 and var moneyGate
			&& moneyGate < homePage.IndexOf( "list.Add( new( \"Cash\"", StringComparison.Ordinal ) && moneyGate < homePage.IndexOf( "list.Add( new( \"Bank\"", StringComparison.Ordinal )
			&& homePage.Contains( "if ( !info.SalaryHidden && info.Gross is { } gross )" ),
			"Home applies the HUD's private display choices before cash, bank and salary, and hides them when the choices are unknown" );
		check( hudMarkup.Contains( "@{ var shown = CurrentCard(); }" ) && hudMarkup.Contains( "@{ RecordTree( shown ); }" )
			&& File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnPlayerHud.Meters.cs" ) ).Contains( "if ( data.Downed ) yield break;" ) /* aa71b4d: armour is a meter */
			&& hudSource.Contains( "if ( pawn.Health == 0 ) return DeathCard( pawn, local );" )
			&& hudSource.Contains( "local.DisplayName.Trim(), null, 0, (int)pawn.MaxHealth, 0, 0, default, compact, true );" )
			&& hudSource.Contains( "if ( value != (shown ?? downed) ) mountRevision++;" )
			&& hudSource.Contains( "rendered = value;" )
			&& hudSource.Contains( "SuppressStock( ref hidden, shown ?? downed );" )
			&& hudSource.Contains( "rendered is { Downed: true } card && ReferenceEquals( card.Pawn, player )" )
			&& hudSource.Contains( "!Eligible( out var player, out var local ) ) return;" ),
			"downed cards omit title, armour and pay and require the rendered local pawn before suppressing stock vitals" );
		check( hudMarkup.Contains( "@if ( shown is { } data )" ) && hudMarkup.Contains( "@key=@data.Pawn" )
			&& hudMarkup.Contains( """<Label class="identity" Tokenize=@false Text=@data.Name />""" )
			&& System.Text.RegularExpressions.Regex.IsMatch( hudMarkup,
				"""@if \( !string.IsNullOrWhiteSpace\( data.JobTitle \) \)\s*\{\s*@if \( data.OnDuty \)\s*\{\s*(?:@\*[^*]*\*@\s*)?<IconPanel class="economy-icon" Text="work" [^>]*/>\s*\}\s*<Label class="job-title" Tokenize=@false Text=@data.JobTitle />\s*\}\s*else\s*\{\s*<div class="divider" """ ),
			"an unavailable HUD title yields the divider on the current pawn card; on duty the title carries the work mark (HUD 2ecd722)" );
		var hudReadAt = liveCard.IndexOf( "ReadEconomy( ref pay );", StringComparison.Ordinal );
		var hudOptionsAt = liveCard.IndexOf( "ApplyOptions( ref pay, ref compact );", StringComparison.Ordinal );
		var hudSnapshotAt = liveCard.IndexOf( "return new Readout( player, local, GameManager.Current, local.Id, local.SteamId.Value,", StringComparison.Ordinal );
		check( hudReadAt >= 0 && hudOptionsAt > hudReadAt && hudSnapshotAt > hudOptionsAt
			&& liveCard.IndexOf( "(int)player.MaxArmour, pay, compact, OnDuty: duty != null );", StringComparison.Ordinal ) > hudSnapshotAt
			&& hudSource.Contains( "public string Balance => Wallet is long amount" )
			&& hudSource.Contains( """French ? $"Solde {amount} $" : DrnFormat.Money( amount )""".TrimEnd() )
			&& hudSource.Contains( "public string Rate => Gross is long amount && Seconds is int seconds && seconds > 0" )
			&& hudSource.Contains( """French ? $"{amount} $ brut / {seconds} s" : $"{DrnFormat.MoneyChange( amount )} every {DrnFormat.Duration( seconds )}" """.TrimEnd() )
			&& DrnFormat.Money( 2500 ) == "$2,500" && DrnFormat.MoneyChange( 150 ) == "+$150" && DrnFormat.Duration( 300 ) == "5 min"
			&& hudMarkup.Contains( """<root class="@(shown?.Compact == true ? "compact" : "")">""" )
			&& hudMarkup.Contains( "var pay = CurrentPay( data );" )
			&& hudMarkup.Contains( "@if ( pay.Balance is { } balance )" )
			&& hudMarkup.Contains( """<Label class="economy" Tokenize=@false Text=@balance />""" )
			// 59ed97a (U3-43) brings the salary back as its own line under the job line, shown only when Rate has a value
			// (ApplyOptions clears Gross and Seconds for Settings · HUD "Show salary" off, so Rate is null then).
			&& System.Text.RegularExpressions.Regex.IsMatch( hudMarkup,
				"""@if \( pay\.Rate is \{ \} rate \)\s*\{\s*(?:@\*[^*]*\*@\s*)?<div class="salary">\s*<IconPanel class="economy-icon" Text="schedule" [^>]*/>\s*<Label class="economy" Tokenize=@false Text=@rate """ )
			&& hudMarkup.IndexOf( "<div class=\"salary\">", StringComparison.Ordinal ) > hudMarkup.IndexOf( "<Label class=\"job-title\"", StringComparison.Ordinal ),
			"HUD binds the current pawn's optional wallet and salary independently as literal text, the salary on its own line under the job" );
		check( homePage.Contains( "if ( info.Cash.HasValue ) list.Add(" ) && homePage.Contains( "if ( info.Bank.HasValue ) list.Add(" )
			&& homePage.Contains( "info.Interval is { } seconds ? $\"Salary · every {DrnFormat.Duration( seconds )}\" : \"Salary\"" )
			&& homePage.Contains( "HashCode.Combine( info.Cash, info.Bank, info.Gross, info.Interval )" ),
			"Home shows unknown amounts as absent (not zero), names the pay interval only when known, and redraws when any amount changes" );
		// Retired cb41460: the JobPicker status button markup pin.
		var profileNameRule = Rule( ".profile-name" );
		check( Rule( ".profile-rail" ).Contains( "width: 20%;" ) && Rule( ".profile-rail" ).Contains( "flex-shrink: 0" )
			&& System.Text.RegularExpressions.Regex.IsMatch( profileNameRule, @"(?:^|;)\s*width:\s*100%;" )
			&& profileNameRule.Contains( "white-space: normal;" ) && profileNameRule.Contains( "word-break: break-all;" )
			&& profileNameRule.Contains( "flex-shrink: 0;" ) && !profileNameRule.Contains( "text-overflow: ellipsis;" )
			&& Rule( ".profile-space" ).Contains( "min-width: 0;" ) && Rule( ".profile-space" ).Contains( "max-height: 100%;" )
			&& Rule( ".profile-space" ).Contains( "overflow-y: scroll;" )
			&& topics[0].Contains( "var profileName = ProfileName( dashboard.Name );" ) && topics[0].Contains( "<Label class=\"profile-name\" Tokenize=@false Text=@profileName />" ),
			"the rail shows the literal profile name (the stats, actions and staff panel left with the fallback Home body, 0cdc0dd)" );
		var frameRules = Rule( ".guide-frame" );
		var bodyRules = Rule( ".guide" );
		check( Fits( frameRules, "max-width", 1280 ) && Fits( frameRules, "max-height", 720 )
			&& bodyRules.Contains( "min-height: 0" ) && bodyRules.Contains( "overflow-y: scroll" )
			&& topics[0].IndexOf( "@ref=\"homeCloseButton\"", StringComparison.Ordinal ) >= 0
			&& topics[0].IndexOf( "@ref=\"homeSheet\"", StringComparison.Ordinal ) >
				topics[0].IndexOf( "@ref=\"homeCloseButton\"", StringComparison.Ordinal ),
			"1280x720 guide bounds leave Close above the shrinkable scrolling home body" );
		// Match each selector on its own line. Keep child rules inside the nested frame.
		const string nestedFrame = ".guide-frame.home-frame";
		const string scopedFrame = "DrnMenuShell .guide-frame.home-frame";
		var homeFrame = Rule( nestedFrame );
		var homeOverlay = Rule( scopedFrame );
		var nestedBlock = System.Text.RegularExpressions.Regex.Match( styles,
			@"(?m)^(?<indent>[ \t]+)\.guide-frame\.home-frame[ \t]*\{(?<body>[\s\S]*?)^\k<indent>\}" );
		var actionLabels = System.Text.RegularExpressions.Regex.Match( nestedBlock.Groups["body"].Value,
			@"\.home-nav > button, \.home-close, \.home-actions > button, \.action-grid > button, \.home-staff > button\s*\{[^{}]*label\s*\{(?<rules>[^{}]*)\}" );
		var homeLabels = actionLabels.Groups["rules"].Value;
		check( nestedBlock.Success && styles.IndexOf( "DrnMenuShell {", StringComparison.Ordinal ) >= 0
			&& styles.IndexOf( "DrnMenuShell {", StringComparison.Ordinal ) < nestedBlock.Index
			&& styles.IndexOf( scopedFrame + " {", StringComparison.Ordinal ) >= nestedBlock.Index + nestedBlock.Length
			&& Fits( homeFrame, "width", 1280 ) && Fits( homeFrame, "max-height", 720 ),
			"nested DrnMenuShell frame retains its base bounds before the scoped override" );

		static decimal FrameSize( string rules, string property, string unit )
		{
			var declarations = rules.Split( ';' ).Select( part => part.Trim() )
				.Where( part => part.StartsWith( property + ":", StringComparison.Ordinal ) ).ToArray();
			if ( declarations.Length != 1 ) return -1m;
			var raw = declarations[0][(property.Length + 1)..].Trim();
			return raw.EndsWith( unit, StringComparison.Ordinal ) && decimal.TryParse( raw[..^unit.Length],
				System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture,
				out var amount ) ? amount : -1m;
		}
		var widthPercent = FrameSize( homeOverlay, "width", "%" );
		var widthCap = FrameSize( homeOverlay, "max-width", "px" );
		var heightPercent = FrameSize( homeOverlay, "height", "%" );
		var heightLimit = FrameSize( homeOverlay, "max-height", "px" );
		check( FrameSize( homeFrame, "width", "%" ) == 94m && FrameSize( homeFrame, "max-width", "px" ) == 1160m,
			"the nested Home frame applies the viewport percentage before its pixel cap" );
		check( widthPercent == 94m && widthCap == 1160m && heightPercent == 90m && heightLimit == 760m,
			"the scoped Home frame retains responsive width and height with both pixel caps" );
		foreach ( var (vw, vh, expectedWidth, expectedHeight) in new[] { (1280, 720, 1160m, 648m), (720, 540, 676.8m, 486m) } )
		{
			var effectiveWidth = System.Math.Min( widthCap, vw * widthPercent / 100m );
			var effectiveHeight = System.Math.Min( vh * heightPercent / 100m, heightLimit );
			check( effectiveWidth == expectedWidth && effectiveHeight == expectedHeight
				&& effectiveWidth <= vw && effectiveHeight <= vh, $"declared home frame bounds at {vw}x{vh}" );
		}
		check( homeLabels.Contains( "white-space: normal" ) && homeLabels.Contains( "pointer-events: none" )
			&& homeFrame.Contains( "flex-direction: row" ) && Rule( ".home-nav" ).Contains( "overflow-y: scroll" )
			&& Rule( ".home-staff" ).Contains( "overflow-y: scroll" ) && Rule( ".home-sections" ).Contains( "min-height: 0" )
			&& Rule( "label" ).Contains( "word-break: break-word" )
			&& System.Text.RegularExpressions.Regex.IsMatch( styles,
				@"\.home-nav > button, \.home-close, \.action-grid > button, \.home-staff > button, \.guide\.home-actions > \.colors-toggle\s*\{(?:[^{}]|\{[^{}]*\})*?&:focus\s*\{[^}]*border-color:\s*currentColor;[^}]*box-shadow:\s*0 0 0 2px currentColor inset;" ),
			"localized rail and action labels wrap without intercepting clicks and both scrolling areas retain keyboard focus styles" );
		// Retired e2f965e: the old topic header (Home, title, close and topic browser) left DrnMenuShell.razor with the topic bodies.
		string[] names = ["Jobs","Courier","Sharing","Inventory","Shop","Property","Voting","Reports","Payments"];
		foreach ( var language in new[] { "en", "fr", "fallback" } )
		{
			var phrases = LocaleChecks.Read( language == "fr" ? "fr" : "en" );
			Game.Language = language == "fallback" ? null : new( phrases );
			var resultsHint = GuideTitle( "home.replies", "For private results, return to gameplay and press F6 or choose “Read replies” when shown." );
			// The dashboard points to the same status control that issues the private request.
			var statusLabel = phrases["drn.jobpicker.status.label"];
			var destinations = Enumerable.Range( 0, 9 ).Select( guide.HomeLabel ).ToArray();
			if ( language != "fallback" )
			{
				check( destinations[0] == phrases["drn.cityguide.menu.jobs"]
					&& statusLabel == (language == "fr" ? "Voir mon métier actuel" : "Check current job"),
					"home Jobs destination and status guidance match the picker catalog " + language );
				foreach ( var key in new[] { "retry", "bulletinOffline", "eventOffline", "venueOffline", "volunteerOffline", "attendanceOffline", "reconnect" } )
				{
					var hint = phrases["drn.notices." + key];
					check( hint.Contains( "DarkRP → " + destinations[6] ) && !hint.Contains( "F4" ) && !hint.Contains( "rp_notices" ),
						"notice recovery points to the actual home tile " + language + " " + key );
				}
				foreach ( var key in new[] { "reconnect", "salaryRetry", "route.start" } )
				{
					var hint = phrases["drn.jobpicker." + key];
					check( hint.Contains( "DarkRP" ) && hint.Contains( destinations[0] ) && !hint.Contains( "F4" ) && !hint.Contains( "rp_menu" ),
						"jobs recovery uses the home tile " + language + " " + key );
				}
				var route = phrases["drn.jobpicker.route.start"];
				var diagnostic = phrases["drn.jobpicker.unavailable"];
				var delivery = phrases["drn.jobpicker.route.deliver"];
				var deliverAt = delivery.IndexOf( phrases["drn.jobpicker.deliver.label"], StringComparison.Ordinal );
				check( delivery.StartsWith( language == "fr" ? "Rejoignez le point de livraison à pied et visez-le de près."
						: "Walk to the drop and aim at it up close.", StringComparison.Ordinal )
					&& !delivery.Contains( "F4" ) && delivery.Contains( destinations[0] )
					&& deliverAt > delivery.IndexOf( destinations[0], StringComparison.Ordinal )
					&& delivery.Contains( language == "fr" ? "Le serveur fixe une durée minimale de trajet" : "The server sets a minimum travel time" )
					&& delivery.IndexOf( phrases["drn.replies.expand"], StringComparison.Ordinal ) > deliverAt,
					"close aim precedes reopening Jobs and Deliver, early arrivals use private replies " + language );
				check( route.StartsWith( language == "fr" ? "À pied en tant que coursier, visez un sol plat et dégagé à 300–900 unités"
						: "As a Courier on foot, aim at clear, level ground 300–900 units away", StringComparison.Ordinal )
					&& route.Contains( language == "fr" ? "pour ouvrir le panneau. Choisissez" : "to open the panel. Choose" )
					&& route.IndexOf( phrases["drn.jobpicker.start.label"], StringComparison.Ordinal ) > route.IndexOf( destinations[0], StringComparison.Ordinal )
					&& diagnostic.Contains( destinations[0] ) && diagnostic.IndexOf( "rp_menu", StringComparison.Ordinal ) > diagnostic.IndexOf( destinations[0], StringComparison.Ordinal ),
					"Courier prerequisites precede Jobs then Start and the diagnostic keeps its command alternative " + language );
			}
			check( resultsHint == (language == "fr"
					? "Pour voir les résultats privés, revenez en jeu et appuyez sur P ou choisissez « Lire les réponses » si le bouton apparaît."
					: "For private results, return to gameplay and press P or choose “Read replies” when shown.")
				&& resultsHint.Contains( phrases["drn.replies.expand"] )
				&& destinations[1] == phrases["drn.cityguide.menu.items"] && destinations.Count( title => title == destinations[1] ) == 1,
				"home explains when to read private results without duplicating Inventory " + language );
			check( GuideTitle( "topic.notices", "Notices" ) == phrases["drn.cityguide.topic.notices"], "Notices guide title " + language );
			// Retired (R-11 step 3, Client UI deletes these members; Docs/QA/CityHelpRetirement.md): the nine ordered topic titles
			// (TopicTitle) and the topic finder (MatchesTopic, SelectVisibleResult, SelectResult) with its hidden and French results.
		}
	}

	private void CheckDashboardTitle( Action<bool,string> check )
	{
		var manager = GameManager.Current;
		var local = Connection.Local;
		var pawn = Player.Local;
		var language = Game.Language;
		var orders = (GameManager.Requests.Count, GameManager.Quotes.Count, GameManager.PaymentReviews.Count);
#if !DRN_REAL_HUD_ECONOMY
		var savedEconomy = GameManager.LocalHudEconomy;
#endif
		const string english = "Courier <East>";
		const string french = "Coursier <Est>";
		try
		{
			var actor = new Player { Owner = local, GameObject = new( true, "Title pawn" ) };
			var id = actor.GameObject.Id;
			Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
			Player.Local = null;
			var initial = GameManager.LocalJobRevision;
			check( HomeStats().JobTitle == null, "the dashboard has no title before a matching host update" );
			manager.DeliverJobTitle( local.Id, id, english, french, changed: false );
			check( HomeStats().JobTitle == null && ReferenceEquals( initial, GameManager.LocalJobRevision ),
				"initial spawn refresh waits for the local pawn without changing the job revision" );
			Player.Local = new Player { Owner = local, GameObject = new( true, "Unrelated pawn" ) };
			check( HomeStats().JobTitle == null, "a different local pawn cannot consume a pending title" );
			Player.Local = actor;
			check( HomeStats().JobTitle == english && ReferenceEquals( initial, GameManager.LocalJobRevision ),
				"the exact delayed pawn receives its literal title without changing the job" );
			Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
			manager.DeliverJobTitle( Guid.NewGuid(), id, "Other", "Autre", changed: true );
			check( HomeStats().JobTitle == french && ReferenceEquals( initial, GameManager.LocalJobRevision ),
				"language change reuses the verified title and ignores a foreign update" );

			var replacement = new Player { Owner = local, GameObject = new( true, "Forced replacement" ) };
			manager.DeliverJobTitle( local.Id, replacement.GameObject.Id, "Courier II", "Coursier II", changed: false );
			check( HomeStats().JobTitle == french && ReferenceEquals( initial, GameManager.LocalJobRevision ),
				"a pending replacement title cannot overwrite the still-current pawn's title" );
#if !DRN_REAL_HUD_ECONOMY
			GameManager.LocalHudEconomy = default;
			check( HomeStats().Economy == (null, null, null), "missing balance and pay are not verified zero" );
			GameManager.LocalHudEconomy = (0, null, null);
			check( HomeStats().Economy == (0L, null, null), "a verified empty wallet does not invent salary" );
			GameManager.LocalHudEconomy = (0, 0, 60);
			check( HomeStats().Economy == (0L, 0L, 60), "zero gross pay remains visible on its verified interval" );
			GameManager.LocalHudEconomy = (0, 125, 45);
			check( HomeStats().Economy == (0L, 125L, 45) && ReferenceEquals( initial, GameManager.LocalJobRevision ),
				"delayed salary reaches the open dashboard without a job change" );
#endif
			actor.GameObject.IsDestroyed = true;
#if !DRN_REAL_HUD_ECONOMY
			check( HomeStats().Economy == (null, null, null), "retired pawn hides even a still-populated owner snapshot" );
			GameManager.LocalHudEconomy = default;
#endif
			check( HomeStats().JobTitle == null, "destroying the old pawn retires its title during forced replacement" );
			Player.Local = replacement;
			check( HomeStats().JobTitle == "Coursier II" && ReferenceEquals( initial, GameManager.LocalJobRevision ),
				"the replacement consumes its own title without invalidating job previews" );

			var next = new Player { Owner = local, GameObject = new( true, "Next title pawn" ) };
			manager.DeliverJobTitle( local.Id, next.GameObject.Id, english, french, changed: false );
			manager.DeliverJobChange( local.Id );
			var changedRevision = GameManager.LocalJobRevision;
			check( !ReferenceEquals( initial, changedRevision ) && HomeStats().JobTitle == null,
				"an untitled job revision retires the previous name" );
			Player.Local = next;
			check( HomeStats().JobTitle == null, "a delayed pawn cannot bind the preceding job revision's pending title" );
			manager.DeliverJobTitle( local.Id, next.GameObject.Id, english, french, changed: true );
			var titledRevision = GameManager.LocalJobRevision;
			check( HomeStats().JobTitle == french && !ReferenceEquals( changedRevision, titledRevision ),
				"a titled job change advances the revision and replaces the cleared name" );
			Player.Local = null;
			check( HomeStats().JobTitle == null, "losing the local pawn removes its title from the dashboard" );
			Player.Local = next;
			check( HomeStats().JobTitle == null, "restoring a pawn does not replay a retired title" );
			manager.DeliverJobTitle( local.Id, id, english, french, changed: false );
			check( HomeStats().JobTitle == null, "a delayed title for the old pawn cannot follow its replacement" );
			manager.DeliverJobTitle( local.Id, next.GameObject.Id, "Medic", "Médecin", changed: false );
			check( HomeStats().JobTitle == "Médecin" && ReferenceEquals( titledRevision, GameManager.LocalJobRevision ) &&
				orders == (GameManager.Requests.Count, GameManager.Quotes.Count, GameManager.PaymentReviews.Count),
				"only the new pawn's title returns and dashboard reads send no requests" );
		}
		finally
		{
#if !DRN_REAL_HUD_ECONOMY
			GameManager.LocalHudEconomy = savedEconomy;
#endif
			manager.DeliverJobChange( local.Id );
			Player.Local = pawn;
			Game.Language = language;
		}
	}

	internal static void CheckFinder( Action<bool,string> check, Action<string[]> tick )
	{
		var scene = Game.ActiveScene = new();
		GameManager.Current = new();
		Connection.Local = new( 702 );
		Connection.All = [Connection.Local];
		InputFocus.Current = InputFocus.Next = null;
		// The previous private-reply fixture consumed its own input frame.
		Input.Suppressed = false;
		var requests = GameManager.Requests.Count;
		Toggle();
		var guide = scene.Guide;
		check( guide.atHome, "the finder starts from the F4 dashboard" );
		guide.CheckDashboardTitle( check );
#if !DRN_REAL_HUD_ECONOMY
		// Retired 2026-12-18 (a80a20d): salary arriving while the Jobs tile's picker is open (the Jobs tile now opens the shell page).
#endif
		var colorVisit = guide.visit;
		guide.homeSheet = new Panel { Parent = guide.Panel };
		// Settings (the colour editor button) lives in the Home rail; focus returns there after Apply.
		guide.homeRail = new Panel { Parent = guide.homeSheet };
		guide.colorButton = new Button { Parent = guide.homeRail };
		DrnPreferences MountEditor()
		{
			var shown = guide.editingColors;
			Func<bool> binding = null;
			binding = () => guide.CanApplyColors( colorVisit, shown, binding );
			return shown.Editor = new DrnPreferences
			{
				Parent = guide.homeSheet, CanApply = binding,
				Finished = _ => guide.FinishColors( colorVisit, shown, binding )
			};
		}

		var originalStore = Game.Cookies;
		var store = Game.Cookies = new PaletteStore();
		try
		{
			guide.ToggleColors( colorVisit, null, Game.Language?.SelectedCode );
			check( guide.atHome && guide.editingColors != null && guide.visit == colorVisit, "interface colors opens in place" );
			var first = MountEditor();
			var queuedHomeControl = new Button { Parent = guide.Panel };
			InputFocus.Next = queuedHomeControl;
			first.Cancel();
			check( guide.editingColors == null && InputFocus.Next == queuedHomeControl && InputFocus.Current != guide.colorButton,
				"closing colors respects a queued focus change" );

			InputFocus.Current = InputFocus.Next = null;
			guide.ToggleColors( colorVisit, null, Game.Language?.SelectedCode );
			var session = guide.editingColors;
			var previous = DrnTheme.Current;
			var revision = DrnTheme.Revision;
			var obsolete = MountEditor();
			obsolete.EditAccent( "#71cAFF" );
			var oldSave = obsolete.CaptureApply();
			var editor = MountEditor();
			var staleHex = editor.CaptureAccentEdit( "#112233" );
			var stalePick = editor.CapturePick( 4, "#FFAD75" );
			var beforePick = editor.CaptureApply();
			editor.CapturePick( 4, "#78C9FF" )();
			var rebuiltHex = new TextEntry { Parent = editor };
			editor.RenderAccent( rebuiltHex );
			staleHex();
			stalePick();
			beforePick();
			check( editor.AccentDraft == "#78C9FF" && InputFocus.Current == rebuiltHex &&
				store.Writes.Count == 0 && session.Editor == editor && DrnTheme.Revision == revision,
				"swatch restores its rebuilt field and retires prior text, pick and Apply callbacks" );
			InputFocus.Clear();
			editor.CapturePick( 4, "#FFAD75" )();
			InputFocus.Next = queuedHomeControl;
			editor.RenderAccent( new TextEntry { Parent = editor } );
			check( InputFocus.Next == queuedHomeControl && InputFocus.Current == null && editor.AccentDraft == "#FFAD75",
				"queued external focus wins over swatch focus recovery" );
			InputFocus.Clear();
			editor.RenderAccent( rebuiltHex );
			check( InputFocus.Current == null, "a consumed swatch focus request cannot replay on a later render" );
			var beforeEdit = editor.CaptureApply();
			editor.EditAccent( "#71cAFF" );
			var save = editor.CaptureApply();
			var reads = store.Reads;
			check( !obsolete.CanApply() && editor.CanApply(), "only the current editor owns the same dashboard session" );
			oldSave();
			obsolete.Finished( true );
			beforeEdit();
			check( guide.editingColors == session && session.Editor == editor && store.Writes.Count == 0 &&
				store.Reads == reads && DrnTheme.Current == previous && DrnTheme.Revision == revision,
				"replaced editor and pre-edit callbacks cannot save or finish the current draft" );
			InputFocus.Next = queuedHomeControl;
			check( !editor.CanApply(), "queued external focus blocks the mounted editor" );
			save();
			check( store.Writes.Count == 0 && store.Saved == null && store.Reads == reads &&
				DrnTheme.Current == previous && DrnTheme.Revision == revision && guide.editingColors == session &&
				InputFocus.Next == queuedHomeControl, "blocked Apply leaves the cookie, draft, revision and queued control intact" );
			InputFocus.Next = null;
			check( editor.CanApply(), "the unchanged draft becomes eligible after the focus transfer clears" );
			save();
			var expected = previous with { Accent = "#71cAFF" };
			check( store.Writes.Single() == string.Join( "|", expected.Values ) && store.Saved == store.Writes.Single() &&
				DrnTheme.Current == expected && DrnTheme.Revision == revision + 1 && guide.editingColors == null &&
				InputFocus.Current == guide.colorButton && guide.visit == colorVisit,
				"retry saves once and returns focus to the same dashboard control" );
			save();
			check( store.Writes.Count == 1 && DrnTheme.Revision == revision + 1 && guide.editingColors == null,
				"the closed editor cannot replay the verified save" );
		}
		finally
		{
			Game.Cookies = originalStore;
			DrnPaletteChecks.Evict();
			InputFocus.Current = InputFocus.Next = null;
			guide.homeSheet = null;
		}
		guide.colorButton = null;
		// a80a20d: rail tiles open shell pages. After theme editing a Help click retires Settings and opens Help.
		guide.Tile( 9 )();
		check( scene.Guide == guide && GameManager.Requests.Count == requests &&
			guide.atHome && guide.ShellPage == "help" && guide.editingColors == null,
			"Help after theme editing opens the Help page and retires the colour editor" );
		// The topic views below are older destinations still reached by bookmarks (not rail topics).
		guide.atHome = false;
		guide.Show( Voting );
		var finder = guide.TopicFinder = new() { Parent = guide.Panel };
		CheckTopicLabels( guide, finder, check );
		// Retired (R-11 step 2, Client UI): the old topic finder (TopicFinder, SubmitFinder, SelectResult, ClearFinder and the F key),
		// topic paging on Voting, and the Shop vendor and nearby-vendor browse form with its page buttons, drafts and retries
		// (Docs/QA/CityHelpRetirement.md). No game entry point reaches them; the rail and the shell pages replace them.
		ToggleTopics();

		var razor = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.razor" ) ) +
			File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "DrnMenuShell.Callbacks.cs" ) );
		// Retired e2f965e: the old Shop body product form (displayed-revision Enter and button) left DrnMenuShell.razor.
		// Retired (R-11 step 3, Client UI): the old Shop product draft round trip (RenderProduct, ProductEdited, CaptureShop).
		// Retired (Client UI, after R-11 step 7): the guarded vendor and nearby-vendor dispatch pins (RequestVendor, BrowseVendor,
		// RequestNearbyVendor, BrowseNearbyVendor); no game entry point reaches them. ShopActions.TryBrowseVendor stays covered in GuideChecks.
	}
}
