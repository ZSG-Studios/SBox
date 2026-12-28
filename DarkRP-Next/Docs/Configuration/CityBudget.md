# City budget: `darkrp/city-budget.json`

Business role. The keys are read by [CityBudgetPolicy.Server.cs](../../Code/Roleplay/Configuration/CityBudgetPolicy.Server.cs).
Businesses themselves are set in [Business.md](Business.md).

The city treasury collects the sales tax and the markup NPCs charge in unowned stores. Each pay tick it pays the
budget lines: money for public services such as police, City Hall, the hospital and EMS. The elected Mayor sets
the tax and the lines from the City page, within the limits below. Until a Mayor sets a budget, `DefaultLines` apply.

## Loading

- The file lives in the server's data folder as `darkrp/city-budget.json`. With no file, the defaults below apply.
- Every key is optional. Unknown keys, duplicate keys and out-of-range values reject the whole file. The server then keeps its current settings and logs why.
- `rp_business_reload` (server console, admin) reloads this file together with `darkrp/business.json`.
- Deleting the file after a custom one was loaded is refused. Save `{}` to go back to the defaults.

## Keys

| Key | Default | Range | Meaning |
|---|---|---|---|
| `SalesTaxPercent` | `0` | 0–100 | The sales tax before a Mayor changes it. It must be between `TaxMin` and `TaxMax`. |
| `TaxMin` | `0` | 0–100 | The lowest tax a Mayor may set. |
| `TaxMax` | `20` | 0–100 | The highest tax a Mayor may set. |
| `MaxLinePerTick` | `5000` | 0–10,000,000 | The most one budget line may pay per tick. |
| `MaxLines` | `16` | 0–64 | The most lines a budget may hold. `DefaultLines` must fit. |
| `OpeningTreasury` | `25000` | 0–10,000,000 | Money the treasury starts with. It is granted once, and journaled, the first time the treasury is read. |
| `ResetOnNewMayor` | `true` | true/false | A Mayor's budget ends with their term. The defaults then apply again until the next Mayor sets theirs. |
| `RewardsDailyCap` | `2000` | 0–RewardsDailyCapMax | The most the treasury pays in prize, event and challenge rewards (Activities) per UTC day, when the budget in force has no `city.rewards` line. |
| `RewardsDailyCapMax` | `5000` | 0–10,000,000 | The highest daily rewards cap a Mayor may set. The Mayor sets it as the budget line `city.rewards` ("Prize and event rewards (daily cap)"), whose amount is a daily cap, not funding; `DefaultLines` may also hold `city.rewards`. |
| `MaxSalary` | `1000` | 0–100,000 | The highest public salary per pay a Mayor may give one city department role (a `wage:` line). |
| `MaxSalaryLines` | `48` | 0–256 | Most salary lines a budget may hold. They don't count toward `MaxLines`. |
| `DefaultLines` | see below | object | Maps a target to an amount per tick. |

A budget target is one of:
- one business id, such as `drn.hospital`;
- a whole group: `group:store`, `group:medical`, `group:service` or `group:government` (lowercase);
- `city.rewards`, the daily rewards cap;
- a public salary, `wage:<department id>/<role id>` such as `wage:drn.police/officer`: the wage per pay that role earns at that city department, instead of the role's own wage. It is not funding; the department pays it from its account as usual. Without a line, the role's own wage applies. A Mayor's salaries end with their term like the rest of their budget, apply from the next pay, and every change is in the public budget log.

Each target may appear only once.

Default lines per tick:

| Target | Amount |
|---|---|
| `drn.police` | 600 |
| `drn.cityhall` | 250 |
| `drn.hospital` | 400 |
| `drn.ems` | 300 |

## Example

[city-budget.example.json](city-budget.example.json) starts with a 5 % tax, which a Mayor can move between 0 and 15 %. It funds all medical businesses as one line:

```json
{
  "SalesTaxPercent": 5,
  "TaxMax": 15,
  "OpeningTreasury": 50000,
  "DefaultLines": { "drn.police": 800, "drn.cityhall": 250, "group:medical": 700 }
}
```

To check a change, run `rp_business_reload` and read the server log.
