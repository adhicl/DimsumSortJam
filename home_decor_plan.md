# Home Decor — areas, stages and star budget

Tracks every diorama area: what each purchase adds, what it costs, and how many level wins that
adds up to. Update it whenever an area, stage or price changes, so the star budget stays in step
with the level count.

---

## Star economy

| Rule | Value | Where |
|---|---|---|
| Stars per level won | **1** (tutorial levels included) | `GameSetting.StarsPerWin` |
| Levels in the game | **100** | `Setting.asset` → `maximumLevel` |
| Stars a player can earn | **100** (one per level) | |
| Stars spent so far (all areas below) | **10** | |
| Stars left for future areas | **90** | |

- Stars are granted the moment a level is won (`GameController.CommitMissionProgress`) and saved
  with the win, so killing the app on the win screen keeps them.
- **Old saves:** a save made before stars existed (no `totalStars` key) is back-paid one star per
  level already finished — a player on Level 26 gets 25 stars. Old cloud snapshots
  (`hasStars == false`) are back-paid the same way. See `GameSetting.StarsForFinishedLevels`.
- Stars are only spent on decor (`DecorCatalog.TryBuy`). They can't be bought.
- Tapping decor without enough stars opens **Not Enough Stars** ("You need N more stars to
  unlock X. Win levels to earn stars. Play the next level now?") with a **PLAY** button that
  starts the next level through Home's Play button, lives check included.

---

## Area 1 — Warung Corner  ✅ built

Diorama prefab: `Assets/Prefabs/Scene Objects/HomeDiorama.prefab`
Catalog: `Assets/ScriptObjects/DecorCatalog.asset`

| # | Stage | Decor id | Cost | Total stars | Affordable after | Prefab groups shown | Status |
|---|---|---|---|---|---|---|---|
| 1 | Land with two trees; capybara chef idle in the middle | — (free) | 0 | 0 | start | `Land`, `Chef` | ✅ |
| 2 | Basic gerobak; chef walks behind it and cooks; smoke puffs up | `area1_cart` | 1 | 1 | Level 1 won | `Cart Basic` | ✅ |
| 3 | Round stools with the cat | `area1_stools` | 2 | 3 | Level 3 won | `Rounded Chairs` | ✅ |
| 4 | Long bamboo bench | `area1_bench` | 2 | 5 | Level 5 won | `Long Chair` | ✅ |
| 5 | Deluxe gerobak (striped roof) replaces the basic one; chef hops up onto it | `area1_cart_upgrade` | 3 | 8 | Level 8 won | `Cart Upgrade` (hides `Cart Basic`) | ✅ |
| 6 | String lanterns, flower pots and the standing signboard | `area1_lanterns` | 2 | 10 | Level 10 won | `String Lanterns`, `Flower Pots & Sign` | ✅ |

**Area total: 10 stars → a player who never skips a purchase finishes Area 1 after winning Level 10.**

- [ ] Chest reward when the area is complete (not built yet).
- ✅ When the last built area is complete, the Home decor button shows the next area number with
  "Coming Soon" and a swinging SOON signpost; the popup shows "All decorated! New area coming
  soon." Adding Area 2 to the catalog switches it back to a normal progress button by itself.

---

## Future areas  (planned — fill in as they're designed)

| Area | Theme | Stages | Total stars | Finished after level | Status |
|---|---|---|---|---|---|
| 2 | _tbd_ | | | | ⬜ |
| 3 | _tbd_ | | | | ⬜ |

Budget check: the running total in the last column must stay at or below **100** (the level
count), or the last area can never be finished. Add levels or lower prices if it doesn't.

---

## How decor works (for building the next area)

- **Catalog** (`DecorCatalog.asset`): areas in order; each item has an `id` (the save key —
  **never rename once shipped**), a title, an icon (`Assets/Sprites/Decor/`) and a star cost.
  The current area is the first one with anything left to buy.
- **Diorama** (`HomeDecorDisplay` on the diorama prefab root): each *Piece* maps a decor id to
  the prefab groups it reveals (`roots`), the groups it replaces (`replaces`, e.g. the basic
  cart) and optionally where the chef cooks once it's bought (`chefSpot`). Groups are hidden
  until bought; their direct children drop in one by one when revealed, and replaced groups
  shrink away in a poof first. The editor shows everything, so the diorama can be arranged.
- **Buying** (`DecorPopup`): stars fly from the price into the item, the area bar fills, the
  popup closes itself, then the diorama plays the reveal (drop + squash, yellow flash, pop
  sound per prop; confetti and success sound per stage).
- **Chef**: idles at `Chef Idle Spot` until a piece with a `chefSpot` is owned, then cooks at
  the latest such spot (`Chef Spot Cart Basic`, then `Chef Spot Cart Upgrade`). `Cook Smoke`
  follows the chef, placed by `smokeOffset` in the spot's space. An idle chef walks over before
  the cart lands; a cooking chef waits for the new cart and hops onto it.

To add an area: build its diorama groups, add the area and its items to the catalog, add a
Piece per item on `HomeDecorDisplay`, then add a row to the tables above and re-check the budget.
