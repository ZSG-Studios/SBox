namespace DarkRPNext;

/// <summary>
/// A processing station in the world (a workbench, stove, press). Recipes name the <see cref="Kind"/> they need. Use on it
/// sends <see cref="GameManager.RequestProcessStation"/>; the host checks range and answers with the station's recipes and
/// any running process. The player must stay near the station while a recipe runs.
/// </summary>
[Title( "DarkRP Next Processing Station" ), Category( "DarkRP Next" ), Icon( "precision_manufacturing" )]
public sealed class DrnProcessingStation : Component, Component.IPressable
{
	/// <summary>Station kind recipes refer to (lowercase letters, digits, '_' and '-'), for example "workbench" or "stove".</summary>
	[Property] public string Kind { get; set; } = "workbench";

	/// <summary>The id requests name.</summary>
	public Guid StationId => GameObject.Id;

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		new Component.IPressable.Tooltip( Title( Kind ), "precision_manufacturing", "Use to see what you can make" );

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || !LocalPresser( e ) ) return false;
		return GameManager.RequestProcessStation( Guid.NewGuid(), StationId );
	}

	// "stove" → "Stove", "work_bench" → "Work bench": an English label until stations get names of their own.
	private static string Title( string kind ) =>
		string.IsNullOrEmpty( kind ) ? "Station" : char.ToUpperInvariant( kind[0] ) + kind[1..].Replace( '_', ' ' ).Replace( '-', ' ' );

	// Only the local player's own controller opens the screen; the host repeats every check.
	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
