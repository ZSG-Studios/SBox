# Salary tax policy

The optional dedicated server file `darkrp/salary-tax.json` under `FileSystem.Data` contains one rate for calculating hypothetical salary breakdowns. It defaults to zero. The private [salary preview](Salaries.md) shows gross, tax, net and interval through `rp_salary`. The preview never changes a balance. The current game loop does not schedule salary payments, even when the salary policy stores `PayAutomatically` as `true`.

Use the [12.5% example](salary-tax.example.json), [zero reset](salary-tax.empty.json) and [schema](salary-tax.schema.json). The only optional key is `RateBasisPoints`. Use a plain integer from 0 through 10,000. Each 100 basis points equals 1%. For 12.5%, enter `1250`. The maximum `10000` means 100%. Extra or repeated keys, quoted values, decimals and exponent notation fail validation.

## Calculation

Tax is the whole-unit floor of `gross × RateBasisPoints / 10000`. The server widens the product to a 64-bit integer before division and subtracts tax from gross to get net. It never rounds net independently.

The currency columns show whole dollars for one salary interval. The rate applies to the gross amount once, regardless of interval length.

| Gross | Basis points | Tax | Net |
| ---: | ---: | ---: | ---: |
| 25 | 0 | 0 | 25 |
| 25 | 1,250 | 3 | 22 |
| 40 | 1,250 | 5 | 35 |
| 50 | 1,250 | 6 | 44 |
| 1,000,000 | 10,000 | 1,000,000 | 0 |

To reproduce these calculations from two local policy files, follow the [offline salary preview](Salaries.md#preview-one-interval-offline).

## Integration and recovery

Run `rp_salaries_reload` on the dedicated host to validate salary and tax together. Initially, an absent tax file means zero tax. A malformed first file makes previews unavailable. Later failures retain both previous settings, including when a previously loaded file disappears. Follow the [paired reload diagnostics](Salaries.md#troubleshoot-a-rejected-pair) and retry. A rejected rate also leaves the previous salary opt-in unchanged. Tax settings alone cannot enable automatic payments. To reset only tax, keep salaries valid, write `{}` to `darkrp/salary-tax.json` and reload. To remove all quotes instead, use `{}` in `darkrp/salaries.json`.

For QA, follow the [Citizen preview check](Salaries.md#check-a-player-preview) with 1,250 basis points. Expect $25 gross, $3 tax and $22 net for a 300-second interval. Change `drn.citizen` to 40 in `Amounts` and set `RateBasisPoints` to `10001`. Reload and confirm the previous breakdown survives. Repeat with the tax file removed. Restore it with `{}` and reload. Run `rp_salary` again as Citizen and expect $40 gross, $0 tax and $40 net.
