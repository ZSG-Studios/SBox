using DarkRPNext;
using System;
using System.Linq;

public sealed partial class GameManager
{
    [Rpc.Host]
    internal void LayoutRequest(Guid request, long expected, string operation, int a, int b, string id)
    {
#if SERVER
        HandleLayout(Rpc.Caller, request, expected, operation, a, b, id);
#else
        DevLayout(Rpc.Caller, request, expected, operation, a, b, id);
#endif
    }

#if !SERVER
    /// <summary>
    /// Request, layout revision and one character per slot (30) for the layout in the same reply:
    /// '.' empty, '+' available, 'e' equipped gear, '-' not held now, 'r' restricted, '?' unknown definition.
    /// Raised after DrnLoadout has accepted the reply. Empty when the reply carried no layout.
    /// </summary>
    public static event Action<Guid, long, string> LayoutAvailabilityReply;
#endif

    [Rpc.Broadcast(NetFlags.HostOnly)]
    private void ReceiveLayout(Guid recipient, Guid request, long revision, string payload, string result, string items, int offset, int count, string tools,string stock,string availability)
    {
#if !SERVER
        if(HasLocalRecipient(recipient) && ReferenceEquals(Current,this))
        {
            var projection=ValidAvailability(availability) ? availability : "";
            DarkRPNext.Client.DrnLoadout.Receive(this,request,revision,payload,result,items,offset,count,tools,stock,projection);
            LayoutAvailabilityReply?.Invoke(request,revision,projection);
        }
#endif
    }

    private static bool ValidAvailability(string availability)=>
        availability is { Length: DrnLayout.Size } && availability.All(c=>c is '.' or '+' or 'e' or '-' or 'r' or '?');

    // Host push when a job change opened or closed building tools for this player.
    [Rpc.Broadcast(NetFlags.HostOnly)]
    private void ReceiveLayoutTools(Guid recipient, string tools)
    {
#if !SERVER
        if(HasLocalRecipient(recipient) && ReferenceEquals(Current,this))DarkRPNext.Client.DrnLoadout.PushTools(this,tools);
#endif
    }

    // Host push after spawn, death, job or inventory change. Raised with request Guid.Empty.
    // The revision names the saved layout the projection describes; ignore it if it differs from yours.
    [Rpc.Broadcast(NetFlags.HostOnly)]
    private void ReceiveLayoutAvailability(Guid recipient, long revision, string availability)
    {
#if !SERVER
        if(HasLocalRecipient(recipient) && ReferenceEquals(Current,this) && revision>=0 && ValidAvailability(availability))
        {
            DarkRPNext.Client.DrnLoadout.PushAvailability(this,revision,availability);
            LayoutAvailabilityReply?.Invoke(Guid.Empty,revision,availability);
        }
#endif
    }
}

namespace DarkRPNext
{
    internal static class DrnShortcuts
    {
        internal static string Weapon(BaseCombatWeapon item)
        {
            if(!item.IsValid() || item.GameObject.IsDestroyed) return "";
            var path=item.GameObject.PrefabInstanceSource;
            if(string.IsNullOrWhiteSpace(path)) return "";
            var key="w:"+path;
            return DrnLayout.ReferenceValid(key) ? key : "";
        }

        internal static BaseCombatWeapon Owned(PlayerInventory bag,string key)
        {
            if(!bag.IsValid() || !key.StartsWith("w:",StringComparison.Ordinal))return null;
            BaseCombatWeapon found=null;
            foreach(var item in bag.Weapons)
            {
                if(Weapon(item)!=key || !ReferenceEquals(item.Inventory,bag))continue;
                if(found!=null)return null;
                found=item;
            }
            return found;
        }
        internal static string Tool(string key)
        {
            if(!key.StartsWith("t:",StringComparison.Ordinal) || !DrnToolPolicy.Allows(key[2..]))return null;
            var mode=Game.TypeLibrary.GetTypes<ToolMode>().FirstOrDefault(x=>x.TargetType.Name==key[2..]);
            return mode!=null && Game.TypeLibrary.GetType<ToolMode>(mode.ClassName)?.TargetType==mode.TargetType ? mode.ClassName : null;
        }
    }
}
