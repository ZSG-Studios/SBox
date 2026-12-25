using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The engine's own control for a setting type DarkRP Next has no component for, or an add-on tool's own sheet.
/// Sandbox's controls follow our palette through DrnSandboxTheme.
/// </summary>
public sealed class DrnToolControlHost : Panel
{
	[Parameter] public SerializedProperty Property { get; set; }
	[Parameter] public ToolMode Custom { get; set; }

	private object built;

	protected override void OnParametersSet()
	{
		base.OnParametersSet();
		var next = (object)Property ?? Custom;
		if ( ReferenceEquals( next, built ) ) return;
		built = next;
		DeleteChildren( true );
		if ( Custom is ICustomSettingsSheet sheet ) sheet.BuildSettingsSheet( this );
		else if ( Property is not null && BaseControl.CreateFor( Property ) is { } control ) AddChild( control );
	}
}
