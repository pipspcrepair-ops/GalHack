# Prototype: ship handling

Proves that ships can handle like their build with rules simple enough to read off a console: **gamey, not simulationy**. Every vessel shows four numbers (acceleration per direction, turn rate, top speed, lift margin), and flight does exactly what they say. A hover rover, a small fighter and a capital ship fly over one planet, bump into it, crash into it and land on it, all through one small physics module.

## How it works

The handling model is the piece left here. The game flies it through the shared physics module (`shared/Physics`, by way of `prototypes/physics-sandbox/src/Bridges/HandlingBridge.cs`).

| Piece | Where | What it does |
| --- | --- | --- |
| Handling model | `src/Handling/` | Pure C#, no scene nodes. Turns component data into the four numbers, and steps the flight rules one tick at a time. Deterministic. |

Vessels are plain component data behind `IVesselStructure` (thrusters with facing, thrust and mass; gyros; hover engines; landing gear; hull and cargo mass; the blocks they're drawn and collided from). The canonical block-and-component model can implement that interface later and nothing else changes. The three designs are in `src/Handling/VesselDesigns.cs`; part numbers come from the tunables file.

### The rules

Mass is in tonnes and thrust in kN, so thrust / mass reads straight as m/s².

| Rule | How it works |
| --- | --- |
| Thrust | Each thruster pushes along its facing. Acceleration in a direction is that direction's thrust / mass. Bigger thrusters give more per tonne (small 100 kN/t, large 150, capital 200). |
| Turning | Turn rate (°/s) is total gyro torque / mass whatever a ship's size, never below a floor of 12°/s nor over a top of 90. Its weight is felt in the time it takes to gather into its full turn, and as long to come out of it: 0.25 s up to 20 t, longer from there as the cube root of its mass (1.4 s at 3,800 t). An autopilot turns no faster than its gyros can still stop in what is left. Roll is 1.5× faster. Thrusters never add torque, so a lopsided build flies true. |
| Top speed | 70 m/s in air and 200 in space for every ship, whatever its mass. Hover Mode 50 m/s. Thrust can never push total speed past it, even mid-turn. |
| Lift margin | Upward thrust (plus hover lift) minus weight on the planet. Negative means it can't take off, and the console says so before anyone tries. In air, climbing acceleration is lift margin / mass. |
| Flight assist | Always on. Per ship axis the vessel chases stick × top speed. Let go and it brakes with whichever thrusters face the right way (never weaker than 8 m/s²), easing out the last few m/s: smooth, no overshoot. Cruise (C) holds a speed. With the pilot out of the seat (F) the autopilot holds course. Assist never turns the ship: a flying vessel keeps whatever attitude the pilot leaves it in, in air and in space (no horizon assist, no self-levelling). |
| Boost | Shift: 1.5× thrust for 1.5 s, then a 4 s cooldown. Never raises top speed. |
| Bumps | Contacts slide along and glance off (restitution 0.2). Below 8 m/s closing speed: no damage, ever. |
| Damage | mass × (closing speed − 8)² × 0.001, at the contact point. Ramming uses the reduced mass m₁m₂/(m₁+m₂) and both sides take it. Hull points = 4 per tonne of hull. A ship with none left loses power and falls as a wreck. |
| Craters | Ground hits over 25 m/s blast a crater of 2 × ∛(energy in MJ) metres, capped at 14 m. Visual only (decal, rim, debris). |
| Atmosphere | One altitude switch at 600 m: above it there's no weight and space top speeds apply, and the sky fades to stars. |

**Hover vessels** hold ride height (1.5 m small engines, 3 m large) with a velocity servo, not a spring. Each engine probes straight down for ground or water. The servo's target climb rate is the ground's own rise rate from the probe normals, plus a gain times the height error, within fixed acceleration limits. It tracks bumps tightly and can't oscillate. Look-ahead probes along the direction of travel lift the vessel early for any rise sharper than the slope it's already on (a rock step), and refuse slopes steeper than 30°. Over water the probes see the surface, so it rides at full height and never sinks. Tilt follows the ground normal and settles at 6/s, so a knock is gone within a second. Space hops.

**Landing gear** drops by itself below 15 m when slower than 20 m/s and comes up again past them (with hysteresis). There is no button. Each foot is a stiff, probe-based suspension. A ship on its gear, slower than 3 m/s and with hands off for 0.3 s, settles level over 0.5 s, raises `Landed` and stops simulating (zero cost). Thrust wakes it (`LiftedOff`), unless it's too heavy: then the console says by how much.

### The vessels

| | Sand Flea (hover) | Kestrel (small) | Atlas (capital) |
| --- | --- | --- | --- |
| Mass | 8.2 t | 33.7 t | 970 t |
| Accel fwd / back / up / side | 12.2 / 6.1 / hover / 6.1 | 17.8 / 17.8 / 17.8 / 8.9 | 9.9 / 4.9 / 12.4 / 0.6 |
| Turn | 73°/s | 53°/s | 12°/s (floor; gyros give 10.3) |
| Top speed | 50 | 70 air / 200 space | 70 air / 200 space |
| Lift margin | +80 kN (8 t spare) | +270 kN (28 t spare) | +2494 kN (254 t spare) |

The Kestrel is the first ship a player flies, so it's forgiving: two chin retros stop it from 70 m/s in 4.8 s, and its wingtip jets jink it 50 m sideways (67 m boosted) in the 3.3 s a 300 m/s capital shot takes to cross 1000 m.

## Tunables

Every number lives in [`data/handling.json`](data/handling.json), with a note per section saying what each one means: the planet (gravity, atmosphere ceiling), top speeds by mode, turning (floor, top, roll factor, the time to gather), assist (brake floor, ease rate, cruise), boost and the parts catalogue (thrust and mass per thruster size, gyro torque, hover lift and ride height, gear length).

## Test it

```powershell
.\tools\test.ps1 -Project prototypes/ship-handling -Scene res://tests/HandlingTest.tscn
```

Runs `tests/HandlingTest.tscn` headless and exits 0 or 1. It checks the pure model:
- acceleration is thrust / mass on all six axes; doubling the mass halves it and leaves top speed alone; in flight it really accelerates at its number
- turn rate is torque / mass, with the floor for the capital ship, and it really turns at that rate
- a lopsided build has the same numbers and full thrust adds zero spin
- a ship turns as fast as its gyros give, up to one top rate; a heavier one takes longer to gather and as long to come out; a second gyro adds what the console says it would; an autopilot's half turn ends on its heading
- top speeds are right whatever the mass, air is below space, and neither full boost nor hard turns at full boost ever pass them
- let go at top speed and each vessel stops within the expected time, with no overshoot
- boost is ×1.5, lasts its duration, is refused during its cooldown and fires again after
- lift margin is correct at 0, 3.7, 9.8 and 24 m/s²; an overloaded ship gets the console warning and sinks at its deficit
- the autopilot holds course, cruise holds speed, and nothing re-orients a flying vessel: a fighter left banked or pitched stays at that attitude for 10 s, in air and in space
- jink: the fighter strafes more than its own length while a 300 m/s shot crosses 1000 m (and a 350 m/s one crosses 800 m)

## Known limits

- **Gamey lift:** weight is cancelled for free whenever lift margin is positive, whatever the ship's attitude, and climbing uses the ship's local up axis. A ship rolled on its side still "climbs" with its belly jets.
