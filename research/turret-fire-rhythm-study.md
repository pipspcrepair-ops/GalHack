# Turret fire rhythm: what published design writing says, and a pattern per turret

Paper study, 21 Dec 2026. For the designer to turn into the owner's table (decisions.md:299, "Each turret fires in its own rhythm"; verbatim at decisions-verbatim.md:711). References only: every figure below is ours.

Our starting point: `shared/Arms/data/mounted.json` (origin/main). All six turrets fire one steady `auto` stream at Empyrion's rate. Gun.cs has a `burst` trigger for hand guns, but its pause after a burst is just one normal shot gap, and it needs a fresh trigger press. Turrets have no "pause between bursts" or "delay before the shot" field yet.

Rules from our docs that bound this study:
- Damage is never scaled down (DESIGN.md:1293). The mounted.json header also says per-shot figures are Empyrion's, unscaled. So I keep each round's damage and change only timing, except where a row says otherwise.
- "Every weapon feels different: sound, kick, rate of fire and impact all match the weapon's job" (DESIGN.md:1286).
- Warned, never ambushed: first shots are wild, and accuracy ramps over about 2 s (DESIGN.md:1295-1296). Heavy shots are slow enough to dodge.
- Plasma bolts and rockets must be easy to read in a busy fight (DESIGN.md:1288).
- "No wind up on turrets" (owner, 21 Dec) is about turning. A delay before one shot fires is a different thing, but see open question 3.

## 1. What the sources say

F1. Fire rate is a weapon's identity, set by trading damage per shot against shots per second. Destiny's archetypes are built on an impact-to-rate ratio. Fast types have deep magazines and little kick; slow "marksman" types kick hard. Rate, damage and recoil together make the feel.
- https://destiny.fandom.com/wiki/Heavy_Weapon (archetypes, community wiki)
- https://primagames.com/eguides/destiny-signature-series-strategy-guide/armory/weapon-charts

F2. How strong a gun feels matters more than its DPS. Bungie's balance designer Sage Merrill said he can make a weapon seem overpowered by changing only its sound, and players' opinion flips within a day.
- https://mein-mmo.de/en/destiny-overpowered-waffe-198,48479/

F3. Weak or quiet sound makes the thing feel weak. Swink's "polish" is the harmony of animation, sound and effects with the motion.
- https://en.wikipedia.org/wiki/Game_feel (summary of Swink, Game Feel, 2008)
- https://shop.elsevier.com/books/game-feel/swink/9780123743282

F4. Small timing changes reshape a weapon's role more safely than damage cuts. Halo 3 changed its sniper rifle's time between shots from 0.5 to 0.7 s. It was too strong up close and on body shots; slowing the cadence fixed that without touching its job. Griesemer's GDC 2010 talk "Design in Detail" covers the case.
- https://gamedeveloper.com/design/video-how-changing-i-halo-3-i-s-sniper-rifle-fire-rate-by-0-2-seconds-changed-the-game

F5. A burst can give a gun a job. In Halo 3 the battle rifle's first round is precise and the next two spread wider, which pulls its kill range in to mid range.
- https://halo.bungie.org/bwu/index.html?item=182

F6. A longer wind-up promises a bigger hit; a small one, a small hit. The payoff must match the build-up.
- Jungbluth, "Adding Weight to Your Game Design Part 2: Anticipation": https://gamedeveloper.com/design/adding-weight-to-your-game-design-part-2-anticipation
- The common "charge-up" tell is particles gathering at the barrel, a rising sound, then a flash: https://gamedeveloper.com/design/enemy-attacks-and-telegraphing
- Too long a wind-up feels sluggish: https://www.wayline.io/blog/art-of-delay-enhance-game-feel

F7. Pauses in enemy fire are what make cover usable. In Half-Life the turrets and the corridor cannon fire after a slight delay. Without it, the analysis says, the player would be frozen in cover; with it, a fast dash between cover works.
- https://www.quaddicted.com/webarchive/thegamedesignforum.com_20160521/features/rd_hl_2.html

F8. A pause must look deliberate. Halo's early AI paused after spotting the player. Playtesters read it as a bug, and Bungie removed it. Any gap we add needs a visible and audible reason (a spin, a glow, a reload clank).
- Butcher and Griesemer, GDC 2002 "The Illusion of Intelligence", slide 19: https://www.halo.bungie.org/misc/gdc.2002.haloai/talk.html?page=19

F9. Big volleys at a slow rate felt frustrating and chaotic. In Antegods, turrets fired a volley of medium-range shots slowly. The team changed them to single long-range shots at a fast rate, then planned fewer, harder shots at the same total damage.
- JP Vaughan, "(Re)designing weapons": https://www.gamedeveloper.com/design/-re-designing-weapons

