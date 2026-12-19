#if !ENGINE
using DarkRPNext;

// Rope components as Sandbox leaves them (moved from the retired RopeChecks.cs).
public partial class GameObject { internal Transform LocalTransform; }
public sealed class SpringJoint : Joint { public float MinLength, MaxLength, RestLength; }
internal sealed class ConstraintCleanup : Component
{
    internal GameObject Attachment;
    internal bool DestroyOnDetach = true;
}
internal sealed class LineRenderer : Component { internal List<GameObject> Points; }
public sealed class VerletRope : Component
{
    internal GameObject Attachment;
    internal LineRenderer LinkedRenderer;
    internal float LengthOverride;
    internal int SegmentCount;
}

internal sealed class PointLight : Component { }
public partial class PointLightEntity { internal GameObject OnGameObject, OffGameObject; }

// Rope pairs as Sandbox's Balloon and Light tools leave them: a body on a spring to an anchor under the target.
// Since fd11e72 placement itself is upstream Sandbox plus DrnPlacementAudit (AuditChecks), so the pair is built
// directly here and only Protection's ownership, departure and undo rules for it are checked.
internal static class RopeToolChecks
{
    internal static SpringJoint Connect(GameObject root, GameObject anchor, bool rigid)
    {
        var joint = root.AddComponent<SpringJoint>();
        joint.Body = anchor;
        var cleanup = root.AddComponent<ConstraintCleanup>();
        cleanup.Attachment = anchor;
        cleanup.DestroyOnDetach = false;
        var line = root.AddComponent<LineRenderer>();
        line.Points = [root,anchor];
        if (!rigid)
        {
            var rope = root.AddComponent<VerletRope>();
            rope.LinkedRenderer = line;
            rope.Attachment = anchor;
        }
        return joint;
    }

    private static void Depart(Player player, Player peer, GameObject body, GameObject target, string name, Action<bool,string> check)
    {
        var scene = player.Scene;
        var host = PropProtection.Get(scene);
        Global.IConnectionEvents events = host;
        var owner = player.Owner;
        var anchor = target.Children.Single();
        var motion = body.GetComponent<Rigidbody>();
        host.TrackSpawn(target,owner);
        void Leave(Connection client)
        {
            events.OnPlayerLeft(new PlayerData { Owner = client });
            Connection.All.Remove(client);
        }
        void Join(Connection client)
        {
            Connection.All.Add(client);
            events.OnPlayerJoined(new PlayerData { Owner = client });
        }
        bool Denied(GameObject root)
        {
            var undo = new UndoEvent { Client = owner, Objects = [root] };
            ((Global.IUndoEvents)host).OnUndo(undo);
            return undo.Cancelled && !host.Can(owner,root,PropAction.Delete);
        }
        var parked = body.AddComponent<Rigidbody>();
        parked.MotionEnabled = false;
        Leave(owner);
        check(!motion.MotionEnabled,name + " intact pair freezes");
        Join(owner);
        check(motion.MotionEnabled && !parked.MotionEnabled,name + " immediate return restores prior motion only");
        check(host.SetGrant(owner,body,peer.Owner,PropAction.AxisLocks,true)
            && host.Can(peer.Owner,body,PropAction.AxisLocks)
            && host.SetGrant(owner,body,peer.Owner,PropAction.AxisLocks,false)
            && !host.Can(peer.Owner,body,PropAction.AxisLocks),name + " grant and revoke with creation disabled");
        var cleanup = body.GetComponent<ConstraintCleanup>();
        var other = new GameObject(scene,false);
        other.SetParent(scene);
        host.TrackSpawn(other,owner);
        cleanup.Attachment = other;
        check(Denied(body),name + " same-owner retarget rejected");
        cleanup.Attachment = anchor;
        other.SetParent(anchor);
        other.Tags.Add("world");
        check(Denied(body),name + " world child blocks cleanup");
        other.Tags.Remove("world");
        check(DarkRPNext.Api.Rp.Props.MarkPaid(other) && Denied(body),name + " paid child blocks cleanup");
        other.SetParent(null);
        other.Destroy();
        var child = new GameObject(scene,false);
        child.SetParent(scene);
        host.TrackSpawn(child,peer.Owner);
        child.SetParent(anchor);
        body.Components.Remove(body.GetComponent<SpringJoint>());
        check(Denied(body) && Denied(target),name + " indirect mixed undo denied after spring removal");
        Leave(owner);
        Leave(peer.Owner);
        check(motion.MotionEnabled,name + " mixed body remains unfrozen");
        RealTime.NowDouble += 11;
        host.Tick();
        peer.Owner = new Connection(peer.Owner.SteamId);
        Join(peer.Owner);
        Join(owner);
        check(!body.IsDestroyed && !anchor.IsDestroyed && !target.IsDestroyed && !child.IsDestroyed
            && body.Item.Owner == owner && anchor.Item.Owner == owner && child.Item.Owner == peer.Owner
            && child.Parent == anchor && anchor.Parent == target && Denied(body),
            name + " both departures past grace preserve foreign child and reconnect peer first");
        child.SetParent(scene);
        check(host.Can(owner,body,PropAction.Delete),name + " detachment restores owner cleanup");
        child.Destroy();
        UndoChecks.Run(owner,peer.Owner,body,anchor,name,check);
    }

    private static void Setup(GameObject root, bool balloon, Model model)
    {
        root.AddComponent<Rigidbody>();
        root.AddComponent<ModelRenderer>().Model = model;
        if (balloon)
        {
            var prop = root.AddComponent<Prop>();
            prop.Model = model;
            root.AddComponent<BalloonEntity>().Prop = prop;
            return;
        }
        var bulb = root.AddComponent<PointLightEntity>();
        bulb.OnGameObject = new(root,false,"on");
        bulb.OffGameObject = new(root,false,"off");
        bulb.OnGameObject.AddComponent<PointLight>();
        new GameObject(bulb.OnGameObject,false,"nested").AddComponent<ModelRenderer>().Model = model;
        bulb.OffGameObject.AddComponent<ModelRenderer>().Model = model;
    }

    internal static void Run(Player player, Player peer, Model model, Action<bool,string> check)
    {
        var scene = player.Scene;
        var host = PropProtection.Get(scene);
        foreach (var (name, balloon, rigid) in new[] { ("Balloon",true,false), ("Light",false,false), ("Rigid balloon",true,true) })
        {
            var target = new GameObject(scene,false);
            target.SetParent(scene);
            var anchor = new GameObject(target,false,"anchor");
            var body = new GameObject { Scene = scene };
            Setup(body,balloon,model);
            Connect(body,anchor,rigid);
            host.TrackSpawn(body,player.Owner);
            host.TrackSpawn(anchor,player.Owner);
            host.TrackRope(body,anchor); // what PlaceRope recorded for the deleted Balloon/Light partials
            check(body.Item.Owner == player.Owner && anchor.Item.Owner == player.Owner
                && body.GetComponent<SpringJoint>().Body == anchor && (body.GetComponent<VerletRope>() == null) == rigid,
                name + " pair owns both endpoints");
            RpConfig.Current.Building = false;
            Depart(player,peer,body,target,name,check);
            RpConfig.Current.Building = true;
            anchor.SetParent(null);
            anchor.Destroy();
        }
    }
}
#endif
