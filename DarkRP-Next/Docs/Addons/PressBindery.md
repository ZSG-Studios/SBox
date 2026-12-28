# Run Press and Bindery together

Use one trusted scene owner on the dedicated game thread. This example stages the Proofreader job, its maintenance veto and the Linen bookmark. It has no startup callback.

## Build and load

Compile these four files once in the same server assembly with `SERVER` defined. Define `PRESS_BINDERY_MANUAL` for both [PressJobs.Server.cs](../../Examples/Addons/Compiled/PressJobs.Server.cs) and [BinderyBusiness.Server.cs](../../Examples/Addons/Compiled/BinderyBusiness.Server.cs). You can put `#define PRESS_BINDERY_MANUAL` before the first using in each local copy. This excludes their standalone startup systems. Include [BinderyProducts.cs](../../Examples/Addons/Compiled/BinderyProducts.cs) and [PressBindery.Server.cs](../../Examples/Addons/Compiled/PressBindery.Server.cs). Avoid duplicate providers for either ID.

Import `Sandbox` and keep this field and these methods on the scene owner. Call `TryOpen` explicitly after mounts and scene services are ready. Pass the active gameplay scene. Keep errors private to the operator.

```csharp
private System.IDisposable pair;

private bool TryOpen( Scene scene, out string error )
{
    error = "Already loaded.";
    if ( pair != null ) return false;
    if ( !CityExamples.PressBindery.TryLoad( scene, out var next, out error ) )
        return false;
    pair = next;
    return true;
}

private void Close()
{
    pair?.Dispose();
    pair = null;
}
```

## Approve and retire

Enable Characters, Jobs, Economy, Commerce and Inventory. Start without either approval. After load succeeds, merge the [one-seat approval](press-job-approvals.example.json) and [bookmark price](bindery-shop-prices.example.json) into the corresponding private operator files. Run `rp_jobs_refresh` and `rp_shop_refresh` on the host and verify each result. They commit independently. If either fails, withdraw both entries and refresh both catalogs before retrying. A failed refresh can retain a previous approval.

For planned removal, retire the [job](PressJobs.md#retire-and-reload-safely) and [product](Bindery.md#remove-or-replace-the-business) approvals first. Call `Close()` on teardown, before hotload and before replacing the scene. Cleanup releases the product, job and veto even when startup only partially succeeded. A replacement needs a new explicit load and both successful refreshes. Never carry a handle into the next scene.

## Isolated QA

1. Hold a separate Bindery registration. Attempt the pair and expect failure with a null handle. The original bookmark stays registered. The job and veto must both be free.
2. Release the conflicting handle and retry. Confirm both registrations succeed. A duplicate attempt must leave the existing pair intact.
3. Refresh jobs only and check that the bookmark remains unavailable. Refresh the shop and verify both listings. Check the maintenance file still vetoes admission.
4. In a disposable fixture, release the pair with approvals still present. Fresh lookups should immediately omit both. Reload, dispose the old handle again and verify the replacement survives. Refresh each catalog to reopen it. Close twice and repeat on a fresh scene.
