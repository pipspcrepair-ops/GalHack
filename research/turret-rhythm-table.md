# Each ship weapon's role, gimmick and rhythm of fire: the designer's proposal (7g, F58)

For the owner, 21 Dec 2026. It follows decisions.md "Each turret fires in its own rhythm" and the study research/turret-fire-rhythm-study.md, whose sources (F1 to F15) are cited by number.
- Every figure is ours; the sources are references only.
- Damage per round stays Empyrion's (design section 15), except where the owner settled a change: the minigun and the fixed Gatling fire at half damage a round (21 Dec).
- Already settled, kept as is:
  - minigun and fixed Gatling 600 a minute at half damage;
  - plasma charges 0.5 s, glowing;
  - no wind-up on turning;
  - hostile turrets have no guaranteed misses (each type gets its own inaccuracy value, proposed here) and keep the 2 s accuracy ramp.

**Progression, not a damage ladder.** Each weapon opens a new job, or a stronger answer in an old one. The unlock level is today's (blocks.json).

Terms used in the tables:
- **burst:** rounds fired back to back.
- **inside:** the gap between rounds in a burst.
- **pause:** from the end of one burst to the start of the next.
- **charge:** a shown delay before a shot leaves.
- **dps:** round damage times rounds, over time. "Firing" means while it shoots; "sustained" counts the reload. Blast damage is left out, so the weapons compare like for like.

## Fixed guns (the pilot fires them; built first)

| Weapon (unlock) | Role | Gimmick | Rhythm and figures | dps firing / sustained, now → proposed | Sources |
| --- | --- | --- | --- | --- | --- |
| **Gatling gun SV-G** (level 3) | The first gun: dogfights, and strafing people and light craft. | **The hose.** Every round is a tracer, so you walk the stream onto a jinking target. Its rounds are cheap. | Stream, no pauses: 600 a minute at 80 a round (half of 160; settled). The belt goes from 300 to 600 rounds so it still lasts 60 s. Reload 2 s. | 800 / 774 → 800 / 774 (same) | F10, F14, F1 |
| **Rocket launcher SV-R** (level 7) | The first gun that cracks armour and devices: strikes on thrusters and generators. | **The pair.** Two dumb rockets, the second on the first's line. If point defence or a lucky shot kills the first, the second still lands. (weapon-ideas.md already calls it "paired dumb rockets, a double whoosh".) | Pairs: 2 rockets 0.25 s apart, 4 s from pair to pair (the same 30 a minute on average). Magazine 10 (5 pairs), reload 8 s. | 1175 / 839 → 1175 / 839 (same) | F9, F5 |
| **Cannon SV-C** (level 15) | The duelling gun against mid-size vessels: knocks out one chosen device at range. | **The slam.** The most precise and hardest-kicking fixed gun. A slow, bright rail streak you must lead, then a heard breech clank in the gap. | Single shots, as now: 1.5 s apart, magazine 20, reload 4 s. No change. | 1853 / 1636 (same) | F4, F13, F15 |
| **Laser SV-L** (level 20) | Fire without ammo: steady pressure for as long as the capacitors hold. | **Power, not ammo.** Each pulse comes off the capacitors, so firing competes with the shields and the drives for the bank. It fires in triple pulses, so it is not just another stream. | Bursts of 3: 0.1 s inside, 0.85 s pause (1.05 s a cycle, the same 171 a minute on average). Cell 150, "reload" 1 s as a cell cycle. 1.2 MJ a pulse, as now. | 1140 / 1119 → 1140 / 1119 (same) | F11, F12 |

## Turrets (aim and fire by themselves)

