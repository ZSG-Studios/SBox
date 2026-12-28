#if SERVER
using System;
using System.Linq;
using DarkRPNext;

// Police cars at the station: government.json names the car and the bays, Vehicles' job cars do the rest.
public sealed partial class GameManager
{
	/// <summary>On police cars parked by the city.</summary>
	internal const string PoliceCarTag = "drn_police_car";

	partial void KeepPoliceCars( GovernmentPolicy rules )
	{
		if ( !Businesses.Available ) return;
		var map = StoreMapId();
		var station = Businesses.OfType( rules.PoliceType ).FirstOrDefault();
		SetJobCarBays( "police", !rules.Enabled || rules.PoliceCarPrefab == "" || map is null || station is null
			? Array.Empty<DrnJobCarBay>()
			: rules.PoliceCarBays.Where( bay => bay.MapId == map ).Select( ( bay, i ) => new DrnJobCarBay( $"bay.{i}", station, rules.PoliceCarPrefab,
				new Vector3( bay.X, bay.Y, bay.Z ), bay.Yaw, "drn_police_car", PoliceCarTag, rules.PoliceCarReturnSeconds ) ).ToArray() );
	}
}
#endif
