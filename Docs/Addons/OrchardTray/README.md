# Rename an Orchard Tray label offline

Rename **Red apple** to **Market apple** while keeping the saved key `orchardtray.apple`. The [manifest](orchardtray_goods.sbproj), asset paths and [pear](Assets/orchardtray/products/pear.drngood) stay unchanged. Use the same ID only for the same item. Give a different product its own ID.

From the game root in PowerShell 7, use a private temporary directory on this PC outside the checkout, installation and mounts. This creates a new working copy and edits only its [apple definition](Assets/orchardtray/products/apple.drngood).

```powershell
$ErrorActionPreference = 'Stop'
$source = './Docs/Addons/OrchardTray'
$copy = Join-Path ([IO.Path]::GetTempPath()) ("fruit-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $copy | Out-Null
Copy-Item -LiteralPath "$source/orchardtray_goods.sbproj","$source/Assets" -Destination $copy -Recurse
$asset = 'Assets/orchardtray/products/apple.drngood'
$savedId = 'orchardtray.apple'
$before = Get-Content -LiteralPath "$source/$asset" -Raw | ConvertFrom-Json
if ($before.ProductId -cne $savedId) { throw 'Check the original apple ID' }
$edited = Get-Content -LiteralPath "$copy/$asset" -Raw | ConvertFrom-Json
$edited.DisplayName = 'Market apple'
$edited | ConvertTo-Json | Set-Content -LiteralPath "$copy/$asset" -Encoding utf8
$after = Get-Content -LiteralPath "$copy/$asset" -Raw | ConvertFrom-Json
if ($after.ProductId -cne $savedId -or $after.DisplayName -cne 'Market apple') {
    throw 'Check the copied apple definition'
}
"$savedId — $($before.DisplayName) -> $($after.DisplayName)"
```

Expect `orchardtray.apple — Red apple -> Market apple`. For rollback, copy the original apple file over the edited copy and rebuild the catalog. Keep one version at a time to avoid a duplicate ID. No profile migration, server launch or mount is needed.

## Compare saved lookups

For an offline C# check, compile this snippet with `SERVER` defined in the same assembly as the internal [ProductLookup](../../../Examples/Addons/Compiled/ProductLookup.Server.cs) example and the game API. Call `OrchardLabels.Compare()` in a disposable build. The two definitions model the apple before and after the edit. The empty snapshot simulates removing the pack and its approvals.

```csharp
using DarkRPNext;
using CityExamples;

public static class OrchardLabels
{
    public static string[] Compare()
    {
        const string saved = "orchardtray.apple";
        const string description = "A red apple with a striped paper label.";
        var original = new ProductDefinition( 1, saved, "Red apple", description );
        var renamed = original with { DisplayName = "Market apple" };

        string Read( params ProductDefinition[] items )
        {
            var approvals = items.Length == 0 ? System.Array.Empty<string>() : new[] { saved };
            if ( !ProductCatalog.TryBuild( items, approvals, out var catalog, out var error ) )
                throw new System.InvalidOperationException( error );
            return ProductLookup.Describe( catalog, saved );
        }

        return new[] { Read( original ), Read( renamed ), Read(), Read( renamed ), Read( original ) };
    }
}
```

| Snapshot | Expected result |
| --- | --- |
| Original | orchardtray.apple — Red apple |
| Renamed | orchardtray.apple — Market apple |
| Missing pack | orchardtray.apple — unavailable |
| Restored with approval | orchardtray.apple — Market apple |
| Rolled back | orchardtray.apple — Red apple |

