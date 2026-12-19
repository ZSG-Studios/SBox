using System.Collections.Generic;
using Sandbox;

// Property's side of a Downtown building door (811a6e0), as stand-ins: the real DrnPropertyDoors and PropertyDoorMarker
// need the property catalog and editor attributes. Rights and holds are set per check; calls are counted.
namespace DarkRPNext
{
    internal static class DrnDevSession { public static bool Active => false; }

    internal sealed class PropertyDoorMarker : Component
    {
        public string DoorKey { get; set; } = string.Empty;
    }

    internal static class DrnPropertyDoors
    {
        internal static int Refreshes;
        internal static bool Bound, CanUse, CanLock, Held;
        internal static readonly List<(string MapId, string GroupId)> HeldAsks = new();
        internal static void RequestRefresh( Scene scene ) => Refreshes++;
        internal static bool TryGetDoorRights( Scene scene, Connection caller, GameObject doorObject, out bool canUse, out bool canLock )
        {
            canUse = Bound && CanUse;
            canLock = Bound && CanLock;
            return Bound;
        }
        internal static bool IsHeld( Scene scene, string mapId, string groupId )
        {
            HeldAsks.Add( (mapId, groupId) );
            return Held;
        }
        internal static bool TryGetOwner( Scene scene, string mapId, string groupId, out long owner )
        {
            HeldAsks.Add( (mapId, groupId) );
            owner = Held ? 7 : 0;
            return Bound;
        }
        internal static void Reset()
        {
            Refreshes = 0;
            Bound = CanUse = CanLock = Held = false;
            HeldAsks.Clear();
        }
    }
}
