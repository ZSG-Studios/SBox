# Courier run distances

The optional server policy `darkrp/courier-run.json` defines an ordered sequence of minimum route distances. The [example](courier-run.example.json) starts disabled. In a private test copy, set `Enabled` to `true` to expose the sequence to the server. Loading this file alone starts no run.

| Leg | Minimum distance in game units |
| --- | ---: |
| 1 | 300 |
| 2 | 600 |
| 3 | 450 |

For the second leg, a route of 600 units meets the minimum and 599 falls short. The third leg has its own lower minimum. Repeated distances are allowed. The normal delivery maximum remains 900 units.

Omitting `MaximumDistances` gives every leg a maximum of 900. The disabled [short then long example](courier-run.short-long.example.json) pairs the first minimum with 450 and the second with 900. The first leg accepts 300–450 units and the second accepts 700–900 units, including both endpoints. A distance of 451 exceeds the first limit.

If supplied, `MaximumDistances` must have one entry per minimum in the same order. The server rejects any maximum below its matching minimum, even when disabled. Equal values specify an exact distance.

Use 2–6 whole numbers from 300 through 900 in `MinimumDistances`. The list is required when enabled and validated whenever present. Use each exact field name once. The [schema](courier-run.schema.json) checks the bounds. The server also rejects decimal and exponent forms such as `300.0` and `3e2`.

The [personal best example](courier-run.timed.example.json) starts disabled. Set `Enabled` to `true` in the test copy to opt into timing the fastest completed run for the current session. `TrackPersonalBest` defaults to `false` and has no effect while runs are disabled. It adds no deadline or payout.

The [timed challenge](courier-challenge.schema.json) sets a delivery count and a time limit separately. Run distances change neither that deadline nor the [ordinary Courier job](BuiltinJobs.md), its minimum travel time or its pay.

A missing first file or `{}` leaves the run disabled. After a successful load, deletion or an invalid edit fails the reload and retains the last accepted policy. Restore the previous file or load `{}` to clear the sequence. A failed read must leave ordinary deliveries available under their existing job rules.
