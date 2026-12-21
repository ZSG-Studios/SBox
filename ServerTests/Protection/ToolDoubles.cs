#if !ENGINE
// Engine doubles the retired tool-placement checks used to carry (fd11e72); the remaining checks and linked code need them.
internal sealed class ModelRenderer : Component { internal Model Model; }
internal sealed class ModelCollider : Component { internal Model Model; }

public partial class GameObject
{
    internal GameObject(GameObject parent, bool enabled, string name)
    {
        Name = name;
        Scene = parent.Scene;
        SetParent(parent);
    }
    internal bool AccessDenied { get; set; }
    internal bool HasAccess(Connection caller) => caller != null && !AccessDenied;
    internal GameObject Network => this;
    internal T AddComponent<T>() where T : Component, new()
    {
        var component = new T { GameObject = this };
        Components.Add(component);
        return component;
    }
    internal T GetOrAddComponent<T>() where T : Component, new() => GetComponent<T>() ?? AddComponent<T>();
}
#endif
