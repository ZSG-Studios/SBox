global using PlayerController = Actor;

// The existing Civic actor doubles as the controller. Preserve exact reference identity.
public sealed partial class Actor
{
    internal GameObject SeatedRoot { get; set; }
}

static class Global
{
    internal interface IConnectionEvents { void OnPlayerLeft(PlayerData data); }
}
public sealed partial class PlayerData
{
    internal Actor Network { get; init; }
}

// Minimal vehicle and ledger boundaries. Civic supplies the real catalog, caller and placement logic.
namespace Sandbox.Npcs { sealed class BaseNpc : Component; }
namespace Sandbox
{
    public partial class Component
    {
        internal bool Enabled { get; set; } = true;
    }
    public partial class GameObject
    {
        internal Guid Id { get; init; } = Guid.NewGuid();
        internal GameObject Root => Parent?.Root ?? this;
        internal Action<bool> OnEnabledChange;
        internal bool Enabled
        {
            get => Active;
            set
            {
                if (Active == value) return;
                Active = value;
                var callback = OnEnabledChange;
                OnEnabledChange = null;
                callback?.Invoke(value);
            }
        }
        internal bool IsProxy { get; set; }
        // A parked root remains networked while its components are inactive.
        internal sealed class NetworkState { internal bool Active => true; internal Connection Owner => null; }
        internal NetworkState Network { get; } = new();
        internal Vector3 WorldPosition => WorldTransform.Position;
        internal Rotation WorldRotation => WorldTransform.Rotation;
        internal IEnumerable<GameObject> GetAllObjects(bool _) => [this];
        internal T GetComponent<T>(bool _) where T : Component => Scene.GetAllComponents<T>().SingleOrDefault(c => c.GameObject == this);
        internal IEnumerable<T> GetComponentsInChildren<T>(bool _) where T : class =>
            this is global::Scene world ? world.GetAllComponents<T>() :
                Scene.GetAllComponents<T>().Where(c => c is Component part && part.GameObject.Root == this
                    || c is Actor pawn && pawn.SeatedRoot == this);
        internal Vector3 BoundsSize = new(100,60,50);
        internal BBox GetBounds() => new(WorldPosition,BoundsSize);
    }
    sealed class SkinnedModelRenderer : Component { internal Model Model { get; init; } }
    public class BaseChair : Component
    {
        internal bool IsOccupied { get; set; }
        public virtual bool CanEnter(PlayerController player) => !IsOccupied;
    }
    sealed class Ownable : Component;
    sealed class Joint : Component;
    class Collider : Component { internal Joint[] Joints => []; }
    sealed class Rigidbody : Collider
    {
        internal Vector3 Velocity { get; set; }
        internal Vector3 AngularVelocity { get; set; }
    }
    sealed class FourWheelVehicle : Component
    {
        internal new bool Active => GameObject.Enabled;
        internal BaseChair Seat { get; set; }
    }
}
namespace DarkRPNext
{
    internal sealed partial class GarageBindings
    {
        internal Func<bool> SeedOperatorPages(List<GameObject> sorted,long account,long foreign,string model,string path)
        {
            for (var i = 0; i < sorted.Count; i++)
            {
                if (i < 27 && i % 3 == 2) continue;
                var root = sorted[i];
                var car = authored[root.Id];
                var holder = i < 27 && i % 3 == 1 ? account : foreign;
                assigned.Add(car,new(holder,model,path,[root],null,root.Id,car.Seat,root));
            }
            var before = assigned.ToArray();
            var changed = manualChange;
            return () => manualChange == changed && assigned.Count == before.Length
                && before.All(pair => ReferenceEquals(pair.Value,assigned.GetValueOrDefault(pair.Key)));
        }
        internal static Guid CommittedReturn(Guid root,Connection guest)
        {
            var pass = Get(Game.ActiveScene).assigned.Values.Single(entry => entry.RootId == root).PeekGuestAt(Time.NowDouble);
            return pass != null && ReferenceEquals(pass.Guest,guest) ? pass.ReturnReference : Guid.Empty;
        }
        internal (Func<bool> Current,Action Restore) LockPageRoots(params GameObject[] roots)
        {
            var entries = roots.Select(root => assigned[authored[root.Id]]).ToArray();
            var saved = entries.Select(entry => entry.Lock).ToArray();
            foreach (var entry in entries)
            {
                var pass = entry.Guest;
                entry.Lock = new(pass.Owner,pass.OwnerSession);
            }
            var pinned = entries.Select(entry => entry.Lock).ToArray();
            return (() => entries.Select((entry,i) => ReferenceEquals(entry.Lock,pinned[i])).All(same => same),
                () => { for (var i = 0; i < entries.Length; i++) entries[i].Lock = saved[i]; });
        }
        internal Action TimePagePass(GameObject root,double end)
        {
            var entry = assigned[authored[root.Id]];
            var original = entry.Guest;
            entry.Guest = original with { Window = (Time.NowDouble,end) };
            return () => entry.Guest = original;
        }
        internal void SeedPagePass(GameObject root,Connection issuer,Connection guest,bool locked)
        {
            var entry = assigned[authored[root.Id]];
            var manager = GameManager.Current;
            var admission = manager.GarageSession(issuer) ?? throw new Exception("shared page issuer");
            var borrower = manager.GarageSession(guest) ?? throw new Exception("shared page borrower");
            entry.Guest = new(issuer,admission,guest,borrower,guest.SteamId.Value,Guid.NewGuid(),null);
            if (locked) entry.Lock = new(issuer,admission);
        }
        internal Func<bool> SnapshotPasses()
        {
            var when = Time.NowDouble;
            var saved = assigned.Select(row => (row.Key,row.Value,Pass:row.Value.PeekGuestAt(when))).ToArray();
            return () => assigned.Count == saved.Length && saved.All(row =>
                ReferenceEquals(assigned.GetValueOrDefault(row.Key),row.Value)
                && ReferenceEquals(row.Value.PeekGuestAt(when),row.Pass));
        }
        internal Func<bool> SnapshotRelease(FourWheelVehicle car)
        {
            var entry = assigned[car];
            var guest = entry.PeekGuestAt(Time.NowDouble);
            var changed = manualChange;
            return () => ReferenceEquals(assigned.GetValueOrDefault(car),entry)
                && ReferenceEquals(entry.PeekGuestAt(Time.NowDouble),guest) && manualChange == changed;
        }
        internal Action ReplacePassForRead(FourWheelVehicle car)
        {
            var entry = assigned[car];
            var original = entry.Guest ?? throw new Exception("expected live pass");
            entry.Guest = original with { ReturnReference = Guid.NewGuid() };
            return () => entry.Guest = original;
        }
        internal Action ReplaceAssignmentForRead(FourWheelVehicle car,long? newAccount = null)
        {
            var original = assigned[car];
            assigned[car] = original with { Account = newAccount ?? original.Account };
            return () => assigned[car] = original;
        }
        private enum Stage { StartUpdate }
        internal Action StartupUpdate { get; private set; }
        private void Listen(Stage stage,int priority,Action callback,string name) => StartupUpdate = callback;
    }
}
readonly record struct BBox(Vector3 Center, Vector3 Size)
{
    internal Vector3 Mins => Center - Size * 0.5f;
    internal static BBox FromPositionAndSize(Vector3 center, Vector3 size) => new(center,size);
}
public readonly partial record struct Vector3
{
    internal float x => X;
    internal float y => Y;
    internal float z => Z;
    internal float Length => Distance(default);
    internal Vector3 WithZ(float z) => new(X,Y,z);
}
public sealed partial class Scene
{
    internal Scene Directory => this;
    internal GameObject FindByGuid(Guid id) => Components.OfType<GameObject>().SingleOrDefault(go => go.Id == id);
    internal PropProtection Ledger { get; } = new();
}
static class LimitsSystem { internal static int MaxVehicles { get; set; } = 1; }
sealed class PropProtection
{
    internal static PropProtection Get(Scene scene) => scene.Ledger;
    internal readonly Dictionary<GameObject,Connection> Owners = [];
    internal Connection AutomationOwner(GameObject go) => Owners.GetValueOrDefault(go);
    internal bool AttributedTo(GameObject go,long account) => AutomationOwner(go)?.SteamId == account;
}

public sealed partial class GameManager
{
    private readonly List<(Connection,Guid,string,string,Guid)> garageReplies = [];
    private readonly List<(Connection,Guid,Guid,bool,bool,bool)> grantDurations = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveGarageGrantDurations(Guid recipient,Guid request,bool shortEnabled,bool tenEnabled,bool sessionEnabled,bool capture = true) =>
        grantDurations.Add((Rpc.Recipient,recipient,request,shortEnabled,tenEnabled,sessionEnabled));
    private readonly List<(Connection,Guid,Guid,int,int,bool,bool)> allowanceReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveGarageGrantAllowance(Guid recipient,Guid request,int remaining,int maximum,bool grantsEnabled,
        bool sessionPassesEnabled,bool capture = true) =>
        allowanceReplies.Add((Rpc.Recipient,recipient,request,remaining,maximum,grantsEnabled,sessionPassesEnabled));
    private readonly List<(Connection,Guid,Guid,int)> issuedWindows = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveIssuedPassWindow(Guid recipient,Guid request,int seconds,bool capture = true) =>
        issuedWindows.Add((Rpc.Recipient,recipient,request,seconds));
    private readonly List<(Connection,Guid,Guid,int)> borrowedWindows = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveBorrowedPassWindow(Guid recipient,Guid request,int seconds,bool capture = true) =>
        borrowedWindows.Add((Rpc.Recipient,recipient,request,seconds));
    private readonly List<(Connection,Guid,Guid,string,string,string)> borrowedChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveBorrowedPassChoices(Guid recipient,Guid request,string first,string second,string third,bool capture = true) =>
        borrowedChoices.Add((Rpc.Recipient,recipient,request,first,second,third));
    private readonly List<(Connection,Guid,Guid,string,string,string)> modelChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveIncomingPassChoice(Guid recipient,Guid request,string mode,bool capture = true) =>
        incomingSnapshots.Add((Rpc.Recipient,recipient,request,mode));
    private readonly List<(Connection,Guid,Guid,string)> incomingSnapshots = [];
    private readonly List<(Connection,Guid,Guid,string,int,bool)> incomingSources = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveIncomingPassSource(Guid recipient,Guid request,string mode,int remaining,bool personal,bool capture = true) =>
        incomingSources.Add((Rpc.Recipient,recipient,request,mode,remaining,personal));
    private readonly List<(Connection,Guid,Guid,int,string)> incomingBreaks = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveIncomingBreak(Guid recipient,Guid request,int seconds,string mode,bool capture = true) =>
        incomingBreaks.Add((Rpc.Recipient,recipient,request,seconds,mode));
    private readonly List<(Connection,Guid,Guid,Guid Token,int Count)> issuedReviews = [];
    private void ReceiveIssuedRevocation(Guid recipient,Guid request,Guid token,int count) =>
        issuedReviews.Add((Rpc.Recipient,recipient,request,token,count));
    private readonly List<(Connection,Guid,Guid,Guid Token,int Count)> borrowedReviews = [];
    private void ReceiveBorrowedReturn(Guid recipient,Guid request,Guid token,int count) =>
        borrowedReviews.Add((Rpc.Recipient,recipient,request,token,count));
    private readonly List<(Connection,Guid,Guid,string)> nearestBorrowedChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveNearestBorrowedPassChoice(Guid recipient,Guid request,string reference,bool capture = true) =>
        nearestBorrowedChoices.Add((Rpc.Recipient,recipient,request,reference));
    private readonly List<(Connection,Guid,Guid,int,int)> garageLabelCounts = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveGarageLabelCounts(Guid recipient,Guid request,int active,int parked,bool capture = true) =>
        garageLabelCounts.Add((Rpc.Recipient,recipient,request,active,parked));
    private readonly List<(Connection,Guid,Guid,string)> nearestChoices = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveNearestGarageChoice(Guid recipient,Guid request,string id,bool capture = true) =>
        nearestChoices.Add((Rpc.Recipient,recipient,request,id));
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveGarageModelChoices(Guid recipient,Guid request,string first,string second,string third,bool capture = true) =>
        modelChoices.Add((Rpc.Recipient,recipient,request,first,second,third));
    private void ReceiveGarage(Guid id,string status,string rows,Guid request) => garageReplies.Add((Rpc.Recipient,id,status,rows,request));


    private readonly List<(Connection Target,Guid Recipient)> guestReturns = [];
    private void ReceiveGarageGuestReturned(Guid recipient) => guestReturns.Add((Rpc.Recipient,recipient));

    private readonly List<(Connection Target,Guid Recipient,bool Received)> assignmentNotices = [];
    private Action beforeAssignmentNotice;
    private void ReceiveGarageAssignment(Guid recipient,bool received)
    {
        beforeAssignmentNotice?.Invoke();
        assignmentNotices.Add((Rpc.Recipient,recipient,received));
    }
    private readonly List<(Connection Target,Guid Recipient)> guestRevocations = [];
    private readonly List<(Connection Target,Guid Recipient)> endedPasses = [];
    private void ReceiveGaragePassEnded(Guid recipient) => endedPasses.Add((Rpc.Recipient,recipient));
    private void ReceiveGarageGuestRevoked(Guid recipient) => guestRevocations.Add((Rpc.Recipient,recipient));

    private readonly List<(Connection Target,Guid Recipient,int Minutes,Guid Reference)> guestGrants = [];
    private void ReceiveGarageGuestGrant(Guid recipient,int minutes,Guid returnReference) =>
        guestGrants.Add((Rpc.Recipient,recipient,minutes,returnReference));

    private readonly List<(Connection,Guid,Guid,string)> guestReplies = [];
    private void ReceiveGarageGuest(Guid recipient,Guid request,string status) =>
        guestReplies.Add((Rpc.Recipient,recipient,request,status));

    private readonly List<(Connection,Guid,Guid,int,int)> modelCountReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveOwnedModelCount(Guid recipient,Guid request,int owned,int parked,bool capture = true) =>
        modelCountReplies.Add((Rpc.Recipient,recipient,request,owned,parked));

    private readonly List<(Connection,Guid,Guid,string,int)> ownedLocations = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveOwnedLocation(Guid recipient,Guid request,string direction,int distance,bool capture = true) =>
        ownedLocations.Add((Rpc.Recipient,recipient,request,direction,distance));

    private readonly List<(Connection,Guid,Guid,string,int,int)> ownedRideReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveNearestOwnedRide(Guid recipient,Guid request,string id,int free,int total,bool capture = true) =>
        ownedRideReplies.Add((Rpc.Recipient,recipient,request,id,free,total));

    private readonly List<(Connection,Guid,Guid,string,int)> parkedRideReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveNearestParkedRide(Guid recipient,Guid request,string id,int total,bool capture = true) =>
        parkedRideReplies.Add((Rpc.Recipient,recipient,request,id,total));

    private readonly List<(Connection,Guid,Guid,int)> parkedCapacityReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveOwnedParkedCapacity(Guid recipient,Guid request,int passengers,bool capture = true) =>
        parkedCapacityReplies.Add((Rpc.Recipient,recipient,request,passengers));

    private readonly List<(Connection,Guid,Guid,bool,int,int)> ownedSeatReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveOwnedSeats(Guid recipient,Guid request,bool driverFree,int free,int total,bool capture = true) =>
        ownedSeatReplies.Add((Rpc.Recipient,recipient,request,driverFree,free,total));

