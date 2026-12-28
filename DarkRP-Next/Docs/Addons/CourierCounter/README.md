# Count courier notifications

Copy [CourierCounter.Server.cs](CourierCounter.Server.cs) into a private server source build with the game's global Sandbox imports and [delivery API](../../../Code/Roleplay/Api/DeliveryEvents.Server.cs). Keep the server suffix. The file has no automatic startup. Use a trusted owner on the dedicated game thread for all calls.

1. Keep one `CityExamples.CourierCounter` instance on the owner. Once the active scene has a manager, call `counter.TryBind(scene)`. Read `counter.Count` only after a successful bind. Each observed delivery increments the total once. The callback ignores the event payload.
2. Rebind after a manager or scene replacement, even if the scene object stayed the same. Every bind attempt on a live instance first releases its old subscription and resets the total. A failed attempt leaves it detached. Check the current scene, dedicated context and manager before trying again.
3. The scene's delivery stream accepts one `couriercounter.total` listener. A second owner gets `false`. Keep the original owner or explicitly dispose it before retrying the second. Use a distinct stable ID for an independent listener.
4. Call `counter.Dispose()` before teardown or hot reload. Repeated disposal is safe. The final total stops changing and the instance cannot bind again. Create a fresh instance for a new lifetime.

**Offline check.** In a private simulation, bind twice, deliver once and expect one. Switch scenes and rebind. Expect zero after a notification on the old stream and one after a notification on the new stream. Dispose and verify the count stays at one.

Notifications are transient. Gaps during startup, rebind or shutdown have no replay. The counter tracks callbacks, performs no deduplication and has no durable state. It cannot establish delivery history or reconcile rewards. Keep the total private.

## Read the current challenge rules

Compile the counter with [the challenge API](../../../Code/Roleplay/Api/CourierChallenges.Server.cs). Call `CityExamples.CourierCounter.ReadChallengeRules( scene, french: true )` on demand for French or omit the language argument for English. No counter subscription is needed. Clear the display on a null result, including when the rules are absent or disabled, the scene has changed or its manager is gone.

The pace includes pickup and travel time from the start of the challenge. Divide the duration by the delivery target. The average must stay strictly below that limit because a delivery at the deadline is too late. For three deliveries in 300 seconds the sample suggests at most 99.99 seconds per delivery. It rounds down to the largest safe hundredth, including when the division is exact.

The retry delay runs from the last successful start. At exactly that interval the delay has elapsed, but the host still checks the role, current route and active challenge. Zero means no extra delay. This display cannot determine eligibility. Use the private status button for personal progress or remaining wait. Reading the rules never starts a route or challenge.

## Ask for my shift summary

Compile this client example with [CourierActions](../../../Code/Roleplay/Api/CourierActions.cs). It works independently of the server counter. Create one `CourierMenu` when the connected player opens the menu. Bind `MyShift` to **My shift** and each challenge method to its own button. Pass the current language choice on each click. Opening or redrawing the menu sends nothing.