| Turret (unlock) | Role | Gimmick | Rhythm and figures | dps firing / sustained, now → proposed | Hostile inaccuracy (proposed, degrees, on top of the 2 s ramp) | Sources |
| --- | --- | --- | --- | --- | --- | --- |
| **Minigun CV-M** (level 5) | The first turret: a base's and a ship's guard against people and small craft. | **The stream.** A wall of tracers that punishes staying in the open, with near-continuous fire (the owner's "very little delays"). | Stream: 600 a minute at 212 a round (settled). Belt from 300 to 600, reload 2 s. | 2125 / 2056 → 2120 / 2051 | 2.5: it sprays, so it is hard on someone moving on foot | F10, F14 |
| **Rocket turret CV-R** (level 12) | Anti-armour from a fixed place: breaks hulls and devices that come within reach. | **The pair**, as the fixed launcher, at turret size. You can read it and shoot it down. | Pairs: 2 rockets 0.4 s apart, 10 s from pair to pair. Magazine 8 (4 pairs), reload 8 s inside the last pause. | 1350 / 1080 → 1080 / 1080 (same sustained) | 1.0: precise, but slow rockets that a fast target outruns | F9, F5 |
| **Flak CV-F** (level 12) | Area denial against small craft: makes the sky near a base unsafe to linger in. | **The airburst volley.** Four thumps, then a beat of silence, then four bursts of 3 m blast in the sky. It needs no direct hit, and the pause is your chance to jink. | Bursts of 4: 0.3 s inside, 1.5 s pause (100 a minute on average). Magazine 48 (was 50, so it divides into fours), reload 5 s. | 750 / 643 → 750 / 640 (same) | 3.0: it relies on its blast, not its aim | F12, F7, F13 |
| **Point defence CV-P** (level 17) | Shoots down rockets, shells and plasma bolts: the counter to the rocket turret, the launcher and artillery. | **Snap bursts, one an incoming round:** each burst a quick "brrt" at one target, then a re-aim. It turns fastest (180°/s). **It aims at incoming rounds before craft**, once shots can hit rounds (T4.1; see question 1). | Bursts of 6: 900 a minute inside (0.067 s), 0.8 s pause (300 a minute on average). Belt 300, reload 2 s. 425 a round, as now. | 2125 / 2056 (same) | 1.5 | F11, F5, F7, F8 |
| **Plasma CV-PL** (level 20) | Main battery against shields: one bolt can break a bubble (one T1 bubble holds 8000). | **The charge.** A 0.5 s glowing build-up and a rising hum, then the biggest bolt (settled). The glow is the target's warning. | Single shots with a charge: 0.5 s charge inside an 8 s cycle. Magazine 8, reload 10 s. 14400 a bolt, as now. | 1800 / 1557 (same) | 1.5: it is the warning that keeps it fair | F6, F7, F8 |
| **Artillery CV-A** (level 25) | Long-range siege: bases and big slow ships from beyond their reply. | **The lob.** A shell about 3.5 s in the air that you watch land. The loudest boom in the set, then a heard breech-loader-lock reload. | Single slow shots, as now: 6.5 s apart, magazine 5, reload 13 s. No change. | 2250 / 1604 (same) | 4.0: it only hits big, slow targets well (design section 15) | F13, F15, F8 |

From fast to slow, no two alike: Gatling and minigun streams; PD snap bursts; laser triples; flak volleys of 4; rocket pairs; cannon single slams; plasma charged bolts; artillery lobs.

## For the owner

1. **Point defence aims at incoming rounds.** This can't be built yet: no shot can hit a rocket or a shell today. "Any shot can destroy a projectile" (decisions.md, 13 Dec) is still an open row under T4.1 (root-fix-tasks.md, "Shots hit projectiles"), and `HitKind` has no projectile. Today every turret takes the closest hostile person or creature. The proposal: PD gets its snap bursts now; once that row is built, PD (and only PD) takes incoming rounds within its reach before craft. Is that the order you want, or should PD's aiming wait for that row in full?
2. **The fixed laser's triple pulses.** Owner's "some can go in bursts". It is the one fixed gun given a new pattern; the others keep theirs.
3. **The inaccuracy values** above (the owner, 21 Dec: they apply to every ship-mounted weapon, ours too). The fixed guns take their turret twin's: Gatling 2.5°, rocket launcher 1.0°. The two with no twin, the designer's: **cannon 0.5°, laser 0.5°**, the precise pair (design section 15: "rail guns and lasers are precise"). At 500 m, 0.5° still scatters a round over about 4 m, wider than a person. The figures are a first set for the owner's "an in accuracy value per current type". They sit on top of the scale table (turrets very poor against people on foot) and the 2 s ramp.
4. **Magazines:** Gatling and minigun belts go from 300 to 600 so a belt still lasts 60 s at the doubled rate. Flak goes from 50 to 48.

The code it needs: each row gets a burst size, the gap inside a burst, the pause between bursts and a charge (Starsector's weapon data has the same four, F11). The hand guns' burst trigger (Gun.cs) covers the first two today.

**Proof once it's built:** each weapon fired in TurretTest or CombatTest at its pattern, with the shots' times logged against its row.
