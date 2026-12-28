// DrnSpawnPolicy runs unchanged. Supply listed steel, decor and a formerly listed local chair.
global using System;
global using System.Collections.Generic;
global using System.Linq;

namespace Sandbox
{
    internal readonly record struct Vector3(float x, float y, float z);
    public sealed record ScriptedEntity(string ResourcePath)
    {
        public bool Developer => false;
        public bool IsRemote => false;
        public bool IsMountAvailable => true;
    }
    internal static class ResourceLibrary
    {
        internal const string Beam = "models/construction/steel-structures/box_beam_4.vmdl";
        internal const string Decor = "models/sbox/home/wooden_chair/wooden_chair.vmdl";
        internal static T Get<T>(string path) where T : class =>
            path == "spawnlists/sandbox/steel_structures.spawn" ? new SpawnlistResource(path, false, [new SpawnlistItem(Beam)]) as T :
            path == "spawnlists/drn/decor.spawn" ? new SpawnlistResource(path, false, [new SpawnlistItem(Decor)]) as T :
            path == "entities/sents/chairs/car-seat.sent" ? new ScriptedEntity(path) as T : null;
    }
    internal sealed record TypeDescription(bool IsAbstract, string ClassName, Type TargetType);
    internal sealed class ToolMode { }
    internal static class Game
    {
        internal static class TypeLibrary
        {
            internal static IEnumerable<TypeDescription> GetTypes<T>() => Array.Empty<TypeDescription>();
        }
    }
    internal sealed record SpawnlistResource(string ResourcePath, bool IsRemote, SpawnlistItem[] Items);
    internal enum SpawnlistItemKind { Item }
    internal sealed record SpawnlistItem(string Path)
    {
        internal SpawnlistItemKind Kind => SpawnlistItemKind.Item;
        internal string GetIdent() => "prop:" + Path;
        internal static (string,string,string) ParseIdent(string id) => throw new NotSupportedException();
    }
    internal static class BuilderCatalog
    {
        internal static object Find(string id) => null;
        internal const string DefaultMaterial = "";
    }
}
namespace DarkRPNext
{
    internal static class DrnMaterialPolicy
    {
        internal static bool Allows(string path) => throw new NotSupportedException();
    }
}
