# Body armor

Five vests are built in. Each looks different on the player, and everyone sees the one a player wears.

| Item | Name | Tier | Armor | Suggested price | Stock limit |
| --- | --- | --- | --- | --- | --- |
| `drn.vest_hg1` | Soft vest | HG1 | 20 | $300 | 3 |
| `drn.vest_hg2` | Duty vest | HG2 | 40 | $600 | 3 |
| `drn.vest_rf1` | Plate carrier | RF1 | 60 | $1,200 | 2 |
| `drn.vest_rf2` | Heavy carrier | RF2 | 80 | $2,000 | 2 |
| `drn.vest_rf3` | Assault armor | RF3 | 100 | $3,500 | 1 |

- **Selling them.** With no `darkrp/shop-prices.json` the vests are sold at the prices above. Any price file replaces all defaults: add the lines you want from `shop-prices.armor.json` to it, and the food lines from `shop-prices.survival.json`.
- **When it shows.** While the vest is equipped in the armor slot, also when it is worn through (0 points). It comes off when it is unequipped, dropped, lost, or no longer allowed, and on death; the corpse keeps it.
- **Addon vests.** Any registered item in the armor slot shows a vest. Its `ArmorTier` picks the look; without one its points do: up to 20, 40, 60, 80 and 100.
- **Which players.** One model per level fits every human body, male or female, and all skins. A wider cut is used over jackets, coats, hoodies, heavy knitwear and full outfits, and a third one over the padded Santa jacket. A custom player model whose torso bones are missing or in other places shows no vest; the armor still protects. An avatar's own vest or apron is hidden while armor is worn.
