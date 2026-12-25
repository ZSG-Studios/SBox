namespace DarkRPNext.Client;

/// <summary>The player's menu choices beyond the palette. Normal values add no rules, so default layouts never move.</summary>
public sealed record DrnMenuLook( int Opacity, string Corners )
{
	public static readonly DrnMenuLook Normal = new( 100, "normal" );

	/// <summary>The Q menu at its normal size: the whole screen. Sandbox's own frame is 80% wide with a strip above and below.</summary>
	public static string FullScreenRules( string scope ) =>
		$"{scope} SpawnMenu .container {{ max-width: 100%; min-width: 1000px; padding: 0px; }}\n";

	private int Radius => Corners == "square" ? 0 : 14;

	private static string Alpha( string hex, int percent ) =>
		$"rgba({System.Convert.ToInt32( hex.Substring( 1, 2 ), 16 )}, {System.Convert.ToInt32( hex.Substring( 3, 2 ), 16 )}, {System.Convert.ToInt32( hex.Substring( 5, 2 ), 16 )}, {(percent / 100f).ToString( "0.##", System.Globalization.CultureInfo.InvariantCulture )})";

	/// <summary>Sandbox variables these choices change; appended after the palette's values.</summary>
	public string SandboxVariables( DrnTheme.Palette p )
	{
		var css = "";
		if ( Opacity != Normal.Opacity )
			css += $"$ui-menu-body: {Alpha( p.Background, Opacity * 93 / 100 )};\n$ui-catalog-surface: {Alpha( p.Panel, Opacity * 93 / 100 )};\n";
		if ( Corners != Normal.Corners )
			css += $"$ui-menu-radius: {Radius}px;\n$hud-radius: {Radius}px;\n$hud-radius-sm: {Radius / 2}px;\n";
		return css;
	}

	/// <summary>Q menu layout rules under <paramref name="scope"/>.</summary>
	public string SandboxRules( string scope, DrnTheme.Palette p = null )
	{
		var css = "";
		// Our prop list draws its own two plates, which Sandbox's variables do not reach. They meet the screen's
		// edges, so a chosen corner style never rounds them.
		var plates = $"{scope} DrnPropBrowser .side, {scope} DrnPropBrowser .main";
		if ( Corners != Normal.Corners )
			css += $"{plates} {{ border-radius: 0px; }}\n";
		if ( Opacity != Normal.Opacity && p is not null )
			css += $"{plates} {{ background-color: {Alpha( p.Background, Opacity )}; }}\n";
		// The tool half draws its own plates too: one surface behind the pane, with its halves inside it.
		var panes = $"{scope} DrnToolPanel, {scope} DrnUtilityPanel";
		var halves = $"{scope} DrnToolPanel .side, {scope} DrnToolPanel .main, {scope} DrnUtilityPanel .side, {scope} DrnUtilityPanel .main";
		var cleanup = $"{scope} DrnCleanupPanel .main";
		if ( Corners != Normal.Corners )
		{
			css += $"{panes}, {halves}, {cleanup} {{ border-radius: {Radius}px; }}\n";
			css += $"{scope} ToolsMenu > .tabbar {{ border-radius: {Radius}px {Radius}px 0px 0px; }}\n";
			css += $"{scope} ToolsMenu > .tab-body {{ border-radius: 0px 0px {Radius}px {Radius}px; }}\n";
		}
		if ( Opacity != Normal.Opacity && p is not null )
		{
			// Translucent once: a second translucent layer on top would nearly close it again.
			css += $"{panes}, {cleanup} {{ background-color: {Alpha( p.Background, Opacity )}; }}\n";
			css += $"{halves} {{ background-color: transparent; }}\n";
		}
		return css;
	}

	/// <summary>Rules for the M menu, added to DarkRP Next's shared sheet.</summary>
	public string Rules( DrnTheme.Palette p )
	{
		var css = "";
		if ( Opacity != Normal.Opacity )
			css += $"DrnMenuShell .guide-frame.drn-surface {{ background-color: {Alpha( p.Background, Opacity )}; }}\n";
		if ( Corners != Normal.Corners )
			css += $".drn-card, .drn-raised, .drn-btn, .drn-tab {{ border-radius: {Radius}px; }}\n";
		return css;
	}
}
