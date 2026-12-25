using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sandbox;
using DarkRPNext;

// What the client presentation draws with. Models are records of a name and size: an official leaf is loaded by path or
// package, one of ours comes out of Model.Builder.
namespace Sandbox
{
    internal readonly record struct Color(float R,float G,float B);
    internal readonly record struct Vector2(float x,float y)
    {
        public float Length => MathF.Sqrt(x*x+y*y);
        public Vector2 Normal => new(x/Length,y/Length);
        public static Vector2 operator +(Vector2 a,Vector2 b) => new(a.x+b.x,a.y+b.y);
        public static Vector2 operator -(Vector2 a,Vector2 b) => new(a.x-b.x,a.y-b.y);
    }
    internal readonly record struct Vector4(float x,float y,float z,float w);
    internal readonly record struct Color32(byte R,byte G,byte B);
    internal record struct Vertex(Vector3 position,Vector3 normal,Vector3 tangent,Vector4 uv)
    {
        public Vector3 Position = position, Normal = normal;
        public Vector4 Tangent = new(tangent.x,tangent.y,tangent.z,-1), TexCoord0 = uv;
        public Color32 Color;
    }
    internal sealed class Mesh(Material material)
    {
        public BBox Bounds { get; set; }
        public string Finish => material.Path;
        public Vertex[] Vertices { get; private set; }
        public int[] Indices { get; private set; }
        // What the engine reads back from a built mesh, which is what the door lighting redraws.
        public void CreateVertexBuffer(int count,List<Vertex> source) => CreateVertexBuffer<Vertex>( count,source.ToArray() );
        public void CreateVertexBuffer<T>(int count,T[] source) => Vertices = source.Select( v => Read( v ) ).ToArray();
        public void CreateIndexBuffer(int count,Span<int> source) => Indices = source.ToArray();
        private static Vertex Read(object v)
        {
            if (v is Vertex own) return own with { TexCoord0 = default }; // four-component coordinates are skipped
            var from = (DowntownDoorLighting.ChartVertex)v;
            return new Vertex { Position = from.Position, Normal = from.Normal, Tangent = from.Tangent, TexCoord0 = new(from.Uv.x,from.Uv.y,0,0) };
        }
        public void CreateIndexBuffer(int count,List<int> source) => Indices = source.ToArray();
    }
    internal sealed class Model
    {
        public string Name { get; private set; } = "";
        public BBox Bounds { get; private set; }
        public static readonly HashSet<string> Missing = new();
        public bool IsError { get; private set; }
        public bool Built { get; private set; }
        public List<Mesh> Meshes { get; } = new();
        public static Model Builder => new() { Built = true };
        public Model AddMesh(Mesh mesh) { Meshes.Add(mesh); return this; }
        public Model WithViewBounds(BBox bounds) { Bounds = bounds; return this; }
        public Model WithHullBounds(BBox bounds) => this;
        public Model WithName(string name) { Name = name; return this; }
        public Model WithSurface(string name) => this;
        public Model Create() => this;
        // The front and back sheet of the piece, wound outwards, like the engine's own curtain.
        public Vertex[] GetVertices()
        {
            var (c,h) = (Bounds.Center,Bounds.Size*.5f);
            Vertex At(float x,float y,float z) => new(new(c.x+x*h.x,c.y+y*h.y,c.z+z*h.z),new(0,0,z),default,new((x+1)/2,(1-y)/2,0,0));
            return new[] { At(-1,-1,1),At(1,-1,1),At(1,1,1),At(-1,1,1), At(1,-1,-1),At(-1,-1,-1),At(-1,1,-1),At(1,1,-1) };
        }
        public uint[] GetIndices() => new uint[] { 0,1,2,0,2,3,4,5,6,4,6,7 };
        private static readonly Dictionary<string,Model> loaded = new();
        public static Model Load(string path)
        {
            if (Missing.Contains(path)) return new Model { Name = path, IsError = true };
            if (loaded.TryGetValue(path,out var known)) return known;
            // The engine's shutter pieces, at the bounds measured in the installed files.
            if (path.EndsWith("_curtain_128.vmdl")) return loaded[path] = new Model { Name = path, Bounds = new(new(0,64,0),new(128,128,0)) };
            if (path.EndsWith("_curtain_bottom.vmdl")) return loaded[path] = new Model { Name = path, Bounds = new(new(0,-1,.04f),new(128,2,2)) };
            var leaf = path.Contains("trim_sheets/doors/");
            return loaded[path] = new Model { Name = path, Bounds = leaf
                ? new(new(path.EndsWith("01c.vmdl") ? 1 : 0,-23,54),new(2,48,108)) : new(default,new(100,100,100)) };
        }
    }
    internal class ModelRenderer : Component
    {
        public Color Tint { get; set; }
        public Model Model { get; set; }
        protected virtual void OnEnabled() { }
        public SceneObject SceneObject => null;
    }
    internal sealed class SceneObject { public bool Batchable; public (bool NeedsLightProbe,int _) Light; public Bits Flags = new(); internal sealed class Bits { public bool NeedsLightProbe; } }
    internal sealed class Material
    {
        public string Path { get; private set; } = "";
        public static bool Online = true;
        public static Material Load(string path) => new() { Path = path, IsError = !Online && path.Contains("security_shutter") };
        public bool IsError { get; private set; } public bool IsValid => true;
        public Material CreateCopy() => new();
        public void Set(string name,float value) { }
        public void SetFeature(string name,int value) { }
    }
    /// <summary>Files the map mounts, and what the public package service answers.</summary>
    internal static class FileSystem { public static class Mounted { public static readonly HashSet<string> Files = new(); public static bool FileExists(string path) => Files.Contains(path); } }
    internal static class Cloud
    {
        public static bool Online;
        public static readonly List<string> Asked = new();
        public static Task<T> Load<T>(string id) where T:class
        {
            Asked.Add(id);
            if (!Online) throw new Exception("offline");
            var name = id["facepunch.".Length..];
            return Task.FromResult(Model.Load($"models/props/trim_sheets/doors/{(name.StartsWith("metal") ? "metal" : "wooden")}_doors/{name}.vmdl") as T);
        }
    }
    internal enum NetworkMode { Never }
    internal enum NetFlags { HostOnly }
    internal sealed class SkipHotloadAttribute : Attribute { }
    internal static class Rpc { public sealed class HostAttribute : Attribute { } public sealed class BroadcastAttribute(NetFlags f) : Attribute { } public static Connection Caller { get; set; } }
    internal static class Sound { public static readonly List<string> Played = new(); public static void Play(string name,Vector3 at) => Played.Add(name); }
    internal partial class Component { protected virtual void OnDisabled() { } }
    internal sealed partial class GameObject { public GameObject Parent { get; private set; } public NetworkMode NetworkMode { get; set; } public T Get<T>() where T:class => GetComponent<T>(true); }
}
public sealed partial class GameManager { internal static void SendDoorRefusal(Connection caller,GameObject door,DrnDoorRefusal reason) { } }
namespace DarkRPNext
{
    internal static class DowntownHost { public static bool Active => true; }
    internal static class DrnDevSession { public static bool Active => true; }
    internal static class DowntownDoorUse
    {
        public static bool LocalPawnAims(GameObject door) => true;
        public static Vector3? ActorPosition(Connection caller,Component door) => null;
        public static bool TryUse(Connection caller,Component door,int expected,int current) => true;
    }
    internal static class DrnCircuitPreview
    {
        public static bool HasHardware(GameObject root) => false;
        public static bool TryPress(GameObject root,Component.IPressable.Event e,out bool handled) => handled = false;
    }
    internal static class DowntownDoorLighting
    {
        internal struct ChartVertex { public Vector3 Position, Normal; public Vector4 Tangent; public Vector2 Uv, Uv1, Lightmap; public Color32 Color; }
        public static Model Chart(Model model,string name,bool hardware = false) => model;
        public static bool Bind(SceneObject obj,string name,Model model) => true;
    }
    internal sealed partial class DowntownDoorPresentation
    {
        private const float HingeReveal = .28f;
        private float PinDistance { get; set; }
        private float PairClearance { get; set; }
        internal void SetHinge(DowntownOpening row,global::Transform closed) { }
        private void AlignHinge() { }
    }
    internal sealed class DowntownGarageSignals : Component { }
    internal sealed class PropertyDoorMarker : Component { public string DoorKey { get; set; } }
    internal sealed class DrnPropertyDoorStatus : Component { }
    internal sealed class PropertyDoorInteraction : Component { public string PropertyTitle => null; }
    public enum DrnDoorRefusal : byte { JobOnly, Locked, Lockdown, Sealed }
    public enum CustodyPointPurpose { Unspecified, Detention, Release }
    internal sealed class CustodyPointMarker : Component { public string PointId { get; set; } public CustodyPointPurpose Purpose { get; set; } }
    internal static class DrnJobDoors { public static bool Allows(Scene s,Connection c,GameObject d,out string why) { why = null; return true; } }
    internal static class DrnPropertyDoors
    {
        public static bool TryGetOwner(Scene s,string map,string group,out long owner) { owner = 0; return true; }
        public static bool IsHeld(Scene s,string map,string group) => false;
        public static bool TryGetDoorRights(Scene s,Connection c,GameObject d,out bool use,out bool canLock) => use = canLock = true;
    }
}
