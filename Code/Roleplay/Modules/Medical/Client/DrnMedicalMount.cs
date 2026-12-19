#if !SERVER
using System;

namespace DarkRPNext.Client;

/// <summary>Opens the treatment screen when the host accepts Use on an NPC doctor (<c>GameManager.MedicalTreatmentOpened</c>). One per client scene.</summary>
internal sealed class DrnMedicalMount : GameObjectSystem
{
	private readonly Action<DrnTreatmentSnapshot> opened;

	public DrnMedicalMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		opened = Opened;
		GameManager.MedicalTreatmentOpened += opened;
		DrnStatusEffects.Register( DrnMedicalStatus.Source, DrnMedicalStatus.Current );
	}

	private void Opened( DrnTreatmentSnapshot snapshot )
	{
		// Only the live scene's system answers; others may linger while a scene retires.
		if ( Scene.IsValid() && !Scene.IsDestroyed && ReferenceEquals( Scene, Game.ActiveScene ) ) DrnTreatmentOverlay.Open( snapshot );
	}

	public override void Dispose()
	{
		// The status provider stays registered: it is static, reads only the pushed state, and a newer scene's mount
		// registers the same one (removing it here could drop the newer scene's).
		if ( opened != null ) GameManager.MedicalTreatmentOpened -= opened;
		base.Dispose();
	}
}
#endif
