global using System;
global using System.Collections.Generic;
global using System.Linq;
global using DarkRPNext;
global using DarkRPNext.Api;

// Engine boundaries only. Motion and ground trace use a single horizontal axis.
public sealed partial class Scene
{
    public GameManager Manager;
    public bool IsValid() => true;
    internal Ground Trace = new();
}
static class Application { internal static bool IsDedicatedServer = true; }
static partial class Networking { internal static bool IsHost = true; }
static class Time { internal static double NowDouble; }
static class Log
{
    internal static readonly List<string> Lines = new();
    internal static void Error(string message) => Lines.Add(message);
    internal static void Error(Exception error) => Lines.Add(error.Message);
    internal static void Info(string message) => Lines.Add(message);
    internal static void Warning(string message) => Lines.Add(message);
}
public sealed partial class Connection
{
    internal static readonly List<Connection> All = new();
    internal bool IsHost { get; init; }
    internal bool IsActive { get; set; } = true;
    internal bool CanSpawnObjects { get; set; }
    internal static Connection Find(Guid id) => All.FirstOrDefault(c => c.Id == id);
    internal Guid Id = Guid.NewGuid();
    internal long? SteamId = 101;
    internal string DisplayName { get; set; }
    internal void Kick(string message) => All.Remove(this);
}
internal enum NetFlags { HostOnly }
static class Rpc
{
    internal sealed class BroadcastAttribute : Attribute
    {
        public BroadcastAttribute(NetFlags flags) { }
    }
    internal static Connection Caller { get; set; }
    internal static Connection Recipient { get; private set; }
    internal sealed class HostAttribute : Attribute { }
    private sealed class Scope(Connection previous) : IDisposable
    {
        public void Dispose() => Recipient = previous;
    }
    internal static Action<Connection> OnNextRecipient { get; set; }
    internal static IDisposable FilterInclude(Connection owner)
    {
        var scope = new Scope(Recipient);
        Recipient = owner;
        var hook = OnNextRecipient;
        OnNextRecipient = null;
        try { hook?.Invoke(owner); }
        catch { scope.Dispose(); throw; }
        return scope;
    }
}
public readonly partial record struct Vector3(float X, float Y = 0, float Z = 0)
{
    internal float Distance(Vector3 other) => (float)double.Hypot(double.Hypot(X - other.X, Y - other.Y), Z - other.Z);
    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vector3 operator *(Vector3 a, float n) => new(a.X * n, a.Y * n, a.Z * n);
}
enum PhysicsBodyType { Static }
sealed partial class Ground
{
    internal Vector3 End { get; private set; }
    internal object IgnoredHierarchy { get; set; }
    internal Ground Ray(Vector3 from, Vector3 to) { End = to; IgnoredHierarchy = null; return this; }
    internal Ground IgnoreGameObjectHierarchy(object root) { IgnoredHierarchy = root; return this; }
    internal Ground Run() => this;
    internal bool Hit { get; set; } = true;
    internal bool StartedSolid { get; set; }
    internal Ground Body => this;
    internal bool IsValid() => true;
    internal PhysicsBodyType BodyType => PhysicsBodyType.Static;
    internal Ground Normal => this;
    internal float z { get; set; } = 1;
    internal Vector3 HitPosition = new(400);
}
static class ActorValidity
{
    internal static bool IsValid(this Actor actor) => actor != null;
}
sealed partial class Actor
{
    internal Actor Controller { get => field ?? this; set; }
    internal Actor GameObject { get => field ?? this; init; }
    internal Actor PlayerData => this;
    internal float Health { get; set; } = 100;
    internal float MaxHealth { get; set; } = 100;
    internal Actor EyeTransform => this;
    internal Vector3 Position = default;
    internal Vector3 Forward => new(1);
    partial void OnMoved(Vector3 destination);
    internal Vector3 WorldPosition
    {
        get => Position;
        set { Position = value; OnMoved(value); }
    }
}
#if !HOST_DATA
static class RpConfig
{
    internal static RpSettings Current = RpSettings.Parse("{}");
    internal static bool EnsureLoaded() => true;
}
#endif
sealed class LocalStore : IProfileStore
{
    internal static readonly List<Profile> Writes = new();
    public Profile Load(long account) => Writes.LastOrDefault(p => p.Account == account);
    internal static bool FailSave = false;
    internal static Action<Profile> AfterSave { get; set; }
    public void Save(Profile profile)
    {
        if (FailSave) throw new InvalidOperationException("simulated save failure");
        Writes.Add(profile);
        AfterSave?.Invoke(profile);
    }
}
public sealed partial class GameManager
{
    internal readonly Scene Scene = new();
    private readonly Actor actor = new();
    private readonly Connection owner = new();
    private readonly List<string> replies = new();
    internal static GameManager Get(Scene scene) => scene.Manager;
    private readonly Dictionary<Connection,Actor> additionalPlayers = new();
    private Actor FindLivePlayer(Connection connection) => additionalPlayers.GetValueOrDefault(connection, actor);
    private bool IsCurrentPlayerData(Actor data, Connection connection) =>
        data == (connection == owner ? actor : additionalPlayers.GetValueOrDefault(connection));
    private readonly List<(Connection Filter, Guid Id)> recipients = new();
    private Guid LastReplyTicket { get; set; }
    partial void AfterReply();
    private void ReceiveRoleplay(Guid id, Guid ticket, string message)
    {
        LastReplyTicket = ticket;
        recipients.Add((Rpc.Recipient, id));
        replies.Add(message);
        AfterReply();
    }
}
