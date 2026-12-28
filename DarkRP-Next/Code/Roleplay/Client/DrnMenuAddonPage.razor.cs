using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Builds the addon's panel once per opening (and again on Retry), through AddonUiRegistry.TryCreate so a factory never
// throws into the shell. The shell sends Home when the tab is removed while open (DrnMenuShell.RouteRailTopic).
public partial class DrnMenuAddonPage
{
	/// <summary>The addon tab's Key ("pack.id"), which is also its rail id.</summary>
	public string TabKey { get; set; }

	private string title = "";
	private DrnPage.Status state = DrnPage.Status.Loading;
	private Panel slot;
	private Panel body;
	private string built;

	public override void Tick()
	{
		base.Tick();
		if ( built != TabKey ) Build();
		if ( body.IsValid() && slot.IsValid() && !ReferenceEquals( body.Parent, slot ) ) slot.AddChild( body );
	}

	private void Retry() => Build();

	public override void OnDeleted()
	{
		base.OnDeleted();
		if ( body.IsValid() ) body.Delete( true );
		body = null;
	}

#if SERVER
	private void Build() => built = TabKey;
#else
	private void Build()
	{
		built = TabKey;
		if ( body.IsValid() ) body.Delete( true );
		body = null;
		var tab = DrnMenuShell.AddonTabFor( TabKey );
		title = tab?.Title ?? "";
		body = tab == null ? null : DarkRPNext.Api.AddonUiRegistry.TryCreate( tab.Key, tab.Create );
		state = body.IsValid() ? DrnPage.Status.Ready : DrnPage.Status.Error;
		StateHasChanged();
	}
#endif

	protected override int BuildHash() => HashCode.Combine( title, state );
}
