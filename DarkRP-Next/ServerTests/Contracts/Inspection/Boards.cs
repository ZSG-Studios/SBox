using System.Text.Json;

public sealed partial class GameManager
{
    public static void CheckBoards(string json)
    {
        Current = new GameManager();
        Game.ActiveScene = Current.Scene;
        Current.ExerciseBoards(JsonSerializer.Deserialize<NoticeboardResource>(json));
    }

    private void ExerciseBoards(NoticeboardResource board)
    {
        const string hint = "Aim directly at a nearby map noticeboard.";
        var content = board.Heading + "\n" + board.Message;
        ResourceLibrary.Boards = [board];
        var rules = new NoticeAdmissionRules(Scene);
        Connection.All.Clear();
        var observer = new Connection { SteamId = 999 };
        Connection.All.AddRange([owner, observer]);
        Check(OpenProfile(owner) && OpenProfile(observer), "board reader and observer ready");
        var root = new GameObject(Scene);
        var map = new MapInstance { GameObject = root, MapName = "drn.old-town" };
        var wall = new GameObject(Scene) { Parent = root };
        var sign = new GameObject(Scene) { Parent = wall };
        var front = new GameObject(Scene) { Parent = sign };
        var outside = new GameObject(Scene);
        var copy = new GameObject(Scene) { Parent = outside };
        var marker = new NoticeboardMarker { GameObject = wall, Target = sign, BoardId = board.BoardId };
        Scene.Components.AddRange([map, marker]);

        string Read(GameObject target, float distance = 110, double elapsed = 0.25)
        {
            Time.NowDouble += elapsed;
            Rpc.Caller = owner;
            Scene.Trace.GameObject = target;
            Scene.Trace.HitPosition = new(actor.Position.X + distance);
            return CaptureRead(owner, ReadNoticeboard);
        }
        actor.Position = new(20);
        Check(sign.IsAncestor(root) && !root.IsAncestor(sign) && Read(sign) == content && Scene.Trace.End == new Vector3(130),
            "nested launch-map sign at eye trace limit");
        Check(Read(sign, elapsed: 0) == null && Read(sign, 110.01f) == hint, "throttle and beyond 110");
        Scene.Trace.Hit = false;
        Check(Read(sign) == hint, "no hit despite retained object");
        Scene.Trace.Hit = true;
        Scene.Trace.StartedSolid = true;
        Check(Read(sign) == hint, "obstructed eye trace");
        Scene.Trace.StartedSolid = false;
        Check(Read(front) == hint && Read(wall) == hint && Read(root) == hint, "no parent, child or root fallback");
        marker.Target = null;
        Check(Read(wall) == hint, "unset target never defaults to marker owner");
        marker.Target = copy;
        Check(Read(copy) == hint, "map marker cannot bind an outside target");
        marker.Target = sign;
        marker.GameObject = outside;
        Check(Read(sign) == hint, "outside marker cannot bind a map target");
        marker.GameObject = root;
        Check(Read(sign) == hint, "launch root cannot host trusted marker");
        marker.GameObject = wall;
        var extra = new NoticeboardMarker { GameObject = outside, Target = sign, BoardId = board.BoardId };
        Scene.Components.Add(extra);
        Check(Read(sign) == content, "outside copy cannot shadow valid target");
        extra.GameObject = wall;
        Check(Read(sign) == hint, "duplicate trusted target rejected");
        extra.BoardId = "";
        Check(Read(sign) == hint, "broken second binding still ambiguous");
        extra.Active = false;
        Check(Read(sign) == content, "inactive duplicate ignored");
        Scene.Components.Remove(extra);
        sign.Active = false;
        Check(Read(sign) == hint, "inactive sign");
        sign.Active = true;
        marker.Valid = false;
        Check(Read(sign) == hint, "destroyed marker");
        marker.Valid = true;
        Scene.Components.Remove(marker);
        Check(Read(sign) == hint, "removed marker leaves no cached notice");
        Scene.Components.Add(marker);
        ResourceLibrary.Boards = [board, board];
        Check(Read(sign) == hint, "duplicate mounted definitions");
        ResourceLibrary.Boards = [];
        Check(Read(sign) == hint, "unmounted board leaves no cached text");
        ResourceLibrary.Boards = [board];
        map.IsLoaded = false;
        Check(Read(sign) == hint, "unloaded launch map");
        map.IsLoaded = true;
        var otherMap = new MapInstance { GameObject = outside };
        Scene.Components.Add(otherMap);
        Check(Read(sign) == hint, "multiple launch maps denied");
        otherMap.UseMapFromLaunch = false;
        Check(Read(sign) == content, "additive map does not override launch map");
        sign.Parent = outside;
        Check(Read(sign) == hint, "sign moved outside launch hierarchy");
        sign.Parent = wall;
        var host = new Connection { IsHost = true };
        const string settings = "darkrp/settings.json";
        var saved = FileSystem.Data[settings];
        FileSystem.Data[settings] = """{"Modules":{"Communication":false}}""";
        RpConfig.ReloadCommand(host);
        Check(Read(sign) == null, "communication pause blocks map notices");
        FileSystem.Data[settings] = saved;
        RpConfig.ReloadCommand(host);
        Check(Read(sign) == content, "restored communication reads the current sign");
        const string denied = "Notice unavailable.";
        IDisposable Register(Predicate<NoticeAdmission> rule)
        {
            if (!Rp.Server.TryRegisterNoticeRule(Scene,"qa.reader",0,rule,out var token))
                throw new Exception("notice rule registration");
            return token;
        }
        NoticeAdmission seen = default;
        int calls = 0;
        using (Register(context => { calls++; seen = context; return true; }))
        {
            Check(Read(outside) == hint && calls == 0, "unbound targets never evaluated");
            Check(Read(sign) == denied && calls == 1 && seen == new NoticeAdmission(owner.SteamId.Value,board.BoardId),
                "veto uses exact host reader and board");
        }
        Check(Read(sign) == content, "rule disposal restores normal read");
        using (Register(_ => throw new InvalidOperationException("fixture veto fault")))
            Check(Read(sign) == denied, "fault fails closed without exposing rule details");
        using (Register(_ => { NoticeAdmissionRules.CanRead(Scene,owner,board.BoardId); return false; }))
            Check(Read(sign) == denied, "nested evaluation closes outer read");
        using (Register(_ => { marker.Target = front; Scene.Trace.GameObject = front; return false; }))
            Check(Read(sign) == denied, "same definition different exact target rejected");
        marker.Target = sign;
        var message = board.Message;
        using (Register(_ => { board.Message = "Updated message"; return false; }))
            Check(Read(sign) == denied, "changed text under same ID rejected");
        board.Message = message;
        using (Register(_ => { ResourceLibrary.Boards = []; return false; }))
            Check(Read(sign) == denied, "unmount during callback rejected");
        ResourceLibrary.Boards = [board];
        using (Register(_ => { Scene.Trace.Hit = false; return false; }))
            Check(Read(sign) == denied, "callback losing line of sight rejected");
        Scene.Trace.Hit = true;
        using (Register(_ => { actor.Health = 0; return false; }))
            Check(Read(sign) == denied, "reader death during callback rejected");
        actor.Health = 100;
        using (Register(_ => { Connection.All.Remove(owner); return false; }))
            Check(Read(sign) == null, "departed reader gets no late notice");
        Connection.All.Add(owner);
        using (Register(_ => { sessions[owner.Id] = new Session { Owner = owner }; return false; }))
            Check(Read(sign) == null, "replacement profile cannot inherit read");
        Rpc.OnNextRecipient = viewer =>
        {
            Check(ReferenceEquals(viewer,owner),"noticeboard reader selects the player aiming at the sign");
            actor.Health = 0;
        };
        try
        {
            Check(Read(sign) == null && actor.Health == 0 && Rpc.OnNextRecipient == null,
                "loss of the live pawn during private delivery suppresses board content and fallback");
        }
        finally { Rpc.OnNextRecipient = null; actor.Health = 100; }
        Check(Read(sign) == content, "next valid read succeeds after interrupted checks");
        using (Register(_ => { rules.Dispose(); return false; }))
            Check(Read(sign) == denied, "scene rule disposal during evaluation closes read");
        Check(Read(sign) == denied && !Rp.Server.TryRegisterNoticeRule(Scene,"qa.reader",0,_ => false,out _),
            "disposed registry cannot implicitly allow or register");
        actor.Health = 0;
        Check(Read(sign) == null, "dead reader ignored");
        actor.Health = 100;
        Connection.All.Remove(owner);
        Check(Read(sign) == null, "departed reader ignored");
    }
}