F10. Players expect a big gatling to fire fast. Space Engineers' gatling turret fires 600 rpm. On Space Engineers 2, players called a slower gatling turret "ridiculously slow" for its size, slower than a rifle. Keen answered that rate, spread and audio were still being tuned for feel and performance.
- https://spaceengineerswiki.com/Gatling_Turret
- https://support.keenswh.com/spaceengineers2/pc/comments/109798/vote/toggle

F11. Point defence in a well-liked ship game fires short, fast bursts with a quick refire. Starsector's Burst PD Laser has a 0.1 s charge-up, 0.1 s between shots in a burst, and 0.6 s to refire. Starsector's data spells out the pieces: charge-up (delay before the shot), burst size, burst delay (gap inside the burst) and cooldown.
- https://starsector.wiki.gg/wiki/Burst_PD_Laser
- https://starsector.wiki.gg/wiki/Weapon_data.csv

F12. Bursts and clips make rhythm. FTL's burst lasers charge, then fire a volley of 3 or 5 shots. Burst Laser II is widely held to be one of the game's best weapons. Helldivers 2's autocannon fires slowly (about 190 rpm) from a 10-round magazine and reloads in 5-round clips. PC Gamer named it gun of the year 2024.
- https://ftl.fandom.com/wiki/Laser_(Weapons)
- https://helldivers.wiki.gg/wiki/AC-8_Autocannon
- https://www.pcgamer.com/games/third-person-shooter/gun-of-the-year-2024-helldivers-2s-ac-8-autocannon

F13. Slow, heavy shots are fun in themselves. A slow projectile gives a moment of suspense as you watch the shot fly. The AWP's slow rate is part of why it is loved.
- https://pcgamer.com/what-makes-a-good-game-gun (Evan Lahti)

F14. Sound for fast guns is a loop; slow guns are one shot each. Very fast weapons work best as loops, often with the first one or two shots as single sounds, and a separate tail when firing stops. A loop with a heavy echo baked in sounds like 3-round bursts, not a stream. DICE notes that a loop keeps its burst character at any frame rate, but its single shot can lack punch.
- https://game-audio.notion.site/Automatic-Weapons-in-Games-Audio-Systems-Design-2dfb117030d2802192a3c343fc995f2f
- https://blog.audiokinetic.com/qa/8040/looping-automatic-weapon-system-with-unreal-and-wwise
- https://de.slideshare.net/DICEStudio/panel-audio-four-guns-west
- https://www.cryengine.com/docs/static/engines/cryengine-3/categories/1114113/pages/13205649

F15. Reload is part of the beat. A pump action's sound sells a shotgun with only five frames of animation (PC Gamer's own observation). Halo 3's sniper change (F4) was a gap between shots, part of the same rhythm.
- https://pcgamer.com/an-ode-to-the-shotgun

What I could not confirm: a "sound is 70% of a shotgun's feel" quote (Kynan Pearson) appeared in a search summary, but the page did not load in full. It is left out.

## 2. Proposed pattern per turret

Terms: **burst** = rounds fired back to back; **inside** = gap between rounds in a burst; **pause** = gap from the end of one burst to the start of the next; **charge** = delay, shown on the gun, before a shot leaves. Sustained damage per second (dps) counts the reload. It is round damage x rounds per cycle / cycle time, roughly. Blast damage is left out of the figures, so the comparison is like for like.

