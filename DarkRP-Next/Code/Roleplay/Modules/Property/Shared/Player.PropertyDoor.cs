#if !SERVER
using DarkRPNext;

/// <summary>
/// Client aim and press recovery for <see cref="PropertyDoorInteraction"/>, on upstream's partial
/// <see cref="Player"/>, so Sandbox's Player.cs stays unedited. The interaction's own tooltip and
/// CanPress call <see cref="HasPropertyDoorAim"/>, so no hint filter is needed in Player.
/// </summary>
public sealed partial class Player
{
	// The controller's hover scan includes wider sphere sweeps and does not expose the hit.
	// Mirror the host's exact eye ray for this opt-in interaction only.
	internal bool HasPropertyDoorAim( PropertyDoorInteraction interaction )
	{
		var controller = Controller;
		bool Current() => ReferenceEquals( FindLocalPlayer(), this ) && IsLocalPlayer &&
			controller.IsValid() && controller.Active && ReferenceEquals( Controller, controller ) &&
			Scene == Game.ActiveScene && interaction.IsValid() && interaction.Active && interaction.Scene == Scene;

		if ( !Current() ) return false;
		var target = interaction.GameObject;
		var eye = EyeTransform;
		var origin = eye.Position;
		if ( !(origin.Distance( WorldPosition ) <= 100) ) return false;
		var hit = Scene.Trace.Ray( origin, origin + eye.Forward * 110 )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		return hit.Hit && !hit.StartedSolid && ReferenceEquals( hit.GameObject, target )
			&& origin.Distance( hit.HitPosition ) <= 110 && Current() && ReferenceEquals( interaction.GameObject, target );
	}

	void PlayerController.IEvents.FailPressing()
	{
		// Hover checks each CanPress, but StartPressing retries only the first pressable.
		// Recover only when the native door masked its hovered property interaction.
		var controller = Controller;
		if ( !controller.IsValid() || controller.Hovered is not PropertyDoorInteraction interaction ||
			!interaction.IsValid() || interaction.GetComponent<IPressable>() is not Sandbox.Mapping.Door { IsUsable: false } )
			return;

		bool FreshUse() => ReferenceEquals( FindLocalPlayer(), this ) && IsLocalPlayer && !IsSeated &&
			controller.IsValid() && ReferenceEquals( Controller, controller ) && controller.EnablePressing &&
			ReferenceEquals( controller.Hovered, interaction ) && Input.Pressed( controller.UseButton );

		if ( !FreshUse() ) return;
		IPressable pressable = interaction;
		var use = new IPressable.Event { Source = controller, Ray = controller.EyeTransform.ForwardRay };
		if ( pressable.CanPress( use ) && HasPropertyDoorAim( interaction ) && FreshUse() )
			pressable.Press( use );
	}
}
#endif
