using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext;

/// <summary>
/// Custody points for thieves.rpdowntown3t (Government's CustodyPointMarker). Detention points stand inside the
/// Downtown Courthouse's nine real barred cells (singlecell001-009, two floors), two prisoners each by Government's rule,
/// each facing its cell door. Release points stand on the brick pavement in front of the courthouse's public steps
/// (the pair028 entrance), well over 128 units from every cell. Surveyed in the editor on 2026-12-18.
/// Host only: one object per marker, children of the launch map's MapInstance object (never on its root), not saved
/// and not networked. The map's own info_player_start spawns are the public fallback exits.
/// </summary>
internal static class DowntownCustody
{
	private const string Prefix = "Downtown custody ";

	/// <summary>The doors of the cells with Detention points: city-locked for good (no one opens them, not even
	/// police), because custody moves players by position and an open door would let them stand in the corridor.</summary>
	internal static readonly HashSet<string> CellDoors = new( StringComparer.Ordinal )
	{
		"downtown.singlecell001", "downtown.singlecell002", "downtown.singlecell003", "downtown.singlecell004",
		"downtown.singlecell005", "downtown.singlecell006", "downtown.singlecell007", "downtown.singlecell008",
		"downtown.singlecell009"
	};

	private static readonly (string Id, CustodyPointPurpose Purpose, Vector3 Feet, float Yaw)[] Points =
	{
		("downtown.cell_1", CustodyPointPurpose.Detention, new Vector3( -1480, -2514, -160 ), 90),
		("downtown.cell_2", CustodyPointPurpose.Detention, new Vector3( -1784, -2514, -160 ), 90),
		("downtown.cell_3", CustodyPointPurpose.Detention, new Vector3( -1222, -2176, 16 ), 180),
		("downtown.cell_4", CustodyPointPurpose.Detention, new Vector3( -1222, -1872, 16 ), 180),
		("downtown.cell_5", CustodyPointPurpose.Detention, new Vector3( -1784, -2514, 16 ), 90),
		("downtown.cell_6", CustodyPointPurpose.Detention, new Vector3( -1480, -2514, 16 ), 90),
		("downtown.cell_7", CustodyPointPurpose.Detention, new Vector3( -1222, -2176, -160 ), 180),
		("downtown.cell_8", CustodyPointPurpose.Detention, new Vector3( -1222, -1872, -160 ), 180),
		("downtown.cell_9", CustodyPointPurpose.Detention, new Vector3( -1222, -1568, -160 ), 180),
		("downtown.release_1", CustodyPointPurpose.Release, new Vector3( -864, -1080, 0 ), 90),
		("downtown.release_2", CustodyPointPurpose.Release, new Vector3( -990, -1080, 0 ), 90),
	};

	/// <summary>Replace this map's custody markers with the surveyed set. Host only; a no-op elsewhere.</summary>
	internal static void Install( MapInstance map )
	{
		if ( !DowntownHost.Active || !Networking.IsHost || map is null || !map.IsValid() ) return;
		var parent = map.GameObject;
		if ( !parent.IsValid() || parent.IsDestroyed ) return;

		foreach ( var child in parent.Children.ToArray() )
			if ( child.Name.StartsWith( Prefix, StringComparison.Ordinal ) ) child.Destroy();

		foreach ( var point in Points )
		{
			var go = new GameObject( parent, false, Prefix + point.Id );
			go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			go.WorldPosition = point.Feet;
			go.WorldRotation = Rotation.FromYaw( point.Yaw );
			var marker = go.AddComponent<CustodyPointMarker>();
			marker.PointId = point.Id;
			marker.Purpose = point.Purpose;
			go.Enabled = true;
		}
	}
}
