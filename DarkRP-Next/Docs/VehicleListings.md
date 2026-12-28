# Vehicle listings

Mount the [vehicle pack](Addons/VehicleModels.md) and install [server prices](Configuration/VehiclePrices.md). From the dedicated host run `rp_vehicles_refresh` after changing packs or approvals. This also runs during host initialization. A failed reload pauses the list until a successful reload. Use `{}` to clear prices.

A ready player can enter `rp_vehicles 1` for a private page of up to three priced models. Characters, Commerce and Economy must be enabled. This preview never charges money, creates a vehicle or grants access.

Check with a second observer. Block one model, leave another unpriced and verify both disappear. Remove a mounted definition or change a model path and browse again. Listings should pause until a successful refresh, even after remounting. Discovery checks metadata on each request and cannot detect changed file contents at an identical path.
