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
  with the win, so killing the app on the win screen keeps them. Each level pays once
  (`GameSetting.TryGrantWinStars`, save key `starredLevel`): replaying a level after quitting on
  the win screen doesn't pay again.
- **End of a level** (`WinPopup`, one screen; the top with the coin pill and the "Level N
  Complete!" ribbon stays up): confetti → the collection in the middle (`CollectionProgressPanel`;
  full bars pay their coins into the pill by themselves, then it moves on after a moment; skipped
  if the level moved no jajanan) → the rewards (coins and the
  star, with the double-coins ad) → always back to **Home**, where the coins and the star fly
  from the middle of the screen into their pills (`HomeScene.FlyReward`). The coins are saved
  when the reward is claimed; Home only animates them. The story and the rate prompt wait for
  the fly-in.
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

## Story (`StoryBook.asset` + `StoryChat` on Home)

Spirit Bao, the little spirit who watches over the park, talks to the player in a message card
under Home's top bar, guiding them to build Chef Capy's stall. Each line shows "typing"
dots and then arrives; tapping the card skips ahead. After the last line a button does the
beat's action. Lines pause while a popup covers the card.

**Edit everything in `Assets/ScriptObjects/StoryBook.asset`** (Inspector): the speaker's name
and portrait, then a list of beats. A beat is told once, the first time Home finds it due, and
is saved as seen when its button is pressed.

| Field | Meaning |
|---|---|
| `id` | Save key. Never rename after release. |
| `minLevelsWon` / `maxLevelsWon` | Levels won needed (max -1 = no limit). |
| `needsDecor` | All of these must be owned. |
| `untilDecor` | Skipped once all of these are owned (old news). |
| `messages` | Lines, shown one after another. |
| `buttonLabel`, `action` | `Close`, `PlayNextLevel`, `OpenDecor`, or `OpenDecorOrPlay` (opens the shop if something on offer is affordable, otherwise plays the next level). |
| `unlocksDecor` | Decor offered in the shop once this beat's conditions hold. Decor no beat mentions is always offered: the normal flow, used after the story. |

Area 1 story:

| # | Beat id | When | Says (short) | Button | Unlocks |
|---|---|---|---|---|---|
| 1 | `welcome` | 0 levels won, no cart | Welcome! We need a cart, so let's earn stars | Let's start! → next level | — |
| 2 | `setup_cart` | 1+ levels won, no cart | First stars! Let's set up our cart | Set up cart → shop | Basic cart |
| 3 | `add_seats` | owns cart, stools/bench not both owned | Customers are coming; how about seats? | Sounds good! → shop or play | Stools, bench |
| 4 | `upgrade_stall` | owns stools + bench, upgrade/lanterns not both owned | Let's upgrade the stall and add lanterns | Let's do it! → shop or play | Deluxe cart, lanterns |
| 5 | `area1_done` | owns all 5 | Wonderful! New area coming soon | Yay! | — |

- **Flow change:** every run starts on **Home**, and every won level returns there (no more
  chaining from one tutorial straight into the next), so story beats can play between levels.
- While the story still has decor locked, the decor shop shows "Win levels to unlock new decor
  for Chef Capy!".
- Old saves fall into the right beat by what they own; e.g. Level 25 with no decor gets
  `setup_cart`.

## Customers (`HomeCustomers` on the diorama root)

One or two animal customers visit at a time and pop in and out at the island's front edges.

| Decor owned | What customers do |
|---|---|
| Nothing (land only) | Stroll between a few spots, look around, leave |
| A cart (chef cooking) | Walk to `Order Spot`, bob while ordering; the chef plays GiveItem, the customer plays Receive and a pink heart floats up (bubble sound); then leave |
| Bench | After ordering, usually (75%) sit on a free bench seat (`Seat 1`/`Seat 2` under the bench mesh) for 4–7 s, then leave |

- Spots live under `Customer Spots` (entries, stroll points, order spot). Customers walk around
  whatever props are out, using their bounds, and only pick spots they can reach. Some side
  spots get boxed in once stools and the bench are out, so they are used only in early stages.
- Models: `Assets/Prefabs/Scene Objects/Customers/`. Each needs an Animator with the states
  `Idle`, `Walk`, `Receive` and `Sit` (`Customer_Capybara.controller`).
- [x] Capybara, duck and panda customers, each with Idle, Walk, ReceiveItem and Sit clips.
  The duck and panda use override controllers (`Customer_Duck/Panda.overrideController`) on
  the capybara's controller; their matte materials are in `Assets/3D Mesh/Materials`.
- Sit clips lift the body as if on a chair (~0.27–0.35 above the feet). `HomeCustomers`
  measures each animal's lift from its sit clip and lowers it onto the seat, so seat spots sit
  on the seat surface and new animals need no tuning.

To add an area: build its diorama groups, add the area and its items to the catalog, add a
Piece per item on `HomeDecorDisplay`, then add a row to the tables above and re-check the budget.