| Turret | Pattern | Figures | dps now (firing / sustained) | dps proposed (firing / sustained) | Why | Sound and feel |
| --- | --- | --- | --- | --- | --- | --- |
| Minigun (CV-M) | Stream, no pauses | 600 rpm (0.1 s between rounds), fires as long as a target is held. Belt 600, reload 2 s. Round damage: see open question 1 (recommended 212, half of 425). | 2125 / 2056 | 2120 / 2051 (at 212 a round) | Owner: gatling has "very little delays". Players expect a big gatling at 600 rpm or more (F10). The stream is its identity against the others (F1). | A spinning-barrel loop, not single shots, starting with two single shots and ending with a whine and a tail when it stops (F14). Tracers read as a hose of fire. |
| Point defence (CV-P) | Short fast bursts | 6 rounds at 900 rpm (0.067 s inside), pause 0.8 s. Average 300 rpm. Belt 300, reload 2 s. Round 425, as now. | 2125 / 2056 | 2125 / 2056 (same) | Today it is a clone of the minigun. Short bursts aimed at one target at a time are how a loved PD gun works (F11). Each burst reads as a separate snap at a separate rocket (F5, F7). | A sharp "brrt" per burst, higher-pitched than the minigun. The gap is the dome re-aiming, so it looks deliberate (F8). |
| Flak (CV-F) | Bursts of 4 | 4 rounds at 0.3 s inside (200 rpm), pause 1.5 s. Average 100 rpm. Magazine 48 (12 bursts; was 50), reload 5 s. Round 450, as now. | 750 / 643 | 750 / 640 (same) | A thumping burst then a beat of silence, like FTL's volleys and the Helldivers autocannon's clip rhythm (F12). The pause lets a small craft see the flak and jink (F7, DESIGN.md:1306). | Four deep "thump"s, each a one-shot sound with its own echo (F14), then airbursts in the sky. The pause sells the weight of each round (F13). |
| Rocket (CV-R) | Pairs | 2 rockets 0.4 s apart, 10 s from one pair to the next. Magazine 8 (4 pairs), reload 8 s runs inside the last pause. Round 5400, as now. | 1350 / 1080 | 1080 / 1080 (same sustained) | Pairs read clearly and can be shot down (DESIGN.md:1288, decisions.md:168). Big volleys at a slow rate felt chaotic in Antegods (F9), so pairs, not 4 or 8 at once. | A rail clank, then "whoosh-whoosh" with two smoke trails. The second rocket follows the first's line, so the target sees one threat twice. |
| Plasma (CV-PL) | Single shot with a charge | 1.0 s charge (barrel glows, rising hum), then one bolt. 8 s from shot to shot, charge included. Magazine 8, reload 10 s. Round 14400, as now. | 1800 / 1557 | 1800 / 1557 (same) | The biggest single hit gets the clearest build-up; the wind-up promises the payoff (F6). The glow warns whoever is targeted (F7, warned-never-ambushed) and makes the wait look deliberate (F8). The charge is part of the 8 s, so dps is unchanged. | Rising hum and glowing rings, a deep crack, a bright slow bolt (F6). A vent hiss in the gap. |
| Artillery (CV-A) | Single slow shots, as now | 6.5 s between shots, magazine 5, reload 13 s. Round 14625, as now. No change. | 2250 / 1604 | 2250 / 1604 (same) | It is already the "longer delays" end of the set. A slow, visible shell is fun to watch land (F13), and heavy fire should be dodgeable (DESIGN.md:1306). Changing it adds nothing. | The loudest boom in the set (noise 200), barrel recoil, a shell in the air for about 3.5 s. The 13 s reload is a heard sequence (breech, loader, lock) so the silence reads as reloading (F8, F15). |

The set, from fast to slow: minigun stream; PD bursts; flak bursts; rocket pairs; plasma charge; artillery single. Each is a different rhythm, and no two sound alike (DESIGN.md:1286, F1).

What the code needs (for the designer, not a new weapon): a turret row needs a burst size, a gap inside the burst, a pause between bursts, and a charge delay. Starsector's data has these same four fields (F11). Gun.cs's `burst` trigger covers only the first two today.

## 3. Risks and open questions for the owner

1. **Minigun: faster rate, and what happens to each round's damage.** A 600 rpm gatling needs either (A) each round keeps 425, so the minigun does twice the damage and uses ammo twice as fast; or (B) each round drops to 212, so dps stays the same but one round does half of Empyrion's figure; or (C) it stays at 300 rpm, which already has "very little delay" but sounds slow for a gatling (F10). I recommend B. It keeps the balance and only splits each round in two. But the mounted.json header says Empyrion's per-round damage is not scaled, so it is your call. With A or B, the belt holds 600 rounds so it still lasts 60 s; check how many rounds one belt-12mm item gives.
2. **Warning shots and bursts.** Hostile turrets' first shots miss on purpose (DESIGN.md:1295). Should the first burst be the warning (PD, flak, rocket pair)? It would read cleanly. The alternative keeps the warning as single shots before the pattern starts.
3. **Plasma charge and "no wind up".** I read "no wind up on turrets" as turning speed only. If you meant no delay of any kind before a shot, the plasma drops its 1 s charge and fires a plain shot every 8 s.
4. **The hand-fired Gatling (SV-G) is a fixed gun, not a turret.** Your example was "the Gatling gun". It is outside this study, which covers the six turrets. If the minigun changes to 600 rpm, the fixed Gatling should likely match.
5. **Flak magazine 50 to 48**, so it divides into bursts of 4. Otherwise the last burst is 2 rounds. A small change, but it changes the ammo count.

Risks:
- Burst pauses lower the moment-to-moment pressure on the target (rocket firing dps falls from 1350 to 1080 while sustained stays the same). That is intended (F7), but fights against bases may feel a little slower.
- These are paper figures. Only playing it shows whether 0.8 s PD pauses or 10 s rocket pauses feel right. F4 shows a 0.2 s change can matter.
- Several sources are wikis or news summaries, not designers' own words: F1, F10, F11 and F12. Where a designer is named, it is their talk or post: F2, F4, F5, F6, F8, F9.
