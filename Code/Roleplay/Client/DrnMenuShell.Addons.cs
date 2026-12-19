#if !SERVER
using System.Collections.Generic;
using System.Linq;
using DarkRPNext.Api;

namespace DarkRPNext.Client;

// Addon rail pages (H2-21, Addons b694d30d): the shell's bridge to Rp.Ui's tab registry. DrnMenuShell.Shell.cs declares the
// partial hooks; DrnMenuAddonPage builds the page body.
public partial class DrnMenuShell
{
	private static int addonRevision = 1;
	private static bool addonsHeard;

	private static void AddonsChanged() => addonRevision++;

	private static void HearAddons()
	{
		if ( addonsHeard ) return;
		addonsHeard = true;
		Rp.Ui.Changed -= AddonsChanged;
		Rp.Ui.Changed += AddonsChanged;
	}

	/// <summary>The registered addon tab whose Key is this rail id, or null.</summary>
	internal static AddonTab AddonTabFor( string id )
	{
		if ( string.IsNullOrEmpty( id ) || !id.Contains( '.' ) ) return null;
		HearAddons();
		return Rp.Ui.Tabs.FirstOrDefault( tab => tab.Key == id );
	}

	static partial void AddonKnown( string id, ref bool shown ) => shown = AddonTabFor( id ) != null;

	static partial void AddonEntries( ref IEnumerable<(string Key, string Title, string Icon)> tabs )
	{
		HearAddons();
		tabs = Rp.Ui.Tabs.Select( tab => (tab.Key, tab.Title, tab.Icon) ).ToArray();
	}

	static partial void AddonStamp( ref int revision )
	{
		HearAddons();
		revision = addonRevision;
	}

	// Editor dev session only, for Screen Check: rp_dev_addon_tab on registers a working sample tab and one whose factory
	// throws (the page's error state with Retry); off removes both. Same "devsample" pack as rp_dev_hud_addon.
	// DrnDevSession.Active is false on servers and outside the editor.
	private static readonly List<System.IDisposable> devTabs = new();

	[Sandbox.ConCmd( "rp_dev_addon_tab", Help = "Editor dev session: on adds a sample addon page and a failing one to the M-menu rail; off removes them." )]
	public static void DevAddonTabs( string state )
	{
		if ( !DrnDevSession.Active ) return;
		foreach ( var registration in devTabs ) registration?.Dispose();
		devTabs.Clear();
		if ( state is not ("on" or "1") ) { Log.Info( "Dev addon tabs: off." ); return; }
		Register( "tab", "Sample addon", "extension", DevSampleTab );
		Register( "broken", "Broken addon", "error", () => throw new System.InvalidOperationException( "dev sample: this factory always fails" ) );
		Log.Info( "Dev addon tabs: on." );

		static void Register( string id, string title, string icon, System.Func<Sandbox.UI.Panel> create )
		{
			if ( Rp.Ui.TryRegisterTab( "devsample", id, title, icon, create, out var registration, out var error ) )
				devTabs.Add( registration );
			else Log.Warning( $"Dev addon tab {id}: {error}" );
		}
	}

	private static Sandbox.UI.Panel DevSampleTab()
	{
		var body = new Sandbox.UI.Panel();
		body.AddClass( "addon-sample" );
		body.AddChild( new Sandbox.UI.Label( "This page comes from an addon." ) );
		body.AddChild( new Sandbox.UI.Label( "Addons add pages with Rp.Ui.TryRegisterTab; the menu supplies the frame and title." ) );
		return body;
	}
}
#endif
