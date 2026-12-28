namespace Sandbox
{
    public partial class Component
    {
        internal T GetComponent<T>() => GameObject.Components.GetAll<T>().FirstOrDefault();
        public interface IPressable
        {
            record struct Event(Component Source, int Ray = 0);
            record struct Tooltip(string Title, string Icon, string Description);
            Tooltip? GetTooltip(Event e) => null;
            bool CanPress(Event e) => false;
            bool Press(Event e) => false;
        }
    }
    internal sealed class OtherPressable : Component, Component.IPressable { }
    public partial class GameObject
    {
        internal ComponentList Components { get; } = new();
    }
    internal sealed class ComponentList : List<Component>
    {
        internal IEnumerable<T> GetAll<T>() => this.OfType<T>();
        internal IEnumerable<Component> GetAll() => this;
    }
}

namespace Sandbox.Mapping
{
    internal sealed class Door : Component, Component.IPressable
    {
        internal enum DoorState { Closed, Closing, Open }
        internal DoorState State { get; set; }
        internal string OpenTooltipTitle => "Open";
        internal string CloseTooltipTitle => "Close";
        internal string OpenTooltipIcon => "open";
        internal string CloseTooltipIcon => "close";
        internal string OpenTooltipDescription => "Enter";
        internal string CloseTooltipDescription => "Leave";
        internal bool IsProxy { get; set; }
        internal bool IsUsable { get; set; }
        internal int LockWrites { get; private set; }
        internal bool IsLocked
        {
            get;
            set { LockWrites++; field = value; }
        }
        internal Door LinkedDoor { get; set; }
        internal List<Actor> Toggles { get; } = new();
        internal void Toggle(Actor source) => Toggles.Add(source);
    }
}

sealed partial class Actor
{
    internal bool Active { get; set; } = true;
    internal Actor Network => this;
    internal Connection Owner { get; set; }
}