An unavailable label can also mean a missing approval. Preserve the saved key and check both the definition and approval before rebuilding. A null catalog gives `Catalog unavailable.` and tells you nothing about a particular item. See [product recovery](../Products.md#rebuilding-and-recovering-missing-items).

## Preview an apple without consuming it

Compile these handlers separately in a client menu with [NeedsActions](../../../Code/Roleplay/Api/NeedsActions.cs). Keep the public pack data-only. Bind each method to its own button click. Leave menu creation, selection and refresh free of requests.

```csharp
#if !SERVER
using System;
using DarkRPNext.Api;

namespace CityExamples;

public static class OrchardMenu
{
	private const string Apple = "orchardtray.apple";

	public static void AddInventorySearchButtons( Action<string, Action> addButton )
	{
		addButton( "Find my apples (English)", () => InventoryActions.TryFind( Apple, 1, french: false ) );
		addButton( "Find my apples (French)", () => InventoryActions.TryFind( Apple, 1, french: true ) );
		addButton( "Count my apples (English)", () => InventoryActions.TryRequestCount( Apple, french: false ) );
		addButton( "Count my apples (French)", () => InventoryActions.TryRequestCount( Apple, french: true ) );
		addButton( "Find fruit", () => InventoryActions.TryFind( "fruit", 1, french: false ) );
		addButton( "Show all inventory (English)", () => CityGuide.TryRequestInventoryPage( 1, french: false ) );
		addButton( "Show all inventory (French)", () => CityGuide.TryRequestInventoryPage( 1, french: true ) );
	}

	public static void CheckAppleValue() => NeedsActions.TryRequestFoodInfo( Apple );
	public static void SuggestHeldFood() => NeedsActions.RequestFoodSuggestion();
	public static void PreviewApple() => NeedsActions.TryRequestFoodPreview( Apple );

	public static void AddFullnessButtons( Action<string, Action> addButton ) =>
		AddFullnessButtons( addButton, () => false );

	public static void AddFullnessButtons( Action<string, Action> addButton, Func<bool> isFrench )
	{
		addButton( "Check fullness reminders", () => NeedsActions.RequestReminderStatus( isFrench() ) );
		addButton( "Enable fullness reminders", () => NeedsActions.SetReminder( true, isFrench() ) );
		addButton( "Disable fullness reminders", () => NeedsActions.SetReminder( false, isFrench() ) );
	}

	public static void AddReminderButtons( Action<string, Action> addButton )
	{
		addButton( "Open activity guide", CityGuide.OpenActivityHelp );
		addButton( "Check reminder status", ActivityActions.RequestReminderStatus );
		addButton( "Check in", ActivityActions.RequestCheck );
	}

	public static void AddRestButtons( Action<string, Action> addButton )
	{
		addButton( "Open rest guide", CityGuide.OpenRest );
		addButton( "Open rest benefit guide", CityGuide.OpenRestBenefitHelp );
		addButton( "Check rest status", ActivityActions.RequestRestStatus );
		addButton( "Start rest", ActivityActions.RequestRest );
		addButton( "Cancel rest", ActivityActions.RequestStopRest );
		addButton( "Check rest benefit", ActivityActions.RequestRestBenefitStatus );
	}
}
#endif
```

Call `AddInventorySearchButtons` once when building the menu. Each **Find my apples** click asks for page one of the caller’s inventory matching `orchardtray.apple` in the chosen language. Check the returned IDs and quantities because a fragment can match more than one item. Keep search separate from shop purchases, food previews and consumption. Never run a search on menu open or automatically act on a result.

Click **Count my apples** separately to request the quantity for exactly `orchardtray.apple`. For example, if you hold two apples and another item whose ID starts with `orchardtray.apple`, the search can show both rows. The exact count should report two apples. Use the full saved ID, including its namespace. A label or tag such as `fruit` works only in search. The count request never selects or consumes an item.

For a custom search field, pass [InventoryActions.TryFind](../../../Code/Roleplay/Api/InventoryActions.cs) one term and a page from 1 to 9999. [InventorySearch.IsValidTerm](../../../Code/Roleplay/Api/InventorySearch.cs) checks 1–48 UTF-16 code units. Each must be a letter, decimal digit, dot, underscore or hyphen. Accented letters such as `É` in `École` work directly. Spaces, wildcards and separate combining marks are rejected. The SDK sends the term unchanged. A `true` result means the input passed local checks. Wait for the private host reply before showing matches.

### Search by tag and return to all items

On a host with inventory tag support, merge the `orchardtray.apple` entry from the [inventory labels example](../../Configuration/inventory-labels.example.json) into the operator’s private `darkrp/inventory-labels.json`. Its `Tags` list already includes `fruit`. Preserve unrelated entries. The public pack needs no changes.

With a held apple, click **Find fruit**. The host searches for the literal fragment `fruit` in IDs, labels and configured tags. The apple can match by tag even though neither `orchardtray.apple` nor `Apple` contains that term.

For discard protection, enter `fruit` in **Exact tag**, leave text focus and click **Preview tag counts (F6)**. Only exact configured tags count. Use 1–24 lowercase ASCII letters, digits, hyphens or underscores. The preview changes nothing. To proceed, choose **Review tag protection**, check the tag and confirm separately. Editing the tag cancels review. The host checks all currently held stacks again, including items outside Orchard Tray. If the additions would exceed 64 session protections, the entire request is refused. Check the private reply before relying on the result.

After a search, click **Show all inventory (French)** or **Show all inventory (English)** for the first unfiltered page in that language. The [localized page request](../../../Code/Roleplay/Api/CityGuide.cs) sends only the page and language. It leaves held items unchanged. Changing language alone sends nothing. Existing callers can keep using `CityGuide.TryRequestInventoryPage( 1 )` for the original inventory view.

### Keep a selection while paging

For a stateful alternative, compile [OrchardBrowser.Client.cs](../../../Examples/Addons/Compiled/OrchardBrowser.Client.cs) into the parent game's client source alongside its internal overlay guards. Keep it outside the data pack. After spawning, call `CityExamples.OrchardBrowserPanel.TryAttach(parent, french, out var menu)` once on a private, non-modal panel. Keep the successful handle for this visit. Both inventory and collection buttons are included. Update `menu.Browser.French` from the language picker while attached. Call `menu.Detach()` before hiding the menu, reusing the parent or unloading.

Temporary coverage leaves the selection intact. Dismiss the covering panel and click again. No request is queued. Create a new visit after respawn or reconnect. For custom button layouts, use a fresh `OrchardBrowser` and call `AddButtons` with your click binder instead. Remove your handlers and dispose the browser at the end of the visit.

For custom captions, use `OrchardBrowserPanel.TryAttach(parent, french, "#Verger", "Poire", out var menu)`. The panel displays `#Verger` literally. Custom binders should disable label tokenization before setting text. Captions are set when the buttons are built. Even identical captions keep separate bindings to `orchardtray.apple` and `orchardtray.pear`.

Choose **Selected stack details** to request the current fruit's quantity, discard protection and catalog status in the current language. Wait for the private reply. An unavailable catalog leaves listing status unknown. This action cannot buy, consume or discard anything.

Click **Protection summary** to check F6 for held and empty protected stacks, protected units, free slots and whether protecting all held stacks would fit now. This read changes no protections and reserves no slots. It dismisses an open removal review. Start a fresh review if you still want to remove a protection.

In the attached panel, **Protected stacks • current page** requests up to four protected IDs on pages 1–16, including empty stacks. Select a fruit and click **Check selected item's discard protection** for its private status. Read the response in F6.

**Unprotected stacks** has its own page. Previous and Next move locally. Click the numbered read button for up to four held stacks without discard protection in F6, largest first, including withdrawn items. This read dismisses pending protection reviews and leaves quantities, protections, selection and restock draft unchanged.

To remove just that protection, choose **Review removal for an empty stack**. Check the exact ID, then cancel or confirm. Only confirmation requests removal. The host keeps protection if the quantity has become nonzero. Check F6 for the result. Changing fruit, language or session invalidates the review. Nothing falls back to ordinary or bulk removal.

1. Select **Apple** and choose **Count selected** for the exact apple quantity. In the attached panel, check the product ID beside the desired total. **Count selected** and **Check room before restock (F6)** each request a separate private reply and keep your total intact. Choosing a fruit alone sends nothing.
2. Choose **Filter by fruit**, then **Read page**. Use **Next** or **Previous** for a separate request. The selected fruit and language stay in place. The page number tracks the last locally valid request, even if the host returns no rows.
3. Choose **Clear filter** to reset locally to unfiltered page one. Only **Read page** requests that page. **Count selected** still checks the same fruit.

For a restock check, use **Low stock** in the attached panel. It starts at three units. **Change limit** cycles through 1, 3 and 5 and resets only the low-stock page. The page buttons here are local. Click **Read low stock** to ask for up to four positive stacks at or below the displayed limit in F6. The host checks the whole inventory, including delisted items. Your fruit, filter and regular page stay selected. No seller search, order or discard follows.

Custom menus can call `browser.RequestLowStacks(maximumQuantity, page)` on a click. It uses the visit’s current language. Both the quantity limit and the page must be between 1 and 9999 inclusive. A true return indicates a locally valid request. Check the private reply for holdings.

Check the unit limit and, when shown, the stack limit separately. Three more apples add three units to an existing apple stack. Your first pear needs one unit and one new stack. With no free stacks, adding apples may still be possible if you have unit room. The check reserves nothing and leaves the planned order unchanged.

Keep apples first and select pears. Click **Check room for** beside either exact ID to ask how many more units of that product fit now. Each private F6 read considers one product against the same shared inventory limits. Adding the two results can overstate available room. Use the ordered estimate for the pair. Neither room check changes the desired totals or requests a purchase.

Beside the room check, **Check unprotected stacks (1–8 units)** requests up to three eligible stacks in F6, smallest first. Previous and Next move only this list’s page. Click the numbered read button to fetch that page. A temporary refusal leaves eligibility unknown. Reading the list never frees space, discards items or changes protection.

For a private estimate, select a fruit you hold and enter **Desired total** using one to four digits (1–9999). If you have two apples and want five in total, enter `5`. Check that **Estimate restock** shows `orchardtray.apple → 5`, then click it and read F6. Changing the fruit, language or target replaces the button without sending a request. The host checks current holdings, price, balance and stock room. An estimate neither guarantees a seller nor creates a quote or order.

For two approved products, choose **Keep first target** on `orchardtray.apple → 5`. Select **Pear** and enter `3`. Verify that **Estimate in order** shows apple first and pear second, then click it for one private F6 estimate. The first item takes priority when money or inventory space is limited. Both numbers are desired totals. Keeping a target and switching fruit are local actions. **Clear plan** forgets the first target and leaves the current draft alone. Closing the panel or replacing the local player clears the plan.

Choose **Estimate in reverse** to check pear 3 before apple 5 for this request only. The saved first choice stays apple 5. Each click uses current holdings, prices and available space, so compare the replies before changing inventory. Neither estimate creates an order.

**Compare held foods** sends the two exact IDs in plan order, regardless of the last estimate. The host compares one unit of each against the same current fullness. The target totals stay local. Read the private F6 reply for the effective gain and excess for each food. The comparison leaves any pending meal offer alone and consumes nothing.

The [apple walkthrough](../Products.md#optional-food-inventory-example) approves only apples. For a private two-food exercise, also approve `orchardtray.pear` in the host’s shop and food files, enable `ShowFoodInfo` and `ShowFoodCapacity` in the enabled Needs policy and hold both items. For example, with apple worth 15 points, pear worth 6 and fullness at 92, expect apple to add 8 with 7 excess and pear to add 6 with zero excess. The host checks both items again on each request.

To protect the two held stacks from discard for this session, click **Review protection for both stacks**. Check both IDs, then cancel or choose **Confirm for both stacks** and check F6. The host checks actual quantities and the 64-protection limit together. A missing stack or insufficient capacity leaves both unchanged. Desired totals never trigger a purchase. Editing the total or vendor field cancels the review.

With both targets visible, click **Joint sellers** for a private F6 list of up to three vendors offering both products. **Previous sellers** and **Next sellers** change the page locally. Click **Joint sellers** again to read that page. Changing either target or the language resets the directory to page one. The sample supplies products only. A matching result requires a separate vendor listing both IDs. A listing guarantees neither stock nor a purchase.

Close F6, enter the exact vendor ID from the directory, leave text focus and click **Check at this vendor**. The private check sends the kept product first and the selected product second. It leaves both totals alone and creates no quote. Changing page, target or language clears the vendor field. Entering an ID alone sends nothing.

Choose **Open food controls** for a local shortcut to Needs in the Inventory guide. The button calls `CityGuide.OpenNeeds()` only on a click while the guide is idle. It leaves the fruit selection alone and sends no checklist, preview or consumption request. Use the guide’s separate controls for any further action.

Choose **Open food picker** to jump directly to **Choose food** in an idle guide. `CityGuide.OpenFoodPicker()` leaves the sample’s apple or pear selection in the sample. Click **Choose food** in the guide to fetch held food. Selecting an item, previewing it and confirming use are separate actions. Opening the picker performs none of them.

### Choose a collection goal

For a custom layout, call `AddGoalButtons` on the same browser with your button binder. Click **Goals page 1** through **Goals page 4** for up to three numbered entries per page. Wait for the private reply and choose only a row it lists. The [operator example](../Products.md#check-a-papermill-collection) defines just one goal. Installing Orchard Tray alone adds none.

For example, on a host with five goals, **Goals page 2** lists goals 4 and 5. **Select row 2** sets `SelectedGoal` to 5 locally. **Read selected goal** requests checklist 5 in the current language. Choosing another directory page clears the goal selection and leaves the inventory page, filter and fruit alone. Only the host can confirm which goals are available.

Click **Open selected sources** to focus **Find sources** for that goal in an idle Inventory guide. Without a selection the click does nothing. The shortcut calls `CityGuide.TryOpenCollectionSources( index )` and sends no request. Click **Find sources** separately to ask for operator hints. These hints cannot confirm stock or a price. Tracking requires a separate choice.

To offer a local guide shortcut, bind a separate click to `CityGuide.TryOpenCollection( index )` using the current `SelectedGoal` value when present. It accepts 1–12 and leaves a busy guide or text draft alone. Opening the guide preselects the number without asking the host for a checklist.

### Compare apple value and preview

In `OrchardBrowser`, select **Apple** and click **Check food value** before buying. The button reads the current fruit and language on each click. It sends `foodinfofr orchardtray.apple` for French or `foodinfo orchardtray.apple` for English. Changing the selection or language sends nothing. This check never requests a quote, preview or purchase. A selected pear needs its own approval for a value to be available.

With Needs enabled and both shop and [food approvals](../../Configuration/food-approvals.example.json) in place, compare the private F6 replies at 92/100 fullness.

| Explicit click | Request | Expected result |
| --- | --- | --- |
| **Check apple value** → `CheckAppleValue()` | `foodinfo orchardtray.apple` | With `ShowFoodInfo` enabled, check the base value of 15 points before buying. No apple is required. |
| **Preview held apple** → `PreviewApple()` | `food orchardtray.apple` | With an apple in inventory, check the held count and projected gain of 8 points to reach 100. The reply says “Preview only.” |

Neither request buys or consumes an apple. The SDK methods return whether the ID passed local validation. The host determines availability.

Click **Check my needs** in `OrchardBrowser` for a private status update. The button reads `French` on each click and sends only `needs fr` or `needs`. The original `NeedsActions.RequestStatus()` requests English. Checking status leaves the picker closed and the selected fruit unchanged. Suggestions, previews and use each require their own action.

In `OrchardBrowser`, **Suggest held food** reads `French` at click time and sends only `foodsuggest fr` for French or `foodsuggest` for English. Changing language and opening the picker never request a suggestion. The simpler `OrchardMenu.SuggestHeldFood()` still requests English.

With Inventory and Needs enabled, the host also requires `ShowFoodPicker` and `ShowFoodSuggestion`. Check F6 for a suggested held product and its projected gain, or a message that no suggestion is available. The suggestion can be a different product from the apple. Leave the current selection, pending meal offer and reminder preference alone. Let the player choose whether to preview an item in Inventory.

**A processed preview clears any pending meal offer.** This button cannot create a replacement offer, obtain a receipt or consume an item, even when the operator enables food debits. For a separate consumption test, start a fresh preview in the [built-in inventory flow](../Products.md#optional-food-inventory-example).

## Show the host’s low-fullness threshold

Compile this helper as `OrchardReminder.Server.cs` with the server game code. Keep it outside the data pack. Call `ReadHint` on demand with the current gameplay scene. Clear the hint when it returns null, including before policy load and after reminders become unavailable.

```csharp
using DarkRPNext.Api;

namespace CityExamples;

public static class OrchardReminder
{
	public static string ReadHint( Scene scene )
	{
		return Rp.Needs.TryGetReminderThreshold( scene, out var threshold )
			? $"Optional low-fullness reminders start at {threshold}/100 or below."
			: null;
	}
}
```

The host must enable Needs and `AllowLowFullnessReminder` and set `LowFullnessHint` from 1 to 99. The threshold describes the host policy. It reveals neither a player’s current fullness nor their reminder preference. Reading it leaves both unchanged.

## Choose low-fullness reminders for this session

Call `OrchardMenu.AddFullnessButtons( addButton, () => browser.French )` once per menu with your `OrchardBrowser` instance. Each click reads the current language. For English only, use `OrchardMenu.AddFullnessButtons( addButton )`. Opening the menu or switching languages sends nothing.

**Check fullness reminders** reads the current preference without changing it. **Enable fullness reminders** requests opt-in for this session. **Disable fullness reminders** requests opt-out separately. Wait for the private host reply before showing a change. Never restore the preference automatically on reconnect.

## Resident check-in

Choose **Open activity guide** to focus **Check reminder status** in Jobs without sending a request. If another guide or draft is open, it stays in place.

Call `AddReminderButtons` once per fresh menu. Bind each callback to a player click. **Check reminder status** sends `activitystatus` once to ask privately how much time remains, when available. It leaves the reminder interval alone. **Check in** sends `activity` to acknowledge activity. Never poll for status or check in on the player’s behalf.

If you want to give up a limited seat, choose **Return to Citizen** separately in Jobs. Review the warning and cancel to keep your job, or confirm to ask the host to switch. A successful switch releases your seat and cancels any active courier route. Wait for the host reply. Neither the reminder nor any button in this sample requests a job change.

## Check rest separately from food

Call `AddRestButtons` once per fresh menu and bind each callback to a separate click. **Open rest guide** uses [CityGuide](../../../Code/Roleplay/Api/CityGuide.cs) to jump to the Rest control in Inventory when idle. It leaves an existing guide visit and unsent draft intact. Opening either menu sends no requests.

To check when another pause is available, click **Check rest benefit** once. It sends only `restbenefit`. Read the private reply before deciding whether to rest. An active pause and a wait after the pause are different intervals. During a configured wait you can still rest, but finishing early gives no extra pause. When the wait ends, complete a new rest to earn the next pause. If the host reports benefits disabled, skip this step. Never poll, schedule a restart or assume a benefit was granted.

**Check rest status** asks whether you are resting. Only **Start rest** asks the host to begin. Keep these [ActivityActions](../../../Code/Roleplay/Api/ActivityActions.cs) calls separate so checking status never starts rest.

**Open rest benefit guide** focuses **Rest benefit status** in Inventory when idle. The player must click that control to request a reply.

Click **Start rest**, then **Cancel rest** before completion. Cancellation earns no new benefit. For a second check, start again and stay still until rest completes. Click **Check rest benefit** for a private status reply. This button only asks for information. The host can temporarily pause future fullness drain after uninterrupted rest when both systems and the benefit are enabled. Rest uses no apple and restores no health.
