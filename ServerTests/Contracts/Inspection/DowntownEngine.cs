global using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

internal readonly record struct Transform(Vector3 Position,Rotation Rotation,Vector3 Scale)
{
    public Transform(Vector3 position,Rotation rotation) : this(position,rotation,new Vector3(1,1,1)) { }
    public static Transform Zero => new(Vector3.Zero,Rotation.Identity,new(1,1,1));
    public Vector3 PointToWorld(Vector3 point) => Position + Rotation.Apply(point);
    public Transform RotateAround(Vector3 pivot,Rotation turn) => new(pivot+turn.Apply(Position+-pivot),
        new Rotation(0,0,turn.z*Rotation.w+turn.w*Rotation.z,turn.w*Rotation.w-turn.z*Rotation.z));
}

namespace Sandbox
{
    internal readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 Zero => default;
        public bool IsFinite => float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);
        public float Distance(Vector3 b) => MathF.Sqrt((x-b.x)*(x-b.x)+(y-b.y)*(y-b.y)+(z-b.z)*(z-b.z));
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a) => new(-a.x,-a.y,-a.z);
        public static Vector3 operator *(Vector3 a, Vector3 b) => new(a.x*b.x,a.y*b.y,a.z*b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator /(Vector3 a, float b) => a*(1/b);
    }
    internal readonly record struct Rotation(float x,float y,float z,float w)
    {
        public static Rotation Identity => FromYaw(0);
        public Vector3 Up => new(0,0,1);
        public static Rotation FromYaw(float degrees) => new(0,0,MathF.Sin(degrees*MathF.PI/360),MathF.Cos(degrees*MathF.PI/360));
        public static Rotation FromAxis(Vector3 axis,float degrees) =>
            axis == new Vector3(0,0,1) ? FromYaw(degrees) : throw new NotSupportedException();
        public Vector3 Apply(Vector3 p) => new((1-2*z*z)*p.x-2*z*w*p.y,2*z*w*p.x+(1-2*z*z)*p.y,p.z);
    }
    internal readonly record struct BBox(Vector3 Center,Vector3 Size)
    {
        public static BBox FromPositionAndSize(Vector3 center,Vector3 size) => new(center,size);
    }
    internal static class Application { public static bool IsDedicatedServer { get; set; } = true; }
    internal static class Networking { public static bool IsHost { get; set; } = true; }
    internal static class Game { public static Scene ActiveScene { get; set; } public static bool IsOnMenu { get; set; } }
    internal static class Log
    {
        public static List<string> Messages { get; } = new();
        public static void Warning(string message) => Messages.Add(message);
        public static void Info(string message) => Messages.Add(message);
    }
    internal static class Validity { public static bool IsValid(this object o) => o != null && o is not GameObject { IsDestroyed:true }; }
    internal abstract class GameObjectSystem(Scene scene) : IDisposable
    {
        protected Scene Scene { get; } = scene;
        protected enum Stage { StartUpdate }
        protected void Listen(Stage stage,int priority,Action callback,string name) => Scene.Update += callback;
        public virtual void Dispose() { }
    }
    internal abstract class GameObjectSystem<T>(Scene scene) : GameObjectSystem(scene) where T:class
    {
        protected static T Get(Scene scene) => scene.Get<T>();
    }
    internal sealed class MapInstance(Scene scene)
    {
        public Scene Scene => scene;
        public bool Active = true, UseMapFromLaunch = true, IsLoaded = true;
        public string MapName = "thieves.rpdowntown3t";
        public Action OnMapUnloaded { get; set; }
    }
    internal sealed class Scene
    {
        public bool IsDestroyed { get; set; }
        public bool IsEditor { get; set; }
        public bool IsLoading { get; set; }
        public Action Update { get; set; }
        public Action OnSpawn { get; set; }
        public bool TestGround; public int FailAt { get; set; }
        public int FirstArcOnly { get; set; } = -1;
        public int ObstructedIndex { get; set; } = -1;
        public List<GameObject> Created { get; } = new();
        public List<MapInstance> Maps { get; } = new();
        public DowntownOverlay Overlay { get; set; }
        private DowntownWindows windows;
        public T Get<T>() where T:class => typeof(T) == typeof(DowntownWindows)
            ? (windows ??= new DowntownWindows(this)) as T : Overlay as T;
        public IEnumerable<T> GetAllComponents<T>() => Maps.OfType<T>();
        public GameObject CreateObject(bool enabled)
        {
            var root = new GameObject(this) { Active = enabled };
            Created.Add(root);
            return root;
        }
        public List<(int Slot,BBox Box)> Sweeps { get; } = new();
        public Trace Trace => new(this);
        public GameObject Target { get; set; }
        public Vector3 Contact { get; set; }
        public bool Solid { get; set; }
        public Action DuringAim { get; set; }
    }
    internal sealed class Trace(Scene scene)
    {
        private bool ray; private Vector3? floor;
        public Trace Box(BBox box,Vector3 start,Vector3 end)
        {
            scene.Sweeps.Add((scene.Created.Count,box));
            return this;
        }
        public Trace Rotated(Rotation rotation) => this;
        public Trace IgnoreDynamic() => this;
        public Trace WithoutTags(params string[] tags) => this;
        public Trace Ray(Vector3 start,Vector3 end) { ray = true; if(scene.TestGround && start.z-end.z==8) floor=(start+end)/2; return this; }
        public Trace IgnoreGameObjectHierarchy(GameObject obj) => this;
        public (bool Hit,bool StartedSolid,GameObject GameObject,Vector3 HitPosition) Run()
        {
            if (!ray)
            {
                var first = scene.Created.Count == scene.FirstArcOnly;
                if (first) scene.FirstArcOnly = -1;
                return (first || scene.Created.Count == scene.ObstructedIndex,false,null,default);
            }
            if(floor.HasValue) return (true,false,null,floor.Value); var result = (scene.Target != null,scene.Solid,scene.Target,scene.Contact);
            var action = scene.DuringAim;
            scene.DuringAim = null;
            action?.Invoke();
            return result;
        }
    }
    internal enum GameObjectFlags { NotSaved = 1, NotNetworked = 2 }
    internal sealed class GameObject(Scene scene)
    {
        public GameObject(GameObject parent,bool active,string name) : this(parent.Scene)
        {
            parent.Children.Add(this);
            Active = active;
            Name = name;
        }
        public Scene Scene => scene;
        public string Name { get; set; }
        public GameObjectFlags Flags { get; set; }
        public bool Active { get; set; }
        public bool IsDestroyed { get; private set; }
        public Transform WorldTransform { get; set; }
        public Transform LocalTransform { get; set; }
        public Vector3 WorldPosition { get; set; }
        public Rotation WorldRotation { get; set; }
        public Vector3 WorldScale { get; set; }
        public List<GameObject> Children { get; } = new();
        private readonly List<Component> components = new();
        public GameObject Components => this;
        public IEnumerable<Component> GetAll() => components;
        public T GetComponent<T>(bool disabled) where T:class => components.OfType<T>().SingleOrDefault();
        public T AddComponent<T>() where T:Component,new()
        {
            var component = new T { GameObject = this };
            components.Add(component);
            return component;
        }
        public int SpawnCalls { get; private set; }
        public bool NetworkSpawn(bool enabled,object owner)
        {
            Active = enabled;
            SpawnCalls++;
            scene.OnSpawn?.Invoke();
            return scene.Created.Count != scene.FailAt;
        }
        public void Destroy()
        {
            IsDestroyed = true;
            Active = false;
            foreach (var child in Children) child.Destroy();
        }
    }
    internal class Component
    {
        public interface IPressable
        {
            public record struct Event(object Source);
            public record struct Tooltip(string Title,string Icon,string Description);
            bool CanPress(Event e);
            bool Press(Event e);
            Tooltip? GetTooltip(Event e);
        }
        public GameObject GameObject { get; set; }
        public Scene Scene => GameObject.Scene;
        public bool Active => GameObject.Active;
        public bool IsProxy { get; set; }
        public Transform WorldTransform { get => GameObject.WorldTransform; set => GameObject.WorldTransform = value; }
        protected virtual void OnStart() { }
        protected virtual void OnUpdate() { }
        public void Start() => OnStart();
        public void Update() => OnUpdate();
        protected virtual void OnFixedUpdate() { }
        public void Tick() => OnFixedUpdate();
    }
    internal sealed class BoxCollider : Component
    {
        public Vector3 Center { get; set; }
        public Vector3 Scale { get; set; }
        public bool Static { get; set; }
    }
    internal readonly record struct Color(float R,float G,float B);
    internal readonly record struct Vector4(float X,float Y,float Z,float W);
    internal readonly record struct Color32(byte R,byte G,byte B); internal record struct Vertex(Vector3 Position,Vector3 Normal,Vector3 Tangent,Vector4 UV){ public Color32 Color; }
    internal sealed class Mesh(Material material)
    {
        public Material Material => material;
        public BBox Bounds { get; set; }
        public Vertex[] Vertices { get; private set; }
        public int[] Indices { get; private set; }
        public void CreateVertexBuffer(int count,List<Vertex> source) => Vertices = source.Take(count).ToArray();
        public void CreateIndexBuffer(int count,List<int> source) => Indices = source.Take(count).ToArray();
    }
    internal static class BuilderCatalog { public const string DefaultMaterial = "fixture/door"; }
    internal sealed class Model
    {
        public static Model Builder => new();
        public Mesh Surface { get; private set; }
        public BBox View { get; private set; }
        public Model AddMesh(Mesh mesh) { Surface = mesh; return this; }
        public Model WithViewBounds(BBox bounds) { View = bounds; return this; }
        public Model WithHullBounds(BBox bounds) => this;
        public Model WithName(string name) => this;
        public Model WithSurface(string name) => this;
        public Model Create() => this;
        public static Model Leaf {get;}=new(); public static Model Load(string path) => path.Contains("trim_sheets")?Leaf:Cube;
        public static Model Cube { get; } = new();
        public BBox Bounds => this==Leaf ? new(new(0,-23,54),new(2,48,108)) : new(default,new(50,50,50));
        public bool IsError => false;
    }
    internal sealed class ModelRenderer : Component
    {
        public Color Tint { get; set; }
        public Model Model { get; set; }
        public Material MaterialOverride { get; set; }
        public enum ShadowRenderType { Off }
        public ShadowRenderType RenderType { get; set; }
    }
    internal static class FileSystem { public static class Mounted { public static string Leaf {get;set;} public static bool FileExists(string path) => (Leaf!=null && path.EndsWith("/"+Leaf+".vmdl_c")) || Material.Present && path == Material.Path + "_c"; } }
    internal sealed class Material
    {
        public const string Path = "materials/glass/glass_c.vmat";
        public static bool Present { get; set; } = true;
        public static Material Glass { get; } = new();
        public static Material Load(string path) => path == "materials/dev/primary_white_vertexcolor.vmat" || path == BuilderCatalog.DefaultMaterial ? new Material() : Present && path == Path ? Glass : null;
        public bool IsError { get; set; }
    }
    internal sealed class SyncAttribute : Attribute { }
    internal static class Rpc { public sealed class HostAttribute : Attribute { } public static Connection Caller { get; set; } }
    internal readonly record struct TimeSince(float Start)
    {
        public static float Now { get; set; }
        public static implicit operator TimeSince(float seconds) => new(Now-seconds);
        public static implicit operator float(TimeSince value) => Now-value.Start;
    }
    internal sealed class Connection
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public ulong? SteamId => 1UL;
        public bool IsActive { get; set; } = true;
        public static Connection Current { get; set; }
        public static Connection Local { get; set; }
        public static Connection Find(Guid id) => Current?.Id == id ? Current : null;
    }
    internal sealed class PlayerController { public bool Active { get; set; } = true; }
    internal sealed class Player : Component
    {
        public PlayerController Controller { get; set; } = new();
        public object PlayerData { get; } = new();
        public int Health { get; set; } = 100;
        public Player Network => this;
        public Connection Owner { get; set; }
        public Vector3 WorldPosition { get; set; }
        public (Vector3 Position,Vector3 Forward) EyeTransform => (WorldPosition,new(1,0,0));
    }
}

public sealed partial class GameManager
{
    internal static GameManager Current { get; set; }
    internal Scene Scene { get; set; }
    internal Player Pawn { get; set; }
    internal readonly Dictionary<Guid,object> sessions = new();
    private bool ProfileReady(Connection caller) => ReferenceEquals(Current,this) && sessions.ContainsKey(caller.Id);
    private Player FindLivePlayer(Connection caller) => Pawn;
    private bool IsCurrentPlayerData(object data,Connection caller) => data == Pawn.PlayerData && caller == Pawn.Owner;
}


