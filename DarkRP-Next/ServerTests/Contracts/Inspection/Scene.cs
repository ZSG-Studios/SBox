global using Player = Actor;
public sealed partial class Scene
{
#if INSPECTION
    public new bool IsDestroyed { get; set; }
#elif !JOB_SPAWNS
    public bool IsDestroyed { get; set; }
#endif
    public bool IsEditor { get; set; }
#if JOB_SPAWNS || INSPECTION
    internal new readonly List<object> Components = new();
#else
    internal readonly List<object> Components = new();
#endif
    partial void BeforeMapScan();
    internal IEnumerable<T> GetAllComponents<T>()
    {
        if (typeof(T) == typeof(MapInstance)) BeforeMapScan();
        return Components.OfType<T>();
    }
}
sealed partial class Ground
{
    internal Action OnHit { get; set; }
    internal GameObject GameObject
    {
        get { OnHit?.Invoke(); return field; }
        set;
    }
}

namespace Sandbox
{
    public partial class GameObject(Scene scene)
    {
        public Scene Scene { get; } = scene;
        public bool IsDestroyed => !Valid;
        public bool Active { get; set; } = true;
        public GameObject Parent { get; set; }
        // Sandbox.Engine.xml specifies that the argument is the proposed ancestor.
        public bool IsAncestor(GameObject ancestor)
        {
            for (var node = Parent; node != null; node = node.Parent)
                if (node == ancestor) return true;
            return false;
        }
        public bool Valid { get; set; } = true;
    }
    public partial class Component
    {
        public GameObject GameObject { get; set; }
        public Scene Scene => GameObject.Scene;
        public bool Active { get; set; } = true;
        public bool Valid { get; set; } = true;
    }
    public class MapInstance : Component
    {
        public string MapName { get; set; }
        public bool UseMapFromLaunch { get; set; } = true;
        public bool IsLoaded { get; set; } = true;
    }
    static class Validity
    {
        public static bool IsValid(this GameObject item) => item?.Valid == true;
        public static bool IsValid(this Component item) => item?.Valid == true && item.GameObject.IsValid();
    }
    sealed class TitleAttribute : Attribute { public TitleAttribute(string title) {} }
    sealed class CategoryAttribute : Attribute { public CategoryAttribute(string category) {} }
    sealed class IconAttribute : Attribute { public IconAttribute(string icon) {} }
    sealed class PropertyAttribute : Attribute { }
    // Networked property markers (PropertyDoorInteraction.Status.cs); the fixture has no network, so they are inert.
    [Flags] enum SyncFlags { None = 0, FromHost = 1, Query = 2, Interpolate = 4 }
    sealed class SyncAttribute : Attribute { public SyncAttribute(SyncFlags flags = SyncFlags.None) {} }

    sealed class DescriptionAttribute : Attribute { public DescriptionAttribute(string text) {} }
#if HOST_DATA && !JOB_SPAWNS
    static class ResourceLibrary
    {
        internal static PropertyGroupResource[] Groups { get; set; }
        internal static NoticeboardResource[] Boards { get; set; } = [];
        internal static IEnumerable<T> GetAll<T>() => Groups.Cast<GameResource>().Concat(Boards).OfType<T>();
    }
#endif
}
