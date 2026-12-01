# Prototype: weather and wind

Proves that GalHack's weather can be a strong sense of place and a real force in play, while staying cheap, deterministic and fair: forecast before it arrives, warned when it's dangerous, and never a silent killer. The slice compiles the model, the force module and the glue in; it draws the weather itself (`prototypes/slice/src/Surface/SurfaceWeather.cs`).

## What it proves

- **A pure, deterministic weather model.** `src/Model` is plain C# with no scene nodes. Weather states and planet archetypes are data (`data/weather.json`, with a schema). The timeline is generated from a seed and always known well ahead, so a forecast is just a look at segments that haven't started yet. Conditions at any moment are a pure function of the timeline: a smoothstep blend from one weather to the next, stretched so no parameter ever changes faster than its data-defined rate. Hazards (lightning, falling debris, tornadoes) draw from a second random stream, so where the player walks never changes what weather comes next.
- **Weather that matters.** Each state sets temperature, visibility, solar output, wind, movement speed, suit exposure and a creature-activity hint. Rain leaves the ground wet, snow settles and melts, dust storms leave a coat of dust.
- **Lightning and burning debris with no lead-up.** A strike lands the moment it is rolled, on whatever is highest within 70 m. Nothing glows, charges, counts down or shows on the visor first. Get low and the strike goes elsewhere.
- **Tornadoes that lift and fling, but never kill.** A funnel lowers out of the cloud base for 14 s before touchdown, roars from about 700 m, and drags the wind round toward it before it can catch you. Inside, a caught body is carried up and around, then let go. The fall that follows a fling can't take the player below 15% health; that floor belongs to the tornado, and an ordinary fall has no such cap.
- **One small force module.** `src/Forces` applies wind (plain drag, ½ρ·CdA·|v|·v) and vortex forces to anything that implements `IForceBody`. It knows nothing about weather; `src/Glue.cs` is the only place the two meet. Acceleration is force over mass, so a 280 kg skiff strains in the wind while a 6.5 t rover doesn't move.
- **Cheap.** A weather tick costs about 3 µs and a force tick about 1 µs per body, and ticking allocates nothing.

## Test it

```powershell
.\tools\test.ps1 -Project prototypes/weather -Scene res://tests/WeatherTest.tscn
```

Runs `tests/WeatherTest.tscn` headless and exits 0 or 1. It checks that:

- the same seed gives the same timeline, conditions and hazards over two hours, and another seed doesn't
- every forecast appears at least its lead time ahead, and every severe weather is warned first (7 planets × 3 hours)
- wind acceleration is exactly inverse to mass, and the hover vessel drifts at least 5× further than the rover
- a body at a tornado's base is caught, rises, orbits and is let go; the rover is lifted far less
- a tornado is never silent: the visor warns, the funnel shows, the roar is audible and the wind swings round, each well before it arrives
- a fling and its landing never take you below the floor, from full, low or very low health, while the same fall without a fling can kill
- no lightning or burning-debris hit has any telegraph (no hazard to see, no visor warning), every one still deals its full damage, and a player in the open is hit rarely enough to survive a storm; hits are never reduced and can kill
- lightning hits the highest point in its radius, and moves to you if you're the highest thing around
- each weather sets its own temperature, visibility, solar output, wind and creature hint
- no parameter changes faster than its max rate, even when weather is forced every 9 s mid-transition
- the tick cost (printed), within budget

## How it fits together

| Piece | Where | Knows about |
| --- | --- | --- |
| Weather model | `src/Model` | Data only. Plain C#, no nodes |
| Force module | `src/Forces` | `IForceBody` and vortex volumes. Plain C#, no nodes |
| Glue | `src/Glue.cs` | Both: copies tornadoes into the force module |

## Known limits

- Clouds are a flat noise layer, not volumes.
- Time is compressed: a monsoon's "days of downpour" last six to ten minutes.
