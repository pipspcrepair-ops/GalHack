# Prototype: survival vitals

Proves that GalHack's survival can be light pressure, never chores: six vitals, replicator feeding and death, all driven by data, with every hazard flashing on the visor before it costs health.

## What it proves

- **Warned, never silent.** Exposure vitals (body temperature, radiation, breath) lag behind the environment on purpose, and the lag is the warning: a vital crosses its warning line and flashes amber, and only seconds later crosses the line where health drains (cold and heat give 10 s, radiation 5 s, holding your breath 12 s). Falls flash IMPACT once you're falling faster than a safe landing, and only a fall the visor flashed for can hurt. Lava flashes 12 m from the pool's edge. The visor's edges also frost over, shimmer with heat, tint green or darken, so you feel a hazard before you read a number.
- **Harm stops when the cause does.** There are no ailments: no injuries, illnesses or anything else that lingers. Health drains only while the cause is still there, so stepping out of the cold stops harm on the very next tick while body temperature recovers. A test scans every code and data file, type, member and enum value to keep it that way.
- **No damage cap in vitals.** A hit takes what it takes; armor softens hits and falls. Fairness against hostiles (warning shots, inaccuracy at range) belongs in combat code.
- **Light pressure in a condensed early game.** An experienced player should reach a small vessel in 1 to 2 hours. Tuned so 90 minutes of mixed walking, running, sprinting and mining costs two feeds at the survival replicator and no health.
- **Replicators instead of farming.** Every tier feeds you straight to full, at a cost in organics and energy proportional to your hunger; higher tiers get more from each kilogram.
- **Vitals only (root-fix T2.3).** The sim holds one body's vitals and worn gear, nothing else. What a sleeper carries is the game's pack, and what they use (a replicator, a bag) is the world's: an action that needs one is given it. The game drops the bag at death and plugs in air from the pack when the sim asks for it.
- **No death spiral.** You wake at full health with at least half your food. Worn armor loses 10% durability.
- **Deterministic.** The same seed and the same inputs give exactly the same result, bit for bit. Weather is a hash of the seed and the time, never a stateful random stream.

## How it's built

`src/Model/` is plain C# with no engine types: vitals, exposure, armor and replicator feeding. `SurvivalSim` is its single entry point. The slice compiles it in; the tests drive it without a scene.

## Data files

Every number lives in `data/`. The model never hard-codes a rate, and unknown fields are an error, so a typo fails loudly.

| File | What's in it |
| --- | --- |
| `vitals.json` | Maxima, drain and restore rates, warning and harm lines for health, food, stamina, oxygen, body temperature and radiation; falls, lava, the death drop setting (read by the game's death path) and durability loss, movement speeds and mining |
| `armor.json` | Light, medium, heavy and epic heavy suits (2, 3, 4 and 0 booster slots) and the eight boosters, as modifier sets |
| `food.json` | The three replicator tiers with their efficiency, and the survival replicator's energy per unit of fuel |
| `planet.json` | Climate, day and night swing, seeded weather, hazard zones, breathable rooms and cockpits, and the start |

## Test it

```powershell
.\tools\test.ps1 -Project prototypes/survival-vitals -Scene res://tests/VitalsTest.tscn
```

`tests/VitalsTest.tscn` exits 0 if every check passes and 1 if any fails. It checks:
- food drain walking, running, sprinting and mining against the data; stamina running dry costs no health; at zero food health drains and healing is blocked
- every timed hazard (food, suit oxygen, holding your breath, cold, heat, radiation) flashes at least 3 s before health drains; lava flashes 12 m out; falls flash before the landing hurts, and a 4 m drop does neither
- the frozen valley harms a light suit only once body temperature leaves the comfort band, an insulation booster makes it harmless by day and by night, and stepping out stops harm on the next tick
- radiation above 5 RAD drains health, a radiation booster cuts it, and just below the line nothing is lost
- suit oxygen drains with the helmet on in no air (half as fast in thin air), not at all in breathable air, refills to exactly full in a room and in a cockpit; the helmet seals by itself, and low suit air in no air asks for air to be plugged in, which never overfills
- feeding costs in proportion to hunger, higher tiers cost less, a short supply feeds part way, and with no fuel nothing is fed or taken
- no lingering-condition words in any code or data file, type, member or enum value
- death where you fell, then waking at full health with food, armor losing durability
- vitals don't cap a hit, and armor softens it
- the same seed and inputs give a bit-identical 25-minute trace; another seed gives other weather
- 90 minutes of condensed early game costs two feeds and no health

## Known limits

- Heaters, coolers, drinks, showers, water, the immunity shot and melee stamina costs are not in yet.
- Days are 12 minutes long so the cycle shows in a short session; a real day length is a data change.
- Exports need `data/*.json` added to the export filter.
- Single player only. The model is deterministic and has no engine state, ready for a server to own it.
