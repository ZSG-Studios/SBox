public readonly partial record struct Vector3
{
    internal static Vector3 Zero => default;
}

sealed partial class Actor
{
    internal sealed class Physics
    {
        internal Vector3 Position;
        internal bool IsValid() => true;
    }

    internal Actor Body => this;
    internal Actor Transform => this;
    internal Physics PhysicsBody { get; } = new();
    internal bool Active = true;
    internal bool IsProxy;
    internal Scene Scene;
    internal Vector3 WishVelocity, GroundVelocity, Velocity, AngularVelocity;
    internal bool Follow = true;
    internal Action DuringMove;
    internal int Resets;

    partial void OnMoved(Vector3 destination)
    {
        if (Follow) PhysicsBody.Position = destination;
        DuringMove?.Invoke();
    }

    internal void ClearInterpolation() => Resets++;
}

public sealed partial class GameManager
{
    private void ExerciseRecovery(Connection target, Vector3 release)
    {
        var player = additionalPlayers[target] = new Actor { Scene = Scene, Owner = target };
        var account = target.SteamId.Value;
        using var state = new CustodyTransitions(Scene);
        bool Recover() => TryRecoverCustodyExit(state,target);
        Check(state.TryAdvance(1,out _) && !Recover(), "exit requires pending token");
        Check(state.TryCommitDetention(account,30,1,out var timer) && !Recover()
            && state.TryCommitRelease(account,timer.Token,1), "active timer cannot recover before release");
        bool Deferred() => !Recover() && state.TryGetPendingRecovery(account,out var token) && token == timer.Token;
        var moves = 0;
        player.DuringMove = () => moves++;
        bool Unmoved() => Deferred() && moves == 0 && player.WorldPosition == default && player.Resets == 0;
        Check(CustodyMapGeneration == null && Unmoved(), "missing generation retains exact token before movement");
        CustodyMapGeneration = _ => throw new InvalidOperationException();
        Check(Unmoved(), "provider exception retains exact token before movement");
        var generation = Guid.Empty;
        CustodyMapGeneration = scene => scene == Scene ? generation : Guid.Empty;
        Check(Unmoved(), "empty generation retains exact token before movement");
        generation = Guid.NewGuid();
        var provider = CustodyMapGeneration;
        CustodyMapGeneration = scene =>
        {
            CustodyMapGeneration = provider;
            return provider(scene);
        };
        Check(Unmoved() && ReferenceEquals(CustodyMapGeneration,provider),
            "same stamp from replacement provider cannot authorize movement");
        player.IsProxy = true;
        Check(Unmoved(), "proxy retains pending token without movement");
        player.DuringMove = null;
        player.IsProxy = false;
        SpawnPlacement.Occupied.UnionWith([new(301),new(601)]);
        Check(Deferred() && player.WorldPosition == default, "unreachable exit retains pending token");
        SpawnPlacement.Occupied.Clear();
        player.Health = 0;
        Check(Deferred() && player.WorldPosition == default, "dead actor not moved");
        player.Health = 100;
        player.Follow = false;
        player.WishVelocity = player.GroundVelocity = player.Velocity = player.AngularVelocity = new(10);
        Check(Deferred() && player.WorldPosition == release && player.PhysicsBody.Position != release
            && player.Velocity != default, "transform alone cannot confirm arrival");
        player.Follow = true;
        player.DuringMove = () => additionalPlayers[target] = new Actor { Scene = Scene, Owner = target };
        Check(Deferred() && additionalPlayers[target] != player, "replacement actor during movement prevents completion");
        additionalPlayers[target] = player;
        var session = sessions[target.Id];
        player.DuringMove = () => sessions[target.Id] = new Session { Owner = target };
        Check(Deferred() && sessions[target.Id] != session, "replacement session during movement prevents completion");
        sessions[target.Id] = session;
        var marker = Scene.GetAllComponents<CustodyPointMarker>().Single(m => m.Purpose == CustodyPointPurpose.Release);
        var original = marker.GameObject;
        player.DuringMove = () => marker.GameObject = new GameObject(Scene)
            { Parent = original.Parent, WorldTransform = original.WorldTransform };
        Check(Deferred() && marker.GameObject != original && player.WorldPosition == release
            && player.PhysicsBody.Position == release,"same-pose release owner changed during move retains exact pending token");
        marker.GameObject = original;
        var map = original.Parent;
        var parent = original.Parent = new GameObject(Scene) { Parent = map };
        var instance = Scene.GetAllComponents<MapInstance>().Single();
        player.DuringMove = () => marker.Active = false;
        Check(Deferred() && !marker.Active,"disabled release component prevents confirmation");
        marker.Active = true;
        player.DuringMove = () => instance.IsLoaded = false;
        Check(Deferred() && !instance.IsLoaded,"unloaded map prevents confirmation");
        instance.IsLoaded = true;
        foreach (var node in new[] { original, parent, map })
        {
            var lifetime = node.EnabledToken;
            player.DuringMove = node.DisableAndRestore;
            Check(Deferred() && lifetime.IsCancellationRequested && node.EnabledToken != lifetime
                && player.WorldPosition == release && player.PhysicsBody.Position == release,
                "same-pose disable and restore during movement keeps exact pending token");
        }
        player.DuringMove = null;
        var resets = player.Resets;
        Check(Recover() && !state.TryGetPendingRecovery(account,out _) && player.Resets == resets + 1
            && player.WorldPosition == release && player.PhysicsBody.Position == release
            && player.WishVelocity == default && player.GroundVelocity == default && player.Velocity == default
            && player.AngularVelocity == default, "confirmed host arrival clears motion and completes exact recovery");
        Check(!Recover() && player.Resets == resets + 1, "completed exit cannot move twice");
        original.Parent = map;

        // Simulate an independent lifecycle signal even when snapshots and enable tokens are unchanged.
        bool failRead = false;
        CustodyMapGeneration = scene => failRead ? throw new InvalidOperationException() : provider(scene);
        var stable = CustodyMapGeneration;
        void Probe(string label, Action change, bool rotate = true)
        {
            Check(state.TryCommitDetention(account,30,1,out var pending)
                && state.TryCommitRelease(account,pending.Token,1),"independent pending exit for " + label);
            var ownerLifetime = original.EnabledToken;
            var mapLifetime = map.EnabledToken;
            bool invoked = false;
            player.DuringMove = () =>
            {
                invoked = true;
                if (rotate) generation = Guid.NewGuid();
                change();
            };
            var completed = Recover();
            failRead = false;
            CustodyMapGeneration = stable;
            player.DuringMove = null;
            Check(invoked && marker.Active && instance.IsLoaded && instance.GameObject == map
                && original.EnabledToken == ownerLifetime && map.EnabledToken == mapLifetime,
                "direct callback restored visible state and preserved owner lifetimes for " + label);
            Check(!completed && state.TryGetPendingRecovery(account,out var retained) && retained == pending.Token
                && Recover() && !state.TryGetPendingRecovery(account,out _),
                "interruption retains exact token until stable retry for " + label);
        }
        Probe("component-only disable/restore",() => { marker.Active = false; marker.Active = true; });
        Probe("map loaded flag round trip",() => { instance.IsLoaded = false; instance.IsLoaded = true; });
        Probe("map owner round trip",() => { instance.GameObject = new GameObject(Scene); instance.GameObject = map; });
        Probe("same stamp from replacement provider during movement",() => CustodyMapGeneration = provider,false);
        Probe("provider exception during arrival",() => failRead = true,false);
        Probe("provider teardown during movement",CloseCustody,false);
        CustodyMapGeneration = null;
        additionalPlayers.Remove(target);
    }
}
