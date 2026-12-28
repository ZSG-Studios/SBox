// Delivery mounts no addon resources. Use its existing simulated clock for the settings cache.
global using RealTime = Time;

namespace Sandbox;

public class GameResource { }
internal enum AssetTypeFlags { NoEmbedding }
internal sealed class AssetTypeAttribute : Attribute
{
    public string Name { get; set; }
    public string Extension { get; set; }
    public AssetTypeFlags Flags { get; set; }
}

internal static class ResourceLibrary
{
    internal static IEnumerable<T> GetAll<T>() => Array.Empty<T>();
}
