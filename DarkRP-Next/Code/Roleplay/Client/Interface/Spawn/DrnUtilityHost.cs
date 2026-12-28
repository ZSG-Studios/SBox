using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>One of DarkRP Next's own utility pages, created when shown.</summary>
public sealed class DrnUtilityHost : Panel
{
	[Parameter] public TypeDescription Page { get; set; }

	private TypeDescription built;

	protected override void OnParametersSet()
	{
		base.OnParametersSet();
		if ( Page == built ) return;
		built = Page;
		DeleteChildren( true );
		if ( Page?.Create<UtilityPage>() is { } page ) AddChild( page );
	}
}
