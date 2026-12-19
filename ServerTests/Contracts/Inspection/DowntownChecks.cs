using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DarkRPNext;

public static class DowntownChecks
{
    private static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException("Downtown: " + why);
    }

    private const int Doors = 127, OriginalPanes = 42, Panes = OriginalPanes + 7, Total = Doors + Panes;

    private static void Survey()
    {
        var rows = DowntownOpenings.All;
        Check(rows.Count == Total && DowntownOpenings.MapId == "thieves.rpdowntown3t", "final passable and clear counts");
        Check(DowntownFit.TryValidate(rows,out var error) && error == null,"closed batch: " + error);
        // Original authoring numbers survive gaps. Physical data comes only from door-passable, window-clear and window-extra.
        int[] excluded = [9,25,26,27,63,64,76,77,78,79,80,84,85,97,98,99,101,102,104,105,107,110,113,114,115,116,117,123,155];
        var ids = Enumerable.Range(1,156).Except(excluded).ToArray();
        int Hundredths(float value) => checked((int)MathF.Round(value*100));
        string Geometry(int start,int count,bool pane)
        {
            var measured = string.Join("|", rows.Skip(start).Take(count).Select((row,index) =>
            {
                var id = pane ? 7+(start-Doors)+index : ids[index];
                var prefix = pane ? "downtown.window" : "downtown.door";
                Check(row.Id == prefix+id.ToString("000",System.Globalization.CultureInfo.InvariantCulture) &&
                    row.Kind == (pane ? DowntownOpeningKind.Window : DowntownOpeningKind.Door) &&
                    row.Hinge == (pane ? DowntownHinge.None : DowntownHinge.Left) &&
                    row.Size.x == (pane ? 1 : 2), "stable identity and full thickness " + row.Id);
                var yaw = row.Rotation == Rotation.FromYaw(0) ? 0 : row.Rotation == Rotation.FromYaw(90) ? 9000 : -1;
                var p = row.Center;
                return FormattableString.Invariant($"{Hundredths(p.x)},{Hundredths(p.y)},{Hundredths(p.z)},{yaw},{Hundredths(row.Size.y+(pane ? 1 : 3))},{Hundredths(row.Size.z+1)}");
            }));
            return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(measured)));
        }
        Check(Geometry(0,Doors,false) == "73C70758F53789C8630408C0E0E55BBB911EFDAAF8F81EA9BC56DA87269C8E3D",
            "ordered passable door poses and frame dimensions");
        Check(Geometry(Doors,OriginalPanes,true) == "A8F80D70A0CBCF7E4E2EFF2B437D902C85766A786949A55A034736B15825DBAA",
            "ordered clear pane poses and frame dimensions");
        Check(Geometry(Doors+OriginalPanes,Panes-OriginalPanes,true) == "164963D90D50CA9A67533985F7D30955858D86CF79BDEE3C79A3CDDE1AB479A0",
            "window-extra 049 through 055 preserve the measured order, centers, yaw and inset");
        var extra = rows.Single(row => row.Id == "downtown.window054");
        var adjacent = rows.Single(row => row.Id == "downtown.window046");
        var edge = extra with { Center = extra.Center + new Vector3(5,0,0) };
        Check(DowntownFit.TryValidate([adjacent,edge],out _) &&
            !DowntownFit.TryValidate([adjacent,edge with { Center = edge.Center + new Vector3(.25f,0,0) }],out error)
            && error.Contains(adjacent.Id) && error.Contains(extra.Id), "yaw-90 pane separates at the width edge on world X");
        Check(!DowntownFit.TryValidate([extra with { Size = new(1,-1,63) }],out _) &&
            !DowntownFit.TryValidate([extra with { Hinge = DowntownHinge.Right }],out _),
            "reject negative pane width and hinged glass");
        var a = rows[0];
        var b = rows[1];
        foreach (var invalid in new[] { b with { Id = a.Id }, b with { Center = a.Center },
            b with { Id = "Not valid" }, b with { Rotation = default }, b with { Size = default },
            b with { Center = new(float.NaN,0,0) }, b with { Hinge = DowntownHinge.None },
            b with { Kind = DowntownOpeningKind.Window } })
        {
            Check(!DowntownOpenings.TryValidate([a,invalid],out error) && !string.IsNullOrEmpty(error) &&
                !DowntownFit.TryValidate([a,invalid],out _), "reject malformed second row " + invalid.Id);
        }
        var neighbor = a with { Id = b.Id, Center = a.Center + new Vector3(0,a.Size.y,0) };
        Check(DowntownFit.TryValidate([a,neighbor],out _),"touching edges do not overlap");
        var overlap = neighbor with { Center = neighbor.Center + new Vector3(0,-0.1f,0) };
        Check(DowntownOpenings.TryValidate([a,overlap],out _) && !DowntownFit.TryValidate([a,overlap],out error)
            && error.Contains(a.Id) && error.Contains(b.Id), "distinct centers with overlapping parallel leaves");
        var pane = b with { Kind = DowntownOpeningKind.Window, Hinge = DowntownHinge.None };
        Check(DowntownOpenings.TryValidate([pane],out _),"window schema requires no hinge");
    }

    private static GameObject RenderReplica(GameObject host)
    {
        var replica = new GameObject(host.Scene) { Active = true, WorldTransform = host.WorldTransform };
        var display = replica.AddComponent<DarkRPNext.TrimClient.DowntownDoorPresentation>();
        display.Start();
        Check(replica.Children.Count == 0, "unreplicated dimensions cannot render a placeholder");
        var size = host.GetComponent<DowntownDoorPresentation>(true).LeafSize;
        // Only the synced value crosses the fixture boundary. The real client creates the mesh.
        typeof(DarkRPNext.TrimClient.DowntownDoorPresentation).GetProperty("LeafSize",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(display,size);
        display.Update();
        display.Update();
        var trim = replica.Children.Single();
        Check(trim.Active && trim.SpawnCalls == 0 && trim.Flags.HasFlag(GameObjectFlags.NotNetworked | GameObjectFlags.NotSaved)
            && trim.LocalTransform == Transform.Zero && trim.Children.Count == 0 &&
            trim.Components.GetAll().Single() is ModelRenderer && replica.Components.GetAll().Single() == display,
            "one local renderer, no extra collider, press or network spawn");
        var model = trim.GetComponent<ModelRenderer>(true).Model;
        var mesh = model.Surface;
        Check(mesh.Indices.Length > 0 && mesh.Indices.Length % 3 == 0 &&
            mesh.Indices.All(i => i >= 0 && i < mesh.Vertices.Length), "indexed trim geometry is complete");
        bool Enclosed(BBox box, Vector3 point) => MathF.Abs(point.x-box.Center.x) <= box.Size.x/2+.001f &&
            MathF.Abs(point.y-box.Center.y) <= box.Size.y/2+.001f && MathF.Abs(point.z-box.Center.z) <= box.Size.z/2+.001f;
        foreach (var side in new[] { -1,1 })
        {
            Check(mesh.Vertices.Any(v => side*v.Position.x > size.x/2+.5f && v.Position.y < 0) &&
                mesh.Vertices.Any(v => side*v.Position.x > size.x/2 && v.Position.y > 0),
                "raised panels and latch opposite the hinge on face " + side);
        }
        Check(mesh.Vertices.All(v => Enclosed(mesh.Bounds,v.Position) && Enclosed(model.View,v.Position)),
            "mesh and view bounds include both handles");
        return replica;
    }

    private static bool OperableLeaf(GameObject root,int slot)
    {
        var row = DowntownOpenings.All[slot];
        var box = root.GetComponent<BoxCollider>(true);
        var presentation = root.GetComponent<DowntownDoorPresentation>(true);
        if (presentation == null || presentation.LeafSize != row.Size) return false;
        presentation.Start();
        presentation.Update();
        return root.WorldTransform.Position == row.Center && root.WorldTransform.Rotation == row.Rotation &&
            box is { Active:true, Static:true } && box.Center == Vector3.Zero && box.Scale == row.Size &&
            root.GetComponent<DowntownDoor>(true) is { Active:true, Revision:1 } &&
            root.Components.GetAll().OfType<Component.IPressable>().Count() == 1 &&
            root.Children.Count == 0 && root.GetComponent<ModelRenderer>(true) == null;
    }

            public static void MountedModels()
    {
        var scene = Game.ActiveScene = new Scene();
        foreach(var steel in new[]{false,true})
        foreach(var right in new[]{false,true}) foreach(var width in new[]{45f,47.5f})
        {
            var obj=new GameObject(scene){Active=true};
            var display=obj.AddComponent<DarkRPNext.TrimClient.DowntownDoorPresentation>();
            var size=new Vector3(2,width,width==45f?107:107.5f);
            void Set(string key,object value) => display.GetType().GetProperty(key,
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(display,value);
            Set("LeafSize",size);
            Set("Steel",steel);
            FileSystem.Mounted.Leaf=steel?"metal_door_01a":"wooden_door_01d";
            display.Start();
            Set("RightHinged",right);
            display.Update();
            var child=obj.Children.Single();
            var model=child.GetComponent<ModelRenderer>(true).Model;
            var transform=child.LocalTransform;
            Check(model==Model.Leaf,"mounted model selection");
            Check(transform.PointToWorld(model.Bounds.Center*transform.Scale).Distance(Vector3.Zero)<.001f,"scaled origin alignment");
            Check((model.Bounds.Size*transform.Scale).Distance(size)<.001f,"real geometry fit");
            Check(transform.Rotation.Apply(new Vector3(0,1,0)).y*(right?-1:1)>.999f,"hinge orientation");
        }
        FileSystem.Mounted.Leaf="metal_door_04b";
        Check(DarkRPNext.TrimClient.DowntownDoorModels.Find(true)==null,"missing metal texture rejected");
        FileSystem.Mounted.Leaf=null;
        Console.WriteLine("Mounted asset doubles passed both sizes, mirrored hinge, centre alignment and missing metal texture.");
    }

    public static void TrySurvey()
    {
        var scene = Game.ActiveScene = new Scene { TestGround = true };
        var map = new MapInstance(scene);
        scene.Maps.Add(map);
        Networking.IsHost = Application.IsDedicatedServer = true;
        Game.IsOnMenu = false;
        Log.Messages.Clear();
        using var overlay = scene.Overlay = new DowntownOverlay(scene);
        var rows = DowntownOpenings.Surveyed;
        Check(rows.Count==252 && DowntownFit.TryValidate(rows, out _),"all surveyed openings fit when closed");
        Check(DowntownFit.TryIndexPairs(rows,out var pairs) && pairs.Count==26,"double frame registration");
        scene.Update();
        var caller = Rpc.Caller = Connection.Current = new Connection();
        var manager = GameManager.Current = new GameManager { Scene = scene };
        manager.sessions[caller.Id] = new object();
        manager.Pawn = new Player { GameObject = new GameObject(scene) { Active = true }, Owner = caller };
        var input = new Component.IPressable.Event(manager.Pawn.Controller);
        int tested=0, metal=0, right=0, doubles=0;
        scene.Contact = new Vector3(80,0,0);
        foreach(var row in rows.Where(r => r.Kind == DowntownOpeningKind.Door))
        {
            var root=scene.Created.SingleOrDefault(obj=>obj.Name=="Downtown door "+row.Id);
            if(root==null) { Console.WriteLine("Excluded by swing envelope "+row.Id); continue; }
            var host=root.GetComponent<DowntownDoorPresentation>(true);
            Check(host.Steel==(row.Style==DowntownDoorStyle.Metal) && host.RightHinged==(row.Hinge==DowntownHinge.Right),"type and hinge "+row.Id);
            var copy=new GameObject(scene){Active=true};
            var display=copy.AddComponent<DarkRPNext.TrimClient.DowntownDoorPresentation>();
            foreach(var key in new[]{"LeafSize","Steel","RightHinged"}){
                const System.Reflection.BindingFlags flag=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                display.GetType().GetProperty(key,flag).SetValue(display,host.GetType().GetProperty(key,flag).GetValue(host));
            }
            display.Start();
            var visual=copy.Children.Single();
            var mesh=visual.GetComponent<ModelRenderer>(true).Model.Surface;
            Check(mesh.Vertices.Select(v=>v.Color).Distinct().Count()>=4,"separate material tones "+row.Id);
            Check(mesh.Vertices.All(v=>Math.Abs(v.Position.x)<=mesh.Bounds.Size.x/2+.001f && Math.Abs(v.Position.y)<=row.Size.y/2+.001f && Math.Abs(v.Position.z)<=row.Size.z/2+.001f),"hardware bounds "+row.Id);
            scene.Target=root;
            var door=root.GetComponent<DowntownDoor>(true);
            var press=(Component.IPressable)door;
            var pin=new Transform(row.Center,row.Rotation).PointToWorld(new Vector3(0,host.RightHinged?-row.PivotOffset:row.PivotOffset,0));
            Check(press.Press(input) && door.Revision==2,"open "+row.Id);
            TimeSince.Now+=1;
            door.Tick();
            Check(root.WorldTransform.Position.Distance(row.Center)>20 && Math.Abs(root.WorldTransform.Position.Distance(pin)-row.PivotOffset)<.001f,"hinge "+row.Id);
            Check(press.Press(input) && door.Revision==3,"close "+row.Id);
            TimeSince.Now+=1;
            door.Tick();
            Check(root.WorldTransform.Position.Distance(row.Center)<.001f,"closed position "+row.Id);
            tested++;
            if(host.Steel)metal++;
            if(host.RightHinged)right++;
        }
        foreach(var i in pairs.Keys){
            bool Has(int n)=>scene.Created.Any(o=>o.Name=="Downtown door "+rows[n].Id);
            Check(Has(i)==Has(i+1),"orphan pair");
            if(Has(i))doubles++;
        }
        Console.WriteLine($"Simulated unobstructed floor: {tested} open/close, {doubles} pairs, {metal} steel, {right} right-hand");
        Check(tested==203 && doubles==26 && right==36 && metal==59,"new openings exercised");
        map.OnMapUnloaded();
        Check(scene.Created.All(o=>o.IsDestroyed),"all roots retired");
    }

    public static void Run()
    {
        Survey();
        var scene = Game.ActiveScene = new Scene();
        var map = new MapInstance(scene);
        scene.Maps.Add(map);
        Application.IsDedicatedServer = false;
        using (var local = new DowntownOverlay(scene))
            Check(scene.Update == null, "no listener on a local host");
        Application.IsDedicatedServer = true;
        using var overlay = scene.Overlay = new DowntownOverlay(scene);
        void Update() => scene.Update();
        Networking.IsHost = false;
        Update();
        Networking.IsHost = true;
        Game.ActiveScene = new Scene();
        Update();
        Game.ActiveScene = scene;
        map.MapName = "Thieves.rpdowntown3t";
        Update();
        map.MapName = DowntownOpenings.MapId;
        map.IsLoaded = false;
        Update();
        map.IsLoaded = true;
        scene.Maps.Add(new MapInstance(scene));
        Update();
        scene.Maps.RemoveAt(1);
        Check(scene.Created.Count == 0 && map.OnMapUnloaded == null,"nonhost, wrong scene, wrong name, loading and ambiguous maps stay empty");
        var first = DowntownOpenings.All[0];
        Check(!DowntownDoors.TryCreate(scene,first with { Center = default },out _) &&
            !DowntownWindows.TryCreate(scene,first with { Kind = DowntownOpeningKind.Window, Hinge = DowntownHinge.None },out _)
            && scene.Created.Count == 0, "no unauthored door or inferred window");

        scene.ObstructedIndex = 0;
        scene.FirstArcOnly = 1;
        Update();
        Update();
        var batch = scene.Created.ToArray();
        Check(batch.Length == Total && batch.All(root => root.Active && !root.IsDestroyed && root.SpawnCalls == 1) &&
            !batch[0].Components.GetAll().Any() && batch[0].Children.Count == 0 &&
            Enumerable.Range(1,Doors-1).All(index => OperableLeaf(batch[index],index))
            && Log.Messages.Count==2 && Log.Messages[0].StartsWith("Downtown survey excluded 76 leaves") && Log.Messages[1] == "Downtown openings installed. Doors 126, windows 49, blocked 1.","one blocked slot stays inert and ordered without duplicate installation");
        for (var index = Doors; index < Total; index++)
        {
            var pane = batch[index];
            var opening = DowntownOpenings.All[index];
            var visual = pane.GetComponent<ModelRenderer>(true);
            var solid = pane.GetComponent<BoxCollider>(true);
            Check(pane.WorldPosition == opening.Center && pane.WorldRotation == opening.Rotation &&
                visual is { Active:true } && visual.Model == Model.Cube && visual.MaterialOverride == Material.Glass &&
                !visual.MaterialOverride.IsError && solid is { Active:true } && solid.Center == Vector3.Zero &&
                (pane.WorldScale * solid.Scale).Distance(opening.Size) < .001f &&
                (pane.WorldScale * visual.Model.Bounds.Size).Distance(opening.Size) < .001f &&
                !pane.Components.GetAll().OfType<Component.IPressable>().Any(), "one matching solid glass pane " + opening.Id);
            Check(DowntownWindows.TryCreate(scene,opening,out var reused) && reused == pane && scene.Created.Count == Total,
                "stable pane reuse " + opening.Id);
        }
        Check(scene.Sweeps.Count == 2+19+(Doors-2)*18 && scene.Sweeps.All(sample =>
            sample.Box.Center == Vector3.Zero && sample.Box.Size == DowntownOpenings.All[sample.Slot].Size),
            "both blocked directions, fallback and 18-step clear sweeps use exact leaf dimensions");
        var unload = map.OnMapUnloaded;
        var manager = GameManager.Current = new GameManager { Scene = scene };
        var caller = Rpc.Caller = Connection.Current = new Connection();
        manager.sessions[caller.Id] = new object();
        var pawn = manager.Pawn = new Player { GameObject = new GameObject(scene) { Active = true }, Owner = caller };
        var root = scene.Target = batch[1];
        var door = root.GetComponent<DowntownDoor>(true);
        var pressable = (Component.IPressable)door;
        var input = new Component.IPressable.Event(pawn.Controller);
        scene.Contact = new Vector3(110,0,0);
        bool Use(int revision) => DowntownDoorUse.TryUse(caller,door,revision,door.Revision);
        Check(!Use(2) && !Use(0), "wrong revision rejected");
        caller.IsActive = false;
        Check(!Use(1),"inactive sender");
        caller.IsActive = true;
        pawn.Health = 0;
        Check(!Use(1),"dead pawn");
        pawn.Health = 100;
        scene.Target = batch[2];
        Check(!Use(1),"different first hit");
        scene.Target = root;
        scene.Solid = true;
        Check(!Use(1),"solid start");
        scene.Solid = false;
        scene.Contact = new Vector3(110.1f,0,0);
        Check(!Use(1),"over reach");
        scene.Contact = new Vector3(110,0,0);
        scene.DuringAim = () => manager.sessions[caller.Id] = new object();
        Check(!Use(1) && scene.DuringAim == null,"admission replaced during trace");
        var start = root.WorldTransform;
        var replica = RenderReplica(root);
        var doorVisual = replica.Children.Single();
        var row = DowntownOpenings.All[1];
        scene.Target = doorVisual;
        Check(!Use(1), "visual child cannot substitute for the current collider root");
        scene.Target = root;
        Check(pressable.CanPress(input) && pressable.Press(input) && door.Revision == 2 && !pressable.CanPress(input)
            && !pressable.Press(input) && !DowntownDoorUse.TryUse(caller,door,1,1),"exact reach, one transition per revision");
        TimeSince.Now = 1;
        door.Tick();
        Check(pressable.CanPress(input) && root.WorldTransform.Position.Distance(row.Center + new Vector3(-22.5f,22.5f,0)) < .001f && pressable.GetTooltip(input)?.Title == "Close",
            "opening completes once");
        replica.WorldTransform = root.WorldTransform;
        replica.GetComponent<DarkRPNext.TrimClient.DowntownDoorPresentation>(true).Update();
        Check(replica.Children.Single() == doorVisual && doorVisual.LocalTransform == Transform.Zero &&
            root.GetComponent<BoxCollider>(true).Scale == row.Size, "visuals follow one moving root without resizing the collider");
        Check(pressable.Press(input) && door.Revision == 3,"fresh explicit close");
        TimeSince.Now = 2;
        door.Tick();
        Check(root.WorldTransform.Position.Distance(start.Position) < .001f && pressable.GetTooltip(input)?.Title == "Open",
            "close returns to authored position");

        replica.WorldTransform = root.WorldTransform;
        replica.GetComponent<DarkRPNext.TrimClient.DowntownDoorPresentation>(true).Update();
        Check(replica.Children.Single() == doorVisual && doorVisual.LocalTransform == Transform.Zero, "close keeps the same local visual");
        replica.Destroy();
        Check(doorVisual.IsDestroyed && root.Active, "retiring the replica leaves the authoritative door intact");
        var next = new MapInstance(scene);
        scene.DuringAim = () => scene.Maps[0] = next;
        Check(!Use(3) && scene.DuringAim == null,"map replacement during aim rejects stale root");
        Update();
        unload();
        Check(map.OnMapUnloaded == null && batch.All(r => r.IsDestroyed) && scene.Created.Count == 2*Total &&
            scene.Created.Skip(Total).All(r => r.Active) && !Use(3),"old unload and retired press cannot touch new generation");
        var replacement = scene.Target = scene.Created[Total+1];
        var fresh = replacement.GetComponent<DowntownDoor>(true);
        var nextPress = (Component.IPressable)fresh;
        Check(nextPress.Press(input) && fresh.Revision == 2,"fresh identity at the same slot starts at revision one");
        TimeSince.Now = 3;
        fresh.Tick();
        Check(replacement.WorldTransform.Position.Distance(row.Center + new Vector3(22.5f,22.5f,0)) < .001f,
            "unblocked first arc opens about the same pivot in the other direction");
        scene.DuringAim = () => { next.IsLoaded = false; next.OnMapUnloaded(); };
        Check(!DowntownDoorUse.TryUse(caller,fresh,2,fresh.Revision) && next.OnMapUnloaded == null &&
            scene.Created.All(r => r.IsDestroyed),"unload during trace retires every root");
        next.IsLoaded = true;
        scene.OnSpawn = () =>
        {
            scene.OnSpawn = null;
            next.IsLoaded = false;
            next.OnMapUnloaded();
        };
        Update();
        Check(scene.Created.Count == 2*Total+1 && scene.Created.All(r => r.IsDestroyed) && next.OnMapUnloaded == null,
            "unload during network spawn also removes the factory result");
        scene.FailAt = scene.Created.Count + 3;
        next.IsLoaded = true;
        Update();
        Update();
        Check(scene.Created.Count == scene.FailAt && scene.Created.All(r => r.IsDestroyed),
            "partial factory failure rolls back and does not retry each frame");
        overlay.Dispose();
        Update();
        Check(next.OnMapUnloaded == null && scene.Created.Count == scene.FailAt, "dispose detaches even the rejected batch");
        foreach (var failure in new[] { "absent", "error", "spawn", "lost renderer" })
            MissingPane(failure);
    }

    private static void MissingPane(string failure)
    {
        var scene = Game.ActiveScene = new Scene();
        var map = new MapInstance(scene);
        scene.Maps.Add(map);
        using var overlay = scene.Overlay = new DowntownOverlay(scene);
        var blocked = failure == "absent" ? 1 : 0;
        if (blocked == 1) scene.ObstructedIndex = 0;
        Material.Present = failure != "absent";
        Material.Glass.IsError = failure == "error";
        if (failure == "spawn") scene.FailAt = Doors+1;
        if (failure == "lost renderer")
            scene.OnSpawn = () =>
            {
                if (scene.Created.Count == Total)
                    scene.Created[Doors].GetComponent<ModelRenderer>(true).MaterialOverride = null;
            };
        var skipped = failure is "absent" or "error" ? Panes : 1;
        var offset = Log.Messages.Count;
        scene.Update();
        scene.Update();
        var active = scene.Created.Where(r => r.Active && !r.IsDestroyed).ToArray();
        Check(active.Length == Total-skipped && active.Take(Doors).Skip(blocked).All(r => r.GetComponent<DowntownDoor>(true) != null) &&
            (blocked == 0 || !active[0].Components.GetAll().Any())
            && active.Skip(Doors).All(r => r.GetComponent<ModelRenderer>(true)?.MaterialOverride == Material.Glass &&
                r.GetComponent<BoxCollider>(true)?.Active == true), "no invisible collision or lost doors: " + failure);
        Check(skipped == Panes ? scene.Created.Count == Doors :
            scene.Created.Count == Total && scene.Created[Doors].IsDestroyed && scene.Created[Doors+1].Active,
            "failed pane cannot displace later panes: " + failure);
        Check(Log.Messages[offset].StartsWith("Downtown survey excluded 76 leaves") && Log.Messages.Skip(offset+1).SequenceEqual(new[] {
            $"Downtown glass unavailable. Skipped {skipped} window(s).",
            $"Downtown openings installed. Doors {Doors-blocked}, windows {Panes-skipped}, blocked {blocked}."
        }), "one aggregate warning and one stable summary: " + failure);
        var caller = Rpc.Caller = Connection.Current = new Connection();
        var manager = GameManager.Current = new GameManager { Scene = scene };
        manager.sessions[caller.Id] = new object();
        manager.Pawn = new Player { Owner = caller, GameObject = new GameObject(scene) { Active = true } };
        scene.Target = active[Doors-1];
        scene.Contact = new Vector3(80,0,0);
        var last = scene.Target.GetComponent<DowntownDoor>(true);
        Check(((Component.IPressable)last).Press(new(manager.Pawn.Controller)) && last.Revision == 2,
            "final door remains usable despite " + failure);
        map.IsLoaded = false;
        map.OnMapUnloaded();
        Check(scene.Created.All(r => r.IsDestroyed) && map.OnMapUnloaded == null,"skip-safe unload: " + failure);
        Material.Present = true;
        Material.Glass.IsError = false;
    }
}