public sealed partial class GameManager
{
    private void ExerciseDoorInteraction(PropertyTitleLookup lookup, GameObject target, GameObject sibling,
        Connection peer, Func<bool,bool> grant)
    {
        var marker = Scene.GetAllComponents<PropertyDoorMarker>().Single(m => m.GameObject == target);
        var door = new Sandbox.Mapping.Door { GameObject = target };
        var adapter = new PropertyDoorInteraction { GameObject = target };
        var linked = new Sandbox.Mapping.Door { GameObject = sibling };
        var parts = target.Components;
        parts.AddRange([door,adapter]);
        var oldCaller = Rpc.Caller;
        var writes = LocalStore.Writes.Count;
        actor.Owner = owner;
        additionalPlayers.Add(peer,new Actor { Owner = peer });
        Scene.Trace.GameObject = target;
        Scene.Trace.HitPosition = new(110);
        Component.IPressable pressable = adapter;
        var input = new Component.IPressable.Event(adapter);
        void Press(Connection caller, bool authored, bool allowed, string label)
        {
            Rpc.Caller = caller;
            var count = door.Toggles.Count;
            var rows = FileSystem.Data.Rows.Count;
            Check(pressable.CanPress(input) == authored && pressable.GetTooltip(input).HasValue == authored
                && pressable.Press(input) == authored, "door interaction surface " + label);
            if (!authored) TryUsePropertyDoor(caller,adapter);
            Check(door.Toggles.Count == count + (allowed ? 1 : 0) && linked.Toggles.Count == 0
                && (!allowed || door.Toggles.Last() == FindLivePlayer(caller))
                && FileSystem.Data.Rows.Count == rows && LocalStore.Writes.Count == writes,
                "door toggle and persistence " + label);
        }
        void Request(Connection caller, bool desired, bool change, string label)
        {
            var prior = door.IsLocked;
            var assignments = door.LockWrites;
            var rows = FileSystem.Data.Rows.Count;
            var uses = door.Toggles.Count;
            Rpc.Caller = caller;
            adapter.RequestLockState(desired);
            Check(door.IsLocked == (change ? desired : prior) && door.LockWrites == assignments + (change ? 1 : 0)
                && door.Toggles.Count == uses && linked.Toggles.Count == 0 && linked.LockWrites == 0
                && FileSystem.Data.Rows.Count == rows && LocalStore.Writes.Count == writes, "door lock " + label);
        }
        bool LockGrant(bool allow) => lookup.Lookup(target,out var observed) == PropertyLookupStatus.Found
            && lookup.SetCoOwner(owner,target,observed,peer.SteamId.Value,PropertyAction.Lock,allow);
        Press(owner,false,false,"missing marker");
        parts.Add(marker);
        door.IsUsable = true;
        Press(owner,false,false,"native press enabled");
        door.IsUsable = false;
        door.IsLocked = true;
        Press(owner,false,false,"locked");
        door.IsLocked = false;
        door.LinkedDoor = linked;
        Press(owner,false,false,"linked");
        Request(owner,true,false,"linked door refused");
        door.LinkedDoor = null;
        var extra = new PropertyDoorInteraction { GameObject = target };
        parts.Add(extra);
        Press(owner,false,false,"ambiguous adapter");
        parts.Remove(extra);
        var other = new OtherPressable { GameObject = target };
        parts.Add(other);
        Press(owner,false,false,"third pressable");
        parts.Remove(other);
        Scene.Trace.GameObject = sibling;
        Press(owner,true,false,"sibling in same group");
        Scene.Trace.GameObject = target;
        Scene.Trace.HitPosition = new(111);
        Press(owner,true,false,"beyond reach");
        Scene.Trace.HitPosition = new(110);
        Press(owner,true,true,"owner at exact reach");
        ExerciseDoorInput(adapter,door);
        foreach (var step in new[] { 1, 2 })
        {
            foreach (var locking in new[] { false, true })
            {
                int seen = 0;
                var replacementController = new Actor();
                Scene.Trace.OnHit = () =>
                {
                    if (++seen == step) actor.Controller = replacementController;
                };
                if (locking) Request(owner,true,false,"controller changed during trace " + step);
                else Press(owner,true,false,"controller changed during trace " + step);
                Scene.Trace.OnHit = null;
                Check(seen == step && actor.Controller == replacementController,
                    "controller replacement aborts at exact trace " + step);
                if (locking)
                {
                    Request(owner,true,true,"fresh replacement controller locks");
                    Request(owner,false,true,"fresh replacement controller unlocks");
                }
                else Press(owner,true,true,"fresh replacement controller uses");
            }
        }
        actor.Controller = null;
        Press(peer,true,false,"no grant");
        Check(grant(true),"door use grant");
        Press(peer,true,true,"current delegate");
        Request(peer,true,false,"use-only grant cannot lock");
        var traces = 0;
        Scene.Trace.OnHit = () =>
        {
            if (++traces == 2) door.IsLocked = true;
        };
        Press(peer,true,false,"locked on second trace");
        Scene.Trace.OnHit = null;
        Check(traces == 2 && door.IsLocked,"door use checks current native lock");
        door.IsLocked = false;
        var toggles = door.Toggles.Count;
        var beforeRevoke = FileSystem.Data.Rows.Count;
        traces = 0;
        Scene.Trace.OnHit = () =>
        {
            if (++traces == 2) Check(grant(false),"door use revoked during second trace");
        };
        Rpc.Caller = peer;
        Check(pressable.Press(input) && traces == 2 && door.Toggles.Count == toggles
            && FileSystem.Data.Rows.Count == beforeRevoke + 1 && LocalStore.Writes.Count == writes,
            "late revocation alone persists and prevents door toggle");
        Scene.Trace.OnHit = null;
        Press(peer,true,false,"revoked delegate");
        Check(LockGrant(true),"independent lock grant");
        Press(peer,true,false,"lock-only grant cannot use");
        door.State = Sandbox.Mapping.Door.DoorState.Open;
        Request(peer,true,false,"open state refused");
        door.State = Sandbox.Mapping.Door.DoorState.Closing;
        Request(peer,true,false,"closing state refused");
        door.State = Sandbox.Mapping.Door.DoorState.Closed;
        door.IsProxy = true;
        Request(owner,true,false,"proxy refused"); Press(owner,true,false,"proxy use");
        door.IsProxy = false;
        Request(peer,true,true,"lock-only delegate");
        Request(peer,true,false,"repeated lock is inert");
        Press(owner,false,false,"locked against owner use");
        Request(peer,false,true,"unlock while native use disabled");
        Request(peer,false,false,"repeated unlock is inert");
        Request(peer,true,true,"lock before revoke");
        var lockWrites = door.LockWrites;
        var beforeWithdrawal = FileSystem.Data.Rows.Count;
        traces = 0;
        Scene.Trace.OnHit = () =>
        {
            if (++traces == 2) Check(LockGrant(false),"withdraw lock grant on second trace");
        };
        Rpc.Caller = peer;
        adapter.RequestLockState(false);
        Scene.Trace.OnHit = null;
        Check(traces == 2 && door.IsLocked && door.LockWrites == lockWrites
            && FileSystem.Data.Rows.Count == beforeWithdrawal + 1 && LocalStore.Writes.Count == writes,
            "late lock revocation prevents unlock and persists only the grant change");
        Request(peer,false,false,"revoked delegate cannot unlock");
        Request(owner,false,true,"owner unlock after grant withdrawal");
        var substitute = new GameObject(Scene);
        var sameKey = new PropertyDoorMarker { GameObject = substitute, DoorKey = marker.DoorKey };
        var otherDoor = new Sandbox.Mapping.Door { GameObject = substitute };
        var otherAdapter = new PropertyDoorInteraction { GameObject = substitute };
        substitute.Components.AddRange([sameKey,otherDoor,otherAdapter]);
        var host = new Connection { IsHost = true };
        traces = 0;
        Scene.Trace.OnHit = () =>
        {
            if (++traces != 2) return;
            Scene.Components.Remove(marker);
            Scene.Components.Add(sameKey);
            PropertyBindings.RefreshCommand(host);
            Scene.Trace.GameObject = substitute;
        };
        Request(owner,true,false,"same-key target replacement during second trace");
        Scene.Trace.OnHit = null;
        Check(traces == 2 && Rp.Property.CanLock(owner,substitute) && !Rp.Property.CanLock(owner,target)
            && otherDoor.LockWrites == 0 && otherDoor.Toggles.Count == 0,"same-key successor receives no redirected request");
        Rpc.Caller = owner;
        otherAdapter.RequestLockState(true);
        Check(otherDoor.IsLocked && otherDoor.LockWrites == 1,"same-key successor accepts fresh explicit request");
        Scene.Components.Remove(sameKey);
        Scene.Components.Add(marker);
        Scene.Trace.GameObject = target;
        PropertyBindings.RefreshCommand(host);
        Check(lookup.Lookup(target,out var current) == PropertyLookupStatus.Found
            && lookup.RecoveryJournal.Transfer(current.Title,owner.Id,peer.SteamId.Value),
            "transfer authored door to second player");
        Press(owner,true,false,"prior owner");
        Press(peer,true,true,"new owner");
        Check(lookup.TryRecover(),"replay transferred authored door");
        Press(owner,true,false,"prior owner after title replay");
        Press(peer,true,true,"current owner after title replay");
        peer.IsActive = false;
        Press(peer,true,false,"inactive owner in roster");
        peer.IsActive = true;
        Connection.All.Remove(peer);
        var replacement = new Connection { Id = peer.Id, SteamId = peer.SteamId };
        Connection.All.Add(replacement);
        Press(peer,true,false,"stale owner after same-ID replacement");
        Connection.All.Remove(replacement);
        Connection.All.Add(peer);
        additionalPlayers.Remove(peer);
        actor.Owner = null;
        Rpc.Caller = oldCaller;
        parts.Clear();
    }
}