```csharp
#if !SERVER
using System;
using Sandbox;
using DarkRPNext.Api;

namespace CityExamples;

public sealed class CourierMenu : IDisposable
{
	private readonly Connection local = Connection.Local;
	private readonly GameManager manager = GameManager.Current;
	private bool closed;

	private bool Current => !closed && local is { IsActive: true } && ReferenceEquals( local, Connection.Local )
		&& manager is not null && manager == GameManager.Current && manager.Scene == Game.ActiveScene;

	public void MyShift()
	{
		if ( Current ) CourierActions.RequestShiftSummary();
	}

	public void Seats()
	{
		if ( Current ) CourierActions.RequestSeats();
	}

	public void WatchOpening( bool french )
	{
		if ( Current ) CourierActions.RequestOpeningAlert( french );
	}

	public void AlertStatus( bool french )
	{
		if ( Current ) CourierActions.RequestOpeningAlertStatus( french );
	}

	public void CancelAlert( bool french )
	{
		if ( Current ) CourierActions.CancelOpeningAlert( french );
	}

	public void RunRules( bool french )
	{
		if ( Current ) CourierActions.RequestRunRules( french );
	}

	public void RunBest( bool french )
	{
		if ( Current ) CourierActions.RequestRunBest( french );
	}

	public void StartRun( bool french )
	{
		if ( Current ) CourierActions.StartRun( french );
	}

	public void RunStatus( bool french )
	{
		if ( Current ) CourierActions.RequestRunStatus( french );
	}

	public void CancelRun( bool french )
	{
		if ( Current ) CourierActions.CancelRun( french );
	}

	public void ChallengeRules( bool french )
	{
		if ( Current ) CourierActions.RequestChallengeRules( french );
	}

	public void ChallengeStatus( bool french )
	{
		if ( Current ) CourierActions.RequestChallengeStatus( french );
	}

	public void ParcelTiming( bool french )
	{
		if ( Current ) CourierActions.RequestTiming( french );
	}

	public void StartChallenge( bool french )
	{
		if ( Current ) CourierActions.RequestChallengeStart( french );
	}

	public void CancelChallenge( bool french )
	{
		if ( Current ) CourierActions.RequestChallengeCancel( french );
	}

	public void Dispose() => closed = true;
}
#endif
```

After **My shift**, check the private F6 reply for successful deliveries and earnings since joining. The host supplies the totals. The client keeps no delivery history and never polls. Reconnecting starts a new shift.

## Check seats or request an opening alert

Include the [seat lookup](../../../Code/Roleplay/Api/CourierActions.Seats.cs) alongside CourierActions. Bind **Courier seats** to `Seats` for current occupancy. Beside it, bind **Notify me**, **Alert status** and **Cancel alert** separately to `WatchOpening`, `AlertStatus` and `CancelAlert`. Pass `true` for French or `false` for English on each alert click.

Checking seats or status leaves the alert unchanged. Check the private host reply after each request. An alert never reserves a seat or joins the job. The player must apply separately.

## Request a distance run

Bind **My personal record** to `RunBest` on its own button. Pass `true` for French or `false` for English when clicked. Check the private reply for the caller’s record. This click never starts a run or asks for current progress. Detach the button and dispose the menu on close or disconnect. Bind a new menu after reconnect.

Bind **Distance run rules** to `RunRules`. Before starting, click it once and check the private F6 reply for the distance ranges. The click asks only for rules. Opening the menu sends nothing, and receiving the reply never starts a run or requests progress.

Bind **Start distance run**, **Run progress** and **Cancel run** to `StartRun`, `RunStatus` and `CancelRun` respectively. Pass `true` for French or `false` for English at each click. Wait for the private reply to learn whether the host accepted the request and what distance the next delivery requires.

Starting a run leaves parcel pickup and timed challenges on their own buttons. Checking progress never starts a run. Cancelling the run sends only `runcancel` or `runcancel fr`. It leaves the parcel and timed challenge alone.

## Request a timed challenge

Include the [timing action](../../../Code/Roleplay/Api/CourierActions.Timing.cs) and bind **Parcel timing** or **Temps de trajet** beside **Challenge status** to `ParcelTiming`. Pass the current language on each click. Check F6 for the configured travel minimum before pickup or a message that Courier or deliveries are disabled. With a parcel, the reply uses that route’s original deadline. The travel minimum can elapse while delivery requirements remain unmet. The read never starts, completes or cancels a delivery. Click again for a fresh reading.

Before selecting a role, click **Challenge rules** and check the private F6 reply. This reads the host’s rules without applying for Courier, requesting a route or starting a challenge. A rules reply does not establish personal eligibility. Keep **Start challenge** on its own click.

Choose **Challenge status** to read progress. To participate, choose **Start challenge** as a Courier before picking up a delivery. Wait for the private host reply, then request a route separately. **Cancel challenge** leaves the current route alone. The challenge grants no bonus. Pass `true` for a French reply or `false` for English.

Detach the click handlers and dispose the menu when it closes or the session ends. Create a fresh menu after reconnect or a manager change. A delayed click on the retired menu must send nothing, even if the same account rejoins.
