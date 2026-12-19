global using Sandbox;
namespace Sandbox;

public class GameResource { }
internal enum AssetTypeFlags { NoEmbedding }
internal sealed class AssetTypeAttribute : Attribute
{
    public string Name { get; set; }
    public string Extension { get; set; }
    public AssetTypeFlags Flags { get; set; }
}
[Flags]
internal enum ConVarFlags { Server = 1, Admin = 2 }
internal sealed class ConCmdAttribute : Attribute
{
    public ConCmdAttribute(string name, ConVarFlags flags = 0) { }
    public string Help { get; set; }
}
internal interface ISceneStartup { void OnHostInitialize(); }
internal abstract class GameObjectSystem<T> where T : GameObjectSystem<T>
{
    private static readonly Dictionary<Scene,T> Systems = new();
    protected Scene Scene { get; }
    protected GameObjectSystem(Scene scene) { Scene = scene; Systems[scene] = (T)this; }
    public virtual void Dispose() { if (Get(Scene) == this) Systems.Remove(Scene); }
    public static T Get(Scene scene) => Systems.GetValueOrDefault(scene);
}
internal static class Game
{
    internal static Scene ActiveScene { get; set; }
    internal static bool IsOnMenu { get; set; }
}
#if !HOST_DATA
internal static class ResourceLibrary
{
    internal static List<ProductResource> Mounted = new();
    internal static VendorResource[] Vendors = [];
    internal static Action OnVendorScan;
    internal static Action OnProductScan;
    internal static IEnumerable<T> GetAll<T>()
    {
        if (typeof(T) == typeof(ProductResource)) OnProductScan?.Invoke();
        if (typeof(T) != typeof(VendorResource)) return Mounted.OfType<T>();
        OnVendorScan?.Invoke();
        return Vendors.OfType<T>();
    }
}
sealed partial class MemoryData
{
    internal string Prices
    {
        get => this.GetValueOrDefault("darkrp/shop-prices.json");
        set
        {
            if (value == null) Remove("darkrp/shop-prices.json");
            else this["darkrp/shop-prices.json"] = value;
        }
    }
}
#endif
