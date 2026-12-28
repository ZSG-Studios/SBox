# Civic directory

Use [CivicDirectory.Server.cs](../../Examples/Addons/Compiled/CivicDirectory.Server.cs) from a trusted server view on the game thread. It formats enacted rules in page order. A template in [Reedport](../../Examples/Addons/Reedport) can exist without ever appearing here. Removing its pack does not repeal an enacted rule.

## Install as trusted source

1. Copy the example once into the trusted module that owns the view, for example under `Code/CityExamples/` in a private development copy of the parent game. Keep the `.Server.cs` suffix on the helper and its caller. The helper is internal, so compile both in the same assembly. The module must reference the parent game's server API.
2. Call the methods from the view's existing open and refresh handlers. Assign the returned values to plain text fields. The example registers no automatic listener or command. It does not send a reply, read approvals, grant permissions or change any rules. The existing host remains responsible for access and delivery. For player reads use the existing `rp_laws` flow.
3. Keep this source outside `Assets`, public `.csx` scripts and Workshop resource lists. Only the public template data belongs in the Reedport pack. Remove the caller and helper together to uninstall.

The local compiler maps `.Server.cs` to the `SERVER` build. In isolated checks, a separate C# assembly referencing the compiled example failed to call its internal type with CS0122. The example pack manifests and scripts contain no directory reference. This checks source separation and ordinary C# accessibility. It does not establish a sandbox boundary for arbitrary code running on a host. Verify actual client packaging and script loading separately.

## Refresh a selection

On opening the view, replace the list with the result of `CityExamples.CivicDirectory.Render(scene)`. Store the selected ID with the original scene, never a page number or a copy of the law text. For example, the following two callbacks return plain text to the host view.

```csharp
internal static string Open( Sandbox.Scene scene ) =>
    CityExamples.CivicDirectory.Render( scene );

internal static string ReopenArcade( Sandbox.Scene originalScene ) =>
    CityExamples.CivicDirectory.RenderSelection( originalScene, "reedport.arcade" );
```

On refresh replace the entire detail field, including when the result is “Law unavailable.” Drop both selection and scene reference when the scene closes. A later scene may use the same ID for different wording.

## Check stale results

1. With the approved arcade rule enacted on a private test host, capture `var before = DarkRPNext.Api.Rp.Laws.GetAll(scene);`. Compare the directory with [the host's law pages](../Laws.md). The directory preserves enactment order and full wording.
2. Read `reedport.arcade` and then `Reedport.arcade` or an ID with trailing whitespace. Only the exact ID resolves.
3. Have the existing host operator repeal the rule. The detached `before` snapshot still contains the old entry. Reopen the directory and refresh the same selection. The rule must disappear and the selection must read “Law unavailable.” Other pages can move.
4. If the rule is enacted again with revised approved wording, refresh by ID to see the current wording. The original snapshot stays unchanged.
5. Pass the retired scene after a scene switch. Expect “No active laws available.” for the list and “Law unavailable.” for the selection. An unavailable scene and a valid scene with zero laws share the same empty result.
