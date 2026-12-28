# Observing courier deliveries

For a private, in-memory total, copy [CourierCounter.Server.cs](Addons/CourierCounter/CourierCounter.Server.cs) into a trusted server build. Keep one instance per owner. Call `TryBind(scene)` on the dedicated game thread after the active scene has a manager. Check the result before reading `Count`. The [lifecycle guide](Addons/CourierCounter/README.md) covers replacement and shutdown.

If an existing module already owns teardown, the following members show the same aggregate callback inline. Use one approach per scene. Both examples reserve the same listener ID. Put the members inside a server class in a `*.Server.cs` file.

```csharp
private IDisposable subscription;
public long Count { get; private set; }

public bool Bind( Scene scene )
{
    Unbind();
    Count = 0;
    return scene is not null && scene == Game.ActiveScene &&
        DarkRPNext.Api.Rp.Server.TryObserveDeliveries(
            scene, "couriercounter.total", 100, _ => Count++, out subscription );
}

public void Unbind()
{
    subscription?.Dispose();
    subscription = null;
}
```

Call `Bind` again after a scene or manager change. It releases the old listener and resets the count even if the next registration fails. A duplicate ID returns false and leaves the first owner in place. Call `Unbind()` before unloading the module. The standalone counter uses terminal `Dispose()` instead. Create a fresh instance after disposal.

The host publishes `DeliveryCompleted` after a successful commit. Listeners run synchronously in ascending order, then by ID. A failed callback leaves the commit intact. Ignore the event payload and keep callbacks short. The total counts observed notifications only. Missed callbacks have no replay, and the counter cannot reconcile payments or reconstruct history.
