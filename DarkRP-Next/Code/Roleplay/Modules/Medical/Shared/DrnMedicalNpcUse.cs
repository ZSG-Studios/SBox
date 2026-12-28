namespace DarkRPNext;

/// <summary>
/// Use on the hospital's NPC doctor. The host adds it to the doctor it spawns (GameManager.Medical.Flow.cs) while no
/// hospital staff are on duty. Pressing only asks the host: the host checks range, life and who serves the hospital,
/// then answers with <c>GameManager.MedicalTreatmentOpened</c> (the treatment screen) or a refusal.
/// </summary>
[Title( "DarkRP Next Doctor Use" ), Category( "DarkRP Next" ), Icon( "medical_services" )]
public sealed class DrnMedicalNpcUse : Component, Component.IPressable
{
	/// <summary>The hospital's name for the look-at prompt.</summary>
	[Sync( SyncFlags.FromHost )] public string Title { get; set; }

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		new Component.IPressable.Tooltip( string.IsNullOrWhiteSpace( Title ) ? "Doctor" : $"Doctor · {Title}", "medical_services",
			"Heal or treat for a fee" );

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => Active && LocalPresser( e );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !Active || !LocalPresser( e ) ) return false;
		GameManager.RequestTreatmentOpen( GameObject.Id );
		return true;
	}

	// Only the local player's own controller opens the screen; the host repeats every check.
	private static bool LocalPresser( Component.IPressable.Event e )
	{
		if ( e.Source is not PlayerController controller || !controller.IsValid() ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Health > 0 && ReferenceEquals( player.Controller, controller );
	}
}