    private void OwnedCount(Connection viewer,string model,int? total,int parked = 0)
    {
        var records = parkedVehicles.ToArray();
        var before = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,roomReplies.Count);
        var offset = modelCountReplies.Count;
        var request = Guid.NewGuid();
        Time.NowDouble += 0.25;
        Rpc.Caller = viewer;
        ReadOwnedModelCount(model,Guid.Empty);
        ReadOwnedModelCount(model,request);
        if (total.HasValue) ReadOwnedModelCount(model,Guid.NewGuid());
        Check((total.HasValue ? modelCountReplies.Skip(offset).Single() == (viewer,viewer.Id,request,total.Value,parked)
                : modelCountReplies.Count == offset) && Rpc.Recipient == null
            && before == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,roomReplies.Count)
            && records.Length == parkedVehicles.Count
            && records.All(row => ReferenceEquals(row.Value,parkedVehicles.GetValueOrDefault(row.Key))),
            "private owned count includes parked exactly once and leaves the garage unchanged " + model);
    }

    private readonly List<(Connection,Guid,Guid,int,int)> roomReplies = [];
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    private void ReceiveGarageRoom(Guid recipient,Guid request,int active,int parked,bool capture = true) =>
        roomReplies.Add((Rpc.Recipient,recipient,request,active,parked));

    private void GarageRoom(Connection caller,int? active = null,int parked = 0)
    {
        Time.NowDouble += 0.25;
        Rpc.Caller = caller;
        var request = Guid.NewGuid();
        var before = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,allowanceReplies.Count);
        var records = parkedVehicles.ToArray();
        roomReplies.Clear();
        RequestGarageRoom(Guid.Empty);
        RequestGarageRoom(request);
        if (active.HasValue) RequestGarageRoom(Guid.NewGuid());
        Check((active is int free ? roomReplies.Single() == (caller,caller.Id,request,free,parked) : roomReplies.Count == 0)
            && Rpc.Recipient == null && before == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,allowanceReplies.Count)
            && parkedVehicles.Count == records.Length
            && records.All(pair => ReferenceEquals(pair.Value,parkedVehicles.GetValueOrDefault(pair.Key))),
            "only current caller receives correlated garage room without a reservation or text reply");
    }

    private void ExerciseGarage(FleetAsset cart, Connection other, Connection nextGuest)
    {
        var root = new GameObject(Scene);
        var seat = new GarageDriverSeat { GameObject = root };
        var car = new FourWheelVehicle { GameObject = root, Seat = seat };
        var body = new Rigidbody { GameObject = root };
        Scene.Components.AddRange([root, car, seat, body,
            new SkinnedModelRenderer { GameObject = root, Model = new(cart.Model) }]);
        Scene.Ledger.Owners.Add(root,owner);
        actor.Scene = Scene;
        actor.Owner = owner;
        var driver = additionalPlayers[other] = new Actor { Owner = other, Scene = Scene };
        var id = root.Id.ToString("N");
        var entitled = owner;
        void Aim(Connection caller,GameObject hit,string status,Guid? nonce = null,float distance = 256,
            bool solid = false,Action duringHit = null)
        {
            var trace = Scene.Trace;
            var before = parkedVehicles.ToArray();
            var pose = root.WorldTransform;
            var enabled = root.Enabled;
            var request = nonce ?? Guid.NewGuid();
            var ordinary = replies.Count;
            Time.NowDouble += 0.25;
            garageReplies.Clear();
            Scene.Trace = new Ground { GameObject = hit, StartedSolid = solid, OnHit = duringHit,
                HitPosition = FindLivePlayer(caller).Position + new Vector3(distance) };
            try { HandleGarage(caller,"aim","",request); }
            finally { Scene.Trace = trace; }
            var rows = status == "aimed" ? $"{hit.Root.Id:N}:{cart.VehicleId}:active" : "";
            Check((status == null ? garageReplies.Count == 0 : garageReplies.Single() == (caller,caller.Id,status,rows,request))
                && Rpc.Recipient == null && replies.Count == ordinary && parkedVehicles.SequenceEqual(before)
                && root.Enabled == enabled && root.WorldTransform == pose,"private first-hit vehicle read " + status);
        }
        void Send(Connection caller,string action,string expected,bool active,bool legacy = false,bool visible = true)
        {
            Time.NowDouble += 0.25;
            garageReplies.Clear();
            var request = legacy ? Guid.Empty : Guid.NewGuid();
            HandleGarage(caller,action,action == "list" ? "" : id,request);
            var rows = visible && caller == entitled ? $"{id}:{cart.VehicleId}:" + (active ? "active" : "parked") : "";
            Check(garageReplies.Single() == (caller,caller.Id,expected,rows,request) && Rpc.Recipient == null
                && root.Enabled == active && Scene.Directory.FindByGuid(root.Id) == root
                && (active ? parkedVehicles.Count == 0 : parkedVehicles[root.Id].Vehicle == car),
                $"private garage {action} {expected} owner={caller == entitled} actual={garageReplies.Single().Item3}");
        }
        Send(owner,"list","list",true);
        var collider = new GameObject(Scene) { Parent = root };
        var aimNonce = Guid.NewGuid();
        Aim(owner,collider,"aimed",aimNonce);
        Aim(owner,collider,null,aimNonce);
        Aim(owner,collider,null,Guid.Empty);
        Aim(other,collider,"blocked");
        Aim(owner,new GameObject(Scene),"blocked");
        Aim(owner,collider,"blocked",solid:true);
        Aim(owner,collider,"blocked",distance:257);
        var priorController = actor.Controller;
        try
        {
            Aim(owner,collider,"blocked",duringHit:() => actor.Controller = new Actor { Owner = owner, Scene = Scene });
            Check(actor.Controller != priorController,"trace replaced the controller before the reply");
        }
        finally { actor.Controller = priorController; }
        Aim(owner,collider,"aimed");
        Send(other,"park","blocked",true);
        seat.IsOccupied = true;
        Send(other,"park","blocked",true);
        Send(owner,"park","occupied",true);
        Send(owner,"park","blocked",true,legacy:true);
        seat.IsOccupied = false;
        actor.Position = new(257);
        Send(owner,"park","too_far",true);
        Send(owner,"park","blocked",true,legacy:true);
        actor.Position = new(256);
        var originalPose = root.WorldTransform;
        Send(owner,"locate_active","near",true);
        var locateId = garageReplies.Single().Item5;
        foreach (var duplicate in new[] { locateId, Guid.Empty })
        {
            Time.NowDouble += 0.25;
            garageReplies.Clear();
            HandleGarage(owner,"locate_active",id,duplicate);
            Check(garageReplies.Count == 0 && Rpc.Recipient == null,"active locate requires a fresh request");
        }
        Send(other,"locate_active","blocked",true);
        void OwnerDirection(Connection viewer,string direction,int distance,Action change = null,bool parked = false)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = viewer;
            var offset = ownedLocations.Count;
            var request = Guid.NewGuid();
            var before = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count);
            void LocateExact(Guid token)
            {
                if (parked) ReadOwnedParkedLocation(id,token);
                else ReadOwnedLocation(id,token);
            }
            LocateExact(Guid.Empty);
            if (change != null) Rpc.OnNextRecipient = _ => change();
            try
            {
                LocateExact(request);
                Check((direction == null ? ownedLocations.Count == offset
                    : ownedLocations.Skip(offset).Single() == (viewer,viewer.Id,request,direction,distance))
                    && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && before == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count),
                    "exact owned location returns only direction and distance, or nothing after motion");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        OwnerDirection(owner,"",-1,parked:true);
        OwnerDirection(owner,"near",256);
        OwnerDirection(other,"",-1);
        OwnerDirection(owner,null,0,() => root.WorldTransform = new(new Vector3(500),default,1));
        root.WorldTransform = originalPose;
        actor.Position = new(257);
        OwnerDirection(owner,"south",257);
        Send(owner,"locate_active","south",true);
        actor.Position = new(0,257);
        Send(owner,"locate_active","east",true);
        actor.Position = new(-257,257);
        Send(owner,"locate_active","north",true);
        void CheckVertical(bool active)
        {
            foreach (var (position,direction) in new[] {
                (new Vector3(0,0,256),"near"), (new Vector3(0,0,257),"below"),
                (new Vector3(0,0,-257),"above"), (new Vector3(-1,-2,257),"below"),
                (new Vector3(-257,0,-257),"north"), (new Vector3(0,257,-257),"east"),
                (new Vector3(257,-257,-257),"south") })
            {
                actor.Position = position;
                Send(owner,active ? "locate_active" : "locate",direction,active);
            }
        }
        CheckVertical(true);
        actor.Position = new(float.NaN);
        Send(owner,"locate_active","blocked",true);
        actor.Position = new(256);
        seat.IsOccupied = true;
        Send(owner,"locate_active","blocked",true);
        seat.IsOccupied = false;
        var originalMounts = ResourceLibrary.Mounted;
        var substitute = new FourWheelVehicle { GameObject = root, Seat = seat };
        IEnumerable<GameResource> SwapDuringInspection()
        {
            Scene.Components.Remove(car);
            Scene.Components.Add(substitute);
            foreach (var resource in originalMounts) yield return resource;
        }
        try
        {
            ResourceLibrary.Mounted = [];
            Send(owner,"locate_active","unavailable",true,visible:false);
            ResourceLibrary.Mounted = SwapDuringInspection();
            Aim(owner,collider,"unavailable");
            Check(root.GetComponent<FourWheelVehicle>(true) == substitute,"aim discovery replaced the selected vehicle");
            Scene.Components.Remove(substitute);
            Scene.Components.Add(car);
            ResourceLibrary.Mounted = SwapDuringInspection();
            Send(owner,"locate_active","blocked",true);
            Check(root.GetComponent<FourWheelVehicle>(true) == substitute && root.WorldTransform == originalPose
                && Scene.Ledger.Owners[root] == owner,"same active row with a replacement car cannot disclose direction");
        }
        finally
        {
            ResourceLibrary.Mounted = originalMounts;
            Scene.Components.Remove(substitute);
            if (!Scene.Components.Contains(car)) Scene.Components.Add(car);
        }
        Send(owner,"locate_active","near",true);
        Send(other,"check_park","blocked",true);
        Send(owner,"check_park","park_ready",true);
        Check(root.WorldTransform == originalPose && Scene.Ledger.Owners[root] == owner,"park check preserves pose and owner");
        seat.IsOccupied = true;
        Send(owner,"park","occupied",true);
        seat.IsOccupied = false;
        void RefuseMotion(float linear,float angular,string expected)
        {
            body.Velocity = new(linear);
            body.AngularVelocity = new(angular);
            Send(owner,"check_park",expected,true);
            Send(owner,"park",expected,true);
            Check(root.WorldTransform == originalPose && Scene.Ledger.Owners[root] == owner,
                "motion refusal preserves active vehicle and attribution");
        }
        RefuseMotion(1.001f,0,"moving");
        Send(other,"check_park","blocked",true);
        Send(owner,"park","blocked",true,legacy:true);
        RefuseMotion(0,0.051f,"moving");
        RefuseMotion(float.NaN,0.051f,"blocked");
        RefuseMotion(1.001f,float.PositiveInfinity,"blocked");
        var joint = new Joint { GameObject = root };
        Scene.Components.Add(joint);
        RefuseMotion(2,0,"blocked");
        Scene.Components.Remove(joint);
        body.Velocity = new(1);
        body.AngularVelocity = new(0.05f);
        var toggles = 0;
        root.OnEnabledChange = _ => toggles++;
        foreach (var (supported,normal,status) in new[] { (false,1f,"no_floor"), (true,0.799f,"steep_ground") })
        {
            Scene.Trace.Hit = supported;
            Scene.Trace.z = normal;
            foreach (var operation in new[] { "check_park","park" })
            {
                Scene.Trace.IgnoredHierarchy = null;
                Send(owner,operation,status,true);
                Check(ReferenceEquals(Scene.Trace.IgnoredHierarchy,root) && toggles == 0
                    && root.WorldTransform == originalPose && Scene.Ledger.Owners[root] == owner,
                    "unsupported parking excludes the car and never disables or moves it");
            }
            Send(owner,"park","blocked",true,legacy:true);
        }
        Scene.Trace.Hit = true;
        Scene.Trace.z = 0.8f;
        Scene.Trace.BlockHull = true;
        foreach (var operation in new[] { "check_park","park" })
        {
            Scene.Trace.LastHull = null;
            Send(owner,operation,"obstructed",true);
            Check(ReferenceEquals(Scene.Trace.LastHull?.IgnoredHierarchy,root) && toggles == 0
                && root.WorldTransform == originalPose && Scene.Ledger.Owners[root] == owner,
                "obstructed parking excludes the active car and leaves its pose and owner intact");
        }
        Send(owner,"park","blocked",true,legacy:true);
        Scene.Trace.BlockHull = false;
        Scene.Trace.LastHull = null;
        Check(toggles == 0 && root.Enabled && !parkedVehicles.ContainsKey(root.Id),"clearance restoration alone cannot park");
        Send(owner,"check_park","park_ready",true);
        Check(toggles == 0 && ReferenceEquals(Scene.Trace.IgnoredHierarchy,root),"inclusive slope preview excludes the car");
        Check(ReferenceEquals(Scene.Trace.LastHull?.IgnoredHierarchy,root),"deliberate retry previews fresh clearance");
        Scene.Trace.IgnoredHierarchy = null;
        Scene.Trace.LastHull = null;
        var entryLimit = LimitsSystem.MaxVehicles;
        root.OnEnabledChange = _ => Scene.Ledger.Owners[root] = other;
        Send(owner,"park","blocked",true,visible:false);
        Check(Scene.Ledger.Owners[root] == other && root.WorldTransform == originalPose,
            "parking rollback cannot undo a concurrent transfer");
        Scene.Ledger.Owners[root] = owner;
        LimitsSystem.MaxVehicles = 2;
        root.OnEnabledChange = _ => LimitsSystem.MaxVehicles = 0;
        Send(owner,"park","limit",true);
        Check(root.WorldTransform == originalPose && Scene.Ledger.Owners[root] == owner,
            "post-disable capacity refusal leaves the original active vehicle");
        LimitsSystem.MaxVehicles = 2;
        root.OnEnabledChange = _ => { toggles++; LimitsSystem.MaxVehicles = 1; };
        Send(owner,"park","parked",false);
        Check(LimitsSystem.MaxVehicles == 1 && toggles == 1 && ReferenceEquals(Scene.Trace.IgnoredHierarchy,root)
            && ReferenceEquals(Scene.Trace.LastHull?.IgnoredHierarchy,root),"supported parking disables once after fresh floor and clearance traces");
        Scene.Trace.z = 1;
        Aim(owner,collider,"blocked");
        body.Velocity = body.AngularVelocity = default;
        var saved = parkedVehicles[root.Id];
        Send(owner,"locate_active","blocked",false);
        Send(other,"locate","blocked",false);
        Send(owner,"locate","blocked",false,legacy:true);
        Send(owner,"locate","near",false);
        actor.Position = new(257);
        Send(owner,"locate","south",false);
        OwnerDirection(owner,"",-1);
        OwnerDirection(other,"",-1,parked:true);
        var replacementRecord = saved with { };
        try
        {
            OwnerDirection(owner,null,0,() => parkedVehicles[root.Id] = replacementRecord,parked:true);
            Check(ReferenceEquals(parkedVehicles[root.Id],replacementRecord) && !root.Enabled && root.WorldTransform == saved.Pose,
                "stale parked location neither restores the old record nor retrieves the car");
        }
        finally { parkedVehicles[root.Id] = saved; }
        OwnerDirection(owner,"south",257,parked:true);
        CheckVertical(false);
        Check(ReferenceEquals(saved,parkedVehicles[root.Id]) && root.WorldTransform == saved.Pose
            && Scene.Ledger.Owners[root] == owner,"locate preserves parking record, pose and ownership");
        actor.Position = default;
        Send(other,"retrieve","blocked",false);
        Scene.Trace.BlockHull = true;
        Send(other,"retrieve","blocked",false);
        Send(owner,"retrieve","obstructed",false);
        Check(Scene.Trace.LastHull is { IgnoredHierarchy:null },"retrieval does not exclude an active hierarchy");
        Send(owner,"retrieve","blocked",false,legacy:true);
        Scene.Trace.BlockHull = false;
        foreach (var (hit,slope,refusal) in new[] { (false,1f,"no_floor"), (true,0.799f,"steep_ground") })
        {
            Scene.Trace.Hit = hit;
            Scene.Trace.z = slope;
            Send(owner,"check_retrieve",refusal,false);
            Send(owner,"retrieve",refusal,false);
            Send(owner,"retrieve","blocked",false,legacy:true);
            Check(ReferenceEquals(saved,parkedVehicles[root.Id]) && root.WorldTransform == saved.Pose
                && Scene.Ledger.Owners[root] == owner,"support refusal retains the exact parked vehicle " + refusal);
        }
        Scene.Trace.Hit = true;
        Scene.Trace.z = 0.8f;
        Send(owner,"check_retrieve","retrieve_ready",false);
        Scene.Trace.z = 1;
        Check(ReferenceEquals(saved,parkedVehicles[root.Id]) && root.WorldTransform == saved.Pose
            && Scene.Ledger.Owners[root] == owner,"retrieve check preserves exact parking record and ownership");
        seat.IsOccupied = true;
        Send(owner,"retrieve","occupied",false);
        seat.IsOccupied = false;
        root.OnEnabledChange = enabled => seat.IsOccupied = enabled;
        Send(owner,"retrieve","blocked",false);
        Check(seat.IsOccupied && ReferenceEquals(saved,parkedVehicles[root.Id]) && root.WorldTransform == saved.Pose,
            "occupant during activation rolls back the same car and retains the original parking record");
        seat.IsOccupied = false;
        root.OnEnabledChange = enabled => body.Velocity = enabled ? new Vector3(2) : default;
        Send(owner,"retrieve","blocked",false);
        Check(body.Velocity.Length == 2 && ReferenceEquals(saved,parkedVehicles[root.Id])
            && root.WorldTransform == saved.Pose && Scene.Ledger.Owners[root] == owner,
            "motion during activation retains exact record for stopped retry");
        body.Velocity = default;
        root.OnEnabledChange = _ => Scene.Ledger.Owners[root] = other;
        Send(owner,"retrieve","blocked",false,visible:false);
        Check(Scene.Ledger.Owners[root] == other && ReferenceEquals(saved,parkedVehicles[root.Id]),
            "activation after owner transfer restores the parked object without reclaiming ownership");
        Scene.Ledger.Owners[root] = owner;
        LimitsSystem.MaxVehicles = 2;
        root.OnEnabledChange = _ => LimitsSystem.MaxVehicles = 0;
        Send(owner,"retrieve","limit",false);
        Check(ReferenceEquals(saved,parkedVehicles[root.Id]) && root.WorldTransform == saved.Pose,
            "post-enable capacity refusal retains the exact parked record and pose");
        LimitsSystem.MaxVehicles = 2;
        foreach (var obstructed in new[] { true,false })
        {
            var checks = Scene.Trace.HullChecks;
            root.OnEnabledChange = _ =>
            {
                root.BoundsSize = new(120,60,50);
                Scene.Trace.BlockHull = obstructed;
                Scene.Trace.Hit = obstructed;
            };
            Send(owner,"retrieve",obstructed ? "obstructed" : "no_floor",false);
            Check(ReferenceEquals(saved,parkedVehicles[root.Id]) && root.WorldTransform == saved.Pose
                && Scene.Ledger.Owners[root] == owner && ReferenceEquals(Scene.Trace.IgnoredHierarchy,root)
                && Scene.Trace.HullChecks == checks + (obstructed ? 2 : 1)
                && (!obstructed || ReferenceEquals(Scene.Trace.LastHull.IgnoredHierarchy,root)),
                "changed enabled bounds need new support and clearance excluding only this car");
            root.BoundsSize = saved.Bounds.Size;
            Scene.Trace.BlockHull = false;
            Scene.Trace.Hit = true;
        }
        var beforeStable = Scene.Trace.HullChecks;
        root.OnEnabledChange = _ => LimitsSystem.MaxVehicles = 1;
        Send(owner,"retrieve","retrieved",true);
        Check(Scene.Trace.HullChecks == beforeStable+1,"unchanged live bounds need only the original sweep");
        Check(LimitsSystem.MaxVehicles == 1,"reactivated car counts once at the reduced limit");
        LimitsSystem.MaxVehicles = entryLimit;
        Scene.Ledger.Owners.Clear();
        var map = new MapInstance { GameObject = new GameObject(Scene), MapName = "qa.garage" };
        var marker = new GarageVehicleMarker { GameObject = root, MapId = map.MapName, VehicleKey = "qa.cart" };
        Scene.Components.AddRange([map,marker]);
        const string path = "darkrp/garage-assignments/qa.garage.json";
        FileSystem.Data.Remove(path);
        Check(RpConfig.SelectMap(map.MapName),"garage preview has validated map settings");
        var logs = Log.Lines.Count;
        var registry = new GarageBindings(Scene);
        Check(!seat.CanEnter(actor),"driver seat waits for registry initialization");
        GarageRoom(owner);
        ((ISceneStartup)registry).OnHostInitialize();
        Check(seat.CanEnter(actor),"unassigned driver keeps native admission");
        Check(registry.StartupUpdate == null && Log.Lines.Count == logs
            && !registry.AssignedTo(car,other.SteamId.Value) && !registry.AssignedTo(car,owner.SteamId.Value),
            "missing startup file leaves authored vehicle unassigned and available for manual binding");
        entitled = null;
        GarageBindings.Bind(other,other.SteamId.ToString(),id,cart.VehicleId);
        Send(other,"list","list",true);
        var console = new Connection { IsHost = true };
        var first = other.SteamId.ToString();
        var second = owner.SteamId.ToString();
        const string releaseReady = "Garage release check passed. No changes made. Use rp_garage_unbind to recheck and release.";
        const string revokeImpact = " Would revoke the current guest pass.";
        const string releaseDenied = "Garage release unavailable. Check the original binding and current scene vehicle.";
        void PreviewRelease(Connection caller,string account,string expected)
        {
            var unchanged = registry.SnapshotRelease(car);
            var before = Log.Lines.Count;
            var savedRows = parkedVehicles.ToArray();
            var state = (root.Enabled,seat.IsOccupied,replies.Count,garageReplies.Count,guestRevocations.Count);
            GarageBindings.CheckUnbind(caller,account,id);
            Check((expected == null ? Log.Lines.Count == before : Log.Lines.Count == before+1 && Log.Lines[^1] == expected)
                && unchanged() && parkedVehicles.SequenceEqual(savedRows)
                && state == (root.Enabled,seat.IsOccupied,replies.Count,garageReplies.Count,guestRevocations.Count),
                "garage release preview is read-only " + expected);
        }
        void IncomingSource(Connection who,string mode,bool personal = false,int remaining = 0)
        {
            var before = (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,LocalStore.Writes.Count);
            incomingSources.Clear();
            Time.NowDouble += 0.25;
            Rpc.Caller = who;
            var token = Guid.NewGuid();
            ReadIncomingPassSource(Guid.Empty);
            ReadIncomingPassSource(token);
            ReadIncomingPassSource(Guid.NewGuid());
            Check((mode == null ? incomingSources.Count == 0 : incomingSources.Single() == (who,who.Id,token,mode,remaining,personal))
                && Rpc.Recipient == null && before == (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,LocalStore.Writes.Count),
                "incoming source reports saved mode and pause only to the current caller without modifying passes");
        }
        void IncomingSnapshot(Connection who,string expected)
        {
            var before = (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,LocalStore.Writes.Count);
            var token = Guid.NewGuid();
            incomingSnapshots.Clear();
            Time.NowDouble += 0.25;
            Rpc.Caller = who;
            RequestIncomingPassChoice(Guid.Empty);
            RequestIncomingPassChoice(token);
            RequestIncomingPassChoice(Guid.NewGuid());
            Check((expected == null ? incomingSnapshots.Count == 0 : incomingSnapshots.Single() == (who,who.Id,token,expected))
                && Rpc.Recipient == null && before == (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,LocalStore.Writes.Count),
                "private incoming preference only for current admission without F6 or grants");
        }
        void Incoming(Connection who,bool? change,bool? expected,bool french = false,bool personal = false)
        {
            Time.NowDouble += 0.25;
            var start = replies.Count;
            Rpc.Caller = who;
            if (!change.HasValue && !french) GarageIncomingCommand();
            else GarageIncomingCommand(!change.HasValue ? "status" : !change.Value ? "none" :
                expected == null ? "timed" : "all",french ? "fr" : "en");
            var source = change.HasValue ? "" : french
                ? (personal ? " (choix personnel)" : " (réglage par défaut du serveur)")
                : (personal ? " (personal choice)" : " (server default)");
            var message = french
                ? $"Nouveaux pass de conduite pour cette session : {(expected == null ? "2 ou 10 minutes uniquement" : expected.Value ? "acceptés" : "refusés")}{source}. Les pass existants restent inchangés."
                : $"Incoming driver passes this session: {(expected == null ? "2 or 10 minutes only" : expected.Value ? "allowed" : "declined")}{source}. Existing passes are unchanged.";
            Check(replies.Skip(start).Single() == ReplyStatus(who) + message && recipients.Last() == (who,who.Id)
                && Rpc.Recipient == null,"incoming pass preference is private to this admission");
        }
        void Guest(Connection caller,string account,string expected,string vehicleId = null,Guid? nonce = null,bool timed = false,bool shortPass = false)
        {
            Time.NowDouble += 0.25;
            var request = nonce ?? Guid.NewGuid();
            guestGrants.Clear();
            guestReplies.Clear();
            HandleGarageGuest(caller,vehicleId ?? id,account,account == "",request,statusOnly:account is null,timed:timed,shortPass:shortPass);
            if (expected is "granted" or "short_granted")
            {
                var guest = Connection.All.Single(player => player.IsActive && player.SteamId.ToString() == account);
                var rootId = Guid.ParseExact(vehicleId ?? id,"N");
                var reference = GarageBindings.CommittedReturn(rootId,guest);
                Check(reference != Guid.Empty && reference != rootId && reference != request
                    && guestGrants.Single() == (guest,guest.Id,shortPass ? 2 : timed ? 10 : 0,reference),
                    "only the exact admitted guest receives the committed pass duration and opaque return reference");
            }
            else Check(guestGrants.Count == 0,"guest read, refusal, revocation or replay cannot send a grant notice");
            Check(Rpc.Recipient == null && (expected is null ? guestReplies.Count == 0
                : guestReplies.Single() == (caller,caller.Id,request,expected)),
                expected is null ? "unauthorized or repeated guest request stays silent" : $"one private guest response {expected}");
        }
        void Status(Connection caller,string expected) => Guest(caller,null,expected);
        void LabelCounts(Connection caller,string expected,bool french = false,int? titles = null,
            (string Id,bool Parked)? model = null,bool lockedOnly = false,string lockedLabel = null,string exactTitle = null)
        {
            Time.NowDouble += 0.25;
            var prior = replies.Count;
            var selections = garageReplies.Count;
            var savedParking = parkedVehicles.ToArray();
            Rpc.Caller = caller;
            if (exactTitle != null) ReadGarageLabelPage(exactTitle,titles.Value,french);
            else if (lockedLabel != null) ReadLockedGarageLabelMatches(lockedLabel,french);
            else if (lockedOnly && titles is <= 0) ReadLockedGarageTitles(titles.Value,french);
            else if (lockedOnly) GarageUsageCommand("locked",(titles ?? 1).ToString(),french ? "fr" : "en");
            else if (model is { } filter) ReadGarageModelTitles(filter.Id,filter.Parked,titles ?? 1,french);
            else if (titles is int page) ReadGarageTitles(page,french);
            else ReadGarageLabelMatches("Pier Cart",french);
            Check(replies.Count == prior + 1 && recipients.Last() == (caller,caller.Id)
                && replies.Last() == ReplyStatus(caller) + expected && Rpc.Recipient == null
                && garageReplies.Count == selections && parkedVehicles.SequenceEqual(savedParking),
                "private label totals without identity, position, selection or parking mutation");
        }
        void FindLabel(Connection caller,string text,string expected,string state = null,
            string action = "find_label",string rowId = null,Guid? nonce = null)
        {
            Time.NowDouble += 0.25;
            var request = nonce ?? Guid.NewGuid();
            var savedParking = parkedVehicles.ToArray();
            var ordinary = replies.Count;
            garageReplies.Clear();
            HandleGarage(caller,action,text,request);
            var rows = state == null ? "" : $"{rowId ?? id}:{cart.VehicleId}:{state}";
            Check((expected == null ? garageReplies.Count == 0 : garageReplies.Count == 1 && garageReplies[0] == (caller,caller.Id,expected,rows,request))
                && Rpc.Recipient == null && replies.Count == ordinary && parkedVehicles.SequenceEqual(savedParking),
                $"private garage search without parking changes {action} state={state ?? "none"} expected={expected ?? "silent"} actual={garageReplies.FirstOrDefault().Item3 ?? "silent"} count={garageReplies.Count}");
        }
        void AccessSummary(Connection caller,string expected,bool french = false,string key = null)
        {
            Time.NowDouble += 0.25;
            var prior = replies.Count;
            var mutations = guestReplies.Count;
            Rpc.Caller = caller;
            ReadDriverAccess(key ?? id,french);
            Check(replies.Count == prior+1 && recipients.Last() == (caller,caller.Id) && Rpc.Recipient == null
                && replies.Last() == ReplyStatus(caller) + expected && guestReplies.Count == mutations,
                "exact private driver policy without guest details or mutation reply");
        }
        var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string,object> {
            [marker.VehicleKey] = new { Account = first, ModelId = cart.VehicleId }
        });
        FileSystem.Data[path] = json;
        logs = Log.Lines.Count;
        GarageBindings.Preview(other);
        Check(Log.Lines.Count == logs,"nonhost garage preview has no output");
        GarageBindings.Preview(console);
        Check(Log.Lines.Count == logs + 1 && Log.Lines[^1] ==
            "Garage preview: 1 entries, 1 ready, 0 parked (recheck at startup), 0 failed."
            && FileSystem.Data[path] == json && registry.StartupUpdate == null
            && !registry.AssignedTo(car,other.SteamId.Value) && root.Enabled && Scene.Ledger.Owners.Count == 0,
            "host preview validates the marked vehicle without applying or rewriting the assignment");
        FileSystem.Data.Remove(path);
        var native = new BaseChair { GameObject = root };
        car.Seat = native;
        Scene.Components.Remove(seat);
        Scene.Components.Add(native);
        var optInPassenger = new GarageDriverSeat { GameObject = root };
        Scene.Components.Add(optInPassenger);
        GarageBindings.Bind(console,first,id,cart.VehicleId);
        Check(registry.AssignedTo(car,other.SteamId.Value),"ordinary chair has a valid assignment");
        void Locks(Connection caller,int locked,int unlocked,int permanent,int suspended,bool french = false)
        {
            var prior = guestReplies.Count;
            CheckGarageUsage(caller,1,french,french
                ? $"Sièges conducteur · Verrouillés {locked} · Déverrouillés {unlocked} · Réservés au propriétaire {permanent} · Pass valides suspendus {suspended}"
                : $"Driver seats · Locked {locked} · Unlocked {unlocked} · Owner-only {permanent} · Valid passes suspended by locks {suspended}",locks:true);
            Check(guestReplies.Count == prior,"lock summary does not edit guest access");
        }
        Locks(other,0,0,0,0);
        AccessSummary(other,$"{cart.DisplayName} · Standard driver seat rules apply.");
        marker.OwnerLabel = "Pier Cart";
        AccessSummary(other,"Pier Cart · Les règles normales du siège conducteur s’appliquent.",true);
        marker.FrenchOwnerLabel = "Chariot du quai";
        AccessSummary(other,"Chariot du quai · Les règles normales du siège conducteur s’appliquent.",true);
        marker.MapId = "qa.other";
        AccessSummary(other,$"{cart.DisplayName} · Standard driver seat rules apply.");
        marker.MapId = map.MapName;
        var duplicateMarker = new GarageVehicleMarker { GameObject = new GameObject(Scene), MapId = marker.MapId,
            VehicleKey = marker.VehicleKey, Enabled = false };
        Scene.Components.Add(duplicateMarker);
        AccessSummary(other,$"{cart.DisplayName} · Standard driver seat rules apply.");
        Scene.Components.Remove(duplicateMarker);
        foreach (var invalidLabel in new[] { "<b>Pier</b>",first })
        {
            marker.OwnerLabel = invalidLabel;
            AccessSummary(other,$"{cart.DisplayName} · Les règles normales du siège conducteur s’appliquent.",true);
        }
        marker.OwnerLabel = "Pier Cart";
        AccessSummary(owner,"Driver access unavailable.");
        AccessSummary(other,"Driver access unavailable.",key:root.Id.ToString("D"));
        Status(other,"unsupported_seat");
        Status(owner,null);
        Guest(other,second,"blocked");
        Check(native.CanEnter(actor) && !registry.GuestMayDrive(this,native,owner),
            "ordinary driver chair retains native entry and refuses guest passes");
        GarageBindings.Unbind(console,first,id);
        Scene.Components.Remove(optInPassenger);
        Scene.Components.Remove(native);
        Scene.Components.Add(seat);
        car.Seat = seat;
        LabelCounts(other,"No named vehicles.",titles:1);
        var locationRevision = registry.MembershipRevision;
        OwnerDirection(other,"",-1);
        OwnerDirection(other,null,0,() => GarageBindings.Bind(console,first,id,cart.VehicleId));
        Check(registry.MembershipRevision == locationRevision + 1 && registry.AssignedTo(car,other.SteamId.Value),
            "binding during exact location delivery retires the missing result and preserves the assignment");
        OwnerDirection(other,"near",(int)Math.Round((root.WorldPosition-driver.WorldPosition).Length,MidpointRounding.AwayFromZero));
        GarageBindings.Unbind(console,first,id);
        Check(registry.MembershipRevision == locationRevision + 2,"restore the unassigned root for the title page");
        var emptyTitleRevision = registry.MembershipRevision;
        var emptyTitleNotices = assignmentNotices.Count;
        RetireTitlePage(1,() => GarageBindings.Bind(console,first,id,cart.VehicleId));
        Check(registry.MembershipRevision == emptyTitleRevision + 1 && registry.AssignedTo(car,other.SteamId.Value)
            && assignmentNotices.Skip(emptyTitleNotices).Single() == (other,other.Id,true),
            "first matching assignment commits and notifies only the new owner while retiring the empty page");
        LabelCounts(other,"Vehicle titles · 1/1\nPier Cart · Active",titles:1);
        GarageBindings.Unbind(owner,first,id);
        GarageBindings.Unbind(console,second,id);
        GarageBindings.Bind(console,second,id,cart.VehicleId);
        Check(registry.AssignedTo(car,other.SteamId.Value) && !registry.AssignedTo(car,owner.SteamId.Value),
            "nonhost release, wrong original account and direct rebind preserve the first assignment");
        entitled = other;
        Check(seat.CanEnter(driver) && !seat.CanEnter(actor) && new BaseChair { GameObject = root }.CanEnter(actor),
            "opt-in driver seat admits assigned player only and leaves ordinary seats alone");
        Check(!seat.CanEnter(new Actor { Owner = other, Scene = Scene }),"different controller with same owner denied");
        driver.Health = 0;
        Check(!seat.CanEnter(driver),"dead driver denied");
        driver.Health = 100;
        other.IsActive = false;
        Check(!seat.CanEnter(driver),"inactive driver still in roster denied");
        other.IsActive = true;
        Game.ActiveScene = new Scene();
        try { Check(!seat.CanEnter(driver),"driver admission rejects a stale scene"); }
        finally { Game.ActiveScene = Scene; }
        var replacement = new GarageDriverSeat { GameObject = root };
        car.Seat = replacement;
        Check(!seat.CanEnter(driver) && !replacement.CanEnter(driver),"swapping chair invalidates both identities");
        car.Seat = seat;
        Guest(owner,first,"blocked");
        Status(other,"unshared");
        Guest(other,second,"granted");
        Status(owner,null);
        Status(other,"shared");
        Check(seat.CanEnter(actor) && seat.CanEnter(driver),"guest adds driver access without replacing owner");
        AccessSummary(other,"Pier Cart · A guest driver pass is active.");
        FindLabel(other," pier CART ","matched","active");
        FindLabel(other,"CHARIOT DU QUAI","matched","active");
        FindLabel(other,"Pier","blocked");
        FindLabel(owner,"Pier Cart","blocked");
        LabelCounts(owner,"Vehicle matches 0 · Active 0 · Parked 0");
        LabelCounts(owner,"No named vehicles.",titles:1);
        var formerMounts = ResourceLibrary.Mounted;
        var newMarker = new GarageVehicleMarker { GameObject = root, MapId = marker.MapId, VehicleKey = marker.VehicleKey,
            OwnerLabel = marker.OwnerLabel };
        IEnumerable<GameResource> ReplaceMarker()
        {
            if (Scene.Components.Remove(marker)) Scene.Components.Add(newMarker);
            foreach (var resource in formerMounts) yield return resource;
        }
        try
        {
            ResourceLibrary.Mounted = ReplaceMarker();
            AccessSummary(other,$"{cart.DisplayName} · A guest driver pass is active.");
            Check(Scene.Components.Contains(newMarker),"same-label marker replaced during discovery");
            Scene.Components.Remove(newMarker);
            Scene.Components.Add(marker);
            ResourceLibrary.Mounted = ReplaceMarker();
            FindLabel(other,"Pier Cart","unavailable");
            Scene.Components.Remove(newMarker);
            Scene.Components.Add(marker);
            ResourceLibrary.Mounted = ReplaceMarker();
            LabelCounts(other,"Vehicle label lookup unavailable.");
            Scene.Components.Remove(newMarker);
            Scene.Components.Add(marker);
            ResourceLibrary.Mounted = ReplaceMarker();
            LabelCounts(other,"Vehicle label lookup unavailable.",titles:1);
            Scene.Components.Remove(newMarker);
            Scene.Components.Add(marker);
            ResourceLibrary.Mounted = ReplaceMarker();
            ExactTitle(other,id,false,"");
            Check(Scene.Components.Contains(newMarker),"same-label replacement invalidates exact selection");
        }
        finally
        {
            ResourceLibrary.Mounted = formerMounts;
            Scene.Components.Remove(newMarker);
            if (!Scene.Components.Contains(marker)) Scene.Components.Add(marker);
        }
        AccessSummary(owner,"Accès à la conduite indisponible.",true);
        ExactTitle(other,id,false,"Pier Cart");
        Check(seat.CanEnter(actor),"private inspection leaves a valid pass active");
        seat.OwnerOnly = true;
        Check(!seat.CanEnter(actor) && seat.CanEnter(driver) && native.CanEnter(actor),
            "owner-only driver admission retires the guest without restricting ordinary passenger entry");
        seat.OwnerOnly = false;
        Check(!seat.CanEnter(actor),"removing owner-only does not restore retired access");
        AccessSummary(other,"Pier Cart · Guest passes allowed. No active pass.");
        Guest(other,second,"granted");
        seat.OwnerOnly = true;
        Locks(other,0,0,1,0,true);
        Status(other,"owner_only");
        Status(owner,null);
        Guest(other,second,"owner_only");
        AccessSummary(other,"Chariot du quai · Conduite réservée au propriétaire.",true);
        seat.OwnerOnly = false;
        Status(other,"unshared");
        Guest(other,second,"granted");
        Check(seat.CanEnter(actor),"fresh pass after owner-only ends");
        Send(owner,"locate_active","blocked",true);
        Send(other,"locate_active","near",true);
        Send(owner,"park","blocked",true);
        var candidate = additionalPlayers[nextGuest] = new Actor { Owner = nextGuest, Scene = Scene };
        var third = nextGuest.SteamId.ToString();
        seat.IsOccupied = true;
        Guest(other,third,"blocked");
        Status(other,"shared");
        seat.IsOccupied = false;
        Check(seat.CanEnter(actor) && !seat.CanEnter(candidate),"failed replacement preserves only previous guest");
        var grantId = Guid.NewGuid();
        Guest(other,third,"granted",nonce:grantId);
        Check(!seat.CanEnter(actor) && seat.CanEnter(candidate) && seat.CanEnter(driver),
            "successful replacement retires previous pass without changing owner");
        Send(nextGuest,"park","blocked",true);
        seat.IsOccupied = true;
        var revokeId = Guid.NewGuid();
        Guest(other,"","revoked",nonce:revokeId);
        Status(other,"unshared");
        Check(seat.IsOccupied,"revoke leaves the occupant seated");
        seat.IsOccupied = false;
        Check(!seat.CanEnter(candidate) && !seat.CanEnter(actor) && seat.CanEnter(driver),
            "guest revocation restores owner-only access");
        Guest(other,third,null,nonce:grantId);
        Status(other,"unshared");
        Check(!seat.CanEnter(candidate),"replayed grant cannot restore a revoked pass");
        additionalPlayers.Remove(nextGuest);
        Send(other,"check_park","park_ready",true);
        var checkId = garageReplies.Single().Item5;
        Guest(other,second,null,nonce:checkId);
        Check(!seat.CanEnter(actor),"garage check nonce cannot grant a pass");
        var freshGrant = Guid.NewGuid();
        Guest(other,second,"granted",nonce:freshGrant);
        Guest(other,"",null,nonce:revokeId);
        Time.NowDouble += 0.25;
        garageReplies.Clear();
        HandleGarage(other,"park",id,freshGrant);
        Check(garageReplies.Count == 0 && Rpc.Recipient == null && root.Enabled && parkedVehicles.Count == 0
            && seat.CanEnter(actor),"grant nonce cannot park the car and replayed revoke cannot remove a fresh pass");
        Scene.Components.Add(optInPassenger);
        optInPassenger.IsOccupied = true;
        Status(other,"shared");
        Scene.Components.Remove(optInPassenger);
        Scene.Components.Add(native);
        Status(other,"shared");
        car.Seat = native;
        Status(owner,null);
        Status(other,"unsupported_seat");
        car.Seat = seat;
        Scene.Components.Remove(native);
        Status(other,"unshared");
        Check(!seat.CanEnter(actor),"native driver replacement retires the pass even after restoring the original chair");
        Guest(other,second,"granted");
        car.Seat = null;
        Status(other,"unsupported_seat");
        Status(owner,null);
        car.Seat = seat;
        Status(other,"unshared");
        Guest(other,second,"granted");
        car.Seat = replacement;
        Status(other,"unshared");
        car.Seat = seat;
        Check(!seat.CanEnter(actor),"status lookup retires pass on changed chair even after restoration");
        Guest(other,second,"granted");
        var mountedVehicles = ResourceLibrary.Mounted;
        var roomSession = sessions[other.Id];
        IEnumerable<GameResource> ReplaceRoomSession()
        {
            sessions[other.Id] = new Session { Owner = other };
            foreach (var model in mountedVehicles) yield return model;
        }
        try
        {
            ResourceLibrary.Mounted = ReplaceRoomSession();
            GarageRoom(other);
            Check(!ReferenceEquals(roomSession,sessions[other.Id]),"garage room rechecks admission after discovery");
        }
        finally
        {
            sessions[other.Id] = roomSession;
            ResourceLibrary.Mounted = mountedVehicles;
        }
        try
        {
            ResourceLibrary.Mounted = [];
            GarageRoom(other);
            Guest(other,second,"unavailable");
            Status(other,"shared");
            Guest(other,"","revoked");
        }
        finally { ResourceLibrary.Mounted = mountedVehicles; }
        Status(other,"unshared");
        Check(!seat.CanEnter(actor),"revocation while catalog is unavailable survives restored approval");
        Guest(other,second,"granted");
        // An occupied bound vehicle can explain the refusal only to its assigned account.
        seat.IsOccupied = true;
        Send(owner,"park","blocked",true);
        Send(other,"park","occupied",true,visible:false);
        seat.IsOccupied = false;
        const string passOverride = "darkrp/maps/qa.garage.json";
        Check(!FileSystem.Data.FileExists(passOverride),"parking limit fixture starts without a map override");
        void ParkingCap(int cap)
        {
            FileSystem.Data[passOverride] = "{\"MaxParkedVehicles\":" + cap + "}";
            Check(RpConfig.SelectMap(map.MapName) && RpConfig.Current.MaxParkedVehicles == cap,"apply parking cap " + cap);
        }
        void RestoreParkingCap()
        {
            FileSystem.Data.Remove(passOverride);
            Check(RpConfig.SelectMap(map.MapName) && RpConfig.Current.MaxParkedVehicles == 32,"restore parking default");
        }
        try
        {
            ParkingCap(1);
            root.OnEnabledChange = _ => ParkingCap(0);
            Send(other,"park","unavailable",true,visible:false);
            Check(RpConfig.Current.MaxParkedVehicles == 0 && parkedVehicles.Count == 0 && root.Enabled,
                "policy replacement during disable rolls back the pending car");
            Send(other,"check_park","limit",true);
            Send(other,"park","limit",true);
            ParkingCap(1);
            Send(other,"park","parked",false);
        }
        finally { RestoreParkingCap(); }
        var previewLimit = LimitsSystem.MaxVehicles;
        try
        {
            LimitsSystem.MaxVehicles = -1;
            RestoreParkingCap();
            var parkingPolicy = RpConfig.Current;
            var parkedBeforePreview = parkedVehicles.ToArray();
            string ParkingPreview(string json)
            {
                FileSystem.Data[passOverride] = json;
                var index = Log.Lines.Count;
                var before = (replies.Count,guestReplies.Count,garageReplies.Count,LocalStore.Writes.Count);
                RpConfig.PreviewCommand(other);
                Check(Log.Lines.Count == index,"garage preview ignores remote callers");
                RpConfig.PreviewCommand(console);
                Check(ReferenceEquals(parkingPolicy,RpConfig.Current) && parkedVehicles.SequenceEqual(parkedBeforePreview)
                    && !root.Enabled && FileSystem.Data[passOverride] == json
                    && before == (replies.Count,guestReplies.Count,garageReplies.Count,LocalStore.Writes.Count),
                    "garage preview leaves the active settings and parked vehicle untouched");
                return Log.Lines.Skip(index).Single();
            }
            LimitsSystem.MaxVehicles = 4;
            const string masked = """{"MaxParkedVehicles":6}""";
            var bounded = ParkingPreview(masked);
            Check(bounded.Contains("sandbox.limit.vehicles fell from unlimited to 4 since settings reload. Parking at last reload 32.")
                && bounded.Contains("Effective parking now 4, after reload 4 (active cap 4).")
                && !bounded.Contains("The lower MaxParkedVehicles limit"),"active cap already bounds the pending parking limit");
            FileSystem.Data[passOverride] = "{";
            RpConfig.ReloadCommand(console);
            Check(ParkingPreview(masked) == bounded,"failed reload and repeated preview preserve the unlimited baseline");
            var reduced = ParkingPreview("""{"MaxParkedVehicles":2,"MaxGarageGrantsPerAdmission":2,"Modules":{"GarageSessionPasses":false,"GarageTenMinutePasses":false}}""").Split('\n');
            Check(reduced[0].Contains("Effective parking now 4, after reload 2 (active cap 4).")
                && reduced[0].Contains("New guest driver grants limited to 2-minute passes.")
                && reduced[0].Split("Existing passes keep their original duration.").Length == 2
                && reduced.Skip(1).SequenceEqual(["MaxGarageGrantsPerAdmission 1024 -> 2","MaxParkedVehicles 32 -> 2",
                    "Modules.GarageSessionPasses True -> False","Modules.GarageTenMinutePasses True -> False"]),
                "combined candidate separates effective parking and one retention notice from the ordered changes");
            var doctorStart = Log.Lines.Count;
            RpConfig.DoctorCommand(other,"garage","preview");
            RpConfig.DoctorCommand(console,"garage","preview");
            var garageRows = Log.Lines.Skip(doctorStart).Single().Split('\n');
            Check(garageRows[0] == "Garage policy dry run valid, not applied"
                && garageRows[1] == "Active · New grants · 2-minute = True, 10-minute = True, session = True · MaxGarageGrantsPerAdmission = 1024 · MaxParkedVehicles = 32 (ceiling after active limit = 4)"
                && garageRows[2] == "Proposed · New grants · 2-minute = True, 10-minute = False, session = False · MaxGarageGrantsPerAdmission = 2 · MaxParkedVehicles = 2 (ceiling after active limit = 2)"
                && ReferenceEquals(parkingPolicy,RpConfig.Current) && parkedVehicles.SequenceEqual(parkedBeforePreview)
                && !root.Enabled,"only the operator sees garage policy differences without loading them or retrieving the car");
            Check(ParkingPreview("""{"MaxParkedVehicles":0}""").Contains("Effective parking now 4, after reload 0 (active cap 4)."),
                "zero blocks future parking");
            RestoreParkingCap();
            parkingPolicy = RpConfig.Current;
            Check(!ParkingPreview(masked).Contains("Effective parking now"),"successful reload resets the active cap baseline");
            LimitsSystem.MaxVehicles = -1;
            Check(!ParkingPreview("{}").Contains("sandbox.limit.vehicles fell"),"relaxing the active limit needs no warning");
        }
        finally
        {
            LimitsSystem.MaxVehicles = previewLimit;
            RestoreParkingCap();
        }
        AccessSummary(other,"Pier Cart · Driving unavailable while parked.");
        FindLabel(other,"Chariot du quai","matched","parked");
        FindLabel(owner,"Chariot du quai","blocked");
        AccessSummary(other,"Chariot du quai · Conduite indisponible pendant le stationnement.",true);
        AccessSummary(owner,"Driver access unavailable.");
        Status(other,"shared");
        Status(owner,null);
        Check(!seat.CanEnter(driver) && !seat.CanEnter(actor),"parked driver seat is inaccessible to owner and guest");
        PreviewRelease(owner,first,null);
        PreviewRelease(console,second,releaseDenied);
        PreviewRelease(console,first,"Vehicle parked. Retrieve it before release.");
        GarageBindings.Unbind(console,first,id);
        Check(registry.AssignedTo(car,other.SteamId.Value),"parked assignment cannot be released");
        var retiredAdmission = GarageSession(other);
        CloseProfile(other);
        Connection.All.Remove(other);
        var fresh = new Connection { SteamId = other.SteamId, Id = other.Id };
        Connection.All.Add(fresh);
        var rejoined = additionalPlayers[fresh] = new Actor { Owner = fresh, Scene = Scene };
        Check(OpenProfile(fresh),"bound garage owner rejoined");
        var retiredReference = Guid.NewGuid();
        NotifyGarageGuestGrant(other,retiredAdmission,10,retiredReference);
        NotifyGarageGuestGrant(fresh,retiredAdmission,10,retiredReference);
        Check(retiredAdmission != null && GarageSession(fresh) != null && guestGrants.Count == 0 && Rpc.Recipient == null,
            "a delayed notice cannot move from the retired connection to its same-ID replacement");
        entitled = fresh;
        Send(owner,"retrieve","blocked",false);
        Send(fresh,"list","list",false);
        Status(fresh,"unshared");
        var retainedCar = parkedVehicles[root.Id];
        try
        {
            ParkingCap(0);
            GarageRoom(fresh,1,0);
            Send(fresh,"list","list",false);
            Check(ReferenceEquals(retainedCar,parkedVehicles[root.Id]),"lower cap retains the exact parked record");
            Send(fresh,"check_retrieve","retrieve_ready",false);
            Send(fresh,"retrieve","retrieved",true);
        }
        finally { RestoreParkingCap(); }
        Check(!seat.CanEnter(driver) && seat.CanEnter(rejoined),"recycled connection ID cannot revive retired driver");
        PreviewRelease(console,first,releaseReady);
        Guest(fresh,second,"granted",timed:true);
        var releaseNotices = guestRevocations.Count;
        var ownerNotices = assignmentNotices.Count;
        var releaseIndex = Scene.Components.IndexOf(root);
        Scene.Components[releaseIndex] = new GameObject(Scene) { Id = root.Id };
        try
        {
            PreviewRelease(console,first,releaseDenied);
            GarageBindings.Unbind(console,first,id);
            Check(Log.Lines[^1] == releaseDenied && registry.AssignedTo(car,fresh.SteamId.Value),
                "an earlier release check cannot authorize a replacement root with the same ID");
        }
        finally { Scene.Components[releaseIndex] = root; }
        PreviewRelease(console,first,releaseReady + revokeImpact);
        seat.IsOccupied = true;
        PreviewRelease(console,first,"Vehicle occupied. Wait for all occupants to leave.");
        GarageBindings.Unbind(console,first,id);
        seat.IsOccupied = false;
        Check(registry.AssignedTo(car,fresh.SteamId.Value),"occupied assignment cannot be released");
        PreviewRelease(console,first,releaseReady + revokeImpact);
        Check(guestRevocations.Count == releaseNotices && assignmentNotices.Count == ownerNotices,
            "occupied or stale release checks cannot notify the owner or guest");
        GarageBindings.Unbind(console,first,id);
        Check(!registry.AssignedTo(car,fresh.SteamId.Value) && Log.Lines[^1] == "Garage assignment released for this scene.",
            "only a fresh explicit release removes the empty binding");
        GarageBindings.Unbind(console,first,id);
        Check(guestRevocations.Skip(releaseNotices).Single() == (owner,owner.Id)
            && assignmentNotices.Skip(ownerNotices).Single() == (fresh,fresh.Id,false) && Rpc.Recipient == null,
            "manual release revokes the live timed guest once, including replay");
        Check(seat.CanEnter(actor),"manual release restores native driver admission");
        entitled = null;
        var bindNotices = assignmentNotices.Count;
        GarageBindings.Bind(fresh,second,id,cart.VehicleId);
        var bindLogs = Log.Lines.Count;
        GarageBindings.CheckBind(fresh,second,id,cart.VehicleId);
        Check(Log.Lines.Count == bindLogs && registry.DriverAssignment(car) == null,"nonhost cannot preview a binding");
        void PreviewBind(string model,string expected)
        {
            var prior = Log.Lines.Count;
            GarageBindings.CheckBind(console,second,id,model);
            Check(Log.Lines.Count == prior+1 && Log.Lines[^1] == expected && registry.DriverAssignment(car) == null,
                "binding preview reports fixed guidance and creates no assignment");
        }
        seat.IsOccupied = true;
        PreviewBind(cart.VehicleId,"Vehicle occupied. Wait for all occupants to leave.");
        seat.IsOccupied = false;
        PreviewBind("fleet.free","Vehicle model unapproved. Check the exact model ID, unique path and positive price approval.");
        GarageBindings.Bind(console,second,id,"fleet.free");
        Send(fresh,"list","list",true);
        Send(owner,"list","list",true);
        const string bindReady = "Garage binding check passed. No changes made. Use rp_garage_bind to recheck and assign.";
        const string bindFull = "Vehicle capacity reached. Free a slot on the receiving account.";
        const string lastSlot = " Active slots remaining after assignment · 0.";
        LimitsSystem.MaxVehicles = -1;
        PreviewBind(cart.VehicleId,bindReady + " Active slots after assignment remain unlimited.");
        LimitsSystem.MaxVehicles = 1;
        PreviewBind(cart.VehicleId,bindReady + lastSlot);
        var competingRoot = new GameObject(Scene);
        var competingCar = new FourWheelVehicle { GameObject = competingRoot };
        Scene.Components.AddRange([competingRoot,competingCar]);
        Scene.Ledger.Owners.Add(competingRoot,owner);
        LimitsSystem.MaxVehicles = 3;
        PreviewBind(cart.VehicleId,bindReady + " Active slots remaining after assignment · 1.");
        LimitsSystem.MaxVehicles = 1;
        GarageBindings.Bind(console,second,id,cart.VehicleId);
        Check(Log.Lines[^1] == bindFull && registry.DriverAssignment(car) == null && seat.CanEnter(rejoined),
            "commit recounts the attributed car that arrived after preview and retains native entry");
        PreviewBind(cart.VehicleId,bindFull);
        Scene.Ledger.Owners.Remove(competingRoot);
        Scene.Components.Remove(competingCar);
        Scene.Components.Remove(competingRoot);
        Check(registry.DriverAssignment(car) == null && assignmentNotices.Count == bindNotices,
            "previews and denied binds stay silent even after capacity becomes available");
        GarageRoom(owner,1,1);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner),"typed capacity selects the owner before the first assignment");
            GarageBindings.Bind(console,second,id,cart.VehicleId);
        };
        try
        {
            GarageRoom(owner);
            Check(Rpc.OnNextRecipient == null,"first assignment retires the previously free active slot");
        }
        finally { Rpc.OnNextRecipient = null; }
        GarageRoom(owner,0,1);
        Check(registry.AssignedTo(car,owner.SteamId.Value) && assignmentNotices.Skip(bindNotices).Single() == (owner,owner.Id,true)
            && Rpc.Recipient == null,"explicit bind takes the final free slot and privately informs the receiving owner");
        GarageBindings.Bind(console,second,id,cart.VehicleId);
        Check(assignmentNotices.Count == bindNotices + 1,"duplicate bind cannot repeat the notice");
        LimitsSystem.MaxVehicles = entryLimit;
        entitled = owner;
        GarageBindings.Unbind(console,first,id);
        Send(fresh,"park","blocked",true);
        Send(owner,"list","list",true);
        Check(registry.AssignedTo(car,owner.SteamId.Value) && Scene.Ledger.Owners.Count == 0,
            "explicit reassignment survives stale release without granting ledger ownership");
        Guest(owner,first,"granted");
        Check(seat.CanEnter(rejoined),"guest admitted on current connection");
        var beforeLeaving = endedPasses.Count;
        void GuestLeft() => ((Global.IConnectionEvents)registry).OnPlayerLeft(new PlayerData { Network = rejoined });
        GuestLeft();
        GuestLeft();
        Status(owner,"unshared");
        Check(!seat.CanEnter(rejoined) && endedPasses.Skip(beforeLeaving).Single() == (owner,owner.Id)
            && Rpc.Recipient == null,"departure before roster removal informs only the owner once");
        Guest(owner,first,"granted");
        void RequirePassOptIn(bool enabled)
        {
            if (enabled) FileSystem.Data[passOverride] = """{"Modules":{"GarageIncomingOptIn":true}}""";
            else FileSystem.Data.Remove(passOverride);
            Check(RpConfig.SelectMap(map.MapName) && RpConfig.Current.Enabled("GarageIncomingOptIn") == enabled,
                "incoming default follows the selected garage map");
        }
        RequirePassOptIn(true);
        IncomingSnapshot(fresh,"none");
        Check(seat.CanEnter(rejoined),"opt-in policy does not revoke an existing grant");
        Incoming(fresh,true,true);
        RequirePassOptIn(false);
        RequirePassOptIn(true);
        IncomingSnapshot(fresh,"all");
        IncomingSource(fresh,"all",true);
        Incoming(fresh,false,false);
        Check(seat.CanEnter(rejoined),"declining future grants keeps current access");
        RequirePassOptIn(false);
        Incoming(fresh,null,false,french:true,personal:true);
        var resetPause = PauseIncoming(fresh,command:true);
        var beforeReset = (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count);
        Time.NowDouble += 0.125;
        ResetIncomingGaragePasses(false);
        Check(beforeReset == (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count)
            && sessions[fresh.Id].NextRequest == resetPause + 0.25,"throttled reset cannot widen the underlying preference");
        Time.NowDouble = resetPause + 0.25;
        GarageIncomingCommand();
        Check(replies.Skip(beforeReset.Item1).Single() == ReplyStatus(fresh)
            + "Incoming driver passes this session: paused · 300 s remaining (personal choice · declined). Existing passes are unchanged."
            && recipients.Last() == (fresh,fresh.Id),"paused status still identifies the explicit decline");
        IncomingSource(fresh,"none",true,300);
        Time.NowDouble = resetPause + 1;
        GarageIncomingCommand("default","en");
        Check(replies.Count == beforeReset.Item1 + 2 && replies.Last() == ReplyStatus(fresh)
            + "Incoming driver passes this session: paused · 299 s remaining (server default · allowed). Existing passes are unchanged."
            && recipients.Last() == (fresh,fresh.Id) && Rpc.Recipient == null,"deliberate reset retains the original pause deadline");
        IncomingSource(fresh,"all",false,299);
        RequirePassOptIn(true);
        IncomingSource(fresh,"none",false,299);
        Time.NowDouble = resetPause + 299;
        var resetRead = Guid.NewGuid();
        Rpc.Caller = fresh;
        RequestIncomingBreak(resetRead);
        Check(incomingBreaks.Single() == (fresh,fresh.Id,resetRead,1,"none") && seat.CanEnter(rejoined),
            "reset follows the reloaded default without revoking or restarting the break");
        incomingBreaks.Clear();
        Time.NowDouble = resetPause + 299.75;
        Incoming(fresh,null,false);
        Incoming(fresh,true,true);
        CloseProfile(fresh);
        additionalPlayers.Remove(fresh);
        Connection.All.Remove(fresh);
        GuestLeft();
        Check(endedPasses.Count == beforeLeaving + 2 && endedPasses.Last() == (owner,owner.Id),
            "departure after profile cleanup still notifies the current owner");
        Guest(owner,first,"blocked");
        Connection.All.Add(other);
        Check(OpenProfile(other),"garage observer restored");
        IncomingSnapshot(fresh,null);
        IncomingSource(fresh,null);
        IncomingSource(other,"none");
        IncomingSnapshot(other,"none");
        Guest(owner,first,"blocked");
        PauseIncoming(other);
        Time.NowDouble += 0.25;
        Rpc.Caller = other;
        ResumeIncomingGaragePasses(false);
        IncomingSnapshot(other,"none");
        RequirePassOptIn(false);
        IncomingSnapshot(other,"all");
        Incoming(other,null,true);
        Status(owner,"unshared");
        Check(!seat.CanEnter(driver),"same account and GUID on a replacement session cannot inherit guest access");
        Guest(owner,first,"granted");
        Check(seat.CanEnter(driver),"fresh explicit grant after rejoin");
        other.IsActive = false;
        Guest(owner,"","revoked");
        Status(owner,"unshared");
        other.IsActive = true;
        Check(!seat.CanEnter(driver) && seat.CanEnter(actor),"offline guest revocation survives restored activity");
        Guest(owner,first,"granted");
        var reassignmentNotices = guestRevocations.Count;
        var transferNotices = assignmentNotices.Count;
        var checkedAssignment = registry.DriverAssignment(car);
        GarageBindings.CheckReassign(console,second,third,id);
        Check(Log.Lines[^1] == "Garage reassignment check passed. No changes made. Use rp_garage_reassign to recheck and transfer." + revokeImpact + lastSlot
            && ReferenceEquals(checkedAssignment,registry.DriverAssignment(car)) && seat.CanEnter(driver),
            "dry run preserves exact manual assignment and guest");
        seat.IsOccupied = true;
        GarageBindings.Reassign(console,second,third,id);
        Check(Log.Lines[^1] == "Vehicle occupied. Wait for all occupants to leave.",
            "real transfer checks new occupancy after successful preview");
        Check(seat.IsOccupied && registry.AssignedTo(car,owner.SteamId.Value),"occupied transfer preserves driver and owner");
        seat.IsOccupied = false;
        GarageBindings.Reassign(console,first,third,id);
        GarageBindings.Reassign(owner,second,third,id);
        LimitsSystem.MaxVehicles = 0;
        GarageBindings.CheckReassign(console,second,third,id);
        Check(Log.Lines[^1] == "Vehicle capacity reached. Free a slot on the receiving account."
            && ReferenceEquals(checkedAssignment,registry.DriverAssignment(car)),"capacity preview preserves binding");
        GarageBindings.Reassign(console,second,third,id);
        LimitsSystem.MaxVehicles = 1;
        Check(registry.AssignedTo(car,owner.SteamId.Value) && seat.CanEnter(driver),
            "stale owner, non-console and full target retain the guest pass");
        string peerId = null;
        LockGuest(owner,true,"locked",vehicle:id);
        Check(guestRevocations.Count == reassignmentNotices && assignmentNotices.Count == transferNotices,
            "previews and refused transfers send no ownership or revocation notices");
        GarageBindings.Reassign(console,second,third,id);
        Check(registry.AssignedTo(car,nextGuest.SteamId.Value) && !registry.AssignedTo(car,owner.SteamId.Value)
            && !seat.CanEnter(driver) && !seat.CanEnter(actor) && Scene.Ledger.Owners.Count == 0,
            "last assignment slot changes only the explicit owner without carrying over guest admission");
        GarageBindings.Reassign(console,second,third,id);
        Check(guestRevocations.Skip(reassignmentNotices).Single() == (other,other.Id) && Rpc.Recipient == null
            && assignmentNotices.Skip(transferNotices).SequenceEqual([(nextGuest,nextGuest.Id,true),(owner,owner.Id,false)]),
            "transfer privately revokes the locked session guest exactly once despite replay");
        Status(nextGuest,"unshared");
        Guest(nextGuest,first,"granted");
        var promotionNotices = assignmentNotices.Count;
        GarageBindings.Reassign(console,third,first,id);
        Check(registry.AssignedTo(car,other.SteamId.Value) && guestRevocations.Count == reassignmentNotices + 1
            && assignmentNotices.Skip(promotionNotices).SequenceEqual([(other,other.Id,true),(nextGuest,nextGuest.Id,false)])
            && Rpc.Recipient == null,"guest becoming owner gets one assignment notice and no revocation");
        Guest(other,third,"granted");
        var staleRecipientIndex = Connection.All.IndexOf(nextGuest);
        Connection.All[staleRecipientIndex] = new Connection { SteamId = nextGuest.SteamId, Id = nextGuest.Id };
        try { GarageBindings.Unbind(console,first,id); }
        finally { Connection.All[staleRecipientIndex] = nextGuest; }
        Check(registry.DriverAssignment(car) == null && guestRevocations.Count == reassignmentNotices + 1
            && assignmentNotices.Skip(promotionNotices + 2).Single() == (other,other.Id,false),
            "committed release cannot notify the retired guest or a same-ID replacement");
        LimitsSystem.MaxVehicles = entryLimit;
        void SilentBind(string reason)
        {
            var count = assignmentNotices.Count;
            GarageBindings.Bind(console,first,id,cart.VehicleId);
            Check(registry.AssignedTo(car,other.SteamId.Value) && assignmentNotices.Count == count && Rpc.Recipient == null,
                "manual bind commits without a delivered notice for " + reason);
        }
        other.IsActive = false;
        try { SilentBind("offline owner"); }
        finally { other.IsActive = true; }
        GarageBindings.Unbind(console,first,id);
        var duplicateOwner = new Connection { Id = Guid.NewGuid(), SteamId = other.SteamId, IsActive = true };
        Connection.All.Add(duplicateOwner);
        try { SilentBind("ambiguous owner"); }
        finally { Connection.All.Remove(duplicateOwner); }
        GarageBindings.Unbind(console,first,id);
        var bindSession = sessions[other.Id];
        try
        {
            ResourceLibrary.Mounted = ReplaceRoomSession();
            SilentBind("admission replaced during discovery");
            Check(!ReferenceEquals(bindSession,sessions[other.Id]),"bind exercised admission turnover");
        }
        finally
        {
            ResourceLibrary.Mounted = mountedVehicles;
            sessions[other.Id] = bindSession;
        }
        GarageBindings.Unbind(console,first,id);
        var attempts = 0;
        beforeAssignmentNotice = () => { attempts++; throw new InvalidOperationException(); };
        try { SilentBind("failed private delivery"); }
        finally { beforeAssignmentNotice = null; }
        Check(attempts == 1,"assignment notification failure is isolated without retry");
        GarageBindings.Unbind(console,first,id);
        var startupNotices = assignmentNotices.Count;
        registry.Dispose();
        Check(RpConfig.SelectMap(map.MapName),"garage repair uses validated map settings");
        GarageBindings FailedStartup()
        {
            FileSystem.Data[path] = "{";
            var retry = new GarageBindings(Scene);
            ((ISceneStartup)retry).OnHostInitialize();
            Check(retry.StartupUpdate == null && !retry.AssignedTo(car,other.SteamId.Value),
                "invalid startup file never schedules a partial assignment");
            FileSystem.Data[path] = json;
            return retry;
        }
        FileSystem.Data[path] = json;
        var queued = new GarageBindings(Scene);
        ((ISceneStartup)queued).OnHostInitialize();
        var passenger = new GarageDriverSeat { GameObject = root };
        Check(queued.StartupUpdate != null && !seat.CanEnter(driver) && !seat.CanEnter(actor)
            && passenger.CanEnter(actor),"pending assignment reserves only the authored driver chair");
        GarageRoom(other);
        queued.StartupUpdate();
        Check(seat.CanEnter(driver) && !seat.CanEnter(actor) && assignmentNotices.Count == startupNotices,
            "first update publishes driver restriction without manual notices");
        queued.Dispose();
        var repair = FailedStartup();
        Check(seat.CanEnter(actor),"failed startup does not reserve the driver seat");
        GarageBindings.Apply(other);
        Check(!repair.AssignedTo(car,other.SteamId.Value),"nonhost cannot apply corrected file");
        seat.IsOccupied = true;
        GarageBindings.Apply(console);
        Check(!repair.AssignedTo(car,other.SteamId.Value),"occupied repair refused");
        seat.IsOccupied = false;
        GarageBindings.Apply(console);
        Check(repair.AssignedTo(car,other.SteamId.Value),"corrected repair succeeds after passenger leaves");
        FileSystem.Data[path] = json.Replace(first,second);
        GarageBindings.Apply(console);
        Check(repair.AssignedTo(car,other.SteamId.Value) && !repair.AssignedTo(car,owner.SteamId.Value)
            && Log.Lines[^1].StartsWith("No failed startup plan"),"applied startup cannot be replaced");
        repair.Dispose();
        var manual = FailedStartup();
        GarageBindings.Bind(console,second,id,cart.VehicleId);
        GarageBindings.Apply(console);
        Check(manual.AssignedTo(car,owner.SteamId.Value),"manual binding survives repair request");
        GarageBindings.Unbind(console,second,id);
        GarageBindings.Apply(console);
        Check(!manual.AssignedTo(car,owner.SteamId.Value) && !manual.AssignedTo(car,other.SteamId.Value),
            "manual release does not restore startup repair eligibility");
        manual.Dispose();
        FileSystem.Data.Remove(path);

        // Each driver owns one car and borrows the other's. Returning and revoking must affect opposite passes.
        var peerRoot = new GameObject(Scene);
        var peerSeat = new GarageDriverSeat { GameObject = peerRoot };
        var peerCar = new FourWheelVehicle { GameObject = peerRoot, Seat = peerSeat };
        Scene.Components.AddRange([peerRoot,peerCar,peerSeat,new Rigidbody { GameObject = peerRoot },
            new SkinnedModelRenderer { GameObject = peerRoot, Model = new(cart.Model) }]);
        var spareRoot = new GameObject(Scene);
        var spareSeat = new GarageDriverSeat { GameObject = spareRoot };
        var spareCar = new FourWheelVehicle { GameObject = spareRoot, Seat = spareSeat };
        Scene.Components.AddRange([spareRoot,spareCar,spareSeat,new Rigidbody { GameObject = spareRoot },
            new SkinnedModelRenderer { GameObject = spareRoot, Model = new(cart.Model) }]);
        GameObject AddNamedCar(string key,string name,string french)
        {
            var go = new GameObject(Scene);
            var chair = new GarageDriverSeat { GameObject = go };
            Scene.Components.AddRange([go,chair,new FourWheelVehicle { GameObject = go, Seat = chair },
                new Rigidbody { GameObject = go },new SkinnedModelRenderer { GameObject = go, Model = new(cart.Model) },
                new GarageVehicleMarker { GameObject = go, MapId = map.MapName, VehicleKey = key,
                    OwnerLabel = name, FrenchOwnerLabel = french }]);
            Scene.Ledger.Owners.Add(go,other);
            return go;
        }
        var titleCars = new[] { AddNamedCar("qa.west","West","Ouest"), AddNamedCar("qa.east","East","") };
        var seatRoots = new[] { root, peerRoot, titleCars[0], titleCars[1] };
        var originalPassengers = seatRoots.SelectMany(go => new[] {
            new BaseChair { GameObject = go }, new BaseChair { GameObject = go }
        }).ToArray();
        Scene.Components.AddRange(originalPassengers);
        var pair = new GarageBindings(Scene);
        ((ISceneStartup)pair).OnHostInitialize();
        peerId = peerRoot.Id.ToString("N");
        var spareId = spareRoot.Id.ToString("N");
        var labelLimit = LimitsSystem.MaxVehicles;
        try
        {
            LimitsSystem.MaxVehicles = 3; // West, East and the primary cart.
            GarageBindings.Bind(console,first,id,cart.VehicleId);
            Check(pair.AssignedTo(car,other.SteamId.Value),"primary label cart bound alongside West and East");
        }
        finally { LimitsSystem.MaxVehicles = labelLimit; }
        var secondMarker = new GarageVehicleMarker { GameObject = spareRoot, MapId = map.MapName,
            VehicleKey = "qa.spare", OwnerLabel = "Spare", FrenchOwnerLabel = "Pier Cart" };
        Scene.Components.Add(secondMarker);
        Scene.Ledger.Owners.Add(spareRoot,other);
        FindLabel(other,"Pier Cart","ambiguous");
        LabelCounts(other,"Vehicle matches 2 · Active 2 · Parked 0");
        spareRoot.Enabled = false;
        parkedVehicles.Add(spareRoot.Id,new(other.SteamId.Value,spareCar,cart.VehicleId,cart.Model,
            spareRoot.WorldTransform,spareRoot.GetBounds(),[spareRoot]));
        var originalTitleRecord = parkedVehicles[spareRoot.Id];
        var replacementTitleRecord = originalTitleRecord with { };
        void CountTitles(Connection who,string text,(int Active,int Parked)? expected,Action change = null)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = who;
            var nonce = Guid.NewGuid();
            var prior = (replies.Count,recipients.Count,garageReplies.Count,modelChoices.Count,parkedVehicles.Count);
            garageLabelCounts.Clear();
            if (change != null) Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,who),"title counts select only the requesting owner");
                change();
            };
            try
            {
                ReadGarageLabelCounts(text,Guid.Empty);
                ReadGarageLabelCounts(text,nonce);
                ReadGarageLabelCounts(text,Guid.NewGuid());
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && prior == (replies.Count,recipients.Count,garageReplies.Count,modelChoices.Count,parkedVehicles.Count)
                    && (expected is { } counts
                        ? garageLabelCounts.Single() == (who,who.Id,nonce,counts.Active,counts.Parked)
                        : garageLabelCounts.Count == 0),"one current private title count or silence without selection or text");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        CountTitles(other,"Pier Cart",(1,1));
        CountTitles(other,"Chariot du quai",(1,0));
        CountTitles(owner,"Pier Cart",(0,0));
        CountTitles(other,"Missing",(0,0));
        CountTitles(other,null,null);
        CountTitles(other,"Pier\tCart",null);
        try
        {
            CountTitles(other,"Pier Cart",null,() => parkedVehicles[spareRoot.Id] = replacementTitleRecord);
            Check(ReferenceEquals(parkedVehicles[spareRoot.Id],replacementTitleRecord),
                "equal active and parked counts cannot revive a retired parking record");
            CountTitles(other,"Pier Cart",(1,1));
            CountTitles(other,"Pier Cart",null,() => secondMarker.FrenchOwnerLabel = "Depot");
            CountTitles(other,"Pier Cart",(1,0));
        }
        finally { secondMarker.FrenchOwnerLabel = "Pier Cart"; parkedVehicles[spareRoot.Id] = originalTitleRecord; }
        var titleOutput = (replies.Count,recipients.Count,garageReplies.Count,modelChoices.Count);
        Time.NowDouble += 0.25;
        Rpc.Caller = other;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other),"ordinary title summary selects the owner");
            parkedVehicles[spareRoot.Id] = replacementTitleRecord;
        };
        try
        {
            ReadGarageLabelMatches("Pier Cart",true);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && titleOutput == (replies.Count,recipients.Count,garageReplies.Count,modelChoices.Count)
                && ReferenceEquals(parkedVehicles[spareRoot.Id],replacementTitleRecord),
                "same totals cannot validate a summary captured against a retired parked record");
            LabelCounts(other,"Véhicules correspondants 2 · En activité 1 · Stationnés 1",true);
        }
        finally { Rpc.OnNextRecipient = null; parkedVehicles[spareRoot.Id] = originalTitleRecord; }
        secondMarker.OwnerLabel = "Pier Cart";
        secondMarker.FrenchOwnerLabel = "";
        var scopedId = Guid.NewGuid();
        FindLabel(other,"Pier Cart","ambiguous");
        FindLabel(other,"Pier Cart","matched","active","find_label_active",nonce:scopedId);
        FindLabel(other,"Pier Cart",null,action:"find_label_parked",nonce:scopedId);
        FindLabel(other,"Pier Cart",null,action:"find_label_active",nonce:Guid.Empty);
        FindLabel(other,"Pier Cart","matched","parked","find_label_parked",spareId);
        FindLabel(owner,"Pier Cart","blocked",action:"find_label_active");
        FindLabel(owner,"Pier Cart","blocked",action:"find_label_parked");
        FindLabel(other,"East","blocked",action:"find_label_parked");
        // The bound cart and the two attributed carts share a model but only the spare is parked.
        FindLabel(other,cart.VehicleId,"ambiguous",action:"find_model_active");
        FindLabel(other,cart.VehicleId,"matched","parked","find_model_parked",spareId);
        FindLabel(owner,cart.VehicleId,"blocked",action:"find_model_active");
        FindLabel(owner,cart.VehicleId,"blocked",action:"find_model_parked");
        FindLabel(other,cart.VehicleId.ToUpperInvariant(),"blocked",action:"find_model_parked");
        Scene.Components.Remove(secondMarker);
        try { FindLabel(other,cart.VehicleId,"matched","parked","find_model_parked",spareId); }
        finally { Scene.Components.Add(secondMarker); }
        var eastMarker = titleCars[1].GetComponent<GarageVehicleMarker>(true);
        eastMarker.OwnerLabel = "Pier Cart";
        FindLabel(other,"Pier Cart","ambiguous",action:"find_label_active");
        FindLabel(other,"Pier Cart","matched","parked","find_label_parked",spareId);
        eastMarker.OwnerLabel = "East";
        void RetireTitlePage(int page,Action change,string exactTitle = null)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = other;
            var output = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,modelChoices.Count);
            var parking = parkedVehicles.ToArray();
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,other),"ordinary title page selects the current owner");
                change();
            };
            try
            {
                if (exactTitle == null) ReadGarageTitles(page,false);
                else ReadGarageLabelPage(exactTitle,page,false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && output == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,modelChoices.Count)
                    && parkedVehicles.SequenceEqual(parking),"retired title page sends no text or choice and preserves parking");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        try
        {
            RetireTitlePage(2,() => eastMarker.OwnerLabel = "Zenith");
            LabelCounts(other,"Vehicle titles · 2/2\nZenith · Active",titles:2);
        }
        finally { eastMarker.OwnerLabel = "East"; }
        LabelCounts(other,"Vehicle titles · 1/2\nEast · Active\nPier Cart · Active\nPier Cart · Parked",titles:1);
        LabelCounts(other,"Vehicle titles · 2/2\nWest · Active",titles:2);
        LabelCounts(other,"Noms des véhicules · 1/2\nChariot du quai · En activité\nEast · En activité\nOuest · En activité",true,1);
        LabelCounts(other,"Noms des véhicules · 2/2\nPier Cart · Stationné",true,2);
        var north = new GarageVehicleMarker { GameObject = peerRoot, MapId = map.MapName,
            VehicleKey = "qa.north", OwnerLabel = "North" };
        var titleMounts = ResourceLibrary.Mounted;
        var savedSpare = parkedVehicles[spareRoot.Id];
        var revisedSpare = savedSpare with { };
        IEnumerable<GameResource> SwapParkedTitle()
        {
            parkedVehicles[spareRoot.Id] = revisedSpare;
            foreach (var resource in titleMounts) yield return resource;
        }
        void CheckGarageChoices(Connection who,Action<Guid> read,string[] expected)
        {
            Rpc.Caller = who;
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var prior = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,parkedVehicles.Count);
            modelChoices.Clear();
            read(request);
            RequestGarageModelChoices("Broom cart",false,1,false,Guid.NewGuid());
            Check((expected == null ? modelChoices.Count == 0 : modelChoices.Single() ==
                (who,who.Id,request,expected.ElementAtOrDefault(0) ?? "",expected.ElementAtOrDefault(1) ?? "",expected.ElementAtOrDefault(2) ?? ""))
                && prior == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,parkedVehicles.Count)
                && Rpc.Recipient == null,"private owned garage IDs only in sorted page order with shared cooldown");
        }
        var matchingTitles = new[] { marker,secondMarker,eastMarker,titleCars[0].GetComponent<GarageVehicleMarker>(true) }
            .OrderBy(entry => entry.GameObject.Id).ToArray();
        var priorTitles = matchingTitles.Select(entry => entry.OwnerLabel).ToArray();
        var matchingIds = matchingTitles.Select(entry => entry.GameObject.Id.ToString("N")).ToArray();
        void TitleChoices(int page,params string[] expected) =>
            CheckGarageChoices(other,request => RequestGarageLabelChoices("Pier Cart",page,false,request),expected);
        try
        {
            foreach (var entry in matchingTitles) entry.OwnerLabel = "Pier Cart";
            LabelCounts(other,$"Vehicle titles · 1/2\nPier Cart · Active · {root.Id:N}\nPier Cart · Active · {titleCars[1].Id:N}\nPier Cart · Parked · {spareId}",titles:1,exactTitle:"Pier Cart");
            LabelCounts(other,$"Vehicle titles · 2/2\nPier Cart · Active · {titleCars[0].Id:N}",titles:2,exactTitle:"Pier Cart");
            LabelCounts(other,$"Noms des véhicules · 1/1\nChariot du quai · En activité · {root.Id:N}",true,1,exactTitle:"Chariot du quai");
            LabelCounts(owner,"No matching vehicles.",titles:1,exactTitle:"Pier Cart");
            LabelCounts(other,"Invalid vehicle title page.",titles:3,exactTitle:"Pier Cart");
            RetireTitlePage(2,() => eastMarker.OwnerLabel = "East","Pier Cart");
            LabelCounts(other,"Invalid vehicle title page.",titles:2,exactTitle:"Pier Cart");
            eastMarker.OwnerLabel = "Pier Cart";
            TitleChoices(2,matchingIds[3]);
            Rpc.OnNextRecipient = _ => matchingTitles[0].OwnerLabel = "Market Cart";
            TitleChoices(2,null);
            Check(Rpc.OnNextRecipient == null && matchingTitles[0].OwnerLabel == "Market Cart",
                "a skipped title leaves the matching set during delivery");
            TitleChoices(1,matchingIds[1..]);
            matchingTitles[0].OwnerLabel = "Pier Cart";
            TitleChoices(2,matchingIds[3]);
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            for (var i = 0; i < matchingTitles.Length; i++) matchingTitles[i].OwnerLabel = priorTitles[i];
        }
        void ModelRows(Connection who,bool parked,int page,string expected,bool french = false,string metadata = null)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = who;
            var prior = (replies.Count,garageReplies.Count,guestReplies.Count);
            if (metadata == null) ReadGarageModelMatches(cart.VehicleId,parked,page,french);
            else SearchGarageModels(metadata,parked,page,french);
            Check((replies.Count,garageReplies.Count,guestReplies.Count) == (prior.Item1+1,prior.Item2,prior.Item3)
                && recipients.Last() == (who,who.Id) && Rpc.Recipient == null && replies.Last() == ReplyStatus(who) + expected,
                "exact private model directory without garage actions");
        }
        Scene.Ledger.Owners.Add(peerRoot,other);
        try
        {
            // North is still untitled. Sort roots independently of the scene enumeration and label order.
            var rootsById = new[] { root.Id,peerRoot.Id,titleCars[0].Id,titleCars[1].Id }
                .Select(key => key.ToString("N")).OrderBy(key => key,StringComparer.Ordinal).ToArray();
            var firstModels = $"{cart.VehicleId} · Active · 1/2 · 4 vehicles\n" + string.Join("\n",rootsById.Take(3));
            var busySeats = new[] { root,peerRoot,titleCars[0],titleCars[1] }
                .ToDictionary(go => go.Id,go => go.GetComponent<FourWheelVehicle>(true).Seat);
            try
            {
                void RetireOccupiedPage(int page,Action change)
                {
                    Rpc.OnNextRecipient = viewer =>
                    {
                        Check(ReferenceEquals(viewer,other),"occupied model page selects the owner");
                        change();
                    };
                    try
                    {
                        CheckGarageUsage(other,page,true,null,model:cart.VehicleId,occupiedOnly:true);
                        Check(Rpc.OnNextRecipient == null,"occupancy changed inside the private page filter");
                    }
                    finally { Rpc.OnNextRecipient = null; }
                }
                var earliestDriver = busySeats[Guid.Parse(rootsById[0])];
                var finalDriver = busySeats[Guid.Parse(rootsById[3])];
                RetireOccupiedPage(1,() => earliestDriver.IsOccupied = true);
                CheckGarageUsage(other,1,true,$"{cart.VehicleId} · Occupés · 1/1\n{rootsById[0]}",model:cart.VehicleId,occupiedOnly:true);
                RetireOccupiedPage(1,() =>
                {
                    earliestDriver.IsOccupied = false;
                    finalDriver.IsOccupied = true;
                });
                CheckGarageUsage(other,1,true,$"{cart.VehicleId} · Occupés · 1/1\n{rootsById[3]}",model:cart.VehicleId,occupiedOnly:true);
                foreach (var chair in busySeats.Values) chair.IsOccupied = true;
                RetireOccupiedPage(2,() => earliestDriver.IsOccupied = false);
                earliestDriver.IsOccupied = true;
                CheckGarageUsage(other,1,false,$"{cart.VehicleId} · Occupied · 1/2 · 4 vehicles\n" + string.Join("\n",rootsById.Take(3)),
                    model:cart.VehicleId,occupiedOnly:true);
                CheckGarageUsage(other,2,true,$"{cart.VehicleId} · Occupés · 2/2 · 4 véhicules\n{rootsById[3]}",model:cart.VehicleId,occupiedOnly:true);
                CheckGarageUsage(other,3,false,"Invalid vehicle page.",model:cart.VehicleId,occupiedOnly:true);
                IEnumerable<GameResource> OffPageExit()
                {
                    busySeats[Guid.Parse(rootsById[3])].IsOccupied = false;
                    foreach (var asset in titleMounts) yield return asset;
                }
                ResourceLibrary.Mounted = OffPageExit();
                CheckGarageUsage(other,1,false,"Vehicle model lookup unavailable.",model:cart.VehicleId,occupiedOnly:true);
            }
            finally
            {
                ResourceLibrary.Mounted = titleMounts;
                foreach (var chair in busySeats.Values) chair.IsOccupied = false;
            }
            ModelRows(other,false,1,firstModels);
            var firstModelRoot = seatRoots.Single(go => go.Id.ToString("N") == rootsById[0]);
            var modelOutput = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,modelChoices.Count);
            Time.NowDouble += 0.25;
            Rpc.Caller = other;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,other),"plain model page selects the requesting owner");
                firstModelRoot.Enabled = false;
            };
            try
            {
                ReadGarageModelMatches(cart.VehicleId,false,2,true);
                Check(!firstModelRoot.Enabled && Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && modelOutput == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,modelChoices.Count),
                    "loss of a first-page model retires the second text page without a fallback");
            }
            finally { Rpc.OnNextRecipient = null; firstModelRoot.Enabled = true; }
            ModelRows(other,false,2,$"{cart.VehicleId} · En activité · 2/2 · 4 véhicules\n{rootsById[3]}",true);
            ModelRows(other,false,3,"Invalid vehicle page.");
            ModelRows(other,true,1,$"{cart.VehicleId} · Parked · 1/1\n{spareId}");
            ModelRows(owner,false,1,"No matching vehicles.");
            ModelRows(owner,true,1,"Aucun véhicule correspondant.",true);
            const string aliasPath = VehicleLabelsConfig.Path;
            var hadAliases = FileSystem.Data.TryGetValue(aliasPath,out var priorAliases);
            try
            {
                FileSystem.Data[aliasPath] = """{"millhaven.market_cart":{"English":"Cart","Aliases":["Broom cart"],"FrenchAliases":["Équipe de propreté"]}}""";
                VehicleListings.Reload(console);
                void Choices(Connection who,bool parked,int page,bool french,params string[] expected) =>
                    CheckGarageChoices(who,request => RequestGarageModelChoices(french ? "equipe" : "Broom cart",parked,page,french,request),expected);
                Choices(other,false,1,false,rootsById[..3]);
                var skippedRoot = firstModelRoot;
                Rpc.OnNextRecipient = _ => skippedRoot.Enabled = false;
                try
                {
                    Choices(other,false,2,true,null);
                    Check(!skippedRoot.Enabled && Rpc.OnNextRecipient == null,"earlier active match lost during model page delivery");
                }
                finally { Rpc.OnNextRecipient = null; skippedRoot.Enabled = true; }
                Choices(other,false,2,true,rootsById[3]);
                Choices(other,false,3,false,null);
                Choices(other,true,1,false,spareId);
                Choices(owner,true,1,false);
                ModelRows(other,false,2,$"equipe · En activité · 2/2\n{rootsById[3]}",true,"equipe");
                ModelRows(other,true,1,$"Broom cart · Parked · 1/1\n{spareId}",metadata:"Broom cart");
                ModelRows(other,false,1,"No matching vehicles.",metadata:"equipe");
                ModelRows(owner,true,1,"No matching vehicles.",metadata:"Broom cart");
                ModelRows(other,false,1,firstModels);
            }
            finally
            {
                if (hadAliases) FileSystem.Data[aliasPath] = priorAliases;
                else FileSystem.Data.Remove(aliasPath);
                VehicleListings.Reload(console);
            }
            FindLabel(other,id,"matched","active","find_vehicle",id);
            var lookupNonce = Guid.NewGuid();
            FindLabel(other,peerId,"matched","active","find_vehicle",peerId,lookupNonce);
            FindLabel(other,spareId,null,action:"find_vehicle",nonce:lookupNonce);
            FindLabel(other,spareId,"matched","parked","find_vehicle",spareId);
            FindLabel(owner,peerId,"blocked",action:"find_vehicle");
            FindLabel(owner,spareId,"blocked",action:"find_vehicle");
            FindLabel(other,Guid.NewGuid().ToString("N"),"blocked",action:"find_vehicle");
            FindLabel(other,spareRoot.Id.ToString("D"),"blocked",action:"find_vehicle");
            Scene.Components.Add(north);
            ModelRows(other,false,1,firstModels);
            Check(ReferenceEquals(parkedVehicles[spareRoot.Id],savedSpare),"model reads retain the same parked record");
            var activeCart = (cart.VehicleId,false);
            var storedCart = (cart.VehicleId,true);
            LabelCounts(other,"Vehicle titles · 1/2\nEast · Active\nNorth · Active\nPier Cart · Active",model:activeCart);
            LabelCounts(other,"Vehicle titles · 2/2\nWest · Active",titles:2,model:activeCart);
            LabelCounts(other,"Noms des véhicules · 1/1\nPier Cart · Stationné",true,model:storedCart);
            LabelCounts(owner,"No named vehicles.",model:activeCart);
            LabelCounts(owner,"No named vehicles.",model:storedCart);
            LabelCounts(other,"No named vehicles.",model:("millhaven.survey_pod",false));
            LabelCounts(other,"Invalid vehicle model ID.",model:(null,false));
            LabelCounts(other,"Identifiant de modèle invalide.",true,model:(cart.VehicleId.ToUpperInvariant(),true));
            LabelCounts(other,"Invalid vehicle title page.",titles:0,model:activeCart);
            LabelCounts(other,"Page de noms de véhicules invalide.",true,int.MaxValue,storedCart);
            ResourceLibrary.Mounted = SwapParkedTitle();
            LabelCounts(other,"Vehicle label lookup unavailable.",model:storedCart);
            Check(ReferenceEquals(parkedVehicles[spareRoot.Id],revisedSpare),
                "parked model title lookup rejects replacement without reverting it");
            parkedVehicles[spareRoot.Id] = savedSpare;
            ResourceLibrary.Mounted = SwapParkedTitle();
            ModelRows(other,true,1,"Vehicle model lookup unavailable.");
            Check(ReferenceEquals(parkedVehicles[spareRoot.Id],revisedSpare),
                "model directory withholds IDs and leaves a mid-inspection replacement in place");
            parkedVehicles[spareRoot.Id] = savedSpare;
            ResourceLibrary.Mounted = SwapParkedTitle();
            FindLabel(other,spareId,"blocked",action:"find_vehicle");
            Check(ReferenceEquals(parkedVehicles[spareRoot.Id],revisedSpare),
                "exact lookup refuses an equal-value parked replacement without undoing it");
            ResourceLibrary.Mounted = titleMounts;
            FindLabel(other,spareId,"matched","parked","find_vehicle",spareId);
        }
        finally
        {
            ResourceLibrary.Mounted = titleMounts;
            parkedVehicles[spareRoot.Id] = savedSpare;
            Scene.Ledger.Owners.Remove(peerRoot);
            Scene.Components.Remove(north);
        }
        void ExactTitle(Connection caller,string vehicle,bool french,string expected,Guid? replay = null)
        {
            Time.NowDouble += 0.25;
            var nonce = replay ?? Guid.NewGuid();
            var before = (garageReplies.Count,guestReplies.Count,replies.Count);
            var result = HandleGarageTitle(caller,vehicle,nonce,french);
            Check(Rpc.Recipient == null && before == (garageReplies.Count,guestReplies.Count,replies.Count)
                && (expected == null ? result is null : result is { } reply && reply == (caller.Id,vehicle,expected)),
                "exact title is private, correlated and independent of selection");
        }
        Scene.Ledger.Owners.Add(root,other);
        try
        {
            var beforeCapacity = replies.Count;
            var plainCapacityRevision = pair.MembershipRevision;
            var countedIndex = Scene.Components.IndexOf(titleCars[1]);
            var priorCapacity = (recipients.Count,roomReplies.Count,garageReplies.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,other),"plain capacity selects the owner before attributed East disappears");
                Scene.Components.RemoveAt(countedIndex);
            };
            try
            {
                Time.NowDouble += 0.25;
                Rpc.Caller = other;
                ReadGarageCapacity(false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && replies.Count == beforeCapacity
                    && priorCapacity == (recipients.Count,roomReplies.Count,garageReplies.Count)
                    && Scene.Directory.FindByGuid(titleCars[1].Id) == null && pair.MembershipRevision == plainCapacityRevision,
                    "loss of an attributed car suppresses plain capacity without changing any binding");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                if (!Scene.Components.Contains(titleCars[1])) Scene.Components.Insert(countedIndex,titleCars[1]);
            }
            Time.NowDouble += 0.25;
            Rpc.Caller = other;
            ReadGarageCapacity(false);
            Check(replies.Count == beforeCapacity + 1 && recipients.Last() == (other,other.Id)
                && replies.Last() == ReplyStatus(other) + "Garage · Active 3/1 · Parked 1/1\nActive limit blocks retrieval · Bound 1 · Separately attributed 2\nBound cars listed for a parking check · 1\nGuest grants remaining this session · 1024/1024"
                && Rpc.Recipient == null && pair.AssignedTo(car,other.SteamId.Value),
                "bound and attributed cart counts once beside West and East");
            GarageRoom(other,0,0);
            seat.IsOccupied = true;
            try
            {
                Time.NowDouble += 0.25;
                Rpc.Caller = other;
                ReadGarageCapacity(false);
                Check(replies.Count == beforeCapacity + 2 && recipients.Last() == (other,other.Id)
                    && replies.Last().Contains("Active limit blocks retrieval · Bound 1 · Separately attributed 2\nBound cars listed for a parking check · 0")
                    && Rpc.Recipient == null && seat.IsOccupied && pair.AssignedTo(car,other.SteamId.Value),
                    "occupied bound car counts toward capacity but attribution cannot qualify it for parking review");
                var approvedPriceFile = FileSystem.Data[VehiclePrices.Path];
                try
                {
                    FileSystem.Data[VehiclePrices.Path] = "{";
                    VehicleListings.Reload(console);
                    var pausedListings = VehicleListings.Get(Scene);
                    var pausedPage = pausedListings.PageSnapshot;
                    CheckGarageUsage(other,1,false,$"{cart.VehicleId} · Parked only · 1. Active count unavailable. Check again when listings return.",model:cart.VehicleId);
                    CheckGarageUsage(other,1,true,$"{cart.VehicleId} · Véhicules stationnés uniquement · 1. Nombre en activité indisponible. Vérifiez à nouveau au retour des annonces.",model:cart.VehicleId);
                    CheckGarageUsage(owner,1,false,"Vehicle model lookup unavailable.",model:cart.VehicleId);
                    CheckGarageUsage(new Connection { Id = other.Id, SteamId = other.SteamId },1,false,null,model:cart.VehicleId);
                    OwnedCount(other,cart.VehicleId,null);
                    try
                    {
                        Scene.Ledger.Owners.Remove(titleCars[0]);
                        OwnedCount(other,cart.VehicleId,null);
                        Scene.Ledger.Owners.Remove(titleCars[1]);
                        OwnedCount(other,cart.VehicleId,2,1);
                    }
                    finally { foreach (var titleRoot in titleCars) Scene.Ledger.Owners[titleRoot] = other; }
                    var hadOverride = FileSystem.Data.TryGetValue(passOverride,out var savedOverride);
                    try
                    {
                        FileSystem.Data[passOverride] = """{"Modules":{"Vehicles":false}}""";
                        Check(RpConfig.SelectMap(map.MapName),"disable vehicles during paused model lookup");
                        CheckGarageUsage(other,1,false,"Vehicle model lookup unavailable.",model:cart.VehicleId);
                        OwnedCount(other,cart.VehicleId,null);
                    }
                    finally
                    {
                        if (hadOverride) FileSystem.Data[passOverride] = savedOverride;
                        else FileSystem.Data.Remove(passOverride);
                        Check(RpConfig.SelectMap(map.MapName),"restore map after disabled model lookup");
                    }
                    Check(pausedListings.IsCurrentPage(pausedPage) && pausedListings.InspectGarage(out _) == null,
                        "parked-only reads never restore catalog approval");
                    FileSystem.Data[VehiclePrices.Path] = "{}";
                    VehicleListings.Reload(console);
                    OwnedCount(other,cart.VehicleId,4,1);
                    CheckGarageUsage(other,1,false,$"{cart.VehicleId} · You still own 4, including 1 parked. No matching approved vehicles.",model:cart.VehicleId);
                    CheckGarageUsage(other,1,true,$"{cart.VehicleId} · Vous en possédez toujours 4, dont 1 en stationnement. Aucun véhicule approuvé correspondant.",model:cart.VehicleId);
                    OwnedCount(owner,cart.VehicleId,0);
                    CheckGarageUsage(owner,1,false,"No matching vehicles.",model:cart.VehicleId);
                }
                finally
                {
                    FileSystem.Data[VehiclePrices.Path] = approvedPriceFile;
                    VehicleListings.Reload(console);
                }
                CheckGarageUsage(other,1,false,$"{cart.VehicleId} · Active 3 · Selectable 2 · Occupied 1 · Parked 1\nYour slots left across all models · Active 0 · Parking 0",model:cart.VehicleId);
                CheckGarageUsage(owner,1,false,"No matching vehicles.",model:cart.VehicleId);
                OwnedCount(other,cart.VehicleId,4,1);
                OwnedCount(owner,cart.VehicleId,0);
                OwnedCount(other,"fleet.missing",0);
                OwnedCount(other,cart.VehicleId.ToUpperInvariant(),null);
                OwnedCount(new Connection { Id = other.Id, SteamId = other.SteamId },cart.VehicleId,null);
                Check(seat.IsOccupied && pair.AssignedTo(car,other.SteamId.Value),"model counts preserve occupant and binding");
                CheckGarageUsage(other,1,false,"Invalid vehicle model ID.",model:cart.VehicleId.ToUpperInvariant());
                CheckGarageUsage(other,1,false,$"{cart.VehicleId} · Occupied · 1/1\n{id}",model:cart.VehicleId,occupiedOnly:true);
                CheckGarageUsage(other,2,false,"Invalid vehicle page.",model:cart.VehicleId,occupiedOnly:true);
                CheckGarageUsage(owner,1,false,"No matching vehicles.",model:cart.VehicleId,occupiedOnly:true);
                var summaryLimit = LimitsSystem.MaxVehicles;
                try
                {
                    LimitsSystem.MaxVehicles = 4;
                    GarageRoom(other,1,3);
                    root.IsProxy = true;
                    try { GarageRoom(other,1,3); }
                    finally { root.IsProxy = false; }
                    CheckGarageUsage(other,1,true,$"{cart.VehicleId} · En activité 3 · Sélectionnables 2 · Occupés 1 · Stationnés 1\nPlaces restantes tous modèles confondus · En activité 1 · Stationnement 3",model:cart.VehicleId);
                    LimitsSystem.MaxVehicles = -1;
                    GarageRoom(other,-1,31);
                    GarageRoom(owner,-1,32);
                    try
                    {
                        ParkingCap(2);
                        GarageRoom(other,-1,1);
                        GarageRoom(owner,-1,2);
                    }
                    finally { RestoreParkingCap(); }
                    CheckGarageUsage(other,1,false,$"{cart.VehicleId} · Active 3 · Selectable 2 · Occupied 1 · Parked 1\nYour slots left across all models · Active unlimited · Parking 31",model:cart.VehicleId);
                    Check(seat.IsOccupied && pair.AssignedTo(car,other.SteamId.Value),"summary cannot eject a driver or change binding");
                }
                finally { LimitsSystem.MaxVehicles = summaryLimit; }
            }
            finally { seat.IsOccupied = false; }
            CheckGarageUsage(other,1,false,"Active vehicles · 1/1\nMarket Cleanup Cart [millhaven.market_cart] · Bound 1 · Separately attributed 2");
        }
        finally { Scene.Ledger.Owners.Remove(root); }
        var titleNonce = Guid.NewGuid();
        ExactTitle(other,id,true,"Chariot du quai",titleNonce);
        ExactTitle(other,spareId,false,null,titleNonce);
        ExactTitle(other,spareId,true,"Pier Cart");
        ExactTitle(owner,id,true,"");
        LockGuest(other,true,"locked",vehicle:id);
        void LockedChoices(Connection viewer,string[] expected) =>
            CheckGarageChoices(viewer,request => RequestLockedGarageChoices(1,true,request),expected);
        LockedChoices(other,[id]);
        LockedChoices(owner,[]);
        LockedChoices(new Connection { Id = other.Id, SteamId = other.SteamId },null);
        LabelCounts(other,"Guest access locked · 1/1\nPier Cart · Active · Guest access locked",lockedOnly:true);
        LabelCounts(owner,"No named vehicles with guest access locked.",lockedOnly:true);
        LabelCounts(other,"Invalid vehicle title page.",titles:0,lockedOnly:true);
        LabelCounts(other,"Page de noms de véhicules invalide.",true,titles:2,lockedOnly:true);
        const string noLockedMatch = "No matching vehicles with guest access locked.";
        LabelCounts(other,"Guest access locked · Vehicle matches 1 · Active 1 · Parked 0",lockedLabel:" pier CART ");
        LabelCounts(other,"Accès invité verrouillé · Véhicules correspondants 1 · En activité 1 · Stationnés 0",true,lockedLabel:"Chariot du quai");
        LabelCounts(owner,noLockedMatch,lockedLabel:"Pier Cart");
        LabelCounts(other,"Vehicle label lookup unavailable.",lockedLabel:"<bad>");
        LabelCounts(other,"Vehicle matches 2 · Active 1 · Parked 1");
        LabelCounts(other,"Vehicle titles · 1/2\nEast · Active\nPier Cart · Active · Guest access locked\nPier Cart · Parked",titles:1);
        LabelCounts(other,"Noms des véhicules · 1/2\nChariot du quai · En activité · Accès invité verrouillé\nEast · En activité\nOuest · En activité",true,1);
        LockGuest(other,false,"unlocked",vehicle:id);
        LabelCounts(other,"Aucun véhicule nommé avec accès invité verrouillé.",true,lockedOnly:true);
        LabelCounts(other,noLockedMatch,lockedLabel:"Pier Cart");
        LabelCounts(other,"Vehicle titles · 1/2\nEast · Active\nPier Cart · Active\nPier Cart · Parked",titles:1);
        LabelCounts(other,"Invalid vehicle title page.",titles:0);
        LabelCounts(other,"Page de noms de véhicules invalide.",true,int.MaxValue);
        foreach (var go in titleCars) Scene.Ledger.Owners.Remove(go);
        parkedVehicles.Remove(spareRoot.Id);
        spareRoot.Enabled = true;
        Scene.Ledger.Owners.Remove(spareRoot);
        GarageBindings.Bind(console,third,spareId,cart.VehicleId);
        void RevokeDriver(Connection who,string account,string expected,Guid? replay = null)
        {
            Time.NowDouble += 0.25;
            var nonce = replay ?? Guid.NewGuid();
            var before = replies.Count;
            guestReplies.Clear();
            HandleGarageGuest(who,null,account,true,nonce,revokeDriver:true);
            Check(Rpc.Recipient == null && replies.Count == before && (expected is null ? guestReplies.Count == 0
                : guestReplies.Single() == (who,who.Id,nonce,expected)),"private exact driver removal " + expected);
        }
        var priorLimit = LimitsSystem.MaxVehicles;
        LimitsSystem.MaxVehicles = 3;
        var west = titleCars[0].Id.ToString("N");
        var east = titleCars[1].Id.ToString("N");
        void WestChoices(string[] expected) =>
            CheckGarageChoices(other,request => RequestGarageLabelChoices("West",1,false,request),expected);
        WestChoices([]);
        var westRevision = pair.MembershipRevision;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other),"empty West selector filters to the prospective owner");
            GarageBindings.Bind(console,first,west,cart.VehicleId);
        };
        try
        {
            WestChoices(null);
            Check(Rpc.OnNextRecipient == null && pair.MembershipRevision == westRevision + 1,
                "new matching assignment retires the empty typed title selection");
        }
        finally { Rpc.OnNextRecipient = null; }
        WestChoices([west]);
        GarageRoom(other,1,3);
        var capacityOutput = (replies.Count,recipients.Count,roomReplies.Count,garageReplies.Count);
        Time.NowDouble += 0.25;
        Rpc.Caller = other;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other),"plain capacity targets the owner before adding East");
            GarageBindings.Bind(console,first,east,cart.VehicleId);
        };
        try
        {
            ReadGarageCapacity(false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && capacityOutput == (replies.Count,recipients.Count,roomReplies.Count,garageReplies.Count),
                "adding East retires the stale capacity text without a fallback");
        }
        finally { Rpc.OnNextRecipient = null; }
        var capacityIndex = Scene.Components.IndexOf(titleCars[0]);
        var capacityRevision = pair.MembershipRevision;
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,other),"typed capacity targets the current owner before West disappears");
            Scene.Components.RemoveAt(capacityIndex);
        };
        try
        {
            GarageRoom(other);
            Check(Rpc.OnNextRecipient == null && Scene.Directory.FindByGuid(titleCars[0].Id) == null
                && pair.MembershipRevision == capacityRevision,
                "losing a counted root without an assignment change retires the typed capacity");
        }
        finally
        {
            Rpc.OnNextRecipient = null;
            if (!Scene.Components.Contains(titleCars[0])) Scene.Components.Insert(capacityIndex,titleCars[0]);
        }
        GarageRoom(other,0,3);
        void SeatChoices(Connection viewer,int minimum,bool parked,int page,string[] expected) =>
            CheckGarageChoices(viewer,request => RequestGarageSeatChoices(minimum,parked,page,true,request),expected);
        void SeatRead(Connection viewer,string expected,bool french = false,int? minimum = null,int page = 1,bool parkedOnly = false)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = viewer;
            var prior = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count);
            if (parkedOnly) FindParkedGarageSeats(minimum.Value,page,french);
            else if (minimum.HasValue) FindGarageSeats(minimum.Value,page,french);
            else ReadGarageSeats(id,french);
            Check((replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count)
                == (prior.Item1+1,prior.Item2+1,prior.Item3,prior.Item4) && recipients.Last() == (viewer,viewer.Id)
                && Rpc.Recipient == null && replies.Last() == ReplyStatus(viewer) + expected,
                "private passenger availability " + expected);
        }
        var lateChair = new BaseChair { GameObject = root };
        Scene.Components.Add(lateChair);
        const string seatsUnavailable = "Seat information unavailable.";
        SeatRead(other,"Driver seat free · Passenger seats free 2/2");
        SeatRead(owner,seatsUnavailable);
        void OwnedSeatRead(Connection viewer,string vehicle,bool driverFree,int free,int total,Action change = null)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = viewer;
            var request = Guid.NewGuid();
            var offset = ownedSeatReplies.Count;
            var before = (replies.Count,recipients.Count,guestReplies.Count,guestGrants.Count,guestRevocations.Count);
            ReadOwnedSeats(vehicle,Guid.Empty);
            if (change != null) Rpc.OnNextRecipient = _ => change();
            try
            {
                ReadOwnedSeats(vehicle,request);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && ownedSeatReplies.Skip(offset).Single() == (viewer,viewer.Id,request,driverFree,free,total)
                    && before == (replies.Count,recipients.Count,guestReplies.Count,guestGrants.Count,guestRevocations.Count),
                    "private owned seat snapshot without guest changes or text " + vehicle + " " + free);
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        OwnedSeatRead(other,id,true,2,2);
        OwnedSeatRead(owner,id,false,-1,-1);
        OwnedSeatRead(other,id,false,-1,-1,() => car.Seat = lateChair);
        car.Seat = seat;
        void RetireSeatRead(Action change,Action read = null)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = other;
            var prior = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,guestGrants.Count);
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,other),"seat text selects exact owner");
                change();
            };
            try
            {
                if (read == null) ReadGarageSeats(id,false);
                else read();
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                    && prior == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count,guestGrants.Count),
                    "late seat change suppresses owner text without affecting passes");
            }
            finally { Rpc.OnNextRecipient = null; }
        }
        RetireSeatRead(() => car.Seat = lateChair);
        car.Seat = seat;
        originalPassengers[1].IsOccupied = true;
        RetireSeatRead(() =>
        {
            originalPassengers[1].IsOccupied = false;
            originalPassengers[0].IsOccupied = true;
        });
        seat.IsOccupied = true;
        SeatRead(other,"Siège conducteur occupé · Places passagers libres 1/2",true);
        OwnedSeatRead(other,id,false,1,2);
        originalPassengers[1].Active = false;
        SeatRead(other,"Driver seat occupied · Passenger seats free 0/1");
        originalPassengers[1].Active = true;
        seat.IsOccupied = originalPassengers[0].IsOccupied = false;
        var seatCatalog = ResourceLibrary.Mounted;
        IEnumerable<GameResource> ChangeSeats(Action change)
        {
            change();
            foreach (var resource in seatCatalog) yield return resource;
        }
        try
        {
            ResourceLibrary.Mounted = ChangeSeats(() => originalPassengers[0].IsOccupied = true);
            SeatRead(other,seatsUnavailable);
            originalPassengers[0].IsOccupied = false;
            ResourceLibrary.Mounted = ChangeSeats(() => car.Seat = lateChair);
            SeatRead(other,seatsUnavailable);
        }
        finally
        {
            car.Seat = seat;
            ResourceLibrary.Mounted = seatCatalog;
            Scene.Components.Remove(lateChair);
        }
        SeatRead(other,"Driver seat free · Passenger seats free 2/2");
        try
        {
            LimitsSystem.MaxVehicles = 4;
            OwnedCount(other,cart.VehicleId,3);
            var countRevision = pair.MembershipRevision;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,other),"owned model count selects the current owner before the fourth bind");
                GarageBindings.Bind(console,first,peerId,cart.VehicleId);
            };
            try
            {
                OwnedCount(other,cart.VehicleId,null);
                Check(Rpc.OnNextRecipient == null && pair.MembershipRevision == countRevision + 1,
                    "a new assignment invalidates the in-flight count even before the retained model scan");
            }
            finally { Rpc.OnNextRecipient = null; }
            Check(pair.AssignedTo(peerCar,other.SteamId.Value),"four assigned cars for passenger search");
            OwnedCount(other,cart.VehicleId,4);
            var orderedSeats = seatRoots.Select(go => go.Id).OrderBy(key => key).Select(key => key.ToString("N")).ToArray();
            SeatChoices(other,2,false,1,orderedSeats[..3]);
            CheckNearestChoice(other,false,null,passengers:0);
            CheckNearestChoice(other,false,null,passengers:9);
            CheckNearestChoice(other,false,"",passengers:8);
            CheckNearestChoice(owner,false,"",passengers:1);
            var nearestSeat = seatRoots.OrderBy(go => (go.WorldPosition-driver.WorldPosition).Length).ThenBy(go => go.Id).First();
            CheckNearestChoice(other,false,nearestSeat.Id.ToString("N"),passengers:2);
            var nearestPassenger = originalPassengers.First(chair => chair.GameObject == nearestSeat);
            var originalWestPose = titleCars[0].WorldTransform;
            var originalEastPose = titleCars[1].WorldTransform;
            var originalEastLabels = (eastMarker.OwnerLabel,eastMarker.FrenchOwnerLabel);
            try
            {
                titleCars[0].WorldTransform = new(driver.WorldPosition + new Vector3(10),default,1);
                titleCars[1].WorldTransform = new(driver.WorldPosition + new Vector3(30),default,1);
                (eastMarker.OwnerLabel,eastMarker.FrenchOwnerLabel) = ("West","Ouest");
                CheckNearestChoice(other,false,west,passengers:2,exactTitle:"West");
                originalPassengers[4].IsOccupied = originalPassengers[5].IsOccupied = true;
                CheckNearestChoice(other,false,east,passengers:2,exactTitle:"Ouest");
                CheckNearestChoice(owner,false,"",passengers:2,exactTitle:"West");
                CheckNearestChoice(other,false,null,passengers:0,exactTitle:"West");
                CheckNearestChoice(other,false,null,passengers:9,exactTitle:"West");
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,other),"titled passenger choice targets the vehicle owner");
                    originalPassengers[6].IsOccupied = true;
                };
                CheckNearestChoice(other,false,null,passengers:2,exactTitle:"West");
                Check(Rpc.OnNextRecipient == null && originalPassengers[6].IsOccupied,
                    "passenger boarding retires the selected vehicle at delivery");
                CheckNearestChoice(other,false,"",passengers:2,exactTitle:"West");
                CheckNearestChoice(other,false,east,passengers:1,exactTitle:"West");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                originalPassengers[4].IsOccupied = originalPassengers[5].IsOccupied = originalPassengers[6].IsOccupied = false;
                (eastMarker.OwnerLabel,eastMarker.FrenchOwnerLabel) = originalEastLabels;
                titleCars[0].WorldTransform = originalWestPose;
                titleCars[1].WorldTransform = originalEastPose;
            }
            void OwnedRide(int minimum,string expected,bool rebind = false)
            {
                Time.NowDouble += 0.25;
                Rpc.Caller = other;
                var nonce = Guid.NewGuid();
                var offset = ownedRideReplies.Count;
                var prior = (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,nearestChoices.Count);
                var discoveries = 0;
                ResourceLibrary.Mounted = ChangeSeats(() => discoveries++);
                if (rebind) Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,other),"ordinary ride selects the current owner before assignment replacement");
                    ResourceLibrary.Mounted = seatCatalog;
                    GarageBindings.Unbind(console,first,peerId);
                    GarageBindings.Bind(console,first,peerId,cart.VehicleId);
                };
                else if (expected == null) Rpc.OnNextRecipient = _ => nearestPassenger.IsOccupied = true;
                try
                {
                    ReadNearestOwnedRide(0,Guid.NewGuid());
                    ReadNearestOwnedRide(9,Guid.NewGuid());
                    ReadNearestOwnedRide(minimum,nonce);
                    var seats = minimum == 8 ? 0 : 2;
                    Check((expected == null ? (rebind ? Rpc.OnNextRecipient == null : nearestPassenger.IsOccupied) && ownedRideReplies.Count == offset
                        : ownedRideReplies.Skip(offset).Single() == (other,other.Id,nonce,expected,minimum == 1 ? 1 : seats,seats))
                        && discoveries == 1 && prior == (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,nearestChoices.Count)
                        && Rpc.Recipient == null,"nearest ride preserves exact root and passenger counts or retires on occupancy change");
                }
                finally { Rpc.OnNextRecipient = null; nearestPassenger.IsOccupied = false; ResourceLibrary.Mounted = seatCatalog; }
            }
            OwnedRide(8,"");
            var rideRevision = pair.MembershipRevision;
            OwnedRide(2,null,rebind:true);
            Check(pair.MembershipRevision == rideRevision + 2 && pair.AssignedTo(peerCar,other.SteamId.Value),
                "same-owner replacement retires the ordinary ride even with the same eligible roots");
            OwnedRide(2,nearestSeat.Id.ToString("N"));
            OwnedRide(2,null);
            OwnedRide(2,nearestSeat.Id.ToString("N"));
            nearestPassenger.IsOccupied = true;
            OwnedRide(1,nearestSeat.Id.ToString("N"));
            var skippedPassenger = originalPassengers.First(chair => chair.GameObject.Id.ToString("N") == orderedSeats[0]);
            Rpc.OnNextRecipient = _ => skippedPassenger.IsOccupied = true;
            try
            {
                SeatChoices(other,2,false,2,null);
                Check(skippedPassenger.IsOccupied && Rpc.OnNextRecipient == null,"earlier ride loses a required seat during page delivery");
            }
            finally { Rpc.OnNextRecipient = null; skippedPassenger.IsOccupied = false; }
            SeatChoices(other,2,false,2,[orderedSeats[3]]);
            SeatChoices(other,2,false,3,null);
            SeatChoices(other,0,false,1,null);
            SeatChoices(other,9,false,1,null);
            SeatChoices(other,8,false,1,[]);
            SeatChoices(owner,1,false,1,[]);
            SeatRead(other,"Choose 1 to 8 passengers.",minimum:0);
            SeatRead(other,"Indiquez de 1 à 8 passagers.",true,9);
            SeatRead(other,"Invalid vehicle page.",minimum:1,page:0);
            SeatRead(other,"No matching vehicles.",minimum:8);
            SeatRead(owner,"No matching vehicles.",minimum:1);
            var partyChairs = orderedSeats.Select(key =>
                originalPassengers.First(chair => chair.GameObject.Id.ToString("N") == key)).ToArray();
            foreach (var typedPage in new[] { false, true })
            {
                void FreeFirstSeat()
                {
                    if (!typedPage)
                        RetireSeatRead(() => skippedPassenger.IsOccupied = false,() => FindGarageSeats(2,1,false));
                    else
                    {
                        Rpc.OnNextRecipient = _ => skippedPassenger.IsOccupied = false;
                        try { SeatChoices(other,2,false,1,null); }
                        finally { Rpc.OnNextRecipient = null; }
                    }
                    Check(!skippedPassenger.IsOccupied,"earliest car became eligible inside the delivery filter");
                }
                try
                {
                    foreach (var chair in partyChairs) chair.IsOccupied = true;
                    if (typedPage) SeatChoices(other,2,false,1,[]);
                    else SeatRead(other,"No matching vehicles.",minimum:2);
                    FreeFirstSeat();
                    if (typedPage) SeatChoices(other,2,false,1,[orderedSeats[0]]);
                    else SeatRead(other,"Driver seat free · Passenger seats free ≥ 2 · Active · 1/1\n" + orderedSeats[0],minimum:2);

                    // Keep all original matches valid while inserting the missing earlier ID.
                    foreach (var chair in partyChairs) chair.IsOccupied = chair == skippedPassenger;
                    FreeFirstSeat();
                    if (typedPage) SeatChoices(other,2,false,1,orderedSeats[..3]);
                }
                finally
                {
                    foreach (var chair in partyChairs) chair.IsOccupied = false;
                }
            }
            var lastPassenger = partyChairs[3];
            try
            {
                RetireSeatRead(() => skippedPassenger.IsOccupied = true,() => FindGarageSeats(2,2,true));
                SeatRead(other,"Driver seat free · Passenger seats free ≥ 2 · Active · 1/1\n"
                    + string.Join("\n",orderedSeats.Skip(1)),minimum:2);
                RetireSeatRead(() =>
                {
                    skippedPassenger.IsOccupied = false;
                    lastPassenger.IsOccupied = true;
                },() => FindGarageSeats(2,1,false));
                SeatRead(other,"Driver seat free · Passenger seats free ≥ 2 · Active · 1/1\n"
                    + string.Join("\n",orderedSeats.Take(3)),minimum:2);
            }
            finally { skippedPassenger.IsOccupied = lastPassenger.IsOccupied = false; }
            SeatRead(other,"Driver seat free · Passenger seats free ≥ 2 · Active · 1/2 · 4 vehicles\n" + string.Join("\n",orderedSeats.Take(3)),minimum:2);
            SeatRead(other,"Siège conducteur libre · Places passagers libres ≥ 2 · En activité · 2/2 · 4 véhicules\n" + orderedSeats[3],true,2,2);
            SeatRead(other,"Page de véhicules invalide.",true,2,3);
            peerSeat.IsOccupied = true;
            originalPassengers[0].IsOccupied = true;
            SeatChoices(other,1,false,1,orderedSeats.Where(key => key != peerId).ToArray());
            SeatRead(other,"Driver seat free · Passenger seats free ≥ 1 · Active · 1/1\n"
                + string.Join("\n",orderedSeats.Where(key => key != peerId)),minimum:1);
            ResourceLibrary.Mounted = ChangeSeats(() => originalPassengers[4].IsOccupied = true);
            SeatRead(other,"Driver seat free · Passenger seats free ≥ 2 · Active · 1/1\n" + east,minimum:2);
            originalPassengers[4].IsOccupied = false;
            ResourceLibrary.Mounted = ChangeSeats(() => originalPassengers[4].IsOccupied = true);
            CheckNearestChoice(other,false,east,passengers:2);
            Check(originalPassengers[4].IsOccupied,"nearest seat check observed a passenger arriving during discovery");
        }
        finally
        {
            ResourceLibrary.Mounted = seatCatalog;
            peerSeat.IsOccupied = false;
            foreach (var originalSeat in originalPassengers) originalSeat.IsOccupied = false;
            GarageBindings.Unbind(console,first,peerId);
            LimitsSystem.MaxVehicles = 3;
        }
        Guest(other,second,"granted");
        Guest(other,second,"granted",west);
        CheckNearestChoice(other,false,east,shareable:true);
        CheckNearestChoice(other,false,null,passengers:0,shareable:true);
        CheckNearestChoice(other,false,null,passengers:9,shareable:true);
        for (var size = 1; size <= 8; size++)
            CheckNearestChoice(other,false,size <= 2 ? east : "",passengers:size,shareable:true);
        CheckNearestChoice(owner,false,"",passengers:1,shareable:true);
        var eastPassenger = originalPassengers.First(chair => chair.GameObject == titleCars[1]);
        eastPassenger.IsOccupied = true;
        try { CheckNearestChoice(other,false,"",passengers:1,shareable:true); }
        finally { eastPassenger.IsOccupied = false; }
        CheckNearestChoice(other,false,east,cart.VehicleId,2,shareable:true);
        LockGuest(other,true,"locked",vehicle:east);
        CheckNearestChoice(other,false,"",cart.VehicleId,2,shareable:true);
        CheckNearestChoice(other,false,"",passengers:2,shareable:true);
        CheckNearestChoice(other,false,"",shareable:true);
        LockGuest(other,false,"unlocked",vehicle:east);
        CheckNearestChoice(other,false,east,shareable:true);
        Guest(other,second,"granted",east,timed:true);
        CheckNearestChoice(other,false,"",shareable:true);
        CheckNearestChoice(other,false,"",passengers:1,shareable:true);
        CheckNearestChoice(other,false,"",cart.VehicleId,2,shareable:true);
        var scopedSessions = ReviewReturns(2,reviewer:owner,sessionOnly:true);
        Guest(other,second,"short_granted",id,timed:true,shortPass:true);
        var shortReplacement = GarageBindings.CommittedReturn(root.Id,owner);
        var timedSibling = GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),owner);
        var remainingSessionWest = GarageBindings.CommittedReturn(titleCars[0].Id,owner);
        Check(remainingSessionWest != Guid.Empty,"one session pass remains alongside short and ten-minute grants");
        BorrowedChoices(owner,remainingSessionWest.ToString("N"),true,sessionOnly:true);
        var timedReferences = new[] { (root.Id,shortReplacement),(titleCars[1].Id,timedSibling) }
            .OrderBy(row => row.Item1).Select(row => row.Item2.ToString("N")).ToArray();
        BorrowedChoices(owner,timedReferences[0],expectedNext:timedReferences[1],timedOnly:true);
        ConfirmReturns(scopedSessions,"returned",reviewer:owner);
        BorrowedChoices(owner,"",sessionOnly:true);
        Check(GarageBindings.CommittedReturn(titleCars[0].Id,owner) == Guid.Empty
            && GarageBindings.CommittedReturn(root.Id,owner) == shortReplacement
            && GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),owner) == timedSibling,
            "session-only return leaves both timed durations including the replaced grant");
        var fullReview = ReviewReturns(2,reviewer:owner);
        ReviewReturns(0,reviewer:owner,sessionOnly:true);
        ConfirmReturns(fullReview,"none",reviewer:owner);
        ReviewReturns(0,true,sessionOnly:true);
        Guest(other,second,"granted");
        Guest(other,second,"granted",west);
        var westCar = titleCars[0].GetComponent<FourWheelVehicle>(true);
        ParkWest();
        try
        {
            var sessionIssued = ReviewReturns(2,true,sessionOnly:true);
            Guest(other,second,"short_granted",id,timed:true,shortPass:true);
            var newerTimed = GarageBindings.CommittedReturn(root.Id,owner);
            var beforeDisable = pair.SnapshotPasses();
            FileSystem.Data[passOverride] = """{"Modules":{"GarageGuestGrants":false}}""";
            Check(RpConfig.SelectMap(map.MapName) && !RpConfig.Current.Enabled("GarageGuestGrants") && beforeDisable(),
                "disabling grants preserves the issued review and live passes");
            ConfirmReturns(sessionIssued,"cleared",true);
            Check(GarageBindings.CommittedReturn(titleCars[0].Id,owner) == Guid.Empty
                && newerTimed != Guid.Empty && GarageBindings.CommittedReturn(root.Id,owner) == newerTimed
                && GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),owner) == timedSibling,
                "session revocation removes only the parked original and preserves both timed durations");
            ReviewReturns(0,true,sessionOnly:true);
        }
        finally
        {
            parkedVehicles.Remove(titleCars[0].Id);
            titleCars[0].Enabled = true;
            RestoreParkingCap();
        }
        Guest(other,second,"granted",west);
        var sessionWest = GarageBindings.CommittedReturn(titleCars[0].Id,owner);
        var timedReturn = ReviewReturns(2,reviewer:owner,timedOnly:true);
        Guest(other,second,"granted",timed:true);
        var freshTimedRoot = GarageBindings.CommittedReturn(root.Id,owner);
        ConfirmReturns(timedReturn,"returned",reviewer:owner);
        ConfirmReturns(timedReturn,"none",reviewer:owner);
        Check(GarageBindings.CommittedReturn(root.Id,owner) == freshTimedRoot
            && GarageBindings.CommittedReturn(titleCars[0].Id,owner) == sessionWest
            && GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),owner) == Guid.Empty,
            "timed return skips the replacement and preserves the session grant");
        Guest(other,second,"granted",east);
        var sessionEast = GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),owner);
        Guest(other,second,"short_granted",west,timed:true,shortPass:true);
        ParkWest();
        try
        {
            var oldTimedIssue = ReviewReturns(2,true,timedOnly:true);
            var currentTimedIssue = ReviewReturns(2,true,timedOnly:true);
            ConfirmReturns(oldTimedIssue,"unchanged",true);
            ConfirmReturns(currentTimedIssue,"cleared",true);
            ConfirmReturns(currentTimedIssue,"unchanged",true);
            Check(GarageBindings.CommittedReturn(root.Id,owner) == Guid.Empty
                && GarageBindings.CommittedReturn(titleCars[0].Id,owner) == Guid.Empty
                && GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),owner) == sessionEast,
                "only the current timed revocation removes active and parked originals while retaining the session grant");
            ReviewReturns(0,true,timedOnly:true);
            ReviewReturns(0,reviewer:owner,timedOnly:true);
        }
        finally
        {
            parkedVehicles.Remove(titleCars[0].Id);
            titleCars[0].Enabled = true;
        }
        Guest(other,second,"granted");
        Guest(other,second,"granted",west);
        Guest(other,third,"granted",east);
        Guest(nextGuest,second,"granted",spareId);
        titleCars[0].Enabled = false;
        parkedVehicles.Add(titleCars[0].Id,new(other.SteamId.Value,westCar,cart.VehicleId,cart.Model,
            titleCars[0].WorldTransform,titleCars[0].GetBounds(),[titleCars[0]]));
        var driverScope = ReviewReturns(2,true,driverAccount:second);
        Guest(other,second,"granted");
        var replacedDriverPass = GarageBindings.CommittedReturn(root.Id,owner);
        var otherDriverPass = GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),nextGuest);
        var separateIssuerPass = GarageBindings.CommittedReturn(spareRoot.Id,owner);
        ConfirmReturns(driverScope,"cleared",true);
        Check(GarageBindings.CommittedReturn(titleCars[0].Id,owner) == Guid.Empty
            && GarageBindings.CommittedReturn(root.Id,owner) == replacedDriverPass
            && GarageBindings.CommittedReturn(Guid.ParseExact(east,"N"),nextGuest) == otherDriverPass
            && GarageBindings.CommittedReturn(spareRoot.Id,owner) == separateIssuerPass,
            "driver review clears only the original parked grant and preserves replacement, other driver and other issuer");
        parkedVehicles.Remove(titleCars[0].Id);
        titleCars[0].Enabled = true;
        Guest(other,second,"granted",west);
        ParkWest();
        var parkedSeatRecord = parkedVehicles[titleCars[0].Id];
        try
        {
            originalPassengers[4].Active = false;
            OwnedSeatRead(other,west,false,-1,-1);
            void ParkedCapacity(Connection viewer,string vehicle,int expected,Action change = null)
            {
                Time.NowDouble += 0.25;
                Rpc.Caller = viewer;
                var nonce = Guid.NewGuid();
                var before = (replies.Count,garageReplies.Count,guestReplies.Count,ownedSeatReplies.Count,guestGrants.Count);
                var offset = parkedCapacityReplies.Count;
                ReadOwnedParkedCapacity(vehicle,Guid.Empty);
                if (change != null) Rpc.OnNextRecipient = _ => change();
                try
                {
                    ReadOwnedParkedCapacity(vehicle,nonce);
                    Check(parkedCapacityReplies.Skip(offset).Single() == (viewer,viewer.Id,nonce,expected)
                        && Rpc.Recipient == null && Rpc.OnNextRecipient == null && !titleCars[0].Enabled
                        && before == (replies.Count,garageReplies.Count,guestReplies.Count,ownedSeatReplies.Count,guestGrants.Count),
                        "parked design capacity never advertises free seats or retrieves the vehicle " + expected);
                }
                finally { Rpc.OnNextRecipient = null; }
            }
            ParkedCapacity(other,east,-1);
            ParkedCapacity(owner,west,-1);
            var replacementLayoutRecord = parkedSeatRecord with { };
            ParkedCapacity(other,west,-1,() => parkedVehicles[titleCars[0].Id] = replacementLayoutRecord);
            Check(ReferenceEquals(parkedVehicles[titleCars[0].Id],replacementLayoutRecord),
                "parked capacity preserves the replacement record");
            parkedVehicles[titleCars[0].Id] = parkedSeatRecord;
            ParkedCapacity(other,west,2);
            CheckNearestChoice(other,true,west,passengers:2,exactTitle:"Ouest");
            CheckNearestChoice(other,true,"",passengers:2,exactTitle:"East");
            CheckNearestChoice(owner,true,"",passengers:2,exactTitle:"West");
            CheckNearestChoice(other,true,"",passengers:3,exactTitle:"West");
            var parkedChair = originalPassengers[5];
            var chairIndex = Scene.Components.IndexOf(parkedChair);
            try
            {
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,other) && chairIndex >= 0,"parked title read selects the owner");
                    Scene.Components.RemoveAt(chairIndex);
                };
                CheckNearestChoice(other,true,null,passengers:2,exactTitle:"West");
                Check(Rpc.OnNextRecipient == null && !Scene.Components.Contains(parkedChair)
                    && ReferenceEquals(parkedVehicles[titleCars[0].Id],parkedSeatRecord) && !titleCars[0].Enabled,
                    "a missing passenger seat retires the parked choice without retrieval");
                CheckNearestChoice(other,true,"",passengers:2,exactTitle:"West");
                // Losing an authored chair invalidates the whole parked layout, even for a smaller party.
                CheckNearestChoice(other,true,"",passengers:1,exactTitle:"West");
            }
            finally
            {
                Rpc.OnNextRecipient = null;
                if (!Scene.Components.Contains(parkedChair)) Scene.Components.Insert(chairIndex,parkedChair);
            }
            CheckNearestChoice(other,true,west,passengers:1,exactTitle:"West");
            CheckNearestChoice(other,true,west,passengers:2,exactTitle:"West");
            void ParkedRide(Connection viewer,int minimum,string expected,int capacity)
            {
                Time.NowDouble += 0.25;
                Rpc.Caller = viewer;
                var request = Guid.NewGuid();
                var offset = parkedRideReplies.Count;
                var before = (replies.Count,garageReplies.Count,nearestChoices.Count,ownedRideReplies.Count,guestReplies.Count);
                if (expected == null) Rpc.OnNextRecipient = _ => parkedVehicles[titleCars[0].Id] = replacementLayoutRecord;
                try
                {
                    ReadNearestParkedRide(minimum,request);
                    Check((expected == null ? parkedRideReplies.Count == offset
                            && ReferenceEquals(parkedVehicles[titleCars[0].Id],replacementLayoutRecord)
                        : parkedRideReplies.Skip(offset).Single() == (viewer,viewer.Id,request,expected,capacity))
                        && Rpc.OnNextRecipient == null && Rpc.Recipient == null && !titleCars[0].Enabled
                        && before == (replies.Count,garageReplies.Count,nearestChoices.Count,ownedRideReplies.Count,guestReplies.Count),
                        "nearest parked ride checks owner, capacity and winner without retrieval or active fallback " + minimum);
                }
                finally { Rpc.OnNextRecipient = null; }
            }
            ParkedRide(owner,2,"",-1);
            ParkedRide(other,3,"",-1);
            ParkedRide(other,2,null,-1);
            ParkedRide(other,2,west,2);
            Check(ReferenceEquals(parkedVehicles[titleCars[0].Id],replacementLayoutRecord),
                "fresh nearest search uses the new parked record without changing it");
            parkedVehicles[titleCars[0].Id] = parkedSeatRecord;
            SeatChoices(other,2,true,1,[west]);
            SeatChoices(owner,2,true,1,[]);
            SeatChoices(other,3,true,1,[]);
            SeatChoices(other,2,false,1,new[] { id,east }.OrderBy(key => key,StringComparer.Ordinal).ToArray());
            SeatRead(other,"Passenger design capacity ≥ 2 · Free seats and retrieval unchecked · Parked · 1/1\n" + west,
                minimum:2,parkedOnly:true);
            SeatRead(owner,"No matching vehicles.",minimum:2,parkedOnly:true);
            SeatRead(other,"No matching vehicles.",minimum:3,parkedOnly:true);
            SeatRead(other,"Driver seat free · Passenger seats free ≥ 2 · Active · 1/1\n"
                + string.Join("\n",new[] { id,east }.OrderBy(key => key,StringComparer.Ordinal)),minimum:2);
            foreach (var changedRecord in new[] { parkedSeatRecord with { Account = owner.SteamId.Value },
                parkedSeatRecord with { ModelId = "qa.other" } })
            {
                ResourceLibrary.Mounted = ChangeSeats(() => parkedVehicles[titleCars[0].Id] = changedRecord);
                SeatRead(other,"No matching vehicles.",minimum:2,parkedOnly:true);
                Check(ReferenceEquals(parkedVehicles[titleCars[0].Id],changedRecord),"parked seat search preserves replacement");
                parkedVehicles[titleCars[0].Id] = parkedSeatRecord;
            }
        }
        finally
        {
            ResourceLibrary.Mounted = seatCatalog;
            parkedVehicles[titleCars[0].Id] = parkedSeatRecord;
            foreach (var originalSeat in originalPassengers) Scene.Components.Remove(originalSeat);
        }
        seat.IsOccupied = true;
        var driverNonce = Guid.NewGuid();
        RevokeDriver(other,second,"revoked",driverNonce);
        Check(seat.IsOccupied && parkedVehicles.ContainsKey(titleCars[0].Id),"driver removal leaves occupant and parking intact");
        seat.IsOccupied = false;
        Status(other,"unshared");
        Guest(other,null,"unshared",west);
        Guest(other,null,"shared",east);
        Guest(nextGuest,null,"shared",spareId);
        Guest(other,second,"granted");
        RevokeDriver(other,second,null,driverNonce);
        RevokeDriver(fresh,second,null);
        foreach (var invalid in new[] { null,"",first,second + " " }) RevokeDriver(other,invalid,"blocked");
        Status(other,"shared");
        RevokeDriver(other,second,"revoked");
        RevokeDriver(other,second,"blocked");
        Guest(other,null,"shared",east);
        Guest(nextGuest,"","revoked",spareId);
        parkedVehicles.Remove(titleCars[0].Id);
        titleCars[0].Enabled = true;
        void ParkWest()
        {
            titleCars[0].Enabled = false;
            parkedVehicles.Add(titleCars[0].Id,new(other.SteamId.Value,westCar,cart.VehicleId,cart.Model,
                titleCars[0].WorldTransform,titleCars[0].GetBounds(),[titleCars[0]]));
        }
        void RestoreWest()
        {
            parkedVehicles.Remove(titleCars[0].Id);
            titleCars[0].Enabled = true;
            LockGuest(other,false,"unlocked",vehicle:west);
        }
        Guid ReviewWest(Connection caller,bool available = true,bool active = false)
        {
            Time.NowDouble += 0.25;
            var review = active ? HandleActiveGuestReview(caller,west,Guid.NewGuid())
                : HandleParkedGuestReview(caller,west,Guid.NewGuid());
            Check(review is { } result && result.Recipient == caller.Id && result.Id == west
                && (result.Token != Guid.Empty) == available,"guest removal review belongs to the current owner and vehicle state");
            return review.Value.Token;
        }
        void RevokeParked(Connection caller,string expected,Guid? token = null)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            guestReplies.Clear();
            var prior = guestRevocations.Count;
            HandleGarageGuest(caller,west,null,true,nonce,parkedOnly:true,reviewToken:token);
            Check(token.HasValue && expected == "revoked"
                ? guestRevocations.Skip(prior).Single() == (owner,owner.Id) : guestRevocations.Count == prior,
                "only an accepted reviewed parked removal notifies the exact West guest");
            Check(guestReplies.Single() == (caller,caller.Id,nonce,expected) && Rpc.Recipient == null,
                "parked-only removal " + expected);
        }
        void ConfirmActiveWest(Guid token,string expected)
        {
            Time.NowDouble += 0.25;
            var nonce = Guid.NewGuid();
            guestReplies.Clear();
            var prior = guestRevocations.Count;
            HandleGarageGuest(other,west,null,true,nonce,activeOnly:true,reviewToken:token);
            Check(expected == "revoked" ? guestRevocations.Skip(prior).Single() == (owner,owner.Id)
                : guestRevocations.Count == prior,"active review notifies only the guest once on success");
            Check(guestReplies.Single() == (other,other.Id,nonce,expected) && Rpc.Recipient == null,
                "active-only confirmation " + expected);
        }
        Guest(other,second,"granted",west,timed:true);
        var westExpiry = Time.NowDouble + 600;
        LockGuest(other,true,"locked",vehicle:west);
        ParkWest();
        Locks(other,1,2,0,1);
        Check(PassPage(other,true,false,parkedPage:1) == $"Live issued passes · Parked · 1/1\n{west}"
            && PassPage(other,true,true,parkedPage:1) == $"Pass accordés en cours · Stationnés · 1/1\n{west}"
            && PassPage(other,true,false,parkedPage:2) == "Invalid vehicle page."
            && PassPage(owner,true,false,parkedPage:1) == "No matching vehicles.",
            "locked parked pass is listed by exact ID only for its issuer");
        Check(PassPage(other,true,false,activePage:1) == $"Live issued passes · Active · 1/1\n{east}","active list retains East and excludes parked West");
        var westDistance = (titleCars[0].WorldPosition - driver.WorldPosition).Length;
        CheckNearest(other,$"Nearest parked vehicle · {west} · {westDistance:0} units · near");
        CheckNearest(owner,"No eligible parked vehicles with this title.",exactTitle:"West");
        CheckNearest(other,"No eligible active vehicles with this title.",activeOnly:true,exactTitle:"West");
        CheckNearest(other,"No eligible parked vehicles with this title.",exactTitle:"Wes");
        var eastDistance = (titleCars[1].WorldPosition - driver.WorldPosition).Length;
        CheckNearest(other,$"Nearest active vehicle · {east} · {eastDistance:0} units · near",activeOnly:true,exactTitle:"East");
        {
            var markerAtRead = titleCars[0].GetComponent<GarageVehicleMarker>(true);
            var savedTitle = markerAtRead.OwnerLabel;
            var priorLocation = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count);
            var parkedAtRead = parkedVehicles[titleCars[0].Id];
            Time.NowDouble += 0.25;
            Rpc.Caller = other;
            Rpc.OnNextRecipient = viewer =>
            {
                Check(ReferenceEquals(viewer,other),"nearest titled vehicle selects its current owner");
                markerAtRead.OwnerLabel = "Depot";
            };
            try
            {
                ReadNearestGarageLabel("West",true,false);
                Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null && markerAtRead.OwnerLabel == "Depot"
                    && priorLocation == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count)
                    && ReferenceEquals(parkedAtRead,parkedVehicles[titleCars[0].Id]),
                    "changed title retires the old location without moving the parked vehicle");
                CheckNearest(other,"No eligible parked vehicles with this title.",exactTitle:"West");
                CheckNearestChoice(other,true,"",exactTitle:"West");
                Rpc.OnNextRecipient = _ => markerAtRead.OwnerLabel = savedTitle;
                CheckNearestChoice(other,true,null,exactTitle:"West");
                Check(Rpc.OnNextRecipient == null && markerAtRead.OwnerLabel == savedTitle,
                    "an empty title choice retires when the matching parked vehicle returns");
                CheckNearestChoice(other,true,west,exactTitle:"Ouest");
                CheckNearestChoice(other,false,east,exactTitle:"East");
                CheckNearestChoice(owner,true,"",exactTitle:"West");
            }
            finally { Rpc.OnNextRecipient = null; markerAtRead.OwnerLabel = savedTitle; }
        }
        CheckNearest(other,$"Véhicule stationné le plus proche · {west} · {westDistance:0} unités · à proximité",true,exactTitle:"Ouest");
        var beforeNearest = ResourceLibrary.Mounted;
        Action restoreAssignment = null;
        try
        {
            ResourceLibrary.Mounted = ChangeSeats(() => restoreAssignment ??= pair.ReplaceAssignmentForRead(westCar));
            CheckNearest(other,"No eligible parked vehicles.");
            Check(restoreAssignment != null,"mounted discovery replaced the same-owner assignment");
        }
        finally
        {
            ResourceLibrary.Mounted = beforeNearest;
            restoreAssignment?.Invoke();
        }
        CheckNearest(other,$"Véhicule stationné le plus proche · {west} · {westDistance:0} unités · à proximité",true);
        CheckNearestChoice(owner,true,"");
        Locks(owner,0,0,0,0);
        var lockOwnerIndex = Connection.All.IndexOf(other);
        var staleLockOwner = new Connection { Id = other.Id, SteamId = other.SteamId };
        try
        {
            ResourceLibrary.Mounted = ChangeSeats(() => car.Seat = lateChair);
            Locks(other,1,1,0,1);
            Check(car.Seat == lateChair,"changed active driver seat omitted while parked suspension remains");
            car.Seat = seat;
            ResourceLibrary.Mounted = ChangeSeats(() => Connection.All[lockOwnerIndex] = staleLockOwner);
            CheckGarageUsage(other,1,false,null,locks:true);
            Check(Connection.All[lockOwnerIndex] == staleLockOwner,"retired owner receives no fleet lock totals");
        }
        finally
        {
            car.Seat = seat;
            ResourceLibrary.Mounted = seatCatalog;
            Connection.All[lockOwnerIndex] = other;
        }
        AccessSummary(owner,"Driver access unavailable.",key:west);
        AccessSummary(other,"Ouest · Véhicule stationné. Accès invité verrouillé. Laissez-passer suspendu.",true,west);
        Time.NowDouble = westExpiry - 0.5;
        AccessSummary(other,"West · Parked. Guest access locked. Pass suspended.",key:west);
        AccessSummary(other,"West · Parked. Guest access locked. No active pass.",key:west);
        Locks(other,1,2,0,0);
        Check(PassPage(other,true,false,parkedPage:1) == "No matching vehicles.","expired parked pass leaves the list");
        RestoreWest();
        Guest(other,second,"granted",west);
        RevokeParked(other,"blocked");
        LockGuest(other,true,"locked",vehicle:west);
        ParkWest();
        ReviewWest(owner,false);
        var reparkedToken = ReviewWest(other);
        parkedVehicles[titleCars[0].Id] = parkedVehicles[titleCars[0].Id] with { };
        RevokeParked(other,"blocked",reparkedToken);
        var expiredReview = ReviewWest(other);
        Time.NowDouble += 29.75;
        RevokeParked(other,"blocked",expiredReview);
        var superseded = ReviewWest(other);
        var currentReview = ReviewWest(other);
        RevokeParked(owner,"blocked",currentReview);
        RevokeParked(other,"blocked",superseded);
        var westRecord = parkedVehicles[titleCars[0].Id];
        RevokeParked(owner,"blocked");
        AccessSummary(other,"West · Parked. Guest access locked. Pass suspended.",key:west);
        var approvedReview = ReviewWest(other);
        Time.NowDouble += 29.5;
        RevokeParked(other,"revoked",approvedReview);
        RevokeParked(other,"blocked",approvedReview);
        RevokeParked(other,"blocked");
        AccessSummary(other,"Ouest · Véhicule stationné. Accès invité verrouillé. Aucun laissez-passer actif.",true,west);
        LockGuest(other,true,"locked",vehicle:id);
        LabelCounts(other,"Accès invité verrouillé · 1/1\nChariot du quai · En activité · Accès invité verrouillé\nOuest · Stationné · Accès invité verrouillé",true,lockedOnly:true);
        LabelCounts(owner,"No named vehicles with guest access locked.",lockedOnly:true);
        LockedChoices(other,[id,west]);
        LockedChoices(owner,[]);
        var westMarker = titleCars[0].GetComponent<GarageVehicleMarker>(true);
        var originalWest = westMarker.OwnerLabel;
        var lockedMounts = ResourceLibrary.Mounted;
        var replacedWest = westRecord with { };
        IEnumerable<GameResource> DuringLockedRead(Action mutate)
        {
            mutate();
            foreach (var resource in lockedMounts) yield return resource;
        }
        try
        {
            CheckGarageChoices(other,request => RequestLockedGarageChoices(2,false,request),null);
            ResourceLibrary.Mounted = [];
            LockedChoices(other,null);
            ResourceLibrary.Mounted = DuringLockedRead(() => parkedVehicles[titleCars[0].Id] = replacedWest);
            LockedChoices(other,null);
            Check(ReferenceEquals(parkedVehicles[titleCars[0].Id],replacedWest),"locked inspection never restores a stale parked row");
            parkedVehicles[titleCars[0].Id] = westRecord;
            ResourceLibrary.Mounted = DuringLockedRead(() => westMarker.OwnerLabel = "North");
            LockedChoices(other,null);
            Check(westMarker.OwnerLabel == "North","retire the entire locked page on title turnover during discovery");
        }
        finally
        {
            ResourceLibrary.Mounted = lockedMounts;
            parkedVehicles[titleCars[0].Id] = westRecord;
            westMarker.OwnerLabel = originalWest;
        }
        LockedChoices(other,[id,west]);
        try
        {
            westMarker.OwnerLabel = "Pier Cart";
            LabelCounts(other,"Ambiguous title · Guest access locked · Vehicle matches 2 · Active 1 · Parked 1",lockedLabel:"Pier Cart");
            LabelCounts(owner,noLockedMatch,lockedLabel:"Pier Cart");
            LockGuest(other,false,"unlocked",vehicle:id);
            LabelCounts(other,"Guest access locked · Vehicle matches 1 · Active 0 · Parked 1",lockedLabel:"Pier Cart");
        }
        finally { westMarker.OwnerLabel = originalWest; }
        LockedChoices(other,[west]);
        LabelCounts(other,"Guest access locked · 1/1\nWest · Parked · Guest access locked",lockedOnly:true);
        Guest(other,null,"shared",east);
        Check(!titleCars[0].Enabled && ReferenceEquals(westRecord,parkedVehicles[titleCars[0].Id]),
            "exact guest removal keeps the same parked car, lock and sibling grant");
        RestoreWest();
        Guest(other,second,"granted",west);
        ParkWest();
        var replacedPass = ReviewWest(other);
        RevokeParked(other,"revoked");
        RestoreWest();
        Guest(other,second,"granted",west);
        ParkWest();
        RevokeParked(other,"blocked",replacedPass);
        RevokeParked(other,"blocked",approvedReview);
        Guest(other,null,"shared",west);
        RevokeParked(other,"revoked");
        parkedVehicles.Remove(titleCars[0].Id);
        titleCars[0].Enabled = true;
        Guest(other,second,"granted",west);
        var staleActive = ReviewWest(other,active:true);
        Guest(other,"","revoked",west);
        Guest(other,second,"granted",west);
        ConfirmActiveWest(staleActive,"blocked");
        var activeReview = ReviewWest(other,active:true);
        ParkWest();
        ConfirmActiveWest(activeReview,"blocked");
        RevokeParked(other,"blocked",activeReview);
        var parkedReview = ReviewWest(other);
        parkedVehicles.Remove(titleCars[0].Id);
        titleCars[0].Enabled = true;
        ConfirmActiveWest(parkedReview,"blocked");
        Guest(other,null,"shared",west);
        westCar.Seat.IsOccupied = true;
        FindLabel(other,west,"blocked",action:"find_vehicle");
        ReviewWest(owner,false,active:true);
        var reviewedRoot = ReviewWest(other,active:true);
        var westIndex = Scene.Components.IndexOf(titleCars[0]);
        var alternateRoot = new GameObject(Scene) { Id = titleCars[0].Id };
        Scene.Components[westIndex] = alternateRoot;
        try
        {
            Check(Scene.Directory.FindByGuid(titleCars[0].Id) == alternateRoot,"directory now resolves the same ID to another root");
            ConfirmActiveWest(reviewedRoot,"blocked");
            Check(westCar.Seat.IsOccupied,"replaced root cannot revoke or eject an occupied guest");
        }
        finally { Scene.Components[westIndex] = titleCars[0]; }
        Time.NowDouble += 0.25;
        var siblingRequest = Guid.NewGuid();
        guestReplies.Clear();
        HandleGarageGuest(other,east,null,true,siblingRequest,activeOnly:true,reviewToken:reviewedRoot);
        Check(guestReplies.Single() == (other,other.Id,siblingRequest,"blocked") && Rpc.Recipient == null
            && westCar.Seat.IsOccupied,"exact active token cannot revoke a sibling pass");
        var freshActive = ReviewWest(other,active:true);
        ConfirmActiveWest(reviewedRoot,"blocked");
        var ownerIndex = Connection.All.IndexOf(other);
        var replacementOwner = new Connection { Id = other.Id, SteamId = other.SteamId };
        Connection.All[ownerIndex] = replacementOwner;
        try
        {
            Time.NowDouble += 0.25;
            guestReplies.Clear();
            HandleGarageGuest(other,west,null,true,Guid.NewGuid(),activeOnly:true,reviewToken:freshActive);
            Check(HandleActiveGuestReview(other,west,Guid.NewGuid()) == null && guestReplies.Count == 0
                && westCar.Seat.IsOccupied,"retired owner cannot review or revoke an occupied active pass");
        }
        finally { Connection.All[ownerIndex] = other; }
        ConfirmActiveWest(freshActive,"revoked");
        ConfirmActiveWest(freshActive,"blocked");
        Check(westCar.Seat.IsOccupied && guestRevocations.SequenceEqual([(owner,owner.Id),(other,other.Id),(owner,owner.Id),(owner,owner.Id)]),
            "only the parked and active token confirmations notify, with no ejection or replay");
        westCar.Seat.IsOccupied = false;
        Guest(other,null,"unshared",west);
        Guest(other,null,"shared",east);
        void NextChoice(Connection who,string expected,bool french = false,bool issued = false)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = who;
            var request = Guid.NewGuid();
            var unchanged = pair.SnapshotPasses();
            var before = (replies.Count,recipients.Count,guestReplies.Count,guestReturns.Count);
            var choices = issued ? modelChoices : borrowedChoices;
            var opposite = issued ? borrowedChoices : modelChoices;
            var otherCount = opposite.Count;
            choices.Clear();
            void Request(Guid token)
            {
                if (issued) RequestNextIssuedPassChoice(french,token);
                else RequestNextBorrowedPassChoice(french,token);
            }
            Request(request);
            Request(Guid.NewGuid());
            Check(opposite.Count == otherCount && (expected == null ? choices.Count == 0 : choices.Single() == (who,who.Id,request,expected,"",""))
                && Rpc.Recipient == null && unchanged()
                && before == (replies.Count,recipients.Count,guestReplies.Count,guestReturns.Count),
                "next pass choice returns only its private root or return reference without modifying the pass or posting text");
        }
        string NextPass(Connection who,bool issued,bool french = false) => PassPage(who,issued,french,next:true);
        NextChoice(nextGuest,"");
        NextChoice(owner,"");
        Check(NextPass(other,true) == "No timed issued passes." && NextPass(nextGuest,false) == "No timed borrowed passes.",
            "session-only grants do not qualify for next expiry");
        Guest(other,second,"granted",id,timed:true);
        var sharedEnd = Time.NowDouble + 600;
        var longReference = Guid.ParseExact(NextPass(owner,false).Split(' ').Last(),"N");
        Guest(other,second,"short_granted",west,timed:true,shortPass:true);
        var westDeadline = Time.NowDouble + 120;
        Check(NextPass(other,true) == $"{cart.DisplayName} · Guest access unlocked · 120 s left · Vehicle {west}"
            && NextPass(owner,false).EndsWith(" · Return " + PassPage(owner,false,false).Split('\n')
                .Single(line => line.Contains(" · 2 min left · ")).Split(' ').Last()),
            "later short grant wins over earlier ten-minute grant on both sides");
        NextChoice(owner,GarageBindings.CommittedReturn(Guid.ParseExact(west,"N"),owner).ToString("N"),true);
        NextChoice(other,"");
        NextChoice(other,west,issued:true);
        NextChoice(owner,"",issued:true);
        NextChoice(new Connection { Id = owner.Id, SteamId = owner.SteamId },null);
        void PassReadTurnover(Connection currentDriver,bool issued,bool typed = false)
        {
            var index = Connection.All.IndexOf(currentDriver);
            var passReplacement = new Connection { Id = currentDriver.Id, SteamId = currentDriver.SteamId };
            var mountedPasses = ResourceLibrary.Mounted;
            var counts = (replies.Count,recipients.Count);
            IEnumerable<GameResource> SwapDuringPassRead()
            {
                Connection.All[index] = passReplacement;
                foreach (var model in mountedPasses) yield return model;
            }
            try
            {
                ResourceLibrary.Mounted = SwapDuringPassRead();
                Time.NowDouble += 0.25;
                Rpc.Caller = currentDriver;
                if (typed) NextChoice(currentDriver,null,issued:issued);
                else if (issued) ReadNextIssuedPass(false);
                else ReadNextBorrowedPass(false);
                Check(ReferenceEquals(Connection.All[index],passReplacement) && Rpc.Recipient == null
                    && counts == (replies.Count,recipients.Count),"same-ID turnover suppresses private next pass during discovery");
            }
            finally
            {
                Connection.All[index] = currentDriver;
                ResourceLibrary.Mounted = mountedPasses;
            }
        }
        PassReadTurnover(owner,false,true);
        PassReadTurnover(owner,false);
        PassReadTurnover(other,true);
        PassReadTurnover(other,true,true);
        Check(NextPass(other,true).EndsWith(" · Vehicle " + west)
            && NextPass(owner,false).Contains(" · Return ") && westCar.Seat.CanEnter(actor),
            "restored issuer and borrower can still read and use the original short pass");
        var passCatalog = ResourceLibrary.Mounted;
        try
        {
            LimitsSystem.MaxVehicles = 4;
            OwnedSeatRead(other,peerId,false,-1,-1);
            RetireSeatRead(() => GarageBindings.Bind(console,first,peerId,cart.VehicleId),
                () => ReadGarageSeats(peerId,false));
            Check(pair.AssignedTo(peerCar,other.SteamId.Value),"assignment during unavailable seat feedback remains committed");
            // The passenger fixture has removed its chairs. Only the original driver seat remains.
            OwnedSeatRead(other,peerId,true,0,0);
            Guest(other,third,"granted",peerId);
            var allIssued = PassPage(other,true,false).Split('\n');
            var lastIssued = PassPage(other,true,true,issuedPage:2).Split('\n');
            var issuedLabels = allIssued.Skip(1).Concat(lastIssued.Skip(1)).ToArray();
            Check(allIssued.Length == 4 && lastIssued.Length == 2
                && allIssued[0] == "Shared vehicles · Timed 2 · Session 2 · 1/2"
                && lastIssued[0] == "Véhicules partagés · Durée limitée 2 · Session 2 · 2/2"
                && new[] { id,west,east,peerId }.All(key => issuedLabels.Count(row => row.EndsWith(" " + key)) == 1)
                && !issuedLabels.Any(row => row.Contains(longReference.ToString("N"))),
                "owner totals precede paging and preserve four exact roots without borrower references");
            var expiringCode = GarageBindings.CommittedReturn(titleCars[0].Id,owner).ToString("N");
            Time.NowDouble = westDeadline - 0.5;
            BorrowedWindow(owner,expiringCode,1);
            ResourceLibrary.Mounted = ChangeSeats(() => Time.NowDouble = westDeadline);
            var afterExpiry = PassPage(other,true,false,advance:0);
            Check(Time.NowDouble == westDeadline && afterExpiry.StartsWith("Shared vehicles · Timed 1 · Session 2 · 1/1\n")
                && !afterExpiry.Contains(west) && afterExpiry.Contains(id),"issued totals exclude a pass expiring during discovery");
            BorrowedWindow(owner,expiringCode,0,advance:0);
            IssuedWindow(other,west,0,advance:0);
        }
        finally
        {
            ResourceLibrary.Mounted = passCatalog;
            Guest(other,"","revoked",peerId);
            GarageBindings.Unbind(console,first,peerId);
            LimitsSystem.MaxVehicles = 3;
        }
        Time.NowDouble = sharedEnd - 120.25;
        Guest(other,second,"short_granted",west,timed:true,shortPass:true);
        var shortReference = PassPage(owner,false,false).Split('\n').Skip(1)
            .Select(line => Guid.ParseExact(line.Split(' ').Last(),"N")).Single(code => code != longReference);
        var longFirst = longReference.CompareTo(shortReference) < 0;
        var tieCode = longFirst ? longReference : shortReference;
        var tieVehicle = longFirst ? id : west;
        Check(NextPass(owner,false,true) == $"{cart.DisplayName} · Accès invité déverrouillé · Encore 120 s · Retour {tieCode:N}"
            && NextPass(other,true) == $"{cart.DisplayName} · Guest access unlocked · 120 s left · Vehicle {tieVehicle}",
            "equal deadlines use the same lowest return GUID but only the borrower sees that reference");
        NextChoice(owner,tieCode.ToString("N"));
        NextChoice(other,tieVehicle,true,true);
        var samePasses = pair.SnapshotPasses();
        var sharedLogs = Log.Lines.Count;
        GarageBindings.ListOwnerShared(other,first);
        GarageBindings.ListShared(other);
        Check(Log.Lines.Count == sharedLogs,"live pass list is operator only");
        GarageBindings.ListShared(console,2);
        Check(Log.Lines.Last() == "Use rp_garage_list_shared with a page from 1 to 1.","live pass page bounds");
        void SharedRows(bool timed)
        {
            var prior = Log.Lines.Count;
            GarageBindings.ListShared(console);
            var rows = Log.Lines.Last().Split('\n');
            Check(Log.Lines.Count == prior + 1 && rows.Length == (timed ? 4 : 2)
                && rows.Any(line => line.StartsWith(east + " | ") && line.EndsWith(" · session pass"))
                && new[] { id,west }.All(key => rows.Any(line => line.StartsWith(key + " | ") && line.EndsWith(" · timed pass")) == timed)
                && !Log.Lines.Last().Contains(second) && !Log.Lines.Last().Contains(third)
                && !Log.Lines.Last().Contains(longReference.ToString("N")) && !Log.Lines.Last().Contains(shortReference.ToString("N"))
                && samePasses(),"operator listing filters live passes without revealing guests, returning references or retiring records");
        }
        westCar.Seat.IsOccupied = true;
        try { SharedRows(true); }
        finally { westCar.Seat.IsOccupied = false; }
        owner.IsActive = false;
        try { SharedRows(false); }
        finally { owner.IsActive = true; }
        SharedRows(true);
        LockGuest(other,true,"locked",vehicle:id);
        LockGuest(other,true,"locked",vehicle:west);
        ParkWest();
        Locks(other,2,1,0,2);
        void LockedRows(bool retained)
        {
            var prior = Log.Lines.Count;
            GarageBindings.ListLocked(other);
            GarageBindings.ListLocked(console);
            var rows = Log.Lines.Last().Split('\n');
            var suffix = retained ? "retained pass" : "no current grant";
            Check(Log.Lines.Count == prior+1 && rows.Length == 3
                && rows.Any(row => row.StartsWith(id + " | ") && row.Contains(" | active · guest access locked · " + suffix))
                && rows.Any(row => row.StartsWith(west + " | ") && row.Contains(" | parked · guest access locked · " + suffix))
                && !Log.Lines.Last().Contains(second) && !Log.Lines.Last().Contains(third) && samePasses(),
                "host-only inspection separates active and parked locks without revealing drivers or mutating passes");
        }
        LockedRows(true);
        void InspectRoot(string key,string expected)
        {
            var before = Log.Lines.Count;
            var parkedBefore = parkedVehicles.ToArray();
            var liveBefore = pair.SnapshotRelease(car);
            var storedBefore = pair.SnapshotRelease(westCar);
            var outputBefore = (replies.Count,garageReplies.Count,guestRevocations.Count);
            GarageBindings.Inspect(other,key);
            GarageBindings.Inspect(console,key);
            Check(Log.Lines.Count == before+1 && Log.Lines.Last() == expected
                && liveBefore() && storedBefore() && parkedVehicles.SequenceEqual(parkedBefore)
                && outputBefore == (replies.Count,garageReplies.Count,guestRevocations.Count),
                "operator inspection reports exactly one anonymous row without changing bindings, locks or passes");
        }
        Time.NowDouble = sharedEnd - 12.75;
        var activeInspection = $"{id} | {cart.VehicleId} | active · guest access locked · 13 s left · timed pass";
        InspectRoot(id,activeInspection + " · Driver seat free · Passenger seats free 0/0");
        var inspectionCatalog = ResourceLibrary.Mounted;
        try
        {
            seat.IsOccupied = true;
            InspectRoot(id,activeInspection + " · Driver seat occupied · Passenger seats free 0/0");
            ResourceLibrary.Mounted = ChangeSeats(() => seat.IsOccupied = false);
            InspectRoot(id,activeInspection + " · Seat counts unavailable");
            Check(!seat.IsOccupied,"driver change during catalog discovery invalidates seat counts");
        }
        finally { seat.IsOccupied = false; ResourceLibrary.Mounted = inspectionCatalog; }
        InspectRoot(west,$"{west} | {cart.VehicleId} | parked · guest access locked · 13 s left · timed pass · Seat counts unavailable");
        InspectRoot(root.Id.ToString("D"),"Garage vehicle unavailable.");
        InspectRoot(shortReference.ToString("N"),"Garage vehicle unavailable.");
        InspectRoot("ABCDEF0123456789ABCDEF0123456789","Garage vehicle unavailable.");
        var ambiguousCar = new FourWheelVehicle { GameObject = new GameObject(Scene) { Id = root.Id } };
        Scene.Components.Add(ambiguousCar);
        try { InspectRoot(id,"Garage vehicle unavailable."); }
        finally { Scene.Components.Remove(ambiguousCar); }
        BorrowedWindow(owner,longReference.ToString("N"),13);
        BorrowedWindow(owner,shortReference.ToString("N"),13);
        BorrowedWindow(nextGuest,shortReference.ToString("N"),0);
        BorrowedWindow(owner,west,0);
        IssuedWindow(other,id,12);
        IssuedWindow(other,west,12);
        IssuedWindow(other,east,-1);
        IssuedWindow(owner,west,0);
        IssuedWindow(nextGuest,id,0);
        IssuedWindow(other,longReference.ToString("N"),0);
        IssuedWindow(new Connection { Id = other.Id, SteamId = other.SteamId },id,null);
        var lockCatalog = ResourceLibrary.Mounted;
        Action restorePass = null;
        try
        {
            ResourceLibrary.Mounted = ChangeSeats(() => restorePass ??= pair.ReplacePassForRead(westCar));
            Locks(other,2,1,0,1);
            Check(restorePass != null,"replacement during discovery excludes only the stale suspended pass");
            restorePass();
            restorePass = null;
            ResourceLibrary.Mounted = ChangeSeats(() => Time.NowDouble = double.NaN);
            CheckGarageUsage(other,1,false,"Guest lock summary unavailable.",locks:true);
            Check(double.IsNaN(Time.NowDouble),"invalid final clock withholds lock totals");
            Time.NowDouble = sharedEnd - 1.25;
            ResourceLibrary.Mounted = ChangeSeats(() => Time.NowDouble = sharedEnd);
            Locks(other,2,1,0,0);
            Check(Time.NowDouble == sharedEnd && samePasses(),
                "active and parked suspensions expire together at publication without mutating either record");
            ResourceLibrary.Mounted = lockCatalog;
            LockedRows(false);
            InspectRoot(west,$"{west} | {cart.VehicleId} | parked · guest access locked · no current grant · Seat counts unavailable");
        }
        finally
        {
            restorePass?.Invoke();
            ResourceLibrary.Mounted = lockCatalog;
            // Restore the pre-discovery instant for the independent operator reads below.
            Time.NowDouble = sharedEnd - 1;
            RestoreWest();
            LockGuest(other,false,"unlocked",vehicle:id);
        }
        Time.NowDouble = sharedEnd - 0.25;
        var beforeDiscovery = ResourceLibrary.Mounted;
        try
        {
            ResourceLibrary.Mounted = ChangeSeats(() => Time.NowDouble = sharedEnd);
            GarageBindings.ListOwnerShared(console,first);
            Check(Time.NowDouble == sharedEnd && Log.Lines.Last() == "Garage registry unavailable." && samePasses(),
                "owner pass membership expiring during inspection retires the entire page");
            Time.NowDouble = sharedEnd - 0.25;
            ResourceLibrary.Mounted = ChangeSeats(() => Time.NowDouble = sharedEnd);
            GarageBindings.ListShared(console);
            Check(Time.NowDouble == sharedEnd && Log.Lines.Last() == "Garage registry unavailable." && samePasses(),
                "expiry during catalog discovery invalidates the entire listing without retiring the original records");
        }
        finally { ResourceLibrary.Mounted = beforeDiscovery; }
        SharedRows(false);
        Check(PassPage(owner,false,false,next:true,advance:0) == "No timed borrowed passes." && NextPass(other,true,true) == "Aucun pass accordé à durée limitée.",
            "both timed passes disappear at equality without selecting the session grant");
        BorrowedWindow(owner,shortReference.ToString("N"),0);
        void DepartFleet(Actor leaving) => ((Global.IConnectionEvents)pair).OnPlayerLeft(new PlayerData { Network = leaving });
        NextChoice(owner,"");
        NextChoice(other,"",issued:true);
        var expiryNotices = (endedPasses.Count,guestRevocations.Count);
        DepartFleet(actor);
        Check(expiryNotices == (endedPasses.Count,guestRevocations.Count),"expired grants do not send departure notices");
        Guest(other,second,"granted");
        Guest(other,second,"granted",west);
        var multipleNotices = endedPasses.Count;
        DepartFleet(actor);
        Check(endedPasses.Skip(multipleNotices).Single() == (other,other.Id) && !seat.CanEnter(actor)
            && !westCar.Seat.CanEnter(actor),"two passes to a departing guest produce one private owner notice");
        GarageBindings.Unbind(console,first,west);
        GarageBindings.Unbind(console,first,east);
        LimitsSystem.MaxVehicles = priorLimit;
        foreach (var go in titleCars)
            Scene.Components.RemoveAll(o => o == go || o is Component part && part.GameObject == go);
        FindLabel(other,"Pier Cart","matched","active");
        GarageBindings.Bind(console,second,peerId,cart.VehicleId);
        void ClearPasses(Connection caller,bool borrowed,string expected,Guid? replay = null)
        {
            Time.NowDouble += 0.25;
            var nonce = replay ?? Guid.NewGuid();
            guestReplies.Clear();
            var beforeReturns = guestReturns.Count;
            HandleGarageGuest(caller,null,null,!borrowed,nonce,revokeAll:!borrowed,returnAll:borrowed);
            Check(guestReturns.Count == beforeReturns,"bulk removal and replay never send individual owner notices");
            Check(Rpc.Recipient == null && (expected is null ? guestReplies.Count == 0 : guestReplies.Single() == (caller,caller.Id,nonce,expected)),
                $"private bulk guest response {expected}");
        }
        Guest(other,second,"granted");
        Guest(owner,first,"granted",peerId);
        Aim(owner,collider,"blocked");
        Aim(owner,new GameObject(Scene) { Parent = peerRoot },"aimed");
        ClearPasses(nextGuest,false,"unchanged");
        ClearPasses(nextGuest,true,"none");
        Check(seat.CanEnter(actor) && peerSeat.CanEnter(driver),"unrelated session cannot clear either pass");
        var reciprocalEnded = endedPasses.Count;
        var reciprocalRevoked = guestRevocations.Count;
        DepartFleet(driver);
        DepartFleet(driver);
        Check(!seat.CanEnter(actor) && !peerSeat.CanEnter(driver) && endedPasses.Count == reciprocalEnded
            && guestRevocations.Skip(reciprocalRevoked).Single() == (owner,owner.Id) && Rpc.Recipient == null,
            "reciprocal departure prefers one revocation and removes both grants before replay");
        Guest(other,second,"granted");
        Guest(owner,first,"granted",peerId);
        var clearId = Guid.NewGuid();
        ClearPasses(other,false,"cleared",clearId);
        ClearPasses(other,false,"unchanged");
        Check(!seat.CanEnter(actor) && peerSeat.CanEnter(driver),"revoke all keeps the caller's borrowed access");
        Guest(other,second,"granted");
        ClearPasses(other,false,null,clearId);
        Check(seat.CanEnter(actor),"old bulk revoke cannot clear a later grant");
        string PassPage(Connection who,bool issued,bool french,string reference = null,bool next = false,int? parkedPage = null,int? activePage = null,double advance = 0.25,int issuedPage = 1)
        {
            Time.NowDouble += advance;
            var prior = replies.Count;
            Rpc.Caller = who;
            if (parkedPage is int number) ReadParkedPassIds(number,french);
            else if (activePage is int activeNumber) ReadActivePassIds(activeNumber,french);
            else if (next && french) GaragePassesCommand(issued ? "next-issued" : "next-borrowed",french:"fr");
            else if (next) GaragePassesCommand(issued ? "next-issued" : "next-borrowed");
            else if (reference != null && issued) ReadIssuedPass(reference,french);
            else if (reference != null) ReadBorrowedPass(reference,french);
            else if (issued) GaragePassesCommand("issued",issuedPage.ToString(),french ? "fr" : "en");
            else GaragePassesCommand("borrowed",french:french ? "true" : "false");
            var prefix = ReplyStatus(who);
            Check(replies.Count == prior+1 && recipients.Last() == (who,who.Id) && Rpc.Recipient == null
                && replies.Last().StartsWith(prefix),"only the requesting driver receives the pass page");
            return replies.Last()[prefix.Length..];
        }
        string BorrowedReference()
        {
            var page = PassPage(other,false,false);
            var code = page.Split(' ').Last();
            Check(Guid.TryParseExact(code,"N",out var key) && key != Guid.Empty && key.ToString("N") == code
                && code != peerId && page == $"Borrowed vehicles · 1/1\n{cart.DisplayName} · Return {code}"
                && PassPage(other,false,true) == $"Véhicules empruntés · 1/1\n{cart.DisplayName} · Retour {code}"
                && PassPage(owner,true,false) == $"Shared vehicles · 1/1\n{cart.DisplayName} · Vehicle {peerId}",
                "only the borrower receives a bilingual opaque grant reference");
            return code;
        }
        void ReturnOne(Connection who,string code,string expected,Guid? prior = null)
        {
            Time.NowDouble += 0.25;
            var nonce = prior ?? Guid.NewGuid();
            var ordinary = replies.Count;
            guestReplies.Clear();
            var beforeReturns = guestReturns.Count;
            HandleGarageGuest(who,code,null,false,nonce,returnOne:true);
            Check(expected == "returned" ? guestReturns.Skip(beforeReturns).Single() == (owner,owner.Id)
                : guestReturns.Count == beforeReturns,"exact return notifies only the original owner once per committed pass");
            Check(ordinary == replies.Count && Rpc.Recipient == null && (expected is null ? guestReplies.Count == 0
                : guestReplies.Single() == (who,who.Id,nonce,expected)),"private single-pass return " + expected);
        }
        void BorrowedWindow(Connection who,string reference,int? seconds,double advance = 0.25) =>
            PassWindow(who,reference,seconds,advance,false);
        void IssuedWindow(Connection who,string vehicle,int? seconds,double advance = 0.25) =>
            PassWindow(who,vehicle,seconds,advance,true);
        void PassWindow(Connection who,string reference,int? seconds,double advance,bool issued)
        {
            Time.NowDouble += advance;
            var nonce = Guid.NewGuid();
            var unchanged = pair.SnapshotPasses();
            var before = (replies.Count,recipients.Count,guestReplies.Count,guestReturns.Count,guestRevocations.Count);
            borrowedWindows.Clear();
            issuedWindows.Clear();
            Rpc.Caller = who;
            Action<string,Guid> read = issued ? ReadIssuedPassWindow : ReadBorrowedPassWindow;
            read(reference,Guid.Empty);
            read(reference,nonce);
            var rows = issued ? issuedWindows : borrowedWindows;
            Check((seconds.HasValue ? rows.Single() == (who,who.Id,nonce,seconds.Value) : rows.Count == 0)
                && (issued ? borrowedWindows : issuedWindows).Count == 0
                && before == (replies.Count,recipients.Count,guestReplies.Count,guestReturns.Count,guestRevocations.Count)
                && Rpc.Recipient == null && unchanged(),$"private read-only pass window issued={issued} seconds={seconds}");
        }
        void BorrowedChoices(Connection who,string expected,bool french = false,int page = 1,string expectedNext = "",bool sessionOnly = false,bool timedOnly = false,bool suspended = false,double advance = 0.25)
        {
            Time.NowDouble += advance;
            Rpc.Caller = who;
            var nonce = Guid.NewGuid();
            var before = (replies.Count,recipients.Count,modelChoices.Count,guestReplies.Count,guestReturns.Count,guestRevocations.Count);
            borrowedChoices.Clear();
            var passesUnchanged = pair.SnapshotPasses();
            Action<int,bool,Guid> read = suspended ? RequestSuspendedBorrowedChoices : timedOnly ? RequestTimedBorrowedChoices :
                sessionOnly ? RequestSessionBorrowedChoices : RequestBorrowedPassChoices;
            read(page,french,Guid.Empty);
            read(page,french,nonce);
            read(page,french,Guid.NewGuid());
            Check((expected == null ? borrowedChoices.Count == 0 : borrowedChoices.Single() == (who,who.Id,nonce,expected,expectedNext,""))
                && before == (replies.Count,recipients.Count,modelChoices.Count,guestReplies.Count,guestReturns.Count,guestRevocations.Count)
                && Rpc.Recipient == null && passesUnchanged(),"private borrowed picker returns only live personal references without taking action");
        }
        void NearestBorrowed(Connection who,string expected,int? minimum = null,bool minute = false,[System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = who;
            var nonce = Guid.NewGuid();
            var unchanged = pair.SnapshotPasses();
            var counts = (replies.Count,recipients.Count,guestGrants.Count,guestReturns.Count,guestRevocations.Count);
            nearestBorrowedChoices.Clear();
            if (minute) RequestNearestBorrowedMinuteChoice(minimum.Value,nonce);
            else if (minimum is int requiredSeats) RequestNearestBorrowedSeatChoice(requiredSeats,nonce);
            else RequestNearestBorrowedPassChoice(nonce);
            var observed = nearestBorrowedChoices.Count == 0 ? "<silent>" :
                string.Join(",",nearestBorrowedChoices.Select(row => row.Item4 == "" ? "<empty>" : row.Item4));
            var same = unchanged();
            var exact = nearestBorrowedChoices.Count == 1 && nearestBorrowedChoices.Single() == (who,who.Id,nonce,expected);
            Check((expected == null ? nearestBorrowedChoices.Count == 0 : exact)
                && counts == (replies.Count,recipients.Count,guestGrants.Count,guestReturns.Count,guestRevocations.Count)
                && Rpc.Recipient == null && same,
                $"nearest borrowed Garage.cs line {line} seats {minimum?.ToString() ?? "any"} expected {expected ?? "<silent>"} observed {observed} exact {exact} stable {same} live {ReferenceEquals(FindLivePlayer(who),driver)}");
        }
        Guid ReviewReturns(int count,bool issued = false,Connection reviewer = null,string driverAccount = null,bool sessionOnly = false,bool timedOnly = false)
        {
            reviewer ??= other;
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var unchanged = pair.SnapshotPasses();
            var prior = (replies.Count,guestReplies.Count,guestReturns.Count);
            borrowedReviews.Clear();
            issuedReviews.Clear();
            if (driverAccount != null) HandleDriverRevocationReview(reviewer,driverAccount,request);
            else if (timedOnly && issued) HandleTimedPassRevocationReview(reviewer,request);
            else if (timedOnly) HandleTimedPassReturnReview(reviewer,request);
            else if (sessionOnly && issued) HandleSessionPassRevocationReview(reviewer,request);
            else if (sessionOnly) HandleSessionPassReturnReview(reviewer,request);
            else if (issued) HandleIssuedRevocationReview(reviewer,request);
            else HandleBorrowedReturnReview(reviewer,request);
            var row = (issued ? issuedReviews : borrowedReviews).Single();
            Check(issuedReviews.Count + borrowedReviews.Count == 1,"only the requested pass direction receives a preview");
            Check(row == (reviewer,reviewer.Id,request,row.Token,count) && (row.Token == Guid.Empty) == (count == 0)
                && Rpc.Recipient == null && unchanged() && prior == (replies.Count,guestReplies.Count,guestReturns.Count),
                "private return review binds the original passes without changing them");
            return row.Token;
        }
        void ConfirmReturns(Guid token,string expected,bool issued = false,Connection reviewer = null)
        {
            reviewer ??= other;
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var prior = (replies.Count,guestReturns.Count);
            guestReplies.Clear();
            if (issued) HandleGarageGuest(reviewer,null,null,true,request,revokeAll:true,issuedToken:token);
            else HandleGarageGuest(reviewer,null,null,false,request,returnAll:true,borrowedToken:token);
            Check(guestReplies.Single() == (reviewer,reviewer.Id,request,expected) && Rpc.Recipient == null
                && prior == (replies.Count,guestReturns.Count),"private scoped return " + expected);
        }
        var olderIssue = ReviewReturns(1,true);
        Guest(other,second,"granted");
        ConfirmReturns(olderIssue,"unchanged",true);
        var expiredIssue = ReviewReturns(1,true);
        Time.NowDouble += 9.75;
        ConfirmReturns(expiredIssue,"unchanged",true);
        Check(seat.CanEnter(actor),"replaced and expired issued reviews cannot revoke the current pass");
        var liveIssue = ReviewReturns(1,true);
        var replacedReview = ReviewReturns(1);
        ConfirmReturns(replacedReview,"unchanged",true);
        ConfirmReturns(liveIssue,"cleared",true);
        Check(!seat.CanEnter(actor) && peerSeat.CanEnter(driver),"issued confirmation leaves the reciprocal borrowed pass alone");
        Guest(other,second,"granted");
        ConfirmReturns(liveIssue,"unchanged",true);
        var priorReference = GarageBindings.CommittedReturn(peerRoot.Id,other);
        Guest(owner,first,"granted",peerId);
        var oldCode = BorrowedReference();
        Check(Guid.Parse(oldCode) != priorReference,"same guest replacement changes the reviewed identity");
        NearestBorrowed(other,oldCode);
        NearestBorrowed(new Connection { Id = other.Id, SteamId = other.SteamId },null);
        BorrowedChoices(other,oldCode);
        BorrowedChoices(other,oldCode,true);
        BorrowedChoices(new Connection { Id = other.Id, SteamId = other.SteamId },null,sessionOnly:true);
        BorrowedChoices(other,oldCode,sessionOnly:true);
        BorrowedChoices(other,"",suspended:true);
        BorrowedChoices(other,"",timedOnly:true);
        BorrowedChoices(other,null,page:2);
        BorrowedChoices(nextGuest,"");
        ReturnOne(owner,oldCode,"none");
        ReturnOne(nextGuest,oldCode,"none");
        Guest(nextGuest,first,"granted",spareId);
        ConfirmReturns(replacedReview,"none");
        BorrowedWindow(other,oldCode,-1);
        BorrowedWindow(other,priorReference.ToString("N"),0);
        BorrowedWindow(other,"bad",0);
        BorrowedWindow(new Connection { Id = other.Id, SteamId = other.SteamId },oldCode,null);
        Check(peerSeat.CanEnter(driver) && spareSeat.CanEnter(driver),"replacement and later grant survive old confirmation");
        var borrowedSessionPage = PassPage(other,false,false).Split('\n');
        Check(borrowedSessionPage[0] == "Borrowed vehicles · Timed 0 · Session 2 · Next expiring skips session passes. · 1/1"
            && PassPage(other,false,true).Split('\n')[0] == "Véhicules empruntés · Durée limitée 0 · Session 2 · La prochaine expiration exclut les pass de session. · 1/1",
            "borrower sees session totals and why neither pass can be next to expire");
        var passCodes = borrowedSessionPage.Skip(1).Select(line => line.Split(' ').Last()).ToArray();
        Check(passCodes.Length == 2 && passCodes.Contains(oldCode) && !passCodes.Contains(spareId)
            && !passCodes.Contains(peerId),"two borrowed references exclude both owner roots");
        var spareCode = passCodes.Single(code => code != oldCode);
        BorrowedChoices(other,passCodes[0],expectedNext:passCodes[1]);
        BorrowedChoices(other,passCodes[0],expectedNext:passCodes[1],sessionOnly:true);
        var borrowCatalog = ResourceLibrary.Mounted;
        // Only chairs captured at host initialization can count toward passenger capacity.
        var passengerA = originalPassengers[2];
        var passengerB = originalPassengers[3];
        passengerA.IsOccupied = false;
        passengerB.IsOccupied = true;
        Scene.Components.AddRange([passengerA,passengerB]);
        var firstPose = peerRoot.WorldTransform;
        var secondPose = spareRoot.WorldTransform;
        try
        {
            peerRoot.WorldTransform = new(driver.WorldPosition + new Vector3(20),default,1);
            spareRoot.WorldTransform = new(driver.WorldPosition + new Vector3(10),default,1);
            NearestBorrowed(other,spareCode);
            NearestBorrowed(other,null,0);
            NearestBorrowed(other,null,9);
            NearestBorrowed(other,"",8);
            NearestBorrowed(other,oldCode,1);
            NearestBorrowed(other,"",2);
            passengerB.IsOccupied = false;
            NearestBorrowed(other,oldCode,2);
            NearestBorrowed(other,oldCode,2,minute:true);
            NearestBorrowed(other,null,0,minute:true);
            NearestBorrowed(other,null,9,minute:true);
            ResourceLibrary.Mounted = ChangeSeats(() => passengerB.IsOccupied = true);
            NearestBorrowed(other,"",2);
            Check(passengerB.IsOccupied,"passenger arrival during discovery retires the seat match");
            ResourceLibrary.Mounted = borrowCatalog;
            peerSeat.IsOccupied = true;
            NearestBorrowed(other,"",1);
            peerSeat.IsOccupied = false;
            spareRoot.WorldTransform = peerRoot.WorldTransform;
            NearestBorrowed(other,Guid.Parse(oldCode).CompareTo(Guid.Parse(spareCode)) < 0 ? oldCode : spareCode);
            spareSeat.IsOccupied = true;
            NearestBorrowed(other,oldCode);
        }
        finally
        {
            ResourceLibrary.Mounted = borrowCatalog;
            Scene.Components.Remove(passengerA);
            Scene.Components.Remove(passengerB);
            peerSeat.IsOccupied = false;
            spareSeat.IsOccupied = false;
            peerRoot.WorldTransform = firstPose;
            spareRoot.WorldTransform = secondPose;
        }
        var returnedNonce = Guid.NewGuid();
        peerSeat.IsOccupied = true;
        ReturnOne(other,oldCode,"returned",returnedNonce);
        BorrowedChoices(other,spareCode);
        Check(peerSeat.IsOccupied && spareSeat.CanEnter(driver) && seat.CanEnter(actor),
            "one return keeps the rider seated, another borrowed pass and a separate issued pass");
        peerSeat.IsOccupied = false;
        Check(!peerSeat.CanEnter(driver),"returned guest cannot reenter after leaving");
        ReturnOne(other,oldCode,"none");
        Guest(nextGuest,"","revoked",spareId);
        BorrowedChoices(other,"");
        NearestBorrowed(other,"");
        Guest(owner,first,"granted",peerId);
        var abandonedReview = ReviewReturns(1);
        HandleAbandonBorrowedReturn(other,abandonedReview);
        ConfirmReturns(abandonedReview,"none");
        var expiredBorrowedReview = ReviewReturns(1);
        Time.NowDouble += 9.75;
        ConfirmReturns(expiredBorrowedReview,"none");
        var earlierReview = ReviewReturns(1);
        var liveReview = ReviewReturns(1);
        ConfirmReturns(earlierReview,"none");
        Check(peerSeat.CanEnter(driver),"abandoned, expired and superseded reviews cannot remove a pass");
        ConfirmReturns(liveReview,"returned");
        ReviewReturns(0);
        Guest(owner,first,"granted",peerId);
        ConfirmReturns(liveReview,"none");
        var newCode = BorrowedReference();
        BorrowedChoices(other,newCode);
        Check(newCode != oldCode,"regrant rotates the private reference");
        const string noPass = "Borrowed pass unavailable.";
        const string noIssued = "Issued pass unavailable.";
        Check(PassPage(owner,true,false,peerId) == "Issued pass · Guest access unlocked · Session pass"
            && PassPage(other,true,false,peerId) == noIssued && PassPage(nextGuest,true,false,peerId) == noIssued
            && PassPage(owner,true,true,newCode) == "Pass accordé indisponible."
            && BorrowedReference() == newCode && peerSeat.CanEnter(driver),
            "only the exact owner reads session terms without guest identity, return code or grant change");
        Check(PassPage(other,false,false,newCode) == $"{cart.DisplayName} · Driver seat free at inspection · Guest access unlocked · Session pass"
            && PassPage(owner,false,false,newCode) == noPass && PassPage(nextGuest,false,false,newCode) == noPass
            && PassPage(other,false,false,oldCode) == noPass && PassPage(other,false,false,Guid.NewGuid().ToString("N")) == noPass
            && PassPage(other,false,true,Guid.Parse(newCode).ToString("D")) == "Pass emprunté indisponible."
            && BorrowedReference() == newCode && peerSeat.CanEnter(driver),
            "exact seat observation stays private to the current borrower");
        peerSeat.IsOccupied = true;
        try
        {
            Check(PassPage(other,false,true,newCode) == $"{cart.DisplayName} · Siège conducteur indisponible · Accès invité déverrouillé · Pour la session"
                && peerSeat.IsOccupied,"occupied inspection neither identifies nor ejects the driver");
        }
        finally { peerSeat.IsOccupied = false; }
        peerRoot.Enabled = false;
        parkedVehicles.Add(peerRoot.Id,new(owner.SteamId.Value,peerCar,cart.VehicleId,cart.Model,
            peerRoot.WorldTransform,peerRoot.GetBounds(),[peerRoot]));
        try
        {
            NearestBorrowed(other,"");
            Check(PassPage(other,false,false,newCode) == $"{cart.DisplayName} (parked) · Guest access unlocked · Session pass"
                && PassPage(other,false,true,newCode) == $"{cart.DisplayName} (stationné) · Accès invité déverrouillé · Pour la session"
                && !peerRoot.Enabled,"parked pass reveals no driver availability or location");
        }
        finally
        {
            parkedVehicles.Remove(peerRoot.Id);
            peerRoot.Enabled = true;
        }
        Check(BorrowedReference() == newCode && peerSeat.CanEnter(driver),"status checks preserve the original grant");
        ReturnOne(other,oldCode,"none");
        ReturnOne(other,newCode,null,returnedNonce);
        Check(peerSeat.CanEnter(driver),"stale reference and replay cannot revoke the replacement grant");
        var pricesBefore = FileSystem.Data[VehiclePrices.Path];
        try
        {
            FileSystem.Data[VehiclePrices.Path] = "{}";
            VehicleListings.Reload(console);
            peerSeat.IsOccupied = true;
            LabelCounts(other,"No named vehicles.",titles:1);
            Check(PassPage(other,false,false) == $"Borrowed vehicles · 1/1\nVehicle unavailable · Return {newCode}"
                && PassPage(other,false,true) == $"Véhicules empruntés · 1/1\nVéhicule indisponible · Retour {newCode}"
                && PassPage(owner,true,false) == "Shared vehicles · 1/1\nVehicle approval unavailable"
                && PassPage(owner,true,true) == "Véhicules partagés · 1/1\nAutorisation du modèle indisponible",
                "withdrawn model keeps only the borrower's return reference and hides occupant and vehicle details");
            ReturnOne(other,newCode,"returned");
            Check(peerSeat.IsOccupied,"delisted return never ejects a rider");
        }
        finally
        {
            peerSeat.IsOccupied = false;
            FileSystem.Data[VehiclePrices.Path] = pricesBefore;
            VehicleListings.Reload(console);
        }
        Check(!peerSeat.CanEnter(driver),"renewed approval does not restore returned access");
        Guest(owner,first,"granted",peerId);
        var retainedCode = BorrowedReference();
        var priorFleet = ResourceLibrary.Mounted;
        try
        {
            ResourceLibrary.Mounted = [];
            LabelCounts(other,"Vehicle label lookup unavailable.",titles:1);
            Check(PassPage(other,false,false) == "Borrowed vehicle list unavailable."
                && PassPage(owner,true,false) == "Shared vehicle list unavailable.",
                "whole catalog loss discloses no grant details to either account");
            ReturnOne(other,retainedCode,"returned");
        }
        finally { ResourceLibrary.Mounted = priorFleet; }
        Check(!peerSeat.CanEnter(driver) && seat.CanEnter(actor),"return using retained code survives catalog recovery");
        Guest(owner,first,"granted",peerId);
        var returnId = Guid.NewGuid();
        ClearPasses(other,true,"returned",returnId);
        Guest(owner,first,"granted",peerId,returnId);
        ClearPasses(other,true,null,returnId);
        Check(peerSeat.CanEnter(driver),"same nonce valid for different owner and stale return cannot clear new pass");
        ClearPasses(other,true,"returned");
        ClearPasses(other,true,"none");
        Check(seat.CanEnter(actor) && !peerSeat.CanEnter(driver) && seat.CanEnter(driver) && peerSeat.CanEnter(actor),
            "return all keeps the caller's grant and both owners' admission");
        var timedNonce = Guid.NewGuid();
        Guest(owner,first,"granted",peerId,timedNonce,timed:true);
        var expires = Time.NowDouble + 600;
        var timedPage = PassPage(other,false,false);
        var timedCode = timedPage.Split(' ').Last();
        Check(timedPage == $"Borrowed vehicles · 1/1\n{cart.DisplayName} · 10 min left · Return {timedCode}"
            && PassPage(owner,true,true) == $"Véhicules partagés · 1/1\n{cart.DisplayName} · Encore 10 min · Véhicule {peerId}",
            "only the borrower receives the return reference on timed pages");
        Time.NowDouble = expires - 540.25;
        Check(PassPage(other,false,true) == $"Véhicules empruntés · 1/1\n{cart.DisplayName} · Encore 9 min · Retour {timedCode}",
            "exact minute boundary retains the same return reference");
        Check(Guid.TryParseExact(timedCode,"N",out _) && timedCode != oldCode,"timed grant has its own return reference");
        Guest(owner,first,null,peerId,timedNonce,timed:true);
        void LockGuest(Connection who,bool locked,string expected,Guid? replay = null,string vehicle = null)
        {
            Time.NowDouble += 0.25;
            var nonce = replay ?? Guid.NewGuid();
            guestReplies.Clear();
            HandleGarageGuest(who,vehicle ?? peerId,null,false,nonce,guestLock:locked);
            Check(Rpc.Recipient == null && (expected == null ? guestReplies.Count == 0
                : guestReplies.Single() == (who,who.Id,nonce,expected)),"private guest lock " + expected);
        }
        var lockId = Guid.NewGuid();
        LockGuest(other,true,"blocked");
        peerSeat.IsOccupied = true;
        LockGuest(owner,true,"locked",lockId);
        Check(peerSeat.IsOccupied,"owner lock leaves the existing occupant seated");
        var rider = new Actor { Owner = other, Scene = Scene, SeatedRoot = peerRoot };
        var replacementRider = new Actor { Owner = other, Scene = Scene, SeatedRoot = peerRoot };
        Scene.Components.Add(rider);
        IEnumerable<GameResource> SwapRider()
        {
            Scene.Components.Remove(rider);
            if (!Scene.Components.Contains(replacementRider)) Scene.Components.Add(replacementRider);
            foreach (var model in priorFleet) yield return model;
        }
        try
        {
            Time.NowDouble = expires - 530.25;
            Check(PassPage(owner,true,false,peerId) == "Issued pass · Guest access locked · 530 s left\nTo end it, open the Garage and choose Take back all. Nobody will be ejected."
                && PassPage(nextGuest,true,false,peerId) == noIssued && PassPage(other,true,false,peerId) == noIssued,
                "only the owner can inspect an occupied pass without passenger or return details");
            foreach (var action in new[] { "check_park","park" })
            {
                Time.NowDouble += 0.25;
                var nonce = Guid.NewGuid();
                garageReplies.Clear();
                HandleGarage(owner,action,peerId,nonce);
                var (recipient,recipientId,status,_,ticket) = garageReplies.Single();
                Check((recipient,recipientId,status,ticket) == (owner,owner.Id,"occupied",nonce)
                    && Rpc.Recipient == null && peerSeat.IsOccupied && peerRoot.Enabled && !parkedVehicles.ContainsKey(peerRoot.Id),
                    "occupied status read grants no parking authority for " + action);
            }
            Check(PassPage(owner,true,true) == $"Véhicules partagés · 1/1\n{cart.DisplayName} (en service) · Accès invité verrouillé · Encore 9 min · Véhicule {peerId}",
                "verified occupied owner directory exposes the exact root without a return reference");
            Locks(owner,1,0,0,1,true);
            Check(PassPage(owner,true,false,parkedPage:1) == "No matching vehicles."
                && PassPage(owner,true,false,activePage:1) == $"Live issued passes · Active · 1/1\n{peerId}"
                && PassPage(owner,true,true,activePage:1) == $"Pass accordés en cours · En activité · 1/1\n{peerId}"
                && PassPage(owner,true,false,activePage:2) == "Invalid vehicle page." && peerSeat.IsOccupied,
                "occupied active pass is listed only on the active page without ejecting the driver");
            CheckGarageUsage(owner,1,true,$"{cart.VehicleId} · Occupés · 1/1\n{peerId}",model:cart.VehicleId,occupiedOnly:true);
            ResourceLibrary.Mounted = SwapRider();
            Locks(owner,0,0,0,0);
            Check(Scene.Components.Remove(replacementRider) && peerSeat.IsOccupied,"lock summary omits replaced rider without ejection");
            Scene.Components.Add(rider);
            ResourceLibrary.Mounted = SwapRider();
            CheckGarageUsage(owner,1,false,"Vehicle model lookup unavailable.",model:cart.VehicleId,occupiedOnly:true);
            Check(Scene.Components.Remove(replacementRider),"occupied model read rechecks the seated controller across discovery");
            Scene.Components.Add(rider);
            Check(PassPage(owner,true,false) == $"Shared vehicles · 1/1\n{cart.DisplayName} (in use) · Guest access locked · 9 min left"
                && Scene.Components.Contains(replacementRider),"changed rider suppresses the stale owner root");
            Scene.Components.Remove(replacementRider);
            Scene.Components.Add(rider);
            Check(PassPage(owner,true,false,peerId) == noIssued && Scene.Components.Contains(replacementRider)
                && peerSeat.IsOccupied,"same-owner seated controller turnover retires the occupied read");
        }
        finally
        {
            ResourceLibrary.Mounted = priorFleet;
            Scene.Components.Remove(rider);
            Scene.Components.Remove(replacementRider);
        }
        peerSeat.IsOccupied = false;
        Guest(owner,null,"locked",peerId);
        Guest(owner,third,"locked",peerId);
        Guest(owner,third,"locked",peerId,timed:true);
        Check(peerSeat.CanEnter(actor) && !peerSeat.CanEnter(driver)
            && PassPage(other,false,false) == $"Borrowed vehicles · 1/1\n{cart.DisplayName} · Guest access locked · 9 min left · Return {timedCode}"
            && PassPage(owner,true,true) == $"Véhicules partagés · 1/1\n{cart.DisplayName} · Accès invité verrouillé · Encore 9 min · Véhicule {peerId}",
            "lock preserves the original timed pass and owner entry while refusing guest admission");
        Check(PassPage(other,false,true,timedCode) == $"{cart.DisplayName} · Siège conducteur indisponible · Accès invité verrouillé · Encore {Math.Ceiling(expires - Time.NowDouble)} s",
            "exact locked pass omits the return code and owner identity");
        Time.NowDouble = expires - 60.26;
        Check(PassPage(other,false,false) == $"Borrowed vehicles · 1/1\n{cart.DisplayName} · Guest access locked · 2 min left · Return {timedCode}",
            "just above sixty seconds rounds up to two minutes without replacing the reference");
        Time.NowDouble = expires - 60.25;
        Check(PassPage(owner,true,true) == $"Véhicules partagés · 1/1\n{cart.DisplayName} · Accès invité verrouillé · Encore 60 s · Véhicule {peerId}",
            "owner sees seconds at exactly one minute without borrower details");
        Check(PassPage(owner,true,true,peerId) == "Pass accordé · Accès invité verrouillé · Encore 60 s"
            && !peerSeat.CanEnter(driver),"exact French issued status preserves lock and rounds remaining seconds up");
        LockGuest(owner,false,"unlocked");
        LockGuest(owner,true,null,lockId);
        Check(peerSeat.CanEnter(driver),"unlock restores the original driver and ignores replay");
        Time.NowDouble = expires - 1.50;
        Scene.Components.Add(passengerA);
        NearestBorrowed(other,timedCode,1);
        Time.NowDouble = expires - 0.75;
        Check(PassPage(owner,true,false) == $"Shared vehicles · 1/1\n{cart.DisplayName} · 1 s left · Vehicle {peerId}",
            "owner fractional seconds round up");
        Time.NowDouble = expires - 0.51;
        Check(PassPage(other,false,true) == $"Véhicules empruntés · 1/1\n{cart.DisplayName} · Encore 1 s · Retour {timedCode}",
            "final fraction retains the original borrower reference");
        Check(peerSeat.CanEnter(driver),"timed pass still admits immediately before expiry");
        try
        {
            ResourceLibrary.Mounted = ChangeSeats(() => Time.NowDouble = expires);
            NearestBorrowed(other,"",1);
            Check(Time.NowDouble == expires,"expiry during discovery suppresses an otherwise available borrowed seat");
        }
        finally
        {
            ResourceLibrary.Mounted = priorFleet;
            Scene.Components.Remove(passengerA);
        }
        Time.NowDouble = expires;
        Check(!peerSeat.CanEnter(driver) && seat.CanEnter(actor),"exact deadline denies timed entry only");
        Check(PassPage(other,false,false) == "No borrowed vehicles." && PassPage(owner,true,false) == "No shared vehicles.",
            "both directories retire the expired grant");
        Check(PassPage(other,false,false,timedCode) == noPass && PassPage(owner,true,false,peerId) == noIssued,
            "expired pass no longer resolves for either party");
        NearestBorrowed(other,"",1,minute:true);
        ReturnOne(other,timedCode,"none");
        Guest(owner,null,"unshared",peerId);
        var shortNonce = Guid.NewGuid();
        Guest(owner,first,null,peerId,shortPass:true);
        Check(!peerSeat.CanEnter(driver),"short without timed cannot silently issue a session pass");
        Guest(owner,first,"short_granted",peerId,shortNonce,timed:true,shortPass:true);
        var shortExpiry = Time.NowDouble + 120;
        Check(PassPage(owner,true,false) == $"Shared vehicles · 1/1\n{cart.DisplayName} · 2 min left · Vehicle {peerId}"
            && peerSeat.CanEnter(driver),"short pass admits the selected driver for two minutes");
        Guest(owner,first,null,peerId,shortNonce,timed:true,shortPass:true);
        var shortSeatCode = GarageBindings.CommittedReturn(peerRoot.Id,other);
        Check(shortSeatCode != Guid.Empty,"short pass has an exact borrower reference");
        BorrowedChoices(other,shortSeatCode.ToString("N"),true,timedOnly:true);
        Scene.Components.Add(passengerA);
        try
        {
            Time.NowDouble = shortExpiry - 60.25;
            NearestBorrowed(other,shortSeatCode.ToString("N"),1,minute:true);
            Check(Time.NowDouble == shortExpiry - 60,"exactly one minute is sufficient");
            NearestBorrowed(other,"",1,minute:true);
            NearestBorrowed(other,shortSeatCode.ToString("N"),1);
            Check(peerSeat.CanEnter(driver),"below one minute only the filtered lookup excludes the live pass");
        }
        finally { Scene.Components.Remove(passengerA); }
        Time.NowDouble = shortExpiry - 0.01;
        Check(peerSeat.CanEnter(driver),"short pass admits until the final fraction");
        BorrowedChoices(other,"",timedOnly:true,advance:0.01);
        Check(Time.NowDouble == shortExpiry,"timed picker excludes the exact expiry boundary");
        Check(!peerSeat.CanEnter(driver) && peerSeat.CanEnter(actor)
            && PassPage(other,false,false) == "No borrowed vehicles.",
            "a repeated request cannot extend the two-minute deadline or remove owner access");
        Guid ReviewPeerGrant()
        {
            Time.NowDouble += 0.25;
            var before = (guestGrants.Count,guestReplies.Count);
            var plan = HandleGuestGrantReview(owner,peerId,first,10,Guid.NewGuid()) ?? throw new Exception("missing owner grant review");
            Check(plan.Token != Guid.Empty && plan.Recipient == owner.Id && ReferenceEquals(plan.Session,sessions[owner.Id])
                && !peerSeat.CanEnter(driver) && before == (guestGrants.Count,guestReplies.Count),
                "ten-minute review does not grant access or notify the guest");
            return plan.Token;
        }
        void ConfirmPeerGrant(Guid token,int minutes,bool granted)
        {
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            guestGrants.Clear();
            guestReplies.Clear();
            HandleGarageGuest(owner,peerId,first,false,request,grantToken:token,grantMinutes:minutes);
            Check(guestReplies.Single() == (owner,owner.Id,request,granted ? "granted" : "blocked")
                && (granted ? guestGrants.Single() == (other,other.Id,10,GarageBindings.CommittedReturn(peerRoot.Id,other))
                    : guestGrants.Count == 0) && Rpc.Recipient == null,"only the exact reviewed grant notifies the current guest once");
        }
        ConfirmPeerGrant(ReviewPeerGrant(),2,false);
        var displacedGrant = ReviewPeerGrant();
        var savedAdmission = sessions[other.Id];
        sessions[other.Id] = new Session { Owner = other };
        try { ConfirmPeerGrant(displacedGrant,10,false); }
        finally { sessions[other.Id] = savedAdmission; }
        var validGrant = ReviewPeerGrant();
        ConfirmPeerGrant(validGrant,10,true);
        ConfirmPeerGrant(validGrant,10,false);
        Guid ReviewPeerLock()
        {
            Time.NowDouble += 0.25;
            var request = Guid.NewGuid();
            var result = HandleGuestLockReview(owner,peerId,true,request) ?? throw new Exception("missing owner lock review");
            Check(result.Token != Guid.Empty && result.Recipient == owner.Id && result.Id == peerId
                && ReferenceEquals(result.Session,sessions[owner.Id]) && peerSeat.CanEnter(driver),
                "owner review returns a private token without changing access");
            return result.Token;
        }
        void FinishPeerLock(Guid token,string expected,double advance = 0.25)
        {
            Time.NowDouble += advance;
            var request = Guid.NewGuid();
            guestReplies.Clear();
            HandleGarageGuest(owner,peerId,null,false,request,guestLock:true,lockToken:token);
            Check(guestReplies.Single() == (owner,owner.Id,request,expected) && Rpc.Recipient == null,
                "lock confirmation rechecks grant, seat, deadline and consumed tokens " + expected);
        }
        var replacedGrantReview = ReviewPeerLock();
        var restoreGrant = pair.ReplacePassForRead(peerCar);
        try { FinishPeerLock(replacedGrantReview,"blocked"); }
        finally { restoreGrant(); }
        var replacedSeatReview = ReviewPeerLock();
        peerCar.Seat = new GarageDriverSeat { GameObject = peerRoot };
        try { FinishPeerLock(replacedSeatReview,"blocked"); }
        finally { peerCar.Seat = peerSeat; }
        FinishPeerLock(ReviewPeerLock(),"blocked",10);
        var completedLock = ReviewPeerLock();
        FinishPeerLock(completedLock,"locked");
        FinishPeerLock(completedLock,"blocked");
        Check(!peerSeat.CanEnter(driver) && peerSeat.CanEnter(actor),"only successful confirmation suspends the grant");
        peerSeat.IsOccupied = true;
        void SuspendedIssued(Connection who,params string[] expected)
        {
            var unchanged = pair.SnapshotPasses();
            var priorBorrowed = borrowedChoices.Count;
            CheckGarageChoices(who,token => RequestSuspendedIssuedChoices(1,true,token),expected);
            Check(unchanged() && borrowedChoices.Count == priorBorrowed,
                "suspended issued choices neither change grants nor deliver borrower references");
        }
        var suspendedReference = GarageBindings.CommittedReturn(peerRoot.Id,other);
        Check(suspendedReference != Guid.Empty,"locked timed grant still has its original return reference");
        BorrowedChoices(other,suspendedReference.ToString("N"),true,suspended:true);
        Check(suspendedReference.ToString("N") != peerId,"owner root and return reference are distinct");
        SuspendedIssued(owner,peerId);
        SuspendedIssued(other);
        IEnumerable<GameResource> ExpireDuringDiscovery()
        {
            Time.NowDouble += 601;
            foreach (var model in priorFleet) yield return model;
        }
        try
        {
            ResourceLibrary.Mounted = ExpireDuringDiscovery();
            Check(PassPage(other,false,false) == "No borrowed vehicles.","expiration during inspection omits the borrower reference");
        }
        finally { ResourceLibrary.Mounted = priorFleet; }
        BorrowedChoices(other,"",suspended:true);
        SuspendedIssued(owner);
        LockGuest(owner,false,"unlocked");
        Guest(owner,null,"unshared",peerId);
        Check(peerSeat.IsOccupied && seat.CanEnter(actor),"expiry never ejects or times out a session grant");
        peerSeat.IsOccupied = false;
        Guest(owner,first,"granted",peerId,timed:true);
        peerRoot.Enabled = false;
        parkedVehicles.Add(peerRoot.Id,new(owner.SteamId.Value,peerCar,cart.VehicleId,cart.Model,
            peerRoot.WorldTransform,peerRoot.GetBounds(),[peerRoot]));
        var parkedDeadline = Time.NowDouble + 600;
        SuspendedIssued(owner);
        LockGuest(owner,true,"locked");
        SuspendedIssued(owner,peerId);
        LockGuest(owner,false,"unlocked");
        SuspendedIssued(owner);
        Time.NowDouble = parkedDeadline - 0.25;
        Guest(owner,null,"unshared",peerId);
        Check(!peerRoot.Enabled && parkedVehicles.Remove(peerRoot.Id),"expiry while parked leaves the original record");
        peerRoot.Enabled = true;
        Check(!peerSeat.CanEnter(driver),"reactivating the parked car cannot revive an expired guest");

        additionalPlayers[nextGuest] = candidate;
        var supersededGrant = Guid.NewGuid();
        Guest(owner,first,"granted",peerId,supersededGrant,timed:true);
        Guest(owner,third,"granted",peerId,timed:true);
        void ReplaySupersededGrant()
        {
            // Rotate the shared request queue through ordinary unlock requests well inside the ten-minute grant.
            for (var i = 0; i < 64; i++) LockGuest(owner,false,"unlocked");
            Check(!sessions[owner.Id].RecentGarageRequests.Contains(supersededGrant),"old grant left the short request history");
            Guest(owner,first,"blocked",peerId,supersededGrant,timed:true);
        }
        ReplaySupersededGrant();
        Check(peerSeat.CanEnter(candidate) && !peerSeat.CanEnter(driver),"old timed request cannot replace the new guest");
        Guest(owner,"","revoked",peerId);
        ReplaySupersededGrant();
        Check(!peerSeat.CanEnter(candidate) && !peerSeat.CanEnter(driver),"old timed request cannot reactivate a revoked pass");
        Guest(owner,first,"granted",peerId);
        Check(peerSeat.CanEnter(driver) && !peerSeat.CanEnter(candidate),"a fresh deliberate grant still works after replay refusal");
        Guest(owner,"","revoked",peerId);
        additionalPlayers.Remove(nextGuest);

        // Start with an empty admission history on the spare car, independent of prior successful grants.
        CloseProfile(nextGuest);
        Check(OpenProfile(nextGuest),"fresh spare owner admission for the grant ceiling");
        string GrantBudget(Connection who,bool french = false)
        {
            Time.NowDouble += 0.25;
            var before = replies.Count;
            Rpc.Caller = who;
            if (french) GarageUsageCommand(french:"true");
            else GarageUsageCommand();
            Check(replies.Count == before + 1 && recipients.Last() == (who,who.Id) && Rpc.Recipient == null
                && replies.Last().StartsWith(ReplyStatus(who)),"private grant budget");
            return replies.Last().Split('\n').Last();
        }
        const string freshBudget = "Guest grants remaining this session · 1024/1024";
        var independentBudget = GrantBudget(owner);
        Check(independentBudget.StartsWith("Guest grants remaining this session · ") && independentBudget != freshBudget
            && GrantBudget(nextGuest) == freshBudget && GrantBudget(nextGuest) == freshBudget,"fresh grant reads spend no budget");
        var oldestGrant = Guid.NewGuid();
        Incoming(owner,true,null);
        Guest(nextGuest,second,"granted",spareId,oldestGrant,timed:true);
        var retainedOnPause = GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner);
        double PauseIncoming(Connection who,bool french = false,bool command = false)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = who;
            var prior = replies.Count;
            if (command) GarageIncomingCommand("pause",french ? "fr" : "false");
            else PauseIncomingGaragePasses(french);
            var text = french
                ? "Nouveaux pass de conduite pour cette session : en pause · 300 s restantes. Les pass existants restent inchangés."
                : "Incoming driver passes this session: paused · 300 s remaining. Existing passes are unchanged.";
            Check(replies.Skip(prior).Single() == ReplyStatus(who)+text && recipients.Last() == (who,who.Id)
                && Rpc.Recipient == null,"five-minute incoming pause reports only to the caller");
            return Time.NowDouble;
        }
        var pauseAt = PauseIncoming(owner);
        IncomingSnapshot(owner,"none");
        Guest(nextGuest,second,"blocked",spareId,timed:true,shortPass:true);
        Time.NowDouble = pauseAt + 299.25;
        IncomingSnapshot(owner,"none");
        Time.NowDouble = pauseAt + 299.75;
        IncomingSnapshot(owner,"timed");
        Check(spareSeat.CanEnter(actor) && retainedOnPause != Guid.Empty
            && GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner) == retainedOnPause,
            "pause preserves an existing grant and exact expiry restores the earlier timed-only mode");
        PauseIncoming(owner,true,command:true);
        Incoming(owner,true,true);
        IncomingSnapshot(owner,"all");
        Check(GrantBudget(nextGuest,true) == "Accès invités à accorder cette session · 1023/1024","timed grant counts once");
        var beforeDecline = GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner);
        Incoming(other,null,true,true);
        var declineDeadline = sessions[other.Id].NextRequest;
        var silentDecline = (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,LocalStore.Writes.Count);
        Time.NowDouble += 0.125;
        SetIncomingGaragePasses(false,true);
        AcceptShortGaragePasses(false);
        AcceptTimedGaragePasses(false);
        SetIncomingGaragePasses(true,false);
        ReadIncomingGaragePasses(false);
        Check(Time.NowDouble < declineDeadline && sessions[other.Id].NextRequest == declineDeadline
            && silentDecline == (replies.Count,recipients.Count,guestGrants.Count,guestRevocations.Count,LocalStore.Writes.Count)
            && Rpc.Recipient == null,"immediate decline is silent and neither enable nor read extends the throttle");
        Incoming(other,null,false,personal:true);
        IncomingSnapshot(other,"none");
        Time.NowDouble += 0.25;
        var rejectedReads = (replies.Count,recipients.Count,sessions[other.Id].NextRequest);
        GarageIncomingCommand("all","yes");
        GarageIncomingCommand("default","EN");
        GarageIncomingCommand("pause"," fr");
        GarageIncomingCommand("resume","1");
        GarageIncomingCommand("unknown","true");
        GarageTermsCommand("invalid");
        foreach (var badPage in new[] { "", "0", "-1", "01", " 1", "1 ", "+1", "715827883", "2147483648" })
        {
            GarageUsageCommand("active",badPage);
            GaragePassesCommand("borrowed",badPage);
        }
        GarageUsageCommand("capacity","2");
        GarageUsageCommand("locks","2");
        GarageUsageCommand("locked","1","FR");
        GarageUsageCommand("borrowed");
        GaragePassesCommand("next-issued","2");
        GaragePassesCommand("next-borrowed","2");
        GaragePassesCommand("issued","1","yes");
        GaragePassesCommand("active");
        Check(rejectedReads == (replies.Count,recipients.Count,sessions[other.Id].NextRequest),
            "invalid garage mode, page or language spends no request and sends nothing");
        IncomingSnapshot(other,"none");
        Guest(nextGuest,first,"blocked",spareId,timed:true,shortPass:true);
        Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1023/1024"
            && spareSeat.CanEnter(actor) && !spareSeat.CanEnter(driver) && beforeDecline != Guid.Empty
            && GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner) == beforeDecline,
            "declined replacement preserves prior pass, reference and owner quota");
        Incoming(other,true,true);
        var beforeNarrow = ResourceLibrary.Mounted;
        IEnumerable<GameResource> NarrowDuringGrant(bool shortOnly = false)
        {
            ShowIncomingGaragePasses(other,null,true,timedOnly:!shortOnly,shortOnly:shortOnly);
            foreach (var resource in beforeNarrow) yield return resource;
        }
        try
        {
            ResourceLibrary.Mounted = NarrowDuringGrant();
            Guest(nextGuest,first,"blocked",spareId);
        }
        finally { ResourceLibrary.Mounted = beforeNarrow; }
        Incoming(other,null,null,personal:true);
        Incoming(other,true,null,true);
        RequirePassOptIn(true);
        IncomingSnapshot(other,"timed");
        IncomingSource(other,"timed",true);
        RequirePassOptIn(false);
        Guest(nextGuest,first,"blocked",spareId);
        Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1023/1024"
            && GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner) == beforeDecline
            && spareSeat.CanEnter(actor),"timed-only refusal preserves prior guest and quota");
        try
        {
            ResourceLibrary.Mounted = NarrowDuringGrant(shortOnly:true);
            Guest(nextGuest,first,"blocked",spareId,timed:true);
        }
        finally { ResourceLibrary.Mounted = beforeNarrow; }
        RequirePassOptIn(true);
        IncomingSnapshot(other,"short");
        IncomingSource(other,"short",true);
        IncomingSnapshot(owner,"all");
        RequirePassOptIn(false);
        var pausedShortAt = PauseIncoming(other);
        var beforeResume = replies.Count;
        ResumeIncomingGaragePasses(false);
        Check(replies.Count == beforeResume && sessions[other.Id].NextRequest == pausedShortAt + 0.25,
            "immediate resume stays throttled and does not move the deadline");
        IncomingSnapshot(other,"none");
        var breakRequest = Guid.NewGuid();
        Time.NowDouble = pausedShortAt + 1;
        RequestIncomingBreak(breakRequest);
        Check(incomingBreaks.Single() == (other,other.Id,breakRequest,299,"short") && Rpc.Recipient == null,
            "private pause read distinguishes saved short-only access from the effective refusal");
        Time.NowDouble += 0.25;
        GarageIncomingCommand("resume","en");
        Check(replies.Skip(beforeResume).Single() == ReplyStatus(other)
            + "Incoming driver passes this session: 2 minutes only. Existing passes are unchanged."
            && recipients.Last() == (other,other.Id) && Rpc.Recipient == null,
            "early resume privately restores the short-only preference");
        IncomingSnapshot(other,"short");
        Guest(nextGuest,first,"blocked",spareId,timed:true);
        Check(GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner) == beforeDecline
            && spareSeat.CanEnter(actor),"resume cannot widen access or replace the previous driver");
        Incoming(other,true,null);
        var narrowDeadline = sessions[other.Id].NextRequest;
        var narrowReplies = replies.Count;
        AcceptShortGaragePasses(false);
        AcceptTimedGaragePasses(false);
        SetIncomingGaragePasses(true,false);
        Check(replies.Count == narrowReplies && sessions[other.Id].NextRequest == narrowDeadline,
            "immediate narrowing is silent while both broader choices remain throttled");
        IncomingSnapshot(other,"short");
        Guest(nextGuest,first,"blocked",spareId);
        Guest(nextGuest,first,"blocked",spareId,timed:true);
        Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1023/1024"
            && GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner) == beforeDecline
            && spareSeat.CanEnter(actor),"short-only preserves previous guest and budget on both longer attempts");
        Guest(nextGuest,first,"short_granted",spareId,timed:true,shortPass:true);
        Incoming(other,true,true);
        Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1022/1024"
            && spareSeat.CanEnter(driver) && !spareSeat.CanEnter(actor),"short replacement spends one shared grant");
        for (var i = 2; i < 1023; i++) Guest(nextGuest,first,"granted",spareId);
        Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1/1024","one grant left");
        Guest(nextGuest,first,"granted",spareId);
        Check(GrantBudget(nextGuest,true) == "Accès invités à accorder cette session · 0/1024 · Révocation toujours possible"
            && GrantBudget(owner) == independentBudget,"ordinary grants exhaust only this owner's budget");
        var lastPass = PassPage(other,false,false);
        var excessGrant = Guid.NewGuid();
        Guest(nextGuest,second,"grant_limit",spareId,excessGrant);
        Guest(nextGuest,second,null,spareId,excessGrant);
        Guest(nextGuest,second,"grant_limit",spareId,timed:true);
        Guest(nextGuest,second,"grant_limit",spareId,timed:true,shortPass:true);
        Check(PassPage(other,false,false) == lastPass && spareSeat.CanEnter(driver) && !spareSeat.CanEnter(actor),
            "denied short replacement preserves the session pass and its return reference");
        Guest(nextGuest,second,"blocked",spareId,oldestGrant,timed:true);
        Guest(nextGuest,third,"blocked",spareId);
        Check(lastPass.Contains(" · Return ") && PassPage(other,false,false) == lastPass
            && spareSeat.CanEnter(driver) && !spareSeat.CanEnter(actor),
            "overflow and old requests preserve the last guest and private return reference");
        Guest(nextGuest,"","revoked",spareId);
        Guest(nextGuest,first,"grant_limit",spareId);
        Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 0/1024 · Revocation still available"
            && !spareSeat.CanEnter(driver),"manual revoke at capacity neither frees history nor restores access");
        Incoming(nextGuest,true,null);
        PauseIncoming(nextGuest);
        CloseProfile(nextGuest);
        Check(OpenProfile(nextGuest) && GrantBudget(nextGuest) == freshBudget,"new admission resets the successful grant budget");
        Incoming(nextGuest,null,true);
        Guest(nextGuest,first,"granted",spareId);
        Check(spareSeat.CanEnter(driver),"fresh owner admission can grant again");
        void Durations(bool shortEnabled,bool tenEnabled,bool sessionEnabled)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = nextGuest;
            var nonce = Guid.NewGuid();
            var before = (replies.Count,guestReplies.Count,guestGrants.Count,guestRevocations.Count,LocalStore.Writes.Count,
                spareSeat.CanEnter(actor),spareSeat.CanEnter(driver));
            grantDurations.Clear();
            ReadGarageGrantDurations(Guid.Empty);
            ReadGarageGrantDurations(nonce);
            ReadGarageGrantDurations(Guid.NewGuid());
            Check(grantDurations.Single() == (nextGuest,nextGuest.Id,nonce,shortEnabled,tenEnabled,sessionEnabled)
                && Rpc.Recipient == null && before == (replies.Count,guestReplies.Count,guestGrants.Count,guestRevocations.Count,
                    LocalStore.Writes.Count,spareSeat.CanEnter(actor),spareSeat.CanEnter(driver)),
                "private duration lookup returns policy once without changing the current driver or issuing notices");
        }
        void Allowance(int remaining,int maximum,bool grants,bool sessionPasses)
        {
            Time.NowDouble += 0.25;
            Rpc.Caller = nextGuest;
            var nonce = Guid.NewGuid();
            var before = (replies.Count,recipients.Count,guestReplies.Count,guestGrants.Count,garageReplies.Count);
            allowanceReplies.Clear();
            RequestGarageGrantAllowance(Guid.Empty);
            RequestGarageGrantAllowance(nonce);
            RequestGarageGrantAllowance(Guid.NewGuid());
            Check(allowanceReplies.Single() == (nextGuest,nextGuest.Id,nonce,remaining,maximum,grants,sessionPasses)
                && Rpc.Recipient == null && before == (replies.Count,recipients.Count,guestReplies.Count,guestGrants.Count,garageReplies.Count),
                "only one targeted allowance reply without text, reservation or pass notices");
        }
        Durations(true,true,true);
        Allowance(1023,1024,true,true);
        string PassTerms(bool french = false)
        {
            Time.NowDouble += 0.25;
            var prior = replies.Count;
            Rpc.Caller = nextGuest;
            if (french) GarageTermsCommand("fr");
            else GarageTermsCommand();
            Check(replies.Count == prior + 1 && recipients.Last() == (nextGuest,nextGuest.Id)
                && replies.Last().StartsWith(ReplyStatus(nextGuest)) && Rpc.Recipient == null,"private owner pass terms");
            return replies.Last()[ReplyStatus(nextGuest).Length..];
        }
        Check(PassTerms() == "Guest passes · Session, 2 or 10 minutes\nGuest grants remaining this session · 1023/1024\nVehicle and guest eligibility still apply.\nYour incoming preference this session · All",
            "ordinary pass terms distinguish eligibility from remaining grants");
        Incoming(nextGuest,true,null);
        Check(PassTerms() == "Guest passes · Session, 2 or 10 minutes\nGuest grants remaining this session · 1023/1024\nVehicle and guest eligibility still apply.\nYour incoming preference this session · Timed only",
            "personal timed-only preference leaves full issuance policy and allowance intact");
        Allowance(1023,1024,true,true);
        Time.NowDouble += 0.25;
        Rpc.Caller = nextGuest;
        GarageIncomingCommand("short","true");
        Check(recipients.Last() == (nextGuest,nextGuest.Id)
            && replies.Last() == ReplyStatus(nextGuest) + "Nouveaux pass de conduite pour cette session : 2 minutes uniquement. Les pass existants restent inchangés."
            && PassTerms().EndsWith("\nYour incoming preference this session · 2 minutes only"),
            "short preference is localized independently of outgoing terms");
        Incoming(nextGuest,true,true);
        Check(!FileSystem.Data.FileExists(passOverride) && RpConfig.Current.Enabled("GarageSessionPasses")
            && RpConfig.Current.Enabled("GarageTenMinutePasses"),
            "session passes enabled without a map override");
        try
        {
            const string grantsOff = """{"Modules":{"GarageGuestGrants":false}}""";
            var grantModels = ResourceLibrary.Mounted;
            IEnumerable<GameResource> DisableDuringGrant()
            {
                FileSystem.Data[passOverride] = grantsOff;
                Check(RpConfig.SelectMap(map.MapName),"switch off grants during vehicle discovery");
                foreach (var model in grantModels) yield return model;
            }
            try
            {
                ResourceLibrary.Mounted = DisableDuringGrant();
                Guest(nextGuest,second,"unavailable",spareId,timed:true);
            }
            finally { ResourceLibrary.Mounted = grantModels; }
            Check(!RpConfig.Current.Enabled("GarageGuestGrants")
                && PassTerms() == "New driver passes disabled. Existing passes can still be returned or revoked.\nYour incoming preference this session · All",
                "disabled issuance explains the remaining pass controls");
            Incoming(nextGuest,false,false);
            Check(PassTerms() == "New driver passes disabled. Existing passes can still be returned or revoked.\nYour incoming preference this session · None",
                "declined incoming passes stay distinct from disabled grants");
            Durations(false,false,false);
            Allowance(1023,1024,false,false);
            Incoming(nextGuest,true,true);
            Guest(nextGuest,second,"unavailable",spareId);
            Guest(nextGuest,second,"unavailable",spareId,timed:true);
            Guest(nextGuest,second,"unavailable",spareId,timed:true,shortPass:true);
            Check(spareSeat.CanEnter(driver) && !spareSeat.CanEnter(actor),
                "disabled replacement preserves the old guest across every duration");
            FileSystem.Data[passOverride] = """{"Modules":{"GarageSessionPasses":false}}""";
            Check(RpConfig.SelectMap(map.MapName) && !RpConfig.Current.Enabled("GarageSessionPasses"),
                "map restricts new guest passes to timed grants");
            Check(PassTerms(true) == "Accès invité · 2 ou 10 minutes uniquement\nAccès invités à accorder cette session · 1023/1024\nVéhicule et invité à vérifier.\nVotre préférence de réception pour cette session · Tous",
                "timed-only policy and remaining grants are private and localized");
            Durations(true,true,false);
            Allowance(1023,1024,true,false);
            var beforeRefusal = PassPage(other,false,false);
            Guest(nextGuest,second,"timed_only",spareId);
            Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1023/1024"
                && PassPage(other,false,false) == beforeRefusal && spareSeat.CanEnter(driver) && !spareSeat.CanEnter(actor),
                "timed-only refusal spends nothing and leaves the existing session pass intact");
            Guest(nextGuest,second,"granted",spareId,timed:true);
            Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1022/1024"
                && spareSeat.CanEnter(actor) && !spareSeat.CanEnter(driver),"explicit timed replacement spends one grant");
            const string tenOff = """{"Modules":{"GarageTenMinutePasses":false}}""";
            FileSystem.Data[passOverride] = tenOff;
            var retainedTen = GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner);
            Check(RpConfig.SelectMap(map.MapName) && !RpConfig.Current.Enabled("GarageTenMinutePasses")
                && retainedTen != Guid.Empty,"restrict only future ten-minute grants");
            Durations(true,false,true);
            Guest(nextGuest,first,"ten_disabled",spareId,timed:true);
            Check(GrantBudget(nextGuest) == "Guest grants remaining this session · 1022/1024"
                && GarageBindings.CommittedReturn(Guid.ParseExact(spareId,"N"),owner) == retainedTen
                && spareSeat.CanEnter(actor) && !spareSeat.CanEnter(driver),"refusal retains the exact ten-minute pass and budget");
            FileSystem.Data[passOverride] = """{"MaxGarageGrantsPerAdmission":1}""";
            Check(RpConfig.SelectMap(map.MapName) && GrantBudget(nextGuest) == "Guest grants remaining this session · 0/1 · Revocation still available"
                && spareSeat.CanEnter(actor),"lowering below two issued grants clamps the budget without removing the timed pass");
            Durations(true,true,true);
            Allowance(0,1,true,true);
            Guest(nextGuest,first,"grant_limit",spareId);
            Check(spareSeat.CanEnter(actor) && !spareSeat.CanEnter(driver),"over-budget replacement preserves the existing driver");
            FileSystem.Data[passOverride] = grantsOff;
            Check(RpConfig.SelectMap(map.MapName),"disable grants again with an active timed pass");
            Guest(nextGuest,"","revoked",spareId);
            Check(!spareSeat.CanEnter(actor),"owner can revoke with grants disabled");
            Guest(nextGuest,first,"unavailable",spareId);
            FileSystem.Data[passOverride] = "{}";
            Check(RpConfig.SelectMap(map.MapName) && RpConfig.Current.Enabled("GarageGuestGrants")
                && GrantBudget(nextGuest) == "Guest grants remaining this session · 1022/1024",
                "removing the issuance override restores grants without charging refusals");
            Guest(nextGuest,first,"granted",spareId);
            FileSystem.Data[passOverride] = grantsOff;
            Check(RpConfig.SelectMap(map.MapName) && spareSeat.CanEnter(driver),"existing pass survives new grant restriction");
            Incoming(other,false,false);
            ClearPasses(other,true,"returned");
            Check(!spareSeat.CanEnter(driver),"guest can still return a borrowed pass while declining new ones");
            Incoming(other,true,true);
            FileSystem.Data[passOverride] = "{}";
            Check(RpConfig.SelectMap(map.MapName) && RpConfig.Current.Enabled("GarageSessionPasses"),
                "omission restores session grants");
            Guest(nextGuest,first,"granted",spareId);
            FileSystem.Data[passOverride] = """{"Modules":{"GarageSessionPasses":false}}""";
            Check(RpConfig.SelectMap(map.MapName) && spareSeat.CanEnter(driver),"prior session pass remains active");
            FileSystem.Data[passOverride] = """{"MaxGarageGrantsPerAdmission":1,"Modules":{"GarageSessionPasses":false}}""";
            Check(RpConfig.SelectMap(map.MapName) && spareSeat.CanEnter(driver),"reduced budget retains the session pass");
            Guest(nextGuest,"","revoked",spareId);
            Check(!spareSeat.CanEnter(driver) && GrantBudget(nextGuest) == "Guest grants remaining this session · 0/1 · Revocation still available",
                "timed-only and exhausted budget permit revocation without refunding a grant");
            Allowance(0,1,true,false);
            FileSystem.Data[passOverride] = """{"Modules":{"GarageSessionPasses":false,"GarageTenMinutePasses":false}}""";
            Check(RpConfig.SelectMap(map.MapName),"short passes alone remain available");
            Durations(true,false,false);
            FileSystem.Data[passOverride] = tenOff;
            Check(RpConfig.SelectMap(map.MapName),"disable ten minutes independently of session and short passes");
            Guest(nextGuest,second,"short_granted",spareId,timed:true,shortPass:true);
            Guest(nextGuest,first,"granted",spareId);
            Guest(nextGuest,"","revoked",spareId);
            FileSystem.Data[passOverride] = """{"Modules":{"Vehicles":false}}""";
            Check(RpConfig.SelectMap(map.MapName) && PassTerms() == "Guest pass terms unavailable."
                && PassTerms(true) == "Conditions des accès invités indisponibles.","disabled vehicles disclose no grant budget");
        }
        finally
        {
            FileSystem.Data.Remove(passOverride);
            Check(RpConfig.SelectMap(map.MapName) && RpConfig.Current.Enabled("GarageSessionPasses"),
                "removing the override restores ordinary passes");
        }
        pair.Dispose();
        Scene.Components.RemoveAll(o => o == spareRoot || o is Component part && part.GameObject == spareRoot);
        Scene.Components.RemoveAll(o => o == peerRoot || o is Component c && c.GameObject == peerRoot);
        Check(!FileSystem.Data.FileExists("darkrp/maps/qa.civic.json") && RpConfig.SelectMap("qa.civic"),
            "garage repair returns to a valid map inheriting base settings");
        Scene.Components.Remove(map);
        Scene.Components.RemoveAll(o => o == root || o is Component c && c.GameObject == root);
        ExerciseGaragePages(cart,other);
        additionalPlayers.Remove(other);
    }

    private void CheckGarageUsage(Connection caller,int page,bool french,string expected,bool parked = false,string model = null,bool occupiedOnly = false,bool locks = false)
    {
        var prior = (replies.Count,recipients.Count);
        var selection = garageReplies.ToArray();
        var reserved = parkedVehicles.ToArray();
        var owners = Scene.Ledger.Owners.ToArray();
        Time.NowDouble += 0.25;
        Rpc.Caller = caller;
        if (locks) GarageUsageCommand("locks",french:french ? "fr" : "en");
        else if (occupiedOnly) ReadOccupiedModelVehicles(model,page,french);
        else if (model != null) ReadOwnedModelSummary(model,french);
        else if (page < 1 || page > int.MaxValue / 3)
        {
            if (parked) ReadParkedGarageUsage(page,french);
            else ReadActiveGarageUsage(page,french);
        }
        else GarageUsageCommand(parked ? "parked" : "active",page.ToString(),french ? "fr" : "false");
        Check((expected == null ? prior == (replies.Count,recipients.Count)
            : (replies.Count,recipients.Count) == (prior.Item1+1,prior.Item2+1)
                && recipients.Last() == (caller,caller.Id) && replies.Last() == ReplyStatus(caller) + expected)
            && Rpc.Recipient == null && garageReplies.SequenceEqual(selection)
            && parkedVehicles.SequenceEqual(reserved) && Scene.Ledger.Owners.SequenceEqual(owners),
            $"private garage usage preserves owners, selection and parking on page {page} expected {expected}");
    }

    private void CheckNearestChoice(Connection caller,bool parked,string expected,string model = null,int? passengers = null,bool byModel = false,bool shareable = false,string exactTitle = null,
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        Time.NowDouble += 0.25;
        var request = Guid.NewGuid();
        var before = (replies.Count,garageReplies.Count,guestReplies.Count);
        var saved = parkedVehicles.ToArray();
        nearestChoices.Clear();
        Rpc.Caller = caller;
        void Select(Guid nonce)
        {
            if (exactTitle != null && passengers is int requiredSeats)
            {
                if (parked) RequestNearestParkedLabelSeats(exactTitle,requiredSeats,nonce);
                else RequestNearestGarageLabelSeats(exactTitle,requiredSeats,nonce);
            }
            else if (exactTitle != null) RequestNearestGarageLabelChoice(exactTitle,parked,nonce);
            else if (shareable && model != null && passengers is int seats) RequestNearestUnlockedModelSeatChoice(model,seats,nonce);
            else if (shareable && passengers is int partySize) RequestNearestUnlockedSeatChoice(partySize,nonce);
            else if (shareable) RequestNearestUnlockedGarageChoice(nonce);
            else if (passengers.HasValue && (model != null || byModel)) RequestNearestModelSeatChoice(model,passengers.Value,nonce);
            else if (passengers is int count) RequestNearestSeatChoice(count,nonce);
            else if (model != null || byModel) RequestNearestGarageModelChoice(model,parked,nonce);
            else RequestNearestGarageChoice(parked,nonce);
        }
        Select(Guid.Empty);
        Select(request);
        var actual = nearestChoices.Count == 0 ? "<silent>" :
            string.Join(",",nearestChoices.Select(row => row.Item4 == "" ? "<empty>" : row.Item4));
        Check((expected == null ? nearestChoices.Count == 0 : nearestChoices.Count == 1 && nearestChoices.Single() == (caller,caller.Id,request,expected))
            && before == (replies.Count,garageReplies.Count,guestReplies.Count) && Rpc.Recipient == null
            && saved.SequenceEqual(parkedVehicles),$"private nearest choice Garage.cs:{line} parked={parked} shareable={shareable} model={model} seats={passengers} expected={expected ?? "<silent>"} actual={actual}");
    }

    private void CheckRetiredDirection(Connection caller,Action change,string parkedModel = null)
    {
        Time.NowDouble += 0.25;
        Rpc.Caller = caller;
        var before = (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count);
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,caller),"direction selects the current owner before turnover");
            change();
        };
        try
        {
            if (parkedModel == null) ReadNearestActiveVehicle(false);
            else ReadNearestParkedModel(parkedModel,false);
            Check(Rpc.OnNextRecipient == null && Rpc.Recipient == null
                && before == (replies.Count,recipients.Count,garageReplies.Count,guestReplies.Count),
                "retired nearest direction sends neither stale text nor a fallback");
        }
        finally { Rpc.OnNextRecipient = null; }
    }

    private void CheckNearest(Connection caller,string expected,bool french = false,bool activeOnly = false,string model = null,string exactTitle = null)
    {
        Time.NowDouble += 0.25;
        var prior = (replies.Count,garageReplies.Count,guestReplies.Count);
        var saved = parkedVehicles.ToArray();
        Rpc.Caller = caller;
        if (exactTitle != null) ReadNearestGarageLabel(exactTitle,!activeOnly,french);
        else if (activeOnly && model != null) ReadNearestActiveModel(model,french);
        else if (model != null) ReadNearestParkedModel(model,french);
        else if (activeOnly) ReadNearestActiveVehicle(french);
        else ReadNearestParkedVehicle(french);
        Check((replies.Count,garageReplies.Count,guestReplies.Count) == (prior.Item1+1,prior.Item2,prior.Item3)
            && recipients.Last() == (caller,caller.Id) && Rpc.Recipient == null
            && replies.Last() == ReplyStatus(caller) + expected && saved.Length == parkedVehicles.Count
            && saved.All(row => ReferenceEquals(row.Value,parkedVehicles.GetValueOrDefault(row.Key))),
            "nearest vehicle read is private and preserves parked records " + expected);
    }

    private void ExerciseGaragePages(FleetAsset cart,Connection other)
    {
        // Seed the retained records directly so the paging test is independent of the one-car park limit.
        var initialLimit = LimitsSystem.MaxVehicles;
        var roots = new HashSet<GameObject>();
        GameObject Add(bool parked,FleetAsset asset = null,Vector3? position = null)
        {
            asset ??= cart;
            var go = new GameObject(Scene) { Enabled = !parked };
            if (position is Vector3 at) go.WorldTransform = new(at,default,1);
            roots.Add(go);
            var chair = new GarageDriverSeat { GameObject = go };
            var car = new FourWheelVehicle { GameObject = go, Seat = chair };
            Scene.Components.AddRange([go,car,chair,new Rigidbody { GameObject = go },
                new SkinnedModelRenderer { GameObject = go, Model = new(asset.Model) }]);
            Scene.Ledger.Owners.Add(go,owner);
            if (parked) parkedVehicles.Add(go.Id,new(owner.SteamId.Value,car,asset.VehicleId,asset.Model,
                go.WorldTransform,go.GetBounds(),[go]));
            return go;
        }
        void Capacity(Connection caller,bool french,string expected)
        {
            Time.NowDouble += 0.25;
            var prior = replies.Count;
            var lists = garageReplies.Count;
            var saved = parkedVehicles.ToArray();
            Rpc.Caller = caller;
            ReadGarageCapacity(french);
            Check(replies.Count == prior + 1 && recipients.Last() == (caller,caller.Id)
                && replies.Last() == ReplyStatus(caller) + expected && Rpc.Recipient == null
                && garageReplies.Count == lists && parkedVehicles.SequenceEqual(saved),
                "capacity is private and preserves garage rows and reservations");
        }
        string Rows(IEnumerable<GameObject> page) => string.Join("\n",page.Select(go =>
            $"{go.Id:N}:{cart.VehicleId}:" + (go.Enabled ? "active" : "parked")));
        void Read(string operation,string cursor,string expected,string rows,Guid? nonce = null)
        {
            var request = nonce ?? Guid.NewGuid();
            Time.NowDouble += 0.25;
            garageReplies.Clear();
            var saved = parkedVehicles.ToArray();
            HandleGarage(owner,operation,cursor,request);
            Check(Rpc.Recipient == null && (expected is null ? garageReplies.Count == 0
                : garageReplies.Single() == (owner,owner.Id,expected,rows,request))
                && saved.Length == parkedVehicles.Count
                && saved.All(pair => ReferenceEquals(pair.Value,parkedVehicles.GetValueOrDefault(pair.Key)))
                && roots.All(go => go.Enabled != parkedVehicles.ContainsKey(go.Id)),
                $"private garage batch {operation} {expected} preserves vehicle state");
        }
        try
        {
            var parked = Enumerable.Range(0,31).Select(_ => Add(true)).OrderBy(go => go.Id).ToList();
            var originalPosition = actor.Position;
            Check(parked.All(go => go.WorldPosition == parked[0].WorldPosition),"parked candidates share the same distance");
            try
            {
                actor.Position = parked[0].WorldPosition - new Vector3(256);
                CheckNearest(owner,$"Nearest parked vehicle · {parked[0].Id:N} · 256 units · near");
                CheckNearestChoice(owner,true,parked[0].Id.ToString("N"));
                CheckNearestChoice(new Connection { Id = owner.Id, SteamId = owner.SteamId },true,null);
                actor.Position = parked[0].WorldPosition - new Vector3(257);
                CheckNearest(owner,$"Véhicule stationné le plus proche · {parked[0].Id:N} · 257 unités · au nord",true);
            }
            finally { actor.Position = originalPosition; }
            CheckGarageUsage(owner,1,false,"No active vehicles.");
            CheckGarageUsage(owner,1,false,"Parked vehicles · 1/1\nMarket Cleanup Cart [millhaven.market_cart] · Parked 31",parked:true);
            CheckGarageUsage(other,1,true,"Aucun véhicule stationné.",parked:true);
            CheckGarageUsage(owner,2,false,"Invalid parked vehicle page.",parked:true);
            var first = Add(false);
            var second = Add(false);
            Scene.Ledger.Owners[second] = other;
            Capacity(owner,false,"Garage · Active 1/1 · Parked 31/1\nActive limit blocks retrieval · Bound 0 · Separately attributed 1\nBound cars listed for a parking check · 0");
            Capacity(other,false,"Garage · Active 1/1 · Parked 0/1");
            CheckGarageUsage(owner,1,true,"Véhicules actifs · 1/1\nMarket Cleanup Cart [millhaven.market_cart] · Assignés 0 · Autres attribués 1");
            CheckGarageUsage(owner,0,false,"Invalid active vehicle page.");
            CheckGarageUsage(owner,int.MaxValue,true,"Page de véhicules actifs invalide.");
            Read("list","","list",Rows(parked.Append(first)));
            Read("active_list","","list",Rows([first]));
            Read("parked_list","","list",Rows(parked));
            Read("active_list_after",second.Id.ToString("N"),"blocked","");
            Scene.Ledger.Owners[second] = owner;
            var active = new[] { first,second }.OrderBy(go => go.Id).ToList();
            var tieSeats = active.Select(go => go.GetComponent<FourWheelVehicle>(true).Seat).ToArray();
            Check(active[0].WorldPosition == active[1].WorldPosition
                && (active[0].WorldPosition - actor.WorldPosition).Length <= 256,"active pair shares one nearby pose");
            try
            {
                actor.Position = active[0].WorldPosition + new Vector3(0,257);
                CheckRetiredDirection(owner,() => tieSeats[0].IsOccupied = true);
                tieSeats[0].IsOccupied = false;
                CheckNearest(owner,$"Nearest active vehicle · {active[0].Id:N} · 257 units · east",activeOnly:true);
                CheckNearestChoice(owner,false,active[0].Id.ToString("N"));
                CheckNearestChoice(owner,true,parked[0].Id.ToString("N"));
                tieSeats[0].IsOccupied = true;
                actor.Position = active[1].WorldPosition + new Vector3(0,256);
                CheckNearest(owner,$"Véhicule actif le plus proche · {active[1].Id:N} · 256 unités · à proximité",true,activeOnly:true);
                tieSeats[1].IsOccupied = true;
                CheckNearest(owner,"No eligible active vehicles.",activeOnly:true);
                CheckNearestChoice(owner,false,"");
                Check(tieSeats.All(seat => seat.IsOccupied),"nearest active lookup leaves both drivers seated");
            }
            finally
            {
                actor.Position = originalPosition;
                foreach (var seat in tieSeats) seat.IsOccupied = false;
            }
            var mixed = Rows(parked.Append(active[0]));
            Read("list","","list_more",mixed);
            Read("list","","list",mixed,Guid.Empty);
            Read("list_after","","blocked","");
            var cursor = active[0].Id.ToString("N");
            Read("list_after",cursor,"list",Rows(active.Skip(1)));
            var secondStart = active[1].Id.ToString("N");
            Read("list_before",secondStart,"list_more",mixed);
            Read("list_before",cursor,"blocked","");
            Read("list_before","","blocked","");
            Scene.Ledger.Owners[active[0]] = other;
            Read("list_before",secondStart,"blocked","");
            Read("list_after",cursor,"blocked","");
            Scene.Ledger.Owners[active[0]] = owner;
            parked.Add(Add(true));
            active.AddRange(Enumerable.Range(0,31).Select(_ => Add(false)));
            active = active.OrderBy(go => go.Id).ToList();
            var registry = new GarageBindings(Scene);
            try
            {
                ((ISceneStartup)registry).OnHostInitialize();
                var pageConsole = new Connection { IsHost = true };
                var account = owner.SteamId.ToString();
                var unchanged = registry.SeedOperatorPages(active,owner.SteamId.Value,other.SteamId.Value,cart.VehicleId,cart.Model);
                var start = Log.Lines.Count;
                GarageBindings.ListOwnerAssignments(other,account);
                GarageBindings.ListModelAssignments(other,cart.VehicleId);
                GarageBindings.ListOwnerModelAssignments(other,account,cart.VehicleId);
                GarageBindings.ListUnassigned(other);
                GarageBindings.ListOwnerParked(other,account);
                GarageBindings.ListParked(other);
                Check(Log.Lines.Count == start,"players cannot enumerate operator pages");
                void OperatorPage(bool mine,int page,int[] indices)
                {
                    var prior = Log.Lines.Count;
                    if (mine) GarageBindings.ListOwnerAssignments(pageConsole,account,page);
                    else GarageBindings.ListUnassigned(pageConsole,page);
                    var command = mine ? "rp_garage_list_owner <SteamID64>" : "rp_garage_list_unassigned";
                    var expected = $"Garage {page}/2 · GUID | approved model | status (account limits checked at bind)";
                    if (mine) expected += "\nAll pages · Active 9 · Parked 0 · Inactive 0";
                    foreach (var i in indices)
                        expected += $"\n{active[i].Id:N} | {cart.VehicleId} | {(mine ? "active" : "unassigned")}";
                    if (!mine) expected += "\nUse rp_garage_check_bind to check the vehicle, account and model before binding.";
                    if (page == 1) expected += $"\nNext: {command} 2";
                    Check(Log.Lines.Count == prior + 1 && Log.Lines.Last() == expected && unchanged(),
                        "operator filters before paging without changing assignments");
                }
                void ModelPage(string model,int page,string expected)
                {
                    var prior = Log.Lines.Count;
                    GarageBindings.ListModelAssignments(pageConsole,model,page);
                    Check(Log.Lines.Count == prior + 1 && Log.Lines.Last() == expected && unchanged(),
                        "exact approved model filters before paging with no ownership or pass disclosure");
                }
                ModelPage("market_cart",1,"Specify one exact vehicle model ID in pack.item form.");
                ModelPage("millhaven.market_car",1,"Model is not approved for garage assignments.");
                var byModel = active.Where((root,i) => i >= 27 || i % 3 != 2).ToArray();
                Check(byModel.Length == 24,"three complete model pages across both owners");
                for (var p = 1; p <= 3; p++)
                {
                    var expected = $"Garage {p}/3 · GUID | approved model | status (account limits checked at bind)"
                        + string.Concat(byModel.Skip((p-1)*8).Take(8).Select(root => $"\n{root.Id:N} | {cart.VehicleId} | active"));
                    if (p < 3) expected += $"\nNext: rp_garage_list_model {cart.VehicleId} {p+1}";
                    ModelPage(cart.VehicleId,p,expected);
                }
                ModelPage(cart.VehicleId,4,$"Use rp_garage_list_model {cart.VehicleId} with a page from 1 to 3.");
                OperatorPage(true,1,[1,4,7,10,13,16,19,22]);
                OperatorPage(true,2,[25]);
                OperatorPage(false,1,[2,5,8,11,14,17,20,23]);
                OperatorPage(false,2,[26]);
                GarageBindings.ListUnassigned(pageConsole,3);
                Check(Log.Lines.Last() == "Use rp_garage_list_unassigned with a page from 1 to 2." && unchanged(),
                    "filtered page limit preserves assignments");
                GarageBindings.ListParked(pageConsole);
                Check(Log.Lines.Last() == "No parked garage assignments in this scene." && unchanged(),
                    "unassigned parked records are not operator assignments");
                GarageBindings.ListOwnerShared(pageConsole,account);
                Check(Log.Lines.Last() == "No garage assignments with live driver passes for this owner." && unchanged(),
                    "owner shared excludes unshared assignments");
                GarageBindings.ListOwnerParked(pageConsole,"0");
                Check(Log.Lines.Last() == "Specify one exact individual SteamID64." && unchanged(),"owner parked rejects invalid account");
                GarageBindings.ListOwnerParked(pageConsole,account);
                Check(Log.Lines.Last() == "No parked garage assignments for this owner." && unchanged(),"active assignments are not parked");
                int[] selected = [1,4,7,10,13,16,19,22,25];
                void OwnerModelPage(int page,string state)
                {
                    var count = Log.Lines.Count;
                    GarageBindings.ListOwnerModelAssignments(pageConsole,account,cart.VehicleId,page);
                    var expected = $"Garage {page}/2 · GUID | approved model | status (account limits checked at bind)"
                        + string.Concat(selected.Skip((page-1)*8).Take(8).Select(i => $"\n{active[i].Id:N} | {cart.VehicleId} | {state}"));
                    if (page == 1) expected += $"\nNext: rp_garage_list_owner_model <SteamID64> {cart.VehicleId} 2";
                    Check(Log.Lines.Count == count+1 && Log.Lines.Last() == expected && unchanged(),
                        "owner and model intersect before pagination, without foreign rows or account in next command");
                }
                OwnerModelPage(1,"active");
                OwnerModelPage(2,"active");
                GarageBindings.ListOwnerModelAssignments(pageConsole,"0",cart.VehicleId);
                Check(Log.Lines.Last() == "Specify one exact individual SteamID64." && unchanged(),"operator model lookup requires an individual");
                GarageBindings.ListOwnerModelAssignments(pageConsole,account,"millhaven.market_car");
                Check(Log.Lines.Last() == "Model is not approved for garage assignments." && unchanged(),"owner match cannot replace exact model approval");
                var modelMounts = ResourceLibrary.Mounted;
                Action restoreOwner = null;
                IEnumerable<GameResource> ReassignDuringModelRead()
                {
                    restoreOwner ??= registry.ReplaceAssignmentForRead(active[25].GetComponent<FourWheelVehicle>(true),other.SteamId.Value);
                    foreach (var resource in modelMounts) yield return resource;
                }
                try
                {
                    ResourceLibrary.Mounted = ReassignDuringModelRead();
                    GarageBindings.ListOwnerModelAssignments(pageConsole,account,cart.VehicleId,2);
                    Check(restoreOwner != null && Log.Lines.Last() == "Garage model approvals unavailable.",
                        "reassignment during discovery prevents disclosure of a stale final page");
                }
                finally
                {
                    ResourceLibrary.Mounted = modelMounts;
                    restoreOwner?.Invoke();
                }
                OwnerModelPage(2,"active");
                var renderer = active[25].GetComponent<SkinnedModelRenderer>(true);
                var rendererIndex = Scene.Components.IndexOf(renderer);
                try
                {
                    active[0].Enabled = false; // Disabled without a matching parked record.
                    foreach (var index in selected) registry.SeedPagePass(active[index],owner,other,index == 25);
                    registry.SeedPagePass(active[3],other,owner,false);
                    var stablePasses = registry.SnapshotPasses();
                    void IssuedPage(Connection caller,string scope,int page,params int[] expected)
                    {
                        var before = (replies.Count,guestReplies.Count,borrowedChoices.Count,parkedVehicles.Count);
                        var savedCaller = Rpc.Caller;
                        Rpc.Caller = caller;
                        Time.NowDouble += 0.25;
                        var nonce = Guid.NewGuid();
                        modelChoices.Clear();
                        if (scope == "label") RequestLockedGarageLabelChoices(page == 2 ? "Chariot" : " pier CART ",page,page == 2,nonce);
                        else if (scope == "parked") RequestParkedIssuedChoices(page,page == 2,nonce);
                        else if (scope == "session") RequestSessionIssuedChoices(page,false,nonce);
                        else if (scope == "timed") RequestTimedIssuedChoices(page,true,nonce);
                        else RequestIssuedPassChoices(page,false,nonce);
                        Rpc.Caller = savedCaller;
                        string Slot(int n) => n < expected.Length ? active[expected[n]].Id.ToString("N") : "";
                        Check((expected == null ? modelChoices.Count == 0 :
                            modelChoices.Single() == (caller,caller.Id,nonce,Slot(0),Slot(1),Slot(2)))
                            && before == (replies.Count,guestReplies.Count,borrowedChoices.Count,parkedVehicles.Count)
                            && stablePasses() && unchanged() && Rpc.Recipient == null,
                            "private issued picker filters current owner and parking state before paging, page " + page);
                    }
                    IssuedPage(owner,"parked",1);
                    foreach (var index in selected.Reverse().Append(2)) // Index 2 has no binding.
                    {
                        var root = active[index];
                        var car = root.GetComponent<FourWheelVehicle>(true);
                        root.Enabled = false;
                        parkedVehicles.Add(root.Id,new(owner.SteamId.Value,car,cart.VehicleId,cart.Model,
                            root.WorldTransform,root.GetBounds(),[root]));
                        if (index == 16)
                        {
                            IssuedPage(owner,"parked",1,16,19,22);
                            IssuedPage(owner,"parked",2,25);
                            IssuedPage(owner,"parked",3,null);
                            IssuedPage(owner,"active",1,1,4,7);
                            IssuedPage(other,"parked",1);
                            IssuedPage(new Connection { Id = owner.Id, SteamId = owner.SteamId },"parked",1,null);
                            var labelMap = new MapInstance { GameObject = new GameObject(Scene), MapName = "qa.civic" };
                            var labels = new[] { 1,3,4,7,10,16,25 }.Select(i => new GarageVehicleMarker {
                                GameObject = active[i], MapId = labelMap.MapName, VehicleKey = $"qa.cart{i}",
                                OwnerLabel = i == 7 ? "Other" : "Pier Cart", FrenchOwnerLabel = i == 7 ? "Autre" : "Chariot"
                            }).ToArray();
                            var locks = registry.LockPageRoots(active[1],active[3],active[4],active[7],active[13],active[16],active[25]);
                            try
                            {
                                IssuedPage(owner,"label",1,null);
                                Scene.Components.Add(labelMap);
                                Scene.Components.AddRange(labels);
                                IssuedPage(owner,"label",1,1,4,16);
                                IssuedPage(owner,"label",2,25);
                                IssuedPage(owner,"label",3,null);
                                IssuedPage(other,"label",1,3);
                                Check(locks.Current(),"locked label paging never releases or replaces any lock");
                            }
                            finally
                            {
                                locks.Restore();
                                Scene.Components.Remove(labelMap);
                                foreach (var label in labels) Scene.Components.Remove(label);
                            }
                            var originals = stablePasses;
                            var restoreWindows = new[] { 1,7,13,19,25 }.Select(i =>
                                registry.TimePagePass(active[i],Time.NowDouble + (i == 13 ? 0.25 : 120))).ToArray();
                            try
                            {
                                stablePasses = registry.SnapshotPasses();
                                IssuedPage(owner,"timed",1,1,7,19);
                                IssuedPage(owner,"timed",2,25);
                                IssuedPage(owner,"session",1,4,10,16);
                                IssuedPage(owner,"session",2,22);
                                IssuedPage(other,"timed",1);
                                IssuedPage(other,"session",1,3);
                            }
                            finally
                            {
                                foreach (var restoreWindow in restoreWindows) restoreWindow();
                                stablePasses = originals;
                            }
                        }
                    }
                    const string sharedCommand = "rp_garage_list_owner_shared <SteamID64>";
                    for (var sharedPage = 1; sharedPage <= 2; sharedPage++)
                    {
                        GarageBindings.ListOwnerShared(pageConsole,account,sharedPage);
                        var rows = Log.Lines.Last().Split('\n');
                        var expectedRoots = selected.Skip((sharedPage-1)*8).Take(8).Select(i => active[i].Id.ToString("N"));
                        Check(rows.Length == (sharedPage == 1 ? 10 : 2)
                            && rows.Skip(1).Take(8).Select(line => line.Split(' ')[0]).SequenceEqual(expectedRoots)
                            && (sharedPage == 1 ? rows.Last() == $"Next: {sharedCommand} 2"
                                : rows.Last().EndsWith(" · guest access locked · session pass"))
                            && !Log.Lines.Last().Contains(account) && !Log.Lines.Last().Contains(other.SteamId.ToString())
                            && stablePasses() && unchanged(),"owner shared lists only nine parked passes without revealing participants");
                    }
                    GarageBindings.ListOwnerShared(pageConsole,account,3);
                    Check(Log.Lines.Last() == $"Use {sharedCommand} with a page from 1 to 2." && stablePasses(),
                        "owner shared page overflow leaves grants unchanged");
                    var snapshot = parkedVehicles.ToArray();
                    void ParkedPage(int page,string expected,bool ownerOnly = false)
                    {
                        var count = Log.Lines.Count;
                        if (ownerOnly) GarageBindings.ListOwnerParked(pageConsole,account,page);
                        else GarageBindings.ListParked(pageConsole,page);
                        Check(Log.Lines.Count == count + 1 && Log.Lines.Last() == expected && unchanged()
                            && parkedVehicles.Count == snapshot.Length
                            && snapshot.All(pair => ReferenceEquals(parkedVehicles.GetValueOrDefault(pair.Key),pair.Value))
                            && selected.All(i => !active[i].Enabled),"only current parked assignments page without mutation");
                    }
                    const string header = " · GUID | approved model | status (account limits checked at bind)";
                    ParkedPage(1,"Garage 1/2" + header + string.Concat(selected.Take(8).Select(i =>
                        $"\n{active[i].Id:N} | {cart.VehicleId} | parked")) + "\nNext: rp_garage_list_parked 2");
                    ParkedPage(2,"Garage 2/2" + header + $"\n{active[25].Id:N} | {cart.VehicleId} | parked");
                    ParkedPage(3,"Use rp_garage_list_parked with a page from 1 to 2.");
                    const string ownerParkedCommand = "rp_garage_list_owner_parked <SteamID64>";
                    ParkedPage(3,$"Use {ownerParkedCommand} with a page from 1 to 2.",true);
                    IEnumerable<GameResource> RetrieveWhileListing()
                    {
                        active[25].Enabled = true;
                        foreach (var resource in modelMounts) yield return resource;
                    }
                    try
                    {
                        ResourceLibrary.Mounted = RetrieveWhileListing();
                        GarageBindings.ListOwnerParked(pageConsole,account,2);
                        Check(active[25].Enabled && Log.Lines.Last() == "Garage registry unavailable." && unchanged(),
                            "retrieval during discovery invalidates owner parked page");
                    }
                    finally
                    {
                        active[25].Enabled = false;
                        ResourceLibrary.Mounted = modelMounts;
                    }
                    ParkedPage(2,"Garage 2/2" + header + $"\n{active[25].Id:N} | {cart.VehicleId} | parked",true);
                    OwnerModelPage(2,"parked");
                    Scene.Components.RemoveAt(rendererIndex);
                    GarageBindings.ListOwnerModelAssignments(pageConsole,account,cart.VehicleId,2);
                    Check(Log.Lines.Last() == $"Use rp_garage_list_owner_model <SteamID64> {cart.VehicleId} with a page from 1 to 1."
                        && unchanged(),"unverified parked model drops before computing owner page bounds");
                    ModelPage(cart.VehicleId,3,"Garage 3/3" + header + string.Concat(byModel.Where(root => root != active[25]).Skip(16)
                        .Select(root => $"\n{root.Id:N} | {cart.VehicleId} | {(parkedVehicles.ContainsKey(root.Id) ? "parked" : "active")}")));
                    const string rendererHelp = "\nCheck the original model and renderer. Preview price rules with rp_settings_doctor vehicles. Parking is retained.";
                    const string missingSummary = "\nAll pages · Parked approvals unavailable 1/9 · First affected page: rp_garage_list_parked 2";
                    var missingLast = $"Garage 2/2{header}\n{active[25].Id:N} | - | parked unavailable · original {cart.VehicleId} · parked renderer missing or changed";
                    ParkedPage(1,"Garage 1/2" + header + string.Concat(selected.Take(8).Select(i =>
                        $"\n{active[i].Id:N} | {cart.VehicleId} | parked")) + missingSummary + rendererHelp + "\nNext: rp_garage_list_parked 2");
                    ParkedPage(2,missingLast + missingSummary + rendererHelp);
                    var foreignRoot = active[0];
                    var foreignRenderer = foreignRoot.GetComponent<SkinnedModelRenderer>(true);
                    var foreignIndex = Scene.Components.IndexOf(foreignRenderer);
                    var ownerSummary = missingSummary.Replace("rp_garage_list_parked",ownerParkedCommand);
                    parkedVehicles.Add(foreignRoot.Id,new(other.SteamId.Value,foreignRoot.GetComponent<FourWheelVehicle>(true),
                        cart.VehicleId,cart.Model,foreignRoot.WorldTransform,foreignRoot.GetBounds(),[foreignRoot]));
                    Scene.Components.RemoveAt(foreignIndex);
                    try
                    {
                        GarageBindings.ListOwnerParked(pageConsole,account);
                        Check(Log.Lines.Last() == "Garage 1/2" + header + string.Concat(selected.Take(8).Select(i =>
                            $"\n{active[i].Id:N} | {cart.VehicleId} | parked")) + ownerSummary + rendererHelp + $"\nNext: {ownerParkedCommand} 2"
                            && unchanged(),"foreign unavailable parked root does not shift the first affected owner page");
                    }
                    finally
                    {
                        Scene.Components.Insert(foreignIndex,foreignRenderer);
                        parkedVehicles.Remove(foreignRoot.Id);
                    }
                    ParkedPage(2,missingLast + ownerSummary + rendererHelp,true);
                    var firstRenderer = active[1].GetComponent<SkinnedModelRenderer>(true);
                    var firstIndex = Scene.Components.IndexOf(firstRenderer);
                    Scene.Components.RemoveAt(firstIndex);
                    try
                    {
                        ParkedPage(2,missingLast + "\nAll pages · Parked approvals unavailable 2/9 · First affected page: rp_garage_list_parked 1" + rendererHelp);
                    }
                    finally { Scene.Components.Insert(firstIndex,firstRenderer); }
                    Scene.Components.Insert(rendererIndex,renderer);
                    ParkedPage(2,"Garage 2/2" + header + $"\n{active[25].Id:N} | {cart.VehicleId} | parked");
                    const string reviewMap = "darkrp/maps/qa.civic.json";
                    Check(!FileSystem.Data.FileExists(reviewMap),"parked approval review starts with inherited settings");
                    try
                    {
                        FileSystem.Data[reviewMap] = """{"Modules":{"Vehicles":false}}""";
                        Check(RpConfig.SelectMap("qa.civic") && !RpConfig.Current.Enabled("Vehicles"),"pause vehicle approvals");
                        ParkedPage(2,$"Garage 2/2{header}\n{active[25].Id:N} | - | parked unavailable · original {cart.VehicleId} · Vehicles disabled or settings unavailable"
                            + "\nAll pages · Parked approvals unavailable 9/9 · First affected page: rp_garage_list_parked 1"
                            + "\nCheck Vehicles with rp_settings_status. Parking is retained.");
                    }
                    finally
                    {
                        FileSystem.Data.Remove(reviewMap);
                        Check(RpConfig.SelectMap("qa.civic") && RpConfig.Current.Enabled("Vehicles"),"restore inherited vehicle approvals");
                    }
                    ParkedPage(2,"Garage 2/2" + header + $"\n{active[25].Id:N} | {cart.VehicleId} | parked");
                }
                finally
                {
                    if (!Scene.Components.Contains(renderer)) Scene.Components.Insert(rendererIndex,renderer);
                    active[0].Enabled = true;
                    foreach (var index in selected.Append(2))
                    {
                        parkedVehicles.Remove(active[index].Id);
                        active[index].Enabled = true;
                    }
                }
            }
            finally { registry.Dispose(); }
            Read("list","","list_more",Rows(parked.OrderBy(go => go.Id)));
            LimitsSystem.MaxVehicles = 4;
            Capacity(owner,false,"Garage · Active 33/4 · Parked 32/4\nActive limit blocks retrieval · Bound 0 · Separately attributed 33\nBound cars listed for a parking check · 0");
            Capacity(owner,true,"Garage · En activité 33/4 · Stationnés 32/4\nRetrait bloqué par la limite de véhicules actifs · Assignés 0 · Autres attribués 33\nVéhicules assignés à vérifier pour le stationnement · 0");
            LimitsSystem.MaxVehicles = -1;
            Capacity(owner,true,"Garage · En activité 33/illimité · Stationnés 32/32");
            active[0].IsProxy = true;
            Capacity(owner,false,"Garage · Active 33/unlimited · Parked 32/32\nListed · Active 32 · Parked 32");
            CheckGarageUsage(owner,1,false,"Active vehicles · 1/1\nMarket Cleanup Cart [millhaven.market_cart] · Bound 0 · Separately attributed 32\nUnavailable models · Bound 0 · Separately attributed 1");
            active[0].IsProxy = false;
            var mounts = ResourceLibrary.Mounted;
            var capacitySession = sessions[owner.Id];
            IEnumerable<GameResource> DepartDuringCapacity()
            {
                sessions.Remove(owner.Id);
                foreach (var resource in mounts) yield return resource;
            }
            try
            {
                ResourceLibrary.Mounted = DepartDuringCapacity();
                var priorCapacity = (replies.Count,recipients.Count,garageReplies.Count);
                Time.NowDouble += 0.25;
                Rpc.Caller = owner;
                ReadGarageCapacity(false);
                Check(!sessions.ContainsKey(owner.Id) && priorCapacity == (replies.Count,recipients.Count,garageReplies.Count)
                    && Rpc.Recipient == null,"capacity suppresses a stale session during catalog discovery");
                sessions[owner.Id] = capacitySession;
                ResourceLibrary.Mounted = DepartDuringCapacity();
                CheckGarageUsage(owner,1,false,null);
                Check(!sessions.ContainsKey(owner.Id),"usage reached the session change during discovery");
                sessions[owner.Id] = capacitySession;
                ResourceLibrary.Mounted = DepartDuringCapacity();
                CheckGarageUsage(owner,1,false,null,parked:true);
                Check(!sessions.ContainsKey(owner.Id),"parked usage reached the session change during discovery");
            }
            finally
            {
                sessions[owner.Id] = capacitySession;
                ResourceLibrary.Mounted = mounts;
            }
            try
            {
                ResourceLibrary.Mounted = [];
                Capacity(owner,false,"Garage capacity unavailable.");
                CheckGarageUsage(owner,1,false,"Garage capacity unavailable.");
                CheckGarageUsage(owner,1,false,"Garage capacity unavailable.",parked:true);
            }
            finally { ResourceLibrary.Mounted = mounts; }
            LimitsSystem.MaxVehicles = initialLimit;
            var nonce = Guid.NewGuid();
            Read("list_after","","list_more",Rows(active.Take(32)),nonce);
            Read("list_after","",null,"",nonce);
            Read("list_after",active[0].Id.ToString("N"),"blocked","");
            cursor = active[31].Id.ToString("N");
            var final = Rows(active.Skip(32));
            Read("list_after",cursor,"list",final);
            Read("active_list","","list_more",Rows(active.Take(32)));
            var scopedNonce = Guid.NewGuid();
            Read("active_list_after",cursor,"list",final,scopedNonce);
            Read("active_list_after",cursor,null,"",scopedNonce);
            Read("parked_list","",null,"",Guid.Empty);
            Read("active_list_before",active[32].Id.ToString("N"),"list_more",Rows(active.Take(32)));
            Read("active_list_after",active[0].Id.ToString("N"),"blocked","");
            Read("active_list_after",parked[0].Id.ToString("N"),"blocked","");
            Read("parked_list","","list",Rows(parked.OrderBy(go => go.Id)));
            Read("parked_list_before",active[32].Id.ToString("N"),"blocked","");
            Read("parked_list_after",cursor,"blocked","");
            Read("parked_list",cursor,"blocked","");
            Read("list_before",active[32].Id.ToString("N"),"list_more",Rows(active.Take(32)));
            Read("list_before",active[0].Id.ToString("N"),"list_more",Rows(parked.OrderBy(go => go.Id)));
            Read("list_before",active[1].Id.ToString("N"),"blocked","");
            Read("locate_active",active[32].Id.ToString("N"),"near",final);
            Read("check_park",active[32].Id.ToString("N"),"limit",final);
            Scene.Ledger.Owners[active[32]] = other;
            Read("list_before",active[32].Id.ToString("N"),"blocked","");
            Read("list_after",cursor,"blocked","");
            Read("active_list","","list",Rows(active.Take(32)));
            Read("active_list_after",cursor,"blocked","");
            parked.Add(Add(true));
            var byId = parked.OrderBy(go => go.Id).ToArray();
            Read("parked_list","","list_more",Rows(byId.Take(32)));
            Read("parked_list_after",byId[31].Id.ToString("N"),"list",Rows(byId.Skip(32)));
            Read("parked_list_before",byId[32].Id.ToString("N"),"list_more",Rows(byId.Take(32)));

            var priorPrices = FileSystem.Data[VehiclePrices.Path];
            var console = new Connection { IsHost = true };
            var alpha = new FleetAsset("fleet.alpha","Van","models/qa_van.vmdl");
            var beta = new FleetAsset("fleet.beta","Van","models/qa_bus.vmdl");
            try
            {
                ResourceLibrary.Mounted = [beta.Mount(),cart.Mount(),alpha.Mount()];
                FileSystem.Data[VehiclePrices.Path] = """{"fleet.alpha":{"Price":1},"fleet.beta":{"Price":2},"millhaven.market_cart":{"Price":3}}""";
                VehicleListings.Reload(console);
                var acceptedFleet = FileSystem.Data[VehiclePrices.Path];
                FileSystem.Data[VehiclePrices.Path] = """{"fleet.alpha":{"Purchasable":false},"fleet.extra":{"Price":8},"millhaven.market_cart":{"Price":3}}""";
                string FleetImpact(string selector = null) => VehiclePrices.Preview(selector).Split('\n')[0];
                Check(FleetImpact().EndsWith("Loaded prices. Override keys added = 1, changed = 1, removed = 1.")
                    && FleetImpact("fleet.alpha").EndsWith("Loaded prices. Override changed · Price = 1 -> explicitly blocked.")
                    && FleetImpact("fleet.beta").EndsWith("Loaded prices. Override removed · Price = 2 -> omitted."),
                    "scene price preview distinguishes a blocked van from an omitted van without loading the proposal");
                VehicleListings.Reload(console);
                Check(FleetImpact().EndsWith("Retained prices (listings paused). Override keys added = 1, changed = 1, removed = 1.")
                    && FleetImpact("fleet.extra").EndsWith("Retained prices (listings paused). Override added · omitted -> Price = 8."),
                    "unknown vehicle rejects refresh and retains the complete prior scene comparison");
                FileSystem.Data[VehiclePrices.Path] = acceptedFleet;
                VehicleListings.Reload(console);
                Check(FleetImpact().EndsWith("Loaded prices. Override keys added = 0, changed = 0, removed = 0."),
                    "restoring the published fleet resumes listings with no pending differences");
                var ownedVan = Add(false,beta);
                var foreignVan = Add(false,alpha);
                var seatFleet = new[] { ownedVan,active[3],active[2] };
                var savedFleetPoses = seatFleet.Select(go => go.WorldTransform).ToArray();
                var fleetAttribution = seatFleet.ToDictionary(go => go,go => Scene.Ledger.Owners[go]);
                var fleetSeats = seatFleet.SelectMany(go => new[] {
                    new BaseChair { GameObject = go },new BaseChair { GameObject = go }
                }).Concat(Enumerable.Range(0,3).Select(_ => new BaseChair { GameObject = foreignVan })).ToArray();
                Scene.Components.AddRange(fleetSeats);
                for (int i = 0; i < seatFleet.Length; i++)
                    seatFleet[i].WorldTransform = new(actor.WorldPosition + new Vector3(10*(i+1)),default,1);
                fleetSeats[2].IsOccupied = true;
                var priorFleetCatalog = ResourceLibrary.Mounted;
                var cartRenderer = active[2].GetComponent<SkinnedModelRenderer>(true);
                var cartRendererIndex = Scene.Components.IndexOf(cartRenderer);
                IEnumerable<GameResource> ChangeFleet(Action change)
                {
                    change();
                    foreach (var resource in priorFleetCatalog) yield return resource;
                }
                var modelRegistry = new GarageBindings(Scene);
                try
                {
                    ((ISceneStartup)modelRegistry).OnHostInitialize();
                    modelRegistry.SeedOperatorPages([foreignVan],owner.SteamId.Value,other.SteamId.Value,alpha.VehicleId,alpha.Model);
                    modelRegistry.SeedOperatorPages([ownedVan],other.SteamId.Value,owner.SteamId.Value,beta.VehicleId,beta.Model);
                    var unchangedModels = modelRegistry.SeedOperatorPages([active[1],active[2]],owner.SteamId.Value,other.SteamId.Value,cart.VehicleId,cart.Model);
                    GarageBindings.ListOwnerModelAssignments(console,owner.SteamId.ToString(),alpha.VehicleId);
                    Check(Log.Lines.Last() == "No current garage assignments for this owner and model." && unchangedModels(),
                        "same display name and foreign approval cannot substitute for the requested assignment");
                    GarageBindings.ListOwnerModelAssignments(console,owner.SteamId.ToString(),beta.VehicleId);
                    Check(Log.Lines.Last() == $"Garage 1/1 · GUID | approved model | status (account limits checked at bind)\n{ownedVan.Id:N} | {beta.VehicleId} | active"
                        && unchangedModels(),"only the exact owned van appears alongside an owned cart and foreign van");
                    modelRegistry.SeedOperatorPages([active[3]],other.SteamId.Value,owner.SteamId.Value,cart.VehicleId,cart.Model);
                    CheckNearestChoice(owner,false,ownedVan.Id.ToString("N"),passengers:2);
                    CheckNearestChoice(owner,false,active[3].Id.ToString("N"),cart.VehicleId,1);
                    CheckNearestChoice(owner,false,active[2].Id.ToString("N"),cart.VehicleId,2);
                    void ModelRide(string model,int minimum,string expected,int free,int total)
                    {
                        Time.NowDouble += 0.25;
                        Rpc.Caller = owner;
                        var request = Guid.NewGuid();
                        var offset = ownedRideReplies.Count;
                        var before = (replies.Count,nearestChoices.Count,guestGrants.Count);
                        ReadNearestOwnedModelRide(model,minimum,request);
                        Check(ownedRideReplies.Skip(offset).Single() == (owner,owner.Id,request,expected,free,total)
                            && before == (replies.Count,nearestChoices.Count,guestGrants.Count) && Rpc.Recipient == null,
                            "exact ride model filters before distance without broader fallback " + model);
                    }
                    ModelRide(cart.VehicleId,1,active[3].Id.ToString("N"),1,2);
                    ModelRide(cart.VehicleId,2,active[2].Id.ToString("N"),2,2);
                    ModelRide(alpha.VehicleId,2,"",0,0);
                    void CheapestVan(int? minimum,string expected,int price,Action recover = null)
                    {
                        Time.NowDouble += 0.25;
                        Rpc.Caller = owner;
                        var request = Guid.NewGuid();
                        var offset = cheapestVehicles.Count;
                        var before = (replies.Count,garageReplies.Count,notices.Count,LocalStore.Writes.Count,profiles.Get(owner.Id));
                        var vehicle = ownedVan.GetComponent<FourWheelVehicle>(true);
                        var driverSeat = vehicle.Seat;
                        var recovered = false;
                        if (expected == null) Rpc.OnNextRecipient = viewer =>
                        {
                            Check(ReferenceEquals(viewer,owner),"cheapest van selects the requesting owner");
                            if (recover == null) vehicle.Seat = fleetSeats[0];
                            else { recover(); recovered = true; }
                        };
                        try
                        {
                            if (minimum.HasValue) ReadCheapestVehicle("Van",false,minimum.Value,request);
                            else ReadCheapestVehicle("Van",false,request);
                            Check((expected == null ? cheapestVehicles.Count == offset && (recover != null ? recovered : ReferenceEquals(vehicle.Seat,fleetSeats[0]))
                                : cheapestVehicles.Skip(offset).Single() == (owner,owner.Id,request,expected,price))
                                && before == (replies.Count,garageReplies.Count,notices.Count,LocalStore.Writes.Count,profiles.Get(owner.Id))
                                && Rpc.Recipient == null,"cheapest van honors authored passenger capacity without purchase " + minimum);
                        }
                        finally { Rpc.OnNextRecipient = null; vehicle.Seat = driverSeat; }
                    }
                    CheapestVan(null,alpha.VehicleId,1);
                    var cheaperCar = foreignVan.GetComponent<FourWheelVehicle>(true);
                    var cheaperDriver = cheaperCar.Seat;
                    try
                    {
                        cheaperCar.Seat = fleetSeats[6];
                        CheapestVan(3,"",-1);
                        CheapestVan(2,null,-1);
                        CheapestVan(2,beta.VehicleId,2);
                        foreach (var minimum in new[] { 2, 3 })
                        {
                            cheaperCar.Seat = fleetSeats[6];
                            CheapestVan(minimum,null,-1,() => cheaperCar.Seat = cheaperDriver);
                            CheapestVan(minimum,alpha.VehicleId,1);
                        }
                    }
                    finally { cheaperCar.Seat = cheaperDriver; }
                    void StageParkedRide(GameObject go,FleetAsset asset)
                    {
                        var car = go.GetComponent<FourWheelVehicle>(true);
                        go.Enabled = false;
                        parkedVehicles.Add(go.Id,new(owner.SteamId.Value,car,asset.VehicleId,asset.Model,
                            go.WorldTransform,go.GetBounds(),[go]));
                    }
                    void ParkedModelRide(string model,string expected)
                    {
                        Time.NowDouble += 0.25;
                        Rpc.Caller = owner;
                        var request = Guid.NewGuid();
                        var offset = parkedRideReplies.Count;
                        var before = (replies.Count,garageReplies.Count,ownedRideReplies.Count,nearestChoices.Count);
                        if (model == null) ReadNearestParkedRide(2,request);
                        else ReadNearestParkedRide(model,2,request);
                        Check((expected == null ? parkedRideReplies.Count == offset
                            : parkedRideReplies.Skip(offset).Single() == (owner,owner.Id,request,expected,expected == "" ? -1 : 2))
                            && before == (replies.Count,garageReplies.Count,ownedRideReplies.Count,nearestChoices.Count)
                            && !ownedVan.Enabled && !active[2].Enabled && Rpc.Recipient == null,
                            "parked capacity filters exact model before ranking without fallback " + model);
                    }
                    try
                    {
                        StageParkedRide(ownedVan,beta);
                        StageParkedRide(active[2],cart);
                        ParkedModelRide(null,ownedVan.Id.ToString("N"));
                        ParkedModelRide(cart.VehicleId,active[2].Id.ToString("N"));
                        ParkedModelRide(alpha.VehicleId,"");
                        ParkedModelRide("Fleet.Alpha",null);
                        ParkedModelRide("",null);
                    }
                    finally
                    {
                        parkedVehicles.Remove(ownedVan.Id);
                        parkedVehicles.Remove(active[2].Id);
                        ownedVan.Enabled = active[2].Enabled = true;
                    }
                    void SeatTurnover(string model,int passengers,Action change)
                    {
                        var scans = 0;
                        ResourceLibrary.Mounted = ChangeFleet(() => scans++);
                        Rpc.OnNextRecipient = viewer =>
                        {
                            Check(viewer == owner,"passenger choice is scoped to the requesting owner");
                            change();
                        };
                        try
                        {
                            CheckNearestChoice(owner,false,null,model,passengers);
                            Check(Rpc.OnNextRecipient == null && scans == 1,"seat turnover is checked at delivery without rediscovery");
                        }
                        finally { Rpc.OnNextRecipient = null; ResourceLibrary.Mounted = priorFleetCatalog; }
                    }
                    var selectedDriver = ownedVan.GetComponent<FourWheelVehicle>(true).Seat;
                    try
                    {
                        SeatTurnover(null,2,() => selectedDriver.IsOccupied = true);
                        selectedDriver.IsOccupied = false;
                        SeatTurnover(cart.VehicleId,1,() =>
                        {
                            fleetSeats[2].IsOccupied = false;
                            fleetSeats[3].IsOccupied = true;
                        });
                    }
                    finally
                    {
                        selectedDriver.IsOccupied = false;
                        fleetSeats[2].IsOccupied = true;
                        fleetSeats[3].IsOccupied = false;
                    }
                    CheckNearestChoice(owner,false,ownedVan.Id.ToString("N"),passengers:2);
                    CheckNearestChoice(owner,false,active[3].Id.ToString("N"),cart.VehicleId,1);
                    var priorOffers = modelRegistry.SnapshotPasses();
                    // A separately attributed root can appear in seat search but cannot be offered to a guest.
                    CheckNearestChoice(owner,false,"",cart.VehicleId,2,shareable:true);
                    foreach (var go in seatFleet) Scene.Ledger.Owners.Remove(go);
                    CheckNearestChoice(owner,false,ownedVan.Id.ToString("N"),passengers:2,shareable:true);
                    CheckNearestChoice(owner,false,active[2].Id.ToString("N"),cart.VehicleId,2,shareable:true);
                    CheckNearestChoice(owner,false,"",alpha.VehicleId,2,shareable:true);
                    CheckNearestChoice(owner,false,null,"Fleet.Alpha",2,shareable:true);
                    CheckNearestChoice(owner,false,null,cart.VehicleId,0,shareable:true);
                    CheckNearestChoice(owner,false,null,cart.VehicleId,9,shareable:true);
                    ResourceLibrary.Mounted = ChangeFleet(() => fleetSeats[4].IsOccupied = true);
                    CheckNearestChoice(owner,false,"",cart.VehicleId,2,shareable:true);
                    Check(fleetSeats[4].IsOccupied && priorOffers(),"model and seats filter before distance without granting a pass");
                    fleetSeats[4].IsOccupied = false;
                    ResourceLibrary.Mounted = priorFleetCatalog;
                    CheckNearestChoice(owner,false,"",alpha.VehicleId,2);
                    CheckNearestChoice(owner,false,null,"Fleet.Alpha",2);
                    CheckNearestChoice(owner,false,null,cart.VehicleId,0);
                    CheckNearestChoice(owner,false,null,cart.VehicleId,9);
                    ResourceLibrary.Mounted = ChangeFleet(() => fleetSeats[4].IsOccupied = true);
                    CheckNearestChoice(owner,false,"",cart.VehicleId,2);
                    fleetSeats[4].IsOccupied = false;
                    ResourceLibrary.Mounted = ChangeFleet(() => Scene.Components[cartRendererIndex] =
                        new SkinnedModelRenderer { GameObject = active[2], Model = new(beta.Model) });
                    CheckNearestChoice(owner,false,"",cart.VehicleId,2);
                }
                finally
                {
                    ResourceLibrary.Mounted = priorFleetCatalog;
                    Scene.Components[cartRendererIndex] = cartRenderer;
                    foreach (var entry in fleetAttribution) Scene.Ledger.Owners[entry.Key] = entry.Value;
                    modelRegistry.Dispose();
                    foreach (var extraSeat in fleetSeats) Scene.Components.Remove(extraSeat);
                    for (int i = 0; i < seatFleet.Length; i++) seatFleet[i].WorldTransform = savedFleetPoses[i];
                }
                active[0].IsProxy = true;
                CheckGarageUsage(owner,1,false,"Active vehicles · 1/2\nVan [fleet.alpha] · Bound 0 · Separately attributed 1\nVan [fleet.beta] · Bound 0 · Separately attributed 1\nMarket Cleanup Cart [millhaven.market_cart] · Bound 0 · Separately attributed 31");
                CheckGarageUsage(owner,2,true,"Véhicules actifs · 2/2\nModèles indisponibles · Assignés 0 · Autres attribués 1");
                CheckGarageUsage(owner,3,false,"Invalid active vehicle page.");
                var closerVan = Add(true,beta,actor.WorldPosition + new Vector3(10));
                var matchingVan = Add(true,alpha,actor.WorldPosition + new Vector3(300));
                CheckNearest(owner,$"Nearest parked vehicle · {matchingVan.Id:N} · 300 units · north",model:alpha.VehicleId);
                CheckNearest(owner,$"Véhicule stationné le plus proche · {closerVan.Id:N} · 10 unités · à proximité",true,model:beta.VehicleId);
                CheckNearest(owner,"No eligible parked vehicles for this model.",model:"fleet.missing");
                CheckNearestChoice(owner,true,matchingVan.Id.ToString("N"),alpha.VehicleId);
                CheckNearestChoice(owner,true,closerVan.Id.ToString("N"),beta.VehicleId);
                CheckNearestChoice(owner,true,"","fleet.missing");
                CheckNearestChoice(owner,true,null,"");
                CheckNearestChoice(owner,true,null,"Fleet.Alpha");
                CheckNearestChoice(owner,true,null,byModel:true);
                var priorVanPose = foreignVan.WorldTransform;
                var priorBusPose = ownedVan.WorldTransform;
                var vanSeat = foreignVan.GetComponent<FourWheelVehicle>(true).Seat;
                var parkedVan = parkedVehicles[matchingVan.Id];
                var vanRenderer = foreignVan.GetComponent<SkinnedModelRenderer>(true);
                var vanIndex = Scene.Components.IndexOf(vanRenderer);
                var vanCatalog = ResourceLibrary.Mounted;
                IEnumerable<GameResource> ChangeVan(Action change)
                {
                    change();
                    foreach (var resource in vanCatalog) yield return resource;
                }
                try
                {
                    foreignVan.WorldTransform = new(actor.WorldPosition + new Vector3(300),default,1);
                    ownedVan.WorldTransform = new(actor.WorldPosition + new Vector3(10),default,1);
                    void ChangeAtRecipient(bool parked,Action change)
                    {
                        var discoveries = 0;
                        ResourceLibrary.Mounted = ChangeVan(() => discoveries++);
                        Rpc.OnNextRecipient = viewer =>
                        {
                            Check(ReferenceEquals(viewer,owner),"nearest choice selects the current owner");
                            change();
                        };
                        try
                        {
                            CheckNearestChoice(owner,parked,null,alpha.VehicleId);
                            Check(Rpc.OnNextRecipient == null && discoveries == 1,"one discovery before nearest recipient turnover");
                        }
                        finally { Rpc.OnNextRecipient = null; ResourceLibrary.Mounted = vanCatalog; }
                    }
                    var replacementVan = parkedVan with { };
                    CheckRetiredDirection(owner,() => parkedVehicles[matchingVan.Id] = replacementVan,alpha.VehicleId);
                    Check(ReferenceEquals(parkedVehicles[matchingVan.Id],replacementVan),"text refusal leaves replacement parked");
                    parkedVehicles[matchingVan.Id] = parkedVan;
                    CheckNearest(owner,$"Nearest parked vehicle · {matchingVan.Id:N} · 300 units · north",model:alpha.VehicleId);
                    ChangeAtRecipient(true,() => parkedVehicles[matchingVan.Id] = replacementVan);
                    Check(ReferenceEquals(parkedVehicles[matchingVan.Id],replacementVan),"same-root record replacement survives refusal");
                    parkedVehicles[matchingVan.Id] = parkedVan;
                    CheckNearestChoice(owner,true,matchingVan.Id.ToString("N"),alpha.VehicleId);
                    var selectedPose = foreignVan.WorldTransform;
                    ChangeAtRecipient(false,() => foreignVan.WorldTransform = new(actor.WorldPosition + new Vector3(-300),default,1));
                    foreignVan.WorldTransform = selectedPose;
                    ChangeAtRecipient(false,() => vanSeat.IsOccupied = true);
                    CheckNearest(owner,"Aucun véhicule actif localisable pour ce modèle.",true,true,alpha.VehicleId);
                    vanSeat.IsOccupied = false;
                    CheckNearest(owner,$"Nearest active vehicle · {foreignVan.Id:N} · 300 units · north",activeOnly:true,model:alpha.VehicleId);
                    CheckNearestChoice(owner,false,foreignVan.Id.ToString("N"),alpha.VehicleId);
                    CheckNearestChoice(owner,false,ownedVan.Id.ToString("N"),beta.VehicleId);
                    ResourceLibrary.Mounted = ChangeVan(() => Scene.Components[vanIndex] =
                        new SkinnedModelRenderer { GameObject = foreignVan, Model = new(beta.Model) });
                    CheckNearestChoice(owner,false,"",alpha.VehicleId);
                    Scene.Components[vanIndex] = vanRenderer;
                    ResourceLibrary.Mounted = ChangeVan(() => vanSeat.IsOccupied = true);
                    CheckNearestChoice(owner,false,"",alpha.VehicleId);
                    ResourceLibrary.Mounted = ChangeVan(() => parkedVehicles[matchingVan.Id] = parkedVan with { });
                    CheckNearestChoice(owner,true,"",alpha.VehicleId);
                }
                finally
                {
                    ResourceLibrary.Mounted = vanCatalog;
                    Scene.Components[vanIndex] = vanRenderer;
                    parkedVehicles[matchingVan.Id] = parkedVan;
                    vanSeat.IsOccupied = false;
                    foreignVan.WorldTransform = priorVanPose;
                    ownedVan.WorldTransform = priorBusPose;
                }
                matchingVan.IsProxy = true;
                try { CheckNearest(owner,"Aucun véhicule stationné localisable pour ce modèle.",true,model:alpha.VehicleId); }
                finally { matchingVan.IsProxy = false; }
                byId[0].IsProxy = true;
                CheckGarageUsage(owner,1,false,"Parked vehicles · 1/2\nVan [fleet.alpha] · Parked 1\nVan [fleet.beta] · Parked 1\nMarket Cleanup Cart [millhaven.market_cart] · Parked 32",parked:true);
                CheckGarageUsage(owner,2,true,"Véhicules stationnés · 2/2\nModèles indisponibles · Stationnés 1",parked:true);
                byId[0].IsProxy = false;
                FileSystem.Data[VehiclePrices.Path] = """{"fleet.alpha":{"Price":1},"fleet.beta":{"Price":2}}""";
                VehicleListings.Reload(console);
                var key = byId[0].Id;
                var parkedAtDelivery = parkedVehicles[key] with { };
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,owner),"parked usage filters the requesting owner");
                    parkedVehicles[key] = parkedAtDelivery;
                };
                try
                {
                    CheckGarageUsage(owner,1,false,null,parked:true);
                    Check(ReferenceEquals(parkedVehicles[key],parkedAtDelivery),
                        "same-key replacement during delivery survives suppressed parked usage");
                }
                finally { Rpc.OnNextRecipient = null; }
                CheckGarageUsage(owner,1,false,"Parked vehicles · 1/1\nVan [fleet.alpha] · Parked 1\nVan [fleet.beta] · Parked 1\nUnavailable models · Parked 33",parked:true);

                var replacement = parkedVehicles[key] with { };
                var currentFleet = ResourceLibrary.Mounted;
                IEnumerable<GameResource> ReplaceReservation()
                {
                    parkedVehicles[key] = replacement;
                    foreach (var resource in currentFleet) yield return resource;
                }
                ResourceLibrary.Mounted = ReplaceReservation();
                CheckGarageUsage(owner,1,false,"Garage capacity unavailable.",parked:true);
                Check(ReferenceEquals(parkedVehicles[key],replacement),"same-key reservation replacement survives stale usage read");

                // Repeat the discovery change, then invalidate the unavailable response itself.
                replacement = parkedVehicles[key] with { };
                var duringUnavailable = replacement with { };
                Rpc.OnNextRecipient = viewer =>
                {
                    Check(ReferenceEquals(viewer,owner) && ReferenceEquals(parkedVehicles[key],replacement),
                        "unavailable usage selects the original owner after discovery replaced the record");
                    parkedVehicles[key] = duringUnavailable;
                };
                try
                {
                    CheckGarageUsage(owner,1,false,null,parked:true);
                    Check(Rpc.OnNextRecipient == null && ReferenceEquals(parkedVehicles[key],duringUnavailable),
                        "a second replacement during delivery retires the unavailable text without undoing parking");
                }
                finally { Rpc.OnNextRecipient = null; }
            }
            finally
            {
                active[0].IsProxy = false;
                ResourceLibrary.Mounted = mounts;
                FileSystem.Data[VehiclePrices.Path] = priorPrices;
                VehicleListings.Reload(console);
            }
        }
        finally
        {
            LimitsSystem.MaxVehicles = initialLimit;
            foreach (var go in roots)
            {
                Scene.Ledger.Owners.Remove(go);
                parkedVehicles.Remove(go.Id);
            }
            Scene.Components.RemoveAll(o => o is GameObject go && roots.Contains(go)
                || o is Component component && roots.Contains(component.GameObject));
        }
    }
}
