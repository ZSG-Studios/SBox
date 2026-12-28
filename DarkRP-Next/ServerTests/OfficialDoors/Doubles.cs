global using Sandbox;
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

internal readonly record struct Transform(Vector3 Position,Rotation Rotation,Vector3 Scale)
{
    public Transform(Vector3 position,Rotation rotation) : this(position,rotation,new Vector3(1,1,1)) { }
    public static Transform Zero => new(Vector3.Zero,Rotation.Identity,new(1,1,1));
    public Vector3 PointToLocal(Vector3 point) => Rotation.Inverse.Apply(point-Position);
    public Vector3 PointToWorld(Vector3 point) => Position + Rotation.Apply(point);
    public Transform RotateAround(Vector3 pivot,Rotation turn) => new(pivot+turn.Apply(Position-pivot),turn*Rotation,Scale);
}

namespace Sandbox
{
    internal readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 Zero => default;
        public static Vector3 One => new(1,1,1);
        public static Vector3 Up => new(0,0,1);
        public static Vector3 Left => new(0,1,0);
        public static Vector3 Down => new(0,0,-1);
        public static float Dot(Vector3 a, Vector3 b) => a.Dot(b);
        public static Vector3 Cross(Vector3 a, Vector3 b) => new(a.y*b.z-a.z*b.y, a.z*b.x-a.x*b.z, a.x*b.y-a.y*b.x);
        public static Vector3 Forward => new(1,0,0);
        public static Vector3 Backward => new(-1,0,0);
        public bool IsFinite => float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);
        public float Length => MathF.Sqrt(x*x+y*y+z*z);
        public Vector3 Normal => Length > 0 ? this / Length : Zero;
        public float Distance(Vector3 b) => (this-b).Length;
        public float Dot(Vector3 b) => x*b.x+y*b.y+z*b.z;
        public Vector3 WithX(float v) => new(v,y,z);
        public Vector3 WithY(float v) => new(x,v,z);
        public Vector3 WithZ(float v) => new(x,y,v);
        public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator -(Vector3 a) => new(-a.x,-a.y,-a.z);
        public static Vector3 operator *(Vector3 a, Vector3 b) => new(a.x*b.x,a.y*b.y,a.z*b.z);
        public static Vector3 operator *(Vector3 a, float b) => new(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator *(float b, Vector3 a) => a*b;
        public static Vector3 operator /(Vector3 a, float b) => a*(1/b);
        public static Vector3 operator /(Vector3 a, Vector3 b) => new(a.x/b.x,a.y/b.y,a.z/b.z);
    }
    internal readonly record struct Rotation(System.Numerics.Quaternion q)
    {
        public float x => q.X; public float y => q.Y; public float z => q.Z; public float w => q.W;
        public static Rotation Identity => new(System.Numerics.Quaternion.Identity);
        public Vector3 Up => Apply(Vector3.Up);
        public Vector3 Forward => Apply(Vector3.Forward);
        public Rotation Inverse => new(System.Numerics.Quaternion.Inverse(q));
        public static Rotation FromYaw(float degrees) => FromAxis(Vector3.Up, degrees);
        public static Rotation FromAxis(Vector3 axis,float degrees) =>
            new(System.Numerics.Quaternion.CreateFromAxisAngle(new(axis.x,axis.y,axis.z), degrees*MathF.PI/180));
        public static Rotation operator *(Rotation a, Rotation b) => new(a.q*b.q);
        public Vector3 Apply(Vector3 p) { var v = System.Numerics.Vector3.Transform(new(p.x,p.y,p.z), q); return new(v.X,v.Y,v.Z); }
    }
    internal readonly record struct BBox(Vector3 Center,Vector3 Size)
    {
        public Vector3 Mins => Center-Size*.5f; public Vector3 Maxs => Center+Size*.5f;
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
    internal sealed class MapInstance(Scene scene)
    {
        private GameObject self;
        public GameObject GameObject => self ??= new GameObject(scene) { Active = true };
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
        public IEnumerable<T> GetAllComponents<T>() => Maps.OfType<T>().Concat( Created.Where( o => !o.IsDestroyed ).SelectMany( o => o.Components.GetAll() ).OfType<T>() );
        public GameObject CreateObject(bool enabled)
        {
            var root = new GameObject(this) { Active = enabled };
            Created.Add(root);
            return root;
        }
        public Func<Vector3,bool> Blocked { get; set; }
        public Trace Trace => new(this);
        public GameObject Target { get; set; }
        public Vector3 Contact { get; set; }
            }
    internal sealed class Trace(Scene scene)
    {
        private bool ray, fixedOnly, aim;
        private Vector3 from, to;
        public Trace Box(BBox box,Vector3 start,Vector3 end) { from = start; return this; }
        public Trace Rotated(Rotation rotation) => this;
        public Trace IgnoreDynamic() { fixedOnly = true; return this; }
        public Trace WithoutTags(params string[] tags) => this;
        public Trace Ray(Vector3 start,Vector3 end) { ray = true; from = start; to = end; return this; }
        public Trace IgnoreGameObjectHierarchy(GameObject obj) { aim = true; return this; }
        public (bool Hit,bool StartedSolid,GameObject GameObject,Vector3 HitPosition) Run()
        {
            if (!ray) return (scene.Blocked?.Invoke(from) == true,false,null,default);
            if (aim) return (scene.Target != null,false,scene.Target,scene.Contact);
            if (!fixedOnly) return (false,false,null,default);
            if (MathF.Abs(from.z-to.z) > 7.9f) return (true,false,null,(from+to)/2);
            return (true,false,null,to - (to-from).Normal*3);
        }
    }
    internal enum GameObjectFlags { NotSaved = 1, NotNetworked = 2 }
    internal sealed partial class GameObject(Scene scene)
    {
        public GameObject(GameObject parent,bool active,string name) : this(parent.Scene)
        {
            parent.Children.Add(this);
            Active = active;
            Parent = parent;
            Name = name;
        }
        public Scene Scene => scene;
        public string Name { get; set; }
        public GameObjectFlags Flags { get; set; }
        public bool Active { get; set; }
        public bool Enabled { get => Active; set => Active = value; }
        public bool IsDestroyed { get; private set; }
        public Transform WorldTransform { get; set; } = Transform.Zero;
        public Transform LocalTransform { get; set; } = Transform.Zero;
        public Vector3 WorldPosition { get => WorldTransform.Position; set => WorldTransform = WorldTransform with { Position = value }; }
        public Rotation WorldRotation { get => WorldTransform.Rotation; set => WorldTransform = WorldTransform with { Rotation = value }; }
        public Vector3 WorldScale { get => WorldTransform.Scale; set => WorldTransform = WorldTransform with { Scale = value }; }
        public List<GameObject> Children { get; } = new();
        private readonly List<Component> components = new();
        public GameObject Components => this;
        public IEnumerable<Component> GetAll() => components;
        public T GetComponent<T>(bool disabled=false) where T:class => components.OfType<T>().SingleOrDefault();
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
    internal partial class Component
    {
        public interface IPressable
        {
            public record struct Event(object Source);
            public record struct Tooltip(string Title,string Icon,string Description);
            bool CanPress(Event e);
            bool Press(Event e);
            Tooltip? GetTooltip(Event e);
        }
        public GameObject GameObject { get; internal set; }
        internal T GetComponent<T>(bool disabled=false) where T:class => GameObject.GetComponent<T>(disabled);
        public Vector3 WorldPosition => GameObject.WorldPosition;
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
    internal sealed class SyncAttribute : Attribute { }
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
        public static readonly List<Connection> All = new();
        public static Connection Find(Guid id) => All.FirstOrDefault(c => c.Id == id);
    }
    internal sealed class PlayerController { public bool EnablePressing = true; public bool Active { get; set; } = true; }
    internal sealed class Player : Component
    {
        public PlayerController Controller { get; set; } = new();
        public static Player FindLocalPlayer() => null; public object PlayerData { get; } = new();
        public int Health { get; set; } = 100;
        public Player Network => this;
        public Connection Owner { get; set; }
        public new Vector3 WorldPosition { get; set; }
        public (Vector3 Position,Vector3 Forward) EyeTransform => (WorldPosition,new(1,0,0));
    }
}




namespace Sandbox
{
    public sealed class TitleAttribute(string t) : Attribute { }
    public sealed class CategoryAttribute(string t) : Attribute { }
    public sealed class IconAttribute(string t) : Attribute { }
    public sealed class DescriptionAttribute(string t) : Attribute { }
    public sealed class PropertyAttribute : Attribute { }
}

namespace Sandbox
{
    internal static class Time { public static double NowDouble; }
    internal static class RealTime { public static double NowDouble; }
}
