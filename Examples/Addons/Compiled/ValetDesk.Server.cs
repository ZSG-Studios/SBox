using System;
using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>
/// Business and Services example for the custom "quayside.valet" type in Docs/Addons/city-services.business.example.json.
/// A valet on duty charges the business's own "park" fee; the city journal moves the money (cash first, then bank),
/// pays the valet's cut and the sales tax, and a retry with the same receipt never charges twice.
/// Uses Business's module API (<c>DarkRPNext.Businesses</c>), reachable from compiled addons on the host only.
/// </summary>
internal static class ValetDesk
{
	internal const string Type = "quayside.valet";

	/// <summary>Charge <paramref name="customer"/> for parking. <paramref name="receipt"/> is the caller's own id for this job.</summary>
	internal static bool TryPark( string businessId, Connection valet, Connection customer, Guid receipt, out string reason )
	{
		if ( !Businesses.LedgerReady || Businesses.TypeOf( businessId )?.Id != Type )
		{
			reason = "Valet parking is not available right now.";
			return false;
		}

		// Addon setting (Docs/Addons/quayside.example.drnsettings): server owners close the stand with
		// "Addons": { "quayside": { "valet_open": false } } in darkrp/settings.json. Missing or wrong type: the default, open.
		if ( Rp.Settings.TryGetAddonBool( "quayside", "valet_open", out var open ) && !open )
		{
			reason = "Valet parking is closed.";
			return false;
		}

		if ( !Businesses.IsOnDuty( valet, businessId ) || !Businesses.Can( valet, businessId, DrnBusinessPermission.Serve ) )
		{
			reason = DrnBusinessText.Reason( DrnBusinessRefusal.NotOnDuty );
			return false;
		}

		var refusal = Businesses.ChargeService( businessId, "park", valet, customer, receipt );
		reason = refusal == DrnBusinessRefusal.None ? null : DrnBusinessText.Reason( refusal );
		return refusal == DrnBusinessRefusal.None;
	}
}

/// <summary>
/// Hooks for the valet type on the dedicated host: a valet holding the city's "event" permit may go on duty away from
/// the stand, and the log notes when no valet is left on duty.
/// </summary>
internal sealed class ValetHooks : GameObjectSystem<ValetHooks>, ISceneStartup
{
	private IDisposable dutyCheck;

	public ValetHooks( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( dutyCheck is not null || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !Scene.IsValid() || Scene.IsEditor || Scene != Game.ActiveScene ) return;

		dutyCheck = Businesses.SetDutyCheck( ValetDesk.Type, ( actor, _ ) => Rp.Government.HasPermit( actor, "event" ) );
		Businesses.StaffingChanged += OnStaffing;
	}

	private static void OnStaffing( string businessId, DrnBusinessStaffing staffing )
	{
		if ( Businesses.TypeOf( businessId )?.Id == ValetDesk.Type && staffing != DrnBusinessStaffing.Staff )
			Log.Info( $"[valet] {businessId} has no valet on duty ({staffing})." );
	}

	public override void Dispose()
	{
		Businesses.StaffingChanged -= OnStaffing;
		dutyCheck?.Dispose();
		dutyCheck = null;
		base.Dispose();
	}
}
