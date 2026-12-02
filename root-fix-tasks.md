# Root-fix task list, in priority order

**25 Nov 2026.** This is the work that makes every system work on any world, at any star, for any of four sleepers. It turns [ARCHITECTURE.md](ARCHITECTURE.md) section 12 into jobs that can be briefed. **Approved 26 Nov 2026**, with ARCHITECTURE.md, after seven independent reviews (the owner left the approval to Claude). Nothing starts until the owner says go, because of usage quota. Each task's agent re-checks its task against the code as it stands when it's briefed.

**The goal (owner, 1 Dec): the journey.** "The point of the fix list was to address the issue around starting planets." A player goes from the start planet to its moon and gets warp material there, warps to other planets with a warp drive and fuel, gets fold material, and folds to other stars with a fold drive and fold fuel. Every planet they reach has its own everything: places, weather, wildlife and NPCs, and the tool, building and weapons work there. The intended early path, in the owner's words (1 Dec): "Make ship on world. Use ship to travel to moon. Get starsilver, build warp drive. Explore system. Use warp drive to travel high-grav world. Gather fold crystal, build fold drive. Explore neighboring star systems." T6.1 proves it end to end. "The journey and the split", below, marks which core work the solo journey needs and which only several sleepers at once need.

**Where things live (owner, 1 Dec).** One home for each thing. This list, DESIGN.md and the other docs hold what is built and why: each task's builds, proof and order, reviewed before they are pushed. GitHub Issues hold status and reports: each open task has an issue (its number is beside its heading), and every bug and feature report is an issue under its task. A task is done when the merge into test-build that finishes it closes its issue. GitHub closes issues from commit messages only on main, so the merger closes it by hand with the test-build sha and the proving test; "Fixes #n" stays in the message for history. If a fix doesn't hold, its issue is reopened with the sha that broke it. Progress goes on the issue, not here. DONE notes already written here stay as history. The playtest list, decided-vs-built.md and the audits are frozen as history, each open entry pointing at its issue.

**Priority (owner, 25 Nov): "FIX CORE ISSUES FIRST".** These root fixes outrank all other work, the playtest list included. Owner bugs that come from these causes (weapons, tool and building off-world, door glitches, the compass) are fixed here, not patched sooner.

**Everything in this list's order, by importance, not by date** (owner, 1 Dec: "We should be ordering shit by importance, not just whatever I brought up today raised to the top"; "everything should be in the fix list order"; "the most important thing is actually having a completeable game loop. You continue to forget this"). The most important thing is a game loop that can be completed: the journey T6.1 proves. Work that doesn't block it waits behind it, unless the owner pulls it forward (as with the distant flashes, T1.12). Anything with no place here comes to the planner, who places it, inside a task or as a task of its own, by what it breaks, for the owner's go. That includes an owner report, or what a merge or an agent turns up. Neither when it came in nor who raised it moves it up. A remark the owner makes while watching tests is a report, not an order to start a job: it is placed first, and a job starts when its task comes up or the owner says so. A report that blocks a task, or the journey, goes with that task. The Order field on the GitHub board (GalHack Tracker) follows this list.

**Core first, clean-ups around it (owner, 25 Nov).** Only fixes to broken or structurally wrong code are core tasks (T-numbers). New features found during the reviews are listed apart at the end (F-numbers). The point of this list is fixing the core issues: Tiers 1 to 4. Tier 0 exists only to prove them (T0.1a, T0.2, T0.3, T0.4, T0.5). Clean-ups (T0.1b, T0.6, F5, stale worktrees, the history clean) fit into the gaps around the core work and never hold it up.

**Revised 25 Nov after a second look:**
- the prototype (now T0.4) runs in Tier 0;
- identity (T2.9, T3.1a) starts beside the world model; references across worlds (T3.1b) wait for the world manager;
- worlds only freeze in T2.4 and are freed in T3.4;
- each task writes its own failing checks first.

**Reordered 26 Nov (owner): core before saving.**
- World memory (T3.1b, T3.2, T3.4) and the transit world (T2.8a, T2.8b) are core and stay in place.
- The climb and descent (T2.8c) and the saved game (T3.3b) move after Tier 5 (the saved game's move replaced 1 Dec, below), under "After the core", because nothing in the core needs them.
- T3.4 and T4.4 no longer wait on T3.3b. T4.4's save proof moves to T3.3b.
- **1 Dec (owner):** the saved game (T3.3b) moves back onto the loop's path, before Tier 6, since a journey of hours can't be finished without saving; with it come the world memory it records (T3.1b, T3.2).
- Tier 4 can now run beside Tier 3, since it needs only Tier 2.

**How to read it:**
- **Order:** work top to bottom. The list is in build order: every task comes after everything it needs, so nothing waits on a task written below it. A task starts only when the tasks it depends on have merged. Tasks in the same tier with no dependency on each other can run side by side, about 3 agents at once.
- **Each task gives:**
  - what it closes (audit finding numbers, and owner's playtest items in capitals);
  - what it depends on;
  - its proof (the checks that must pass, off the starter);
  - its size (S under a day, M a few days, L a week or more);
  - the agent effort.
- **Finding numbers:**
  - `OW#n` = [offworld-audit.md](offworld-audit.md)
  - `SA xx` = [structure-audit.md](structure-audit.md)
  - `SF` = [silent-failure-audit.md](silent-failure-audit.md)
  - `TC` = [test-coverage-audit.md](test-coverage-audit.md)
- **Every task:**
  - is a root fix, merged on test-build once it passes the quick gate (T0.5);
  - deletes what it replaces in the same merge;
  - is reviewed against ARCHITECTURE.md section 10;
  - gets the full gate, which holds the whole suite and the moving-picture check, only in batches when the owner asks (owner, 29 Nov). No task waits on a long check;
  - leaves the game playable.
- **A test counts only if** (owner, 30 Nov: "it runs a LOT of tests, but very, very few quality tests"):
  - it proves one thing a player would see or feel, named in the check's text;
  - it sets up its own situation directly (the sleeper put beside a lake, a lit place put 800 m off), never by reaching it through a long chain of earlier steps; a chain is only for a test whose point is the chain;
  - it reproduces the bug as the owner saw it before the fix (a visual proof starts with a before shot that shows it), so it fails for the right reason;
  - it passes on 5 fresh seeds of working code: a check that fails differently from run to run is a broken test, fixed or deleted, never listed as a known failure;
  - it has no check that can't fail and no print standing in for a check.
- **Size:** an L task is split into slices of one subsystem each, one agent job per slice. One focused job on the shot damage frame cost used 366k tokens, and a second used 440k.
- **Frame-sensitive tasks** (T1.1, T2.2, T2.4, T2.6, T2.7, T2.8a, T2.8b, T2.8c, T3.4, T4.1, T4.5, T4.9, T4.10) pass the frame check both quiet and live.
- **Every brief carries:**
  - never touch the main checkout;
  - tests quit themselves, at most 4 Godot runs, through the queue;
  - random seeds;
  - tight code;
  - no external assets.

## The journey and the split

Which core work the solo journey needs, and which only several sleepers at once need (1 Dec; the owner decides what, if anything, waits). Of the open core tasks, none is multiplayer only. The multiplayer work sits inside 8 shared core tasks and T3.3b, and in T2.8c after the core.

- **The journey's path:** T2.9 slice 3 beside T2.2, then T2.3, T2.4, T2.6, T2.5, T3.1a, T3.3a, T2.7, T2.8a and T2.8b; then T4.1, T4.2, T4.3, T4.4 and T4.5, with T4.8, T4.9 and T4.10; then T3.1b, T3.2 and T3.3b, the saved game and the world memory it writes (owner, 1 Dec); then T6.1. T3.4 is core but not on this path. The hard needs are T2.6 (places on other worlds) and T2.5 (the tool, building and weapons everywhere).
- **Journey, but a one-way trip runs without them:** T1.7b and T1.11 (looks and repeatable runs), and T3.4 (the start system freed like any other: without it the start system stays parked, and memory grows with every star visited).
- **Multiplayer parts that could wait, at low cost:**
  - T2.3: offline sleepers and the two-sleeper proofs; all four pods live is owner decision 4, so only the owner can move it;
  - T2.4: several points on one world, and the four-world budget split and thread plan;
  - T2.7: the full-peak gate (running undrawn worlds as simulation only is medium cost, since T2.7's own text builds on it);
  - T2.8a: the destination pool under load, and two ships jumping at once;
  - T2.8b: arrival waiting for every client;
  - T2.8c, already after the core: two climbs at once. T3.3b's offline sleepers and logging in come with it onto the path (owner, 1 Dec).
- **Multiplayer parts that should not wait,** because the solo journey would be built on a shortcut that is thrown away later:
  - T2.2's per-world spaces and fixed frame (high cost: cabins, `WorldQuery` and every stored position assume them);
  - T2.3's `Sleeper` object (high: everything would be written against `Game.Survivor` and rewritten);
  - T3.3a's commit queue (medium to high: a single-commit ledger would be rewritten into it);
  - T2.4's interest points as a list (medium; cheap now);
  - T4.6's per-viewer markers (no saving: the same source).
- **Proof and clean-ups:** T0.7 proves landings and places on every world; T0.9, T5.1 and T5.3 are clean-ups the journey doesn't need.

---

## Tier 0: the proof first
Nothing else can be shown fixed without these. **Order:** T0.2 and then T0.5 first, because every later gate and T0.4's numbers run on them. T0.5 carries the known-failure list, so the gate is green on today's code from the start. Then T0.1a and T0.4 side by side, then T0.3. T0.1b and T0.6 are clean-ups that fit in any gap and hold nothing up. Added 1 Dec: T0.7 after T0.3, its place and landing slices before T2.6 and T2.8a; T0.8 any time before F46; T0.9 is a clean-up for the gaps, on the owner's deletion list.

**T0.2 Tools into the repo** (S, low effort; FIRST) — **DONE 29 Nov** (test-build 2570bebb)
- **Moves in:**
  - the test queue scripts (`test-all-q.ps1` and the rest);
  - the owner's settings file (`owner-settings.cfg`);
  - the quiet frame check (`quietpop.ps1`). Its parameters are made explicit: today it hard-codes the Director's scratchpad paths, writes the "lead" pause, waits for Godot to exit, then runs PopRoute `--check=1 --settings=... --seed=`.
- **Also:**
  - the same-seed A/B step, with the baseline at test-build's tip (its first parent when the check runs on test-build itself; test-build's reflog is empty, so it isn't used);
  - PopRoute gets a `--live` pass;
  - the gate passes `--airless`;
  - one min-spec flag shared by every test: CombatTest `--minspec=1` and PopRoute's own stand-in become one;
  - timing checks run only in quiet windows (they take the pause file, as the frame check does). PhysicsTest's 2 ms physics-step check fails under machine load with no code change (2.17 to 2.23 ms), so the gate would flap. The 2 ms threshold is never loosened;
  - logs written as UTF-8 (PowerShell `*>` writes UTF-16).
- **Closes:** TC, the Director's notes.
- **Proof:** the gate and the moving-picture check run from repo tools alone, on a branch, before its merge.

**T0.5 One scripted merge gate** (M, medium effort; after T0.2) — **DONE 29 Nov** (test-build a5788942)
- **What:** one script, `tools/gate.ps1`, so the owner's playtest stops being the only safety net between merges. It has two modes (owner, 29 Nov: a full suite takes hours, so it never holds up a task):
  - **Quick (every merge, 10 to 15 minutes; owner, 29 Nov):** steps 1, 2 and 3 on the task's proof scenes, named by the reviewer. It prints each step's time, and a run past 15 minutes prints "OVER BUDGET" so the list is trimmed.
  - **Full (`-Full`, in batches, only when the owner asks):** steps 1 to 4 on every scene.
- **Steps:**
  1. Scan the diff for the ARCHITECTURE.md section 10 patterns: a `readonly` world field, `Game.Surface`, `Game.Zone` or `Game.Survivor` in simulation code, a `+=` on a world outside `Attach`, `?.` on a system, a direct `GetWorld3D()` query, string ID compares, new statics with state.
  2. Rebuild every project, so a stale DLL can't fake a result (owner rule).
  3. Run the scenes through the queue, up to 4 at once. Every scene has a hard timeout; one that doesn't quit itself fails the run and reports its PID to the owner. Nothing is killed (owner rule). A scene with timing checks that fails in the shared run is run again alone in a quiet window, and that run is the one judged. The gate lists any check that passed only when alone.
  4. Run the frame check against the baseline, test-build's tip (T0.2), quiet and `--live`. Only a regression fails the gate: today's build already fails bike and fly frame checks (ARCHITECTURE.md 2b, 13 fails on 18 Nov), and those stand as the baseline.
- **Known failures:** built from a full run of test-build when T0.5 merges, so the gate is green on today's code. Every entry gives its cause and its owner: a T task, or "outside the root fixes" with its playtest item. The gate fails only on failures not on the list, and the owner takes its entry off when it fixes it. Known before that run:
  - InsideTest `--unseen` (T2.6), SleeperToolTest "a door on someone else's structure is shot out of it" (T4.2), MoonTest's climb into orbit (T1.6);
  - still to be traced and given an owner by the run: SleeperToolTest's varying fails (the door, 8 core-aim fails, tree felling), WeaponTest "the burnt one is frightened" (1 in 102), OrbitTest's two 0.46° body-direction fails, BestiaryTest 264/268 (playtest-list.md, "BestiaryTest fails on batch2"), SliceTest's vehicle checks (playtest-list.md, "Open test failures (13 Nov)"), LayersTest, SurfaceTest's infrastructure checks and BuildTest's one-base check.
- **Today:** `tools/test-all.ps1` and the queue scripts exist, but they're run by hand. The rebuild and quit-yourself rules live only in briefs and memory.
- **Proof:** a branch with a stale DLL, a hanging test or a captured zone fails the quick gate on its own; a dozen scenes, two with timing checks, run through the shared runs and the quiet rerun; `-Full` starts.

**T0.1a Test harness and probe** (M, high effort; after T0.2) — **DONE 30 Nov** (test-build 917c3613)
- **Builds:**
  - `WorldKey` as a typed value (game seed, an anchor in the system tree, a layer; a cabin's key is its structure's ID, a transit world's its jump's ID; ARCHITECTURE.md 4). Only the type here: the tree and storage come in T3.1a.
  - `WorldChoice` taking a start `WorldKey`.
  - `Harness` beside Driver.cs with `Arrive(body)`, `AddSleeper(world)` and `SaveAndReload()`. The last two are stubs that fail loudly until T2.3 and T3.3b.
  - The world probe (every system present, `Ready`, attached).
- **Closes:** TC harness gaps.
- **Proof:** any existing suite starts on a moon, a vacuum world, orbit and another star, and reports. Those runs fail today (that is the bug), so they stay out of the gate until the task that fixes each makes it pass.

**T0.1b One shared `Check`** (S, low effort; after T0.2) — **DONE 30 Nov** (test-build 33fc912c)
- **Replaces:** the 81 copies of `Check` with one in the shared testing code. This is mechanical.

**T0.4 Prototype: several real worlds at once** (M, high effort; after T0.2, beside T0.1a and T0.1b) — **DONE 30 Nov** (measured 29 Nov on proto/t04-multiworld 422c63e6, never merged; its MinSpec fix in test-build 735c39ee; numbers, budget split and thread plan in ARCHITECTURE.md 2b; memory answered by the owner, T1.8; the engine options and the 32 km orbit zone decided by the owner 30 Nov, ARCHITECTURE.md decisions 9 and 10)
- **On a throwaway branch that never merges.**
- **What:** 2 to 4 real slice worlds made by the game's own generator (the starter plus a moon, and more), with wildlife live, places and streaming running. Not empty scenes: a prototype without the game's load measures nothing useful. Also tried, per DESIGN.md 1578:
  - one Godot world each, with per-world physics spaces;
  - a simulation-only mode for the undrawn ones;
  - a multi-world PopRoute route: one sleeper drawn and walking, the others simulating live.
- **Measures:** in quiet windows only (it takes the pause file, as quietpop does, so it's scheduled); on the 4-core stand-in, lowest preset, Mobile renderer, from today's measured baseline. It records:
  - FrameSplit and SystemSplit keyed by world;
  - garbage per world's tick (`GC.GetAllocatedBytesForCurrentThread` round each tick);
  - physics step time per space (needs manual stepping, or engine work);
  - RAM for a world loaded, frozen and freed, including the full collection on free;
  - GPU per layer from PopRoute.Gpu, as a ratio only (there's no real GTX 1050, and the stand-in limits only the CPU).
- **Known numbers from the warp work,** to beat or spread out:
  - a new zone's first ticks: 140 to 260 ms;
  - adding a physics space: 140 to 320 ms (cabin worlds are already their own Jolt spaces);
  - the cost per cabin space (from a pool), the real structure count per world (orbit fragments and pods, hulks, traffic, built and severed pieces) and the seam mirror's body count three deep, for T2.7's gate and section 2b's cap;
  - waking or parking a zone: 37 to 175 ms.
- **Sets:** the budget split per occupied world (each at the full rate), the lower rate for a whole outermost world nobody occupies or a destination being prepared (a cabin has no rate of its own and steps in lockstep with its outermost world), the thread plan and the shares of the process-wide budgets (`FramePacer`, `UploadBudgetMs`, `GcPacer`).
- **Then:** two things go to the owner: the engine options (physics spaces on threads, a no-render World3D), and the largest orbit zone that still holds precision.
- **This is a decision gate. T2.2 and the world-model tasks after it don't start before it.** T2.9 doesn't depend on it.

**T0.3 Clean up the tests that hide bugs** (S, medium effort; after T0.1a) — **DONE 30 Nov** (test-build bbd3fe4b)
- **Not here:** the two tests that assert bugs are rewritten in the tasks that fix those bugs, T4.3 and T4.7. Rewritten now, they would turn the gate red until Tier 4.
- **Removes:** about 30 silent passes. They retry up to N rolls, then fail with the seeds.
- **Stops:** travel tests calming weather and freezing wildlife before they leave.
- **One watchdog (found 29 Nov):** about 80 tests each have a private wall-clock watchdog. It calls `Environment.Exit` from a side thread while the main thread is still in managed code, so the runtime crashes (exit 0xC0000602: "managed code after the runtime's thread state is destroyed") instead of quitting with its code. PoiTest's 30-minute timer can't fire either, because its checks hold the main thread. Fix: one watchdog in `shared/Testing/Backstop.cs`, which ends the process with its exit code through the `TerminateProcess` path Backstop already has. Every copy is deleted. A test that runs out of time then fails with its own code, never a crash.
- **Every scene fits the quick gate (found 30 Nov):** a proof scene must finish well inside the quick gate's 900 s cap with 4 running at once. WarpTest takes 16 min there (962 s, three loops; it passed whole when left to finish) and PoiTest about 33 min alone (playtest-list.md, 'POITEST TOO LONG TO FINISH'). Each is split into scenes of one loop or one site each, with the same checks, so a merge can prove them.
- **Moves** any new flaky or old failure it finds onto T0.5's known-failure list, with its cause and owning task.
- **Closes:** TC.
- **Rule for every later task:** its first step writes failing checks for the findings it closes, off the starter. It merges when they pass. Checks aren't written for all findings up front, because some need harness features that come later (two sleepers in T2.3, save and reload in T3.3b).

**T0.6 Repo hygiene** (S, low effort; mostly done 25 Nov) — **DONE 30 Nov** (test-build 917c3613: checked again, no zero-byte files, no docs/ and no new screenshots tracked; the history rewrite stays left for later, the owner's choice)
- **Done (owner, 25 Nov: "that should get a clean"):**
  - the 16 zero-byte stray `.cs` files in the main checkout (7 in the root, and 9 empty copies of files that have content on test-build) were removed;
  - `asset-notes/` was committed;
  - `.gitignore` now keeps out new screenshots (`prototypes/*/screenshots/`, `shots/`), `scratchpad/`, and the working folders the owner chose to keep local: `docs/font/`, `docs/mockups/`, `docs/music-samples/` and the research PDFs.
- **Screenshots from now on:** a shot a README or the gallery needs is added on purpose with `git add -f`. The gallery's images live in `docs/gallery/`. Agents' proof shots go to their scratchpad, never into git.
- **Left for later:** `.git` is about 930 MB, and 482 MB of that is 904 PNGs in history. The owner chose to stop the growth now and not rewrite history, since a rewrite means re-cutting every branch and the roughly 250 worktrees. Revisit once fewer branches are live. Pruning stale worktrees goes with it.

**T0.7 Tests that meet the bar** [#1](https://github.com/pipspcrepair-ops/GalHack/issues/1) (M, medium effort, in slices; after T0.3; only the slices the journey's proofs use: places, the player's loop and landings. Everything else it held moved to U1, behind the core, on 2 Dec) — **PlaceTest split DONE 1 Dec** (test-build b582d8f0: PlaceWalkInTest, PlaceLootTest, PlacePeopleTest, CreatureShotTest and PlaceBuildCostTest, each check shown red by a planted break; PlaceTest and its 21 rows gone; 11 exact rows for the real bugs they found, each with a replay seed and an owner: T1.9, T4.1, T4.8, T4.9, T4.10, two unowned) — **PlayerTest split DONE 1 Dec** (test-build eca286a7: LoopTest, the one chain with 8 milestones, and GatherTest, InventoryHandsTest, BaseBuildTest, TabMenuTest and JetpackAlertTest on one FocusScene, each check red under a planted break; PlayerTest and its 12 rows gone; its dropped checks carried over (the hands, the compass, machine salvage, the chair's air, the CORE numbers, the hit marker, the head torch, the start screen's names); LoopTest passed 5 fresh seeds; the run-to-run drift traced to the streamer's wall-clock collision, now T1.11; new rows owned by T1.11, T4.9 and T0.7 to trace (a box with no TAKE ALL, starts with a big city generating past 120 s, LoopTest on steep starts). Left: PlacePeopleTest's push check is fragile, 0.84 to over 1.2 m on a few ticks of set-up) — **SliceTest merge DONE 2 Dec** (test-build b425181e, #87: every SliceTest check covered elsewhere, moved, or dropped for a reason; the moved ones went to VehicleGroundTest (the bike by the game's keys; trunk and a crown it stands itself), GatherTest, SleeperToolTest, BaseBuildTest, BlueprintTest, LoopTest, PilotCamTest and SameWorldTest, each red under a planted break and passing 5 fresh seeds; SliceTest's blind trunk check fixed; SliceTest and its 3 rows gone, with the owner's OK; the failures the move brought out have exact rows owned by T4.8 (#788), T4.10, T1.13 (#767) and #88) — **landing slice DONE 2 Dec** (test-build 88d49d72, #97: LandingTest lets a Skiff go 30 m over the start world, a moon, another star's world and a high-gravity world, each reached by Harness.Travel, each check red under a planted break, 5 fresh seeds 20/20; its every-foot check is red on the game, a foot hanging 0.2 to 4.2 m on 17 of 20 landings, owned by T4.5 (#769); WarpTest, WarpLevelTest and OrbitTest set down after their crossings and keep their own checks, WarpLevelTest 380 to 169 s; WorldBuildTest's profile check, broken since T2.9 slice 3, compares by content; 5 flown-landing rows gone; #624 closed as the readout)
- **Moved, 2 Dec** (owner: "You have the director wasting time on non-essential bug fixes"): the rest of T0.7 (the other splits, sweeps, frame budgets, fixtures, the timing marker, the no-rule check and the known failures still to trace) is test upkeep. It now sits in U1 at the end of the core, and nothing in it is worked before the journey works unless the owner pulls it forward.

**T0.8 World-layers.md carries `off` and `later`** (S, low effort) · **part 1 merged 1 Dec** (test-build 3d0d6a4e: the tool writes the off and later legend lines and can rebuild to another path; open: the rebuild check against the doc below) — **DONE 1 Dec** (rebuilt from docs 028ddf8b to another path: 1,165 records against the data file's 1,145, and every difference is on the proof's list: the header's first line; 248 records whose later words now name their field and weight or count; the 23 values added since, all off; 3 removed (phase falling, age now, moment still_going); req phase!=falling gone from 5; theme and old eye_bloom rewritten for age fresh, eye_bloom off; second_wind's lean in later; graveyard_hills in place, off. Two notes for the proof's wording: the sweep's places and dressings go in later on 11 records that are on (meteor_impact and slave_uprising, both off, hold mass_grave in place); and 127 parts of old combos name off values, the same 127 as today's data file, which nothing in the game reads (only the parser). The data file is regenerated in F46's merge)
- **Why:** the import already copies every field (Director, 1 Dec); the `off` and `later` fields were hand-edited into world-layers.txt after it was last generated (9ece7882 on), so a rebuild from the doc would quietly switch about 280 values back on.
- **Builds:** the tool writes the off and later legend and takes an output path (test-build 3d0d6a4e); the doc's `layers` blocks carry every `off` and `later` field of the data file, `later` words naming their field with their weight or count, and section 8.1 documents both. The values the doc added since (the 13 Nov layer values, three fauna, `age fresh`) come in `off`, and the 1 Dec sweep's unbuilt places and dressings go in `later`.
- **Proof:** a rebuild from world-layers.md to another path differs from world-layers.txt only by: the header's first line; `later` words with their field and weight or count; the 23 values added since, all `off`; the 1 Dec sweep's unbuilt places and dressings in `later` on 11 records that are on, and in place on `feature graveyard_hills` (off); and F46's edits (`phase falling`, `age now` and `moment still_going` gone; `req phase!=falling` gone from `age recent`, `century`, `long` and `rule struck` and `gradual`; `theme eye_bloom` and `old eye_bloom` rewritten for `age fresh`, and `eye_bloom` off until it is built; `second_wind`'s `phase.falling*2` lean now `age.fresh*2` in `later`). Every working field of a value that is on names only values that are on (`parts` of `old` combos still name off values, as today; nothing reads them). The data file is regenerated in F46's merge, because Ruin.cs, WorldForce.cs and the tests still name `falling` and `now`.

**T0.9 Dormant prototypes and duplicates out** [#2](https://github.com/pipspcrepair-ops/GalHack/issues/2) (M, low effort; a clean-up, not a root fix; in the gaps; until 2 Dec the owner confirmed each deletion first; then: "Anything no longer need by test can be deleted") — **the owner's approved deletions DONE 1 Dec** (test-build e469c8a8: invasions, boarding and encounters deleted with their tests, 25,691 lines; the dead blueprint shortcut gone, Pilot starts the projector as the BLUEPRINTS tab's PLACE does; the gate runs no scene from them and nothing live refers to them; coop and the merges are still to come) — **the leftovers DONE 2 Dec** (test-build aef44929, archived as tag archive/prototypes-2026-12 at e8eead9e; the owner, 2 Dec: "Anything no longer need by test can be deleted", coop included: coop, saves' Game and Zones, the weather demo and its Fx, and every unlinked demo app, 36,548 lines; each project stays as the host for its tests of live code; changed tests give the same results as on test-build. Left: #121, the flora fork, which is live; #122's last two renderers (SurfaceWeather and planet-surface's WeatherRig), a merge of live code)
- **Why:** about 60k lines of dormant prototypes, demo apps and a forked flora system (code-audit.md #1, #2, #8) cost gate time and invite edits to dead copies.
- **Builds:** a deletion list; each removed with the gate green (since 2 Dec without a per-item approval, by the owner's decision below). Also the dead blueprint toolbar shortcut (slice/src/Items/PlayerInventory.cs:47-48; decided-vs-built.md 6.13).
- **Proof:** the gate runs no scene from a deleted project; nothing live references them.
- **Found by the leftovers branch** (Director, 2 Dec, proto/t09-leftovers):
  - **`ResourceMount`** (slice/src/Boot/ResourceMount.cs) mounts wildlife/shaders, which nothing loads, and throws if they're missing. Removing that mount went ahead (owner, 2 Dec: "go ahead"). **DONE 2 Dec** (test-build a2f3c861, [#793](https://github.com/pipspcrepair-ops/GalHack/issues/793)). Its comment that names never collide is wrong: diegetic-ui's space_sky.gdshader packs to the same path as wildlife's. With the wildlife mount gone there may be no clash left. If two packs can still meet on one path, the mount refuses the clash by name (the same go-ahead).
  - **Members of live code that nothing calls** (about 30 named by the leftovers job's word scan, which is unverified; for example ship-handling's `ImpactRules`): goes ahead on its own branch (owner, 2 Dec: "go ahead"; [#794](https://github.com/pipspcrepair-ops/GalHack/issues/794)). It also takes planet-surface/shaders/glow.gdshader, which nothing has loaded since lightning moved to Bolts (45dfbf82). **DONE 2 Dec** (test-build cba257eb, glow.gdshader included). Each one is deleted only after the whole solution builds without it, and its name is found nowhere in scenes, resources, data or strings, since Godot calls by name.
- **Owner's decision (1 Dec):** delete prototypes/invasions, boarding and encounters and the blueprint toolbar shortcut now (archived as tag archive/prototypes-2026-11, at test-build f9d3a9d9). prototypes/coop stays until ARCHITECTURE.md 9b is confirmed against it. prototypes/saves, the flora fork and the demo apps are later merges, each rehoming its tests first. **Owner's decision (2 Dec)**, asked by the Director about T0.9's leftovers (#117 to #122) and T1.4's three (#123 to #125): "Anything no longer need by test can be deleted". So anything the test build (the game and its tests) no longer uses is deleted, each rehoming any test of live shared code first, as on 1 Dec. Then "Delete coop too", which releases prototypes/coop's ARCHITECTURE.md 9b hold. It is already in the archive tag archive/prototypes-2026-11 (f9d3a9d9). **Timing:** the deletion job is the next on the board after the two running jobs, the SliceTest merge (T0.7) and T1.7b slice 5. [2 Dec status: OPEN · T0.9 · coop, saves, the flora fork and the demo apps to delete after the running jobs]

---

## Tier 1: small root fixes for live bugs
Once Tier 0 is in, T1.1, T1.2, T1.3, T1.7 and T1.8 are independent of each other. T1.4 and T1.6 follow T1.3, and T1.5 follows T1.1. T1.12 and T1.13 depend on none of them.

**T1.1 A per-world build context instead of statics** (M, high effort; after T0.1a, which gives `WorldKey`) — **DONE 30 Nov** (test-build c503bf4e; quiet fly A/B, seed 1640873221: column-wait p95 500.7 ms against 533.9 ms before it, frames alike, so no regression; the fly route fails its limits on both sides)
- **Replaces:**
  - `PoiSiting.StartWorld`, `WorldForce.Current` and `PoiSiting.Loading` with a context passed into `PlanetWorld.Build`, made from the world key;
  - plus a generation check on every worker job: `Place.RebuildStale`, the `DepositFinder` recount, `TerrainStreamer` voxel and height jobs, world builds.
- **Closes:**
  - SA C-A1 (every moon and star world is built as a start world);
  - C-A2 (the forced roll on every world);
  - C-A3 and C-A4 (counters and races).
- **Also swept:** `WildlifePatch.RollAhead` (the destination's first wildlife patch) and `MakeOrbit`'s wreck shapes built on a worker (`StructureShapes.Hold`/`Return`). Neither has a generation check.
- **Found (T1.1, 30 Nov):** the `DepositFinder` recount runs on the main thread; its fault was a static cache keyed to the last world's store, and the ore counts now live on each zone. The streamer's horizon job was already dropped when `Clear` nulls it. `MakeOrbit`'s worker part is the orbit's prepare job; `StructureShapes.Hold`/`Return` run on the main thread. The context comes from the world's maker, not its key (T3.1a). Two worlds building at once give the same result as one at a time. After the `TerrainStreamer` changes, rerun the fly route's column-wait p95: a streamer change regressed fly on 14 Nov (fixed in 5987c13f).

**T1.2 Attach and Detach with handles** (M, high effort) — **DONE 30 Nov** (test-build 2bcc0aac; Game's own start-world hooks sit behind one `Game.Attach`, still on the start world: moving them to the sleeper's world is T2.5's)
- **Replaces:** `Vessel.Register`, `Handover.Move` and `SurfaceZone.Remove`'s hand-kept lists with `Attach(world)` returning a handle, and `Detach(handle)`. Every `+=` on a world moves inside one.
- **`Move` happens at once:** detach, attach, and the record marked dirty, in memory, with nothing waiting on a write (ARCHITECTURE.md 4c). T3.3a adds the loss or duplicate audit inside it, in memory, before the holder changes. Saving it is T3.3a's commit queue.
- **Closes:**
  - SA C-B1 (vessel weather subscription leaks; ships never struck by lightning on another world), with the `VesselDamage.OnWeather` guard deleted;
  - C-B2 (shots in flight jump on another world's frame shift);
  - C-B3 (SkyTraffic).
- **Force fields re-bind** their emitters on `Attach` and `Detach`, so fields on a ship that crosses worlds keep working.
- **Proof:** a lightning strike on a moon reaches the handler of a ship there. A freed hulk is gone from every list. Shots in flight on a moon stay on their line across a frame shift. (Shots in orbit only step after T2.5, which proves them there.)

**T1.3 One settings object, and rules per world** (S, medium effort) — **DONE 30 Nov** (test-build 73f41f8a; the suit's 12 to 26 °C clamp named in OW risk 2, Suit.cs:118, is the climate pod's band, a device rule, so it stays game-wide)
- **Replaces:**
  - mode and Creative living in three flags and copied into every world and machine, with one game-level settings object read when acting;
  - planet and climate rules, which become the world's own, read from its spec.
- **Closes:**
  - SA C-C1, C-C2, A-3.6;
  - OW risk 2 (the suit's temperature clamp is the starter's);
  - the two settings stores (`user://settings.cfg`, GameSettings.cs:22, and `user://audio-settings.json`, SliceAudio.cs:39) become one;
  - the spawn distance becomes a host simulation setting in the game settings, and the static `SpawnReach` (SpawnReach.cs:26-27, set from a client's display settings at Game.Settings.cs:120) is deleted. T2.4 and T2.6 only read it;
  - **a core's 1 g is one game constant** (`Units.StandardGravity`), not a planet rule. Today it reads `zone.Data.Rules.Planet.Gravity` (Vessel.cs:322, 360; Vessel.Hulk.cs:86), which this task makes per world, so cores would take a high-g world's pull. A wreck claimed in orbit takes the starter's surface gravity instead (`Claimed(Game.Surface.Physics.Zone.Strength)`, Spaceflight.Hands.cs:239). All four take the constant;
  - **a world's gravity is standard g × its own `GravityScale`** (DESIGN.md 588). Today a body's gravity is the starter's surface gravity scaled by its size against that system's home (`StarSystem.GravityOf`, StarSystem.cs:154, fed `Game.Surface`, Spaceflight.Worlds.cs:119, 129), so another star's worlds are scaled from the starter. `GravityOf` goes.
- **Proof:** switch to Creative while away, arrive at a world made earlier, and its machines charge nothing. A frozen moon's own rules give its temperature range, not the starter's, checked on the world's rules. A world at another star has standard g × its own scale. A core on a high-g world still gives 1 g. (The suit reads them in T2.5, which proves it in play.)

**T1.4 Every world has every system** [#3](https://github.com/pipspcrepair-ops/GalHack/issues/3) (L, high effort, 3 slices: every system on every world, with the probe; no swallowed faults and required collaborators; one air figure; faults it uncovers go on T0.5's known-failure list with an owner; depends on T0.1a's probe and T1.3, because air and the other facts come from the world's own spec) — **slice 1 DONE 30 Nov** (test-build 08a8738b: every system on every world with named facts, the probe on start world, orbit, moon and another star, shots step in orbit; slices 2 and 3 to come. For slice 2: the "world still being made" waits in SurfaceWeather, WildlifePatch and SkyLight are callers waiting on readiness (rule 10). Left for T2.5: `Spaceflight.Hands` still uses `Game.Zone.Sfx?.`) — **slice 2 DONE 30 Nov** (test-build 91666380, pushed with 3f58820c: one fault path, Checks.Fault through the zone, reported once with world and seed, logged in play, a FAIL in tests; the catch-and-continue sites gone; required collaborators (SleeperTool's six, the decorations library, PhysicsRules, the focus of PoiPlaces, Hulks, RuinLoot and SkyTraffic) throw by name; SurfaceWeather and WildlifePatch wait on Arrived; FaultTest plants each. It brought to light a race: one deco planner shared by every worker, fixed at its root in 3f58820c (one planner per dressing, the forge's caches concurrent; ArrangeTest's 8-thread check). Left: Place.cs's rebuild-race warning and ClipGround's retry log; SurfaceZone.Focus and the weather's Observer, Enclosed and Shelter stand-ins go to T2.5) — **slice 3 DONE 30 Nov; T1.4 DONE** (test-build 2e48e0bc: one oxygen figure per world from its spec (the sky's oxygen by air kind; 0 with no air and in orbit), one threshold (the suit's 16%) through OxygenRules.Breathable; Bestiary's archetype table and BadAir's 15% gone; HasAir stays an atmosphere being present, Breathable is a named fact; AirTest stages air just under 16% (red before: 0 of 12 masked). **Found:** the suit still reads the start world's air on any other world with air (T2.5); radiation has the same two sources (Conditions.RadiationOf and slice.json radiationByArchetype, the second overwriting the first): one figure per world, a small job; thin air: DESIGN has suits draining in thin atmosphere, but the figure ignores how thick the air is (owner's call) — **thin air DONE 1 Dec** (test-build e6316a66, owner's 30 Nov rules in DESIGN's air bullets: usable oxygen is the figure times the air's thickness, rolled per world in its size class's range and thinning with height; short of breath gradually from 16% to the 7% floor; swamp and alien air toxic, ice air under the floor; extreme heat and cold hard to breathe; a sealed helmet draws suit oxygen in step with the shortness it spares; AirTest red first on each, 5 fresh seeds green. T2.9 moves the thickness roll into the body's record with air's other facts))
- **Builds:** orbit and every other zone get the same systems as a surface, with empty data and named facts (`HasAir`, `HasLife`, `HasWater`, ground present). This replaces stand-ins and nulls.
- **Deletes:**
  - every `Zone?.Planet == null` early return: ArmsHost.cs:110, BlockDoors:166, ForceFields:62, SkyLight:91, PoiPlaces:127/144, RuinLoot:36, Underworld:57, PlaceFauna:599, Hulks:61, SkyTraffic:108, Game.Scanner:65, BuildTool.Whole:149;
  - `?.` on required systems.
- **Also:**
  - **No fault is swallowed** (SF R4). A generator or meshing fault is logged with its world key and seed and fails a test run, never dropped quietly: `catch (Exception) { continue; }` with no log (Place.Deco.cs:79, HullVessel.Finish.cs:143, Town.cs:513), `catch (KeyNotFoundException)` that skips or returns false with no log (Town.Rooms.cs:77, PlaceParts.cs:86), and places, hulks, meshes and routes dropped after `PushError` (PoiPlaces.cs:312, Hulks.cs:69, Place.cs:419, Town.cs:367, Town.Runs.cs:94).
  - **Dust reads the world's grit through the world,** not `Zone.Planet.Grit` (ArmsHost.cs:1069; SleeperTool.cs:338, 379, 451; SF #5), which throws once orbit has dust.
  - **Required collaborators are required.** SleeperTool's `Places`, `Debris`, `Sfx`, `Fx`, `Arms` and `Builder` are passed in when it's made, not set afterwards and called with `?.` 30 times (SleeperTool.cs:53-60; SF #10). A missing decorations library or physics `Hover` block fails loudly instead of falling back silently (Place.Deco.cs:36-45, HoverBike.cs:440; SF #11, #12). Hooks that default to stand-ins which look like they work go too, such as `Focus = () => Vector3.Zero` (PoiPlaces.cs:32, Hulks.cs:30, RuinLoot.cs:22, SkyTraffic.cs:31; SF #9): they're passed in when made.
  - **Orbit's loot is made like a surface's:** today orbit's `Lootables` is made without `BodyAt`, `Settle` or `DrawnOf` (OrbitZone.cs:180; SA G1).
  - **Wrongness isn't forced to 0 in space** (Game.Wrongness.cs:52; SA C-G1). It comes from the world, which has no Husks in orbit until they're placed there.
  - **Weather comes from each world's facts** (air, star activity, fields), never its layer (ARCHITECTURE.md 8). Orbit's facts give no weather today, and its weather system still gives the `Strike` and `Events` API, with no hits. (`Hazard` and `Hazards` are already gone.)
  - **Air is one fact per world, not a bool** (owner, 29 Nov: kept as an oxygen figure, so thin air still drains a suit less than vacuum and rooms can drift). Today two oxygen sources disagree:
    - Bestiary's `BadAir` (Vacuum or Oxygen < 15, shared/Bestiary/Core/Conditions.cs:72) uses archetype figures;
    - the sky's `OxygenByAir` gives Ash 13% and Sulfurous 6%.

    They become one oxygen figure per world, from its spec, read against one breathable threshold, the suit's 16% (`vitals.json` `breathablePercent`; `BadAir`'s 15% goes). `HasAir` is derived from it. T4.4 adds the query at a point.
- **Closes:**
  - SF (about 105 hiding calls), SF #9, SF R4 apart from the ledger audit and the failed restore (T3.3a);
  - **NO WEAPONS IN SPACE** in part: the guard that stops shots and NPC weapons stepping in orbit goes. The second stop, ArmsHost being a child of the starter zone (Game.cs:320-322), goes in T2.5;
  - SA C-G1 (empty stand-in wildlife and weather, wrongness forced to 0), C-G2 (the scanner's `InSpace` guard, Game.Scanner.cs:65).
- **Proof:** the world probe passes on every body for the zone's systems (T2.6 adds the places rows). A missing system throws in tests. A swallowed generator fault fails a test run.

**T1.5 The same seed builds the same world** [#735](https://github.com/pipspcrepair-ops/GalHack/issues/735) (M, high effort; after T0.1a, to build the moon and another star's world; T0.5, so its check runs in the full gate; and T1.1, because worker threads racing on `StartWorld` and `WorldForce.Current` are one cause) — **DONE 30 Nov** (test-build 428a67df: `Round.Lay` toggling the static `Round.Cut` across threads, and `HomeCulture.Of`'s cross-world static cache; SameWorldTest checks start world, moon and another star's world at 16 and 64 km; tests' own rolls come from the run's seed)
- **Today:** the world fingerprint test (`SurfaceTest --only=Dump`, 13 Nov) found city planning giving a different city, lots and grounds for the same seed on two runs: 2 of 12 worlds at 16 km and 1 of 4 at 64 km. T1.1's WorldBuildTest (30 Nov) also saw two Water Treatment Works seated 1 m apart when the same seed was built twice; it fingerprints only what the context decides and prints a note when seating differs, for this task to make a check. T1.3 (30 Nov) found WorldBuildTest --to=moon going to a different moon on each run of one seed (Near moon regolith, Sister moon lava, Sister moon ice, seed 4295613417105450160): which moon the harness flies to, or the moons themselves, isn't fixed by the seed. Storage keeps only the seed and the changes (ARCHITECTURE.md 4b), so a world that rebuilds differently puts its saved changes on the wrong things. Co-op (F4) needs every machine to build the same world too.
- **Finds and fixes the cause:** a step that depends on run order, time or threads (worker completion order, hash or dictionary order, a shared random stream drawn from more than one thread, the clock). Fixed at that step, not by retrying until two runs agree.
- **Not this task:** seeds that change when the generator's order changes (SA 5.2: `SpawnSeed = rng.NextU64()` during placement). That is T3.1a's seed helper. This task is the same code giving two answers.
- **Closes:** playtest "Worlds are not deterministic" (playtest-list.md, "Worlds are not deterministic").
- **Proof:** every fresh seed is built twice and fingerprinted, on the start world, a moon and another star's world, at 16 and 64 km, with random seeds each run. The check joins the full gate (T0.5), so a batch run catches any later task that brings the drift back.

**T1.6 The Skiff's climb into orbit stalls** (S, medium effort; after T0.5 and T1.3, which changes every world's gravity and could undo the fix) — **DONE 30 Nov** (test-build 838c9a2d: no stall left to fix. The 13 Nov stall was the old small-grid Skiff; the 1 m grid Skiff, 300 kN up on 20.7 t, crosses in 21.5 to 23.5 s on 11 fresh worlds. MoonTest now fails either climb over 60 s, with the figures)
- **Today:** MoonTest fails "it crossed into orbit" on some worlds, on clean code too: the Skiff climbs at only about 5 m/s (playtest-list.md, "Open test failures (13 Nov)"). The entry's "6.8 km" can't be right with the 1,060 m crossing (orbit.json:59), so the job re-measures first. Before a guard in `Bindings.cs` it also threw at line 107 and never built the Skiff. That points at the vessel's climb (thrust, mass or drag against the world's gravity and air), not the surface-to-orbit seam.
- **Finds and fixes the cause** in the vessel's climb, not by easing the test.
- **Proof:** MoonTest's climb passes on fresh worlds, and the entry comes off T0.5's known-failure list.

**T1.7 Z-fighting: one rule at every builder, one failing check** (M, high effort, 2 slices: the rule in every builder; the scene check as a failing test; after T0.5, whose test run it joins) — **DONE 30 Nov** (test-build faf5aaa9: one cut rule, stand-offs deleted, ZFightTest fails on any pair; same Forward+ seed 3,142 pairs before, 1,750 after; per piece blocks, ship forms, bodies, containers and the bike to 0; the rest listed for T1.7b. On Forward+ the owner's kinds showed no visible fighting before or after)
- **Today (owner: "it's everywhere"; 9, 17 and 18 Nov: "z-fighting based into decos and ship parts across the entire game", cargo containers, painted floor finishes):** one detector and rule exist, `Coplanar` (shared/Geometry/Coplanar.cs: `Find` returns faces of different looks lying within `Gap` 2 mm and overlapping; `Separate` stands a part `Standoff` 3 mm off the face it lies on). But each builder opts in on its own: the POI generator (`MeshStandoff`), deco (`DecoStandoff`) and the bestiary (`MeshBuilder`) do; the block mesher for ships and bases (building `ChunkMesher`) and every other mesh builder don't. The whole-scene check (`Staging.ZFight`, `--view=zfight`) only prints pairs; nothing fails. The stand-off is a fixed 3 mm, which flickers at range and at grazing angles (the floor finishes). Unfinished work making `Find` fast enough for whole meshes (buckets, threads, block faces known apart) sits on `proto/zfix` (f917d188, saved 26 Nov, not reviewed).
- **Builds:** every mesh the game draws passes one path that keeps the rule by construction: whatever lies on a face stands off it, or is cut into it or merged with it. No builder places a flush face of another look. The stand-off follows the depth buffer's precision at the distance the face is seen from, not one fixed figure.
- **Found (30 Nov):** the Mobile renderer's depth buffer is 24-bit: faces 3 mm apart fight from about 50 m, 3 cm apart from 500 m, 10 cm from 1 km. Forward+ (32-bit) was clean at 3 mm at 1 km. No stand-off sized to the farthest view can hold (it would be 25 cm at 460 m), so the one path cuts: what lies on a face of another look is cut into it, at every range. Parallel surfaces more than 5 mm apart can still fight far off; the fix for that is a 32-bit depth buffer (Forward+, rolled back on 23 Nov for far lamps blooming, or an engine change) or a larger camera near plane: **owner's call**. *(30 Nov: Forward+ is in, test-build 9cdd57cb, so the depth buffer is 32-bit; T1.7's distance shots are redone on Forward+.)*
- **Replaces:** the per-builder stand-offs (`MeshStandoff`, `DecoStandoff`, the bestiary's) with that one path; the deco and bestiary coplanar tests fold into the one check.
- **Proof:** `Staging.ZFight` becomes a check in the test run that fails on any fighting pair, at the start's place, a city lot, a ruin, a capital hulk, a player-built ship and base with every block and device, and the cargo containers, over fresh seeds; and one per generated piece (every block, device, deco, POI part, creature, ship form). Owner's shots re-taken from a distance and at grazing angles: floor finishes, containers, door insides, ship parts.
- **Closes:** the playtest list's z-fighting entries ("Lots of z-fighting on a lot of objects", "Z-fighting still on painted floor finishes", "Z-FIGHTING ON ASSETS", "Z-fighting on the inside faces of doors").
- **Every builder after it** (F10's places, F12's fauna, F13's ship forms from `proto/shipforms`) goes through the same path, and the check covers it.

**T1.7b Z-fighting: the pairs between separate pieces** [#4](https://github.com/pipspcrepair-ops/GalHack/issues/4) (M, high effort; after T1.7, which built the one cut path and the check)
- **Today (T1.7's check, 30 Nov):** about 340 deco pieces overlapping other deco pieces where they are placed, each run; roads lying 1 to 2 mm on the terrain (Infra/Mesh against Terrain); machine-screen glass bezels against their glass surface (about 30); the Tells mesh (about 20); pieces left in the per-piece check (deco 61, places about 120, one ship-form chunk seam with 4 pairs); and the first-person hands rig, whose held models are never passed through the cut.
- **Builds:** each one through T1.7's one path (`Coplanar.Cut`), never a second rule. Deco placement never overlaps one piece with another. Roads are cut into the ground or lifted by the terrain's own rule. The hands' held models are baked per item through the cut (`Assembled`), or their parts moved apart in data.
- **Proof:** ZFightTest passes with none of T1.7b's rows left; before and after shots at the distances where each pair fought, same seed, on 3 worlds.
- **In slices (owner, 30 Nov: "Land in slices"):** once its check became sound, T1.7b found more kinds than one job holds. Each slice lands on its own; every kind still left has one exact known-failure row owned by its slice, and no row is ever widened to take a new kind (30 Nov the safety classifier refused an agent widening one; the owner chose exact rows per slice).
  - **Slice 1 (landing):** the check made sound (double weights, the true plane gap, axis-and-cell buckets, two-sided cards, all-corner colours, the sub-pixel floor, every mesh measured against its own origin as the renderer draws it; five direct rule cases red on T1.7's check, green now); held tools, weapons, screen bezels and ore tells cut; rugs (a piece overlaps a rug only standing wholly on it, raised to its top); the sphere's exact poles (the inside-out body face); one floor lift for every dresser; the same seed gives the same stops and counts — **DONE 1 Dec** (test-build 83b2b493; every kind still found has one exact row owned by slices 2 to 6, tested against all 40 distinct lines of 7 runs on 5 seeds; walk and fly frame checks the same as before on a fresh seed).
  - **Slice 2:** pieces rest on what lies under them (the floor, a rug, a support's real top, not its declared height), and placement clashes by real shape, so broken or overgrown pieces don't spill into the next. It owns DressTest's two rows too: a piece knocked over in a ruin falls into a cell the place's debris filled, and Overgrow lays a bloom or vine bit 2 to 4 cm over the floor touching nothing. — **DONE 1 Dec** (test-build 2f72b3d5: pieces rest on what lies under them as drawn and are placed by their drawn shape; a piece's own faces cut as the engine stores their colours, with a margin past the check; a place stood again keeps the cells its dressing cleared; overgrowth lies on the surface it hits; nothing a standing piece draws goes under the floor, and doors and lids open clear of it (CatalogueTest checks every door look; the cryo bed's canopy, doors opened before a lean, one angle per hinge, a knocked-over piece lies with its doors shut). Direct cases red on test-build, green on 5 fresh seeds; its three rows gone. Before and after shots not usable: from a player's eye at 3 to 30 m these pairs barely flicker, and zshots needs to wait for a place's dressing before filming, for slice 6's final proof. Found: one PoiShapesTest doorway-collision failure in a pooled run that can't be replayed, possibly the wider cut on place meshes; watch it)
  - **Slice 3:** place blocks cut across chunks (MeshCut runs one chunk at a time) and dressing kept out of an underground level's wall planes. — **DONE 1 Dec** (test-build e0772b72: a place's blocks are cut as one across chunks; dressing is kept out of an underground level's wall planes; a place's water is cut by every face at its level, either way, the blocks' and the dressing's standing in it (`Place.DressingFaces` into `StandingWater`, each water triangle cut from both sides as one drawn part). ZFightTest.Places' cases red on test-build and 301b0666, green since; the Sewage Works water 52 pairs to 0 on seed 1624370739149857525; 4 fresh seeds and the gate show only listed rows. Left for slice 6: a city works' assembly station against its lot's block (2 pairs), lairs' marks on a place's blocks; and a piece taken from the water leaves its cut until the place stands again)
  - **Slice 4:** terrain against places and infra (a silo's underground faces under the near terrain, infra down-facing faces, flavour ruins at -1 mm), through the ground-level path T1.7 built. — **DONE 1 Dec** (test-build 9ce5a9e6: what is set on the ground is cut against the ground as drawn, which stands flush: infra tiles, a ruin's blocks and spill, and the ground lying on a structure's open face, through Coplanar.Cut; ZFightTest.Ground's cases red on e0772b72, green since; Infra/Mesh pairs 8 to 0 on seed 5841694049934971904. Left for slice 6: an ore tell against a base set on it (#754) and slice 3's water works case on seed 4095965534558458840 (#755))
  - **Slice 5:** far terrain rings and doubled plant tufts, if the check sees them. — **DONE 2 Dec** (test-build e8eead9e: every kind on its two rows was a gap in the check. Headless, a multimesh's instances read back as the identity, so far plants and ground cover were counted piled at their node's corner; the check now reads the buffer as drawn, 5,005,266 pairs to 0 on one world. One real kind fixed: a plant's own tubes over each other at a fork, now cut in Sculptor.Finish through Coplanar.Cut. ZFightTest.Terrain red on 1079b6bf's check, green since; shots identical, since the piles were never drawn. Left for slice 6: plants and cover in one plane by chance, cover not cleared under a base or ship, and row 233's StructureClipper sliver at a ship. Found: ApplyReach misses @-named batches, T7.7 [#790](https://github.com/pipspcrepair-ops/GalHack/issues/790))
  - **Slice 6:** residues (the sleeper's soles 1.7 mm over a deck face, the Trader Tug's cockpit, deco pairs drawn in scenes but not in the forge's meshes, door leaves, two creature lairs laid on one spot; an ore tell's rock against a base set down on it [#754](https://github.com/pipspcrepair-ops/GalHack/issues/754); and a room's dressing standing in a water works' water, slice 3's case still failing on one seed [#755](https://github.com/pipspcrepair-ops/GalHack/issues/755); and a place's dressing against a person's hands at a city works, seen once [#766](https://github.com/pipspcrepair-ops/GalHack/issues/766)). Since slice 1, ZFightTest's stops leave the sleeper's figure out (where its soles rest changes run to run), so slice 6 checks the soles directly: the sleeper stood on a deck, its soles against the deck's faces.
    - Owner, 1 Dec ([#782](https://github.com/pipspcrepair-ops/GalHack/issues/782)): the damage detailing on a damaged shuttle's hull blocks z-fights with the block faces, seen from inside it in creative. Damage is drawn two ways, so which one fights is found first: the block material's scorch and crack pattern (BlockMaterials.cs around 337 and 363), or the hit marks' decals on the hull (DamageFx.cs around 271). A fighting mesh goes through T1.7's one cut path. A fighting decal gets the decal's own fix.
    - From slice 5 (Director, 2 Dec, proto/t17b-terrain), once the check read instanced plants and ground cover where they are drawn. None of these is visible (shot flicker 0), but each kind is owned here:
      - **Plants whose faces lie in one plane by chance:** two broadleaf trunks crossing 4 m apart, a fern's frond on the sloping ground, a tuft on a far plant.
      - **Ground cover tufts whose faces lie in one plane by chance:** two tufts 13 cm apart, a forb's leaf along the slope it leans with. These show in the far chunks' redraw and the scene checks too.
      - **For both:** the slice either changes scattering so no two instances' faces share a plane, or shows the pair stays below the check's sub-pixel floor at every distance it is drawn. Which one is the slice's finding, for the owner.
      - **Ground cover isn't cleared under a base or ship set down on it:** a leaf in a hull's underside, 0.12 mm. Cover under a structure's footprint goes, as slice 4 did for the ground itself.
      - **StructureClipper's cut of the near ground at a ship leaves a sliver along a cut line** (row 233's real kind, 3 pairs, 0 mm). The cut goes through T1.7's one path.

**T1.8 Memory per world** (M, high effort, 2 slices: measure, then cut; after T0.4; owner, 29 Nov: "Memory task first", "10gb be the max, with 16gb being the recommended", then "aim for around 10gb up to 16gb") — **DONE 30 Nov** (test-build 754bce12; min-spec stand-in, fresh seeds: 4 worlds 7.9 to 10.9 GB before, 6.1 to 6.6 GB after, one world 5.0 to 5.3 GB, freed planets back within 10 s. Per-space Jolt memory follows `max_body_pairs`, so neither limit changed; see T2.7)
- **Today (T0.4, 29 Nov, on the 4-core stand-in):** one world's process already holds 4.9 to 9.3 GB private memory, depending on the seed, against a minimum spec of 8 GB. Each extra loaded planet adds 0.5 to 2.7 GB private and 0.3 to 2.6 GB managed, and 120 to 230 MB of video memory, a moon less. Freeing 2 planets gives back 0.5 to 1 GB of managed heap but only 95 to 250 MB of private memory. **Measured (30 Nov, slice 1):** a freed world is never collected, because its place-builder thread (`PoiBuilds`) is never stopped (`PoiLayer.Clear` runs only on Build) and reaches the whole planet through `builds.Hold` (PoiPlaces.cs:207); the GC also keeps 0.4 to 2.7 GB free but committed from world-making garbage (1 to 8.5 GB allocated per world). The largest holders per world: the infra plan's block grids (90 to 800 MB), every tile's finished builder kept (130 to 400 MB, InfraLayer.cs:166, 236), the flood-fill stack `PlaceFauna.Reach` keeps (16 to 256 MB, PlaceFauna.cs:369), and 35 to 43 Jolt spaces at 12.9 MB each (`max_bodies` 20480). Terrain, wildlife and the galaxy are small (under 130 MB together).
- **Measures first:** where one world's memory goes, by owner: terrain voxels and heights, place layouts and meshes, collision, flora and far-tree nodes, wildlife, the galaxy and system records, textures and shader caches, and the managed heap against native. Also why freeing returns so little private memory.
- **Then cuts,** by the largest holders first, until the host's stated peak (ARCHITECTURE.md 2b: 4 occupied worlds with their cabins and destinations) aims for about **10 GB** for the whole process and never goes over **16 GB**. The recommended machine has 16 GB. One world on the minimum spec fits inside its 8 GB with headroom. Nothing is cut by lowering what a world is (its size, places or life). Undrawn worlds hold no view nodes, which is rule 12 (T2.7). Freed memory goes back to the system.
- **Proof:** a memory check in the multi-world PopRoute route (T0.4's `--only=worlds`, brought in as a test): private, managed and video memory per world loaded, frozen and freed, with anything over 16 GB failing the check and anything over 10 GB reported against the aim, on fresh seeds.

**T1.9 Ladders and the walker's leftovers** (S, medium effort; after T1.8 and T0.7's PlaceTest split, which holds the pit-foot ladder) — **DONE 1 Dec** (test-build 77f004e5: on a ladder W follows the camera (down past 30 degrees below level), S the reverse, Space lets go with a hop back, Ctrl climbs down; a ladder is held by any of its cells from the feet to the body's height (LadderHold.Reach); the pit at its foot was a T1.7 regression (Structure.Floored opened the ground under every ground-floor room, 0.8 to 1 m deep), now shut unless a cube is there; every set-down by position goes through Survivor.PlaceOutside, held until the ground's collision there is built; stairs walked down keep their footing (Steps.Down). ClimbTest, FallTest --set-down, PhysicsTest --steps and StartTest red on b582d8f0, green on fresh seeds; before and after shots on 3 worlds. Not reproduced on b582d8f0, so no new check: the 7 cm bounce, hilltop sticking and deadly slides (PhysicsTest's Hilltops passes); the named swamp seeds walk with no rescue)
- **Already fixed, not part of this:** the ROOT MOVEMENT BUG (ramps, angled and half blocks, the Outpost's pad, roof and door) merged 14 Nov in e8a27591, proved by `PhysicsTest.StandOn`; the stuck hopping after a jetpack landing on city ground, by `ClimbTest --landing` (owner, 1 Dec: "long been fixed").
- **Left:** ladders (owner, 30 Nov; playtest-list.md@74c914fb 279): W moves the way the camera points, S the reverse, Space lets go (`WalkController`, `Legs.Vertical` today: W up, Space up), and city_fire's ladder can be climbed from its foot in the pit. The walker's leftovers from 281, unproved since e8a27591: stuck on hilltops or sliding to death down hills on hilly worlds, the 0.6 m feet bounce near a 7 cm step, and the fall through the ground to y -1040. The swamp walk's ground rescues (280, 933) are likely fixed (22 fresh worlds with no rescue) and get one re-run of the named seeds.
- **Proof:** over fresh seeds, before and after: a ladder climbed both ways by looking up and down, left with Space, and climbed from the pit's foot; a walk over a 7 cm step with no bounce; hilly-world walks with no hilltop stick, no deadly slide and no fall-through; the named swamp seeds walk with no rescue.
- **Found 1 Dec:** city_fire's ladder: the feet stand 0.8 m down in a pit in the ladder's own column, so W never takes hold (ClimbTest `--seed=5384659666991781909 --ladders city_fire`, every run). The sleeper set down at a place's way in before the ground's collision is built falls through and is never brought back (the PlaceTest split; a race, `--seed=145075656300387163` 2 of 3), the same fall as the walker's leftover to y -1040. The bunker's stairs need a jump on an arid world (StartTest `--seed=3197808691315829158 --planet=arid`, every run).

**T1.10 J doesn't say NOT FITTED while a fold spools** (S, low effort; no dependencies) — **DONE 1 Dec** (test-build 3b46dbd2: the readout comes from the drive's own state, CANCELLED, SPOOLING n S or the real refusal, through one SayJump for J and both map buttons; the FoldTo delegate and its ?? fallback gone; FoldTest red first on test-build ("NOT FITTED"), green on 5 fresh seeds, and NOT FITTED with the drive taken out)
- **The bug:** pressing J during a fold's spool shows NOT FITTED (playtest-list.md@74c914fb 771): `FoldTo?.Invoke(Target.Star) ?? "NOT FITTED"` (Spaceflight.Jump.cs:100) reads a missing handler as a missing drive.
- **Builds:** the jump readout says what is happening (spooling, its time left) from the drive's own state; T2.8a's jumps per vessel keep it.
- **Proof:** a fitted ship spooling a fold shows the spool, never NOT FITTED; a ship with no fold drive shows NOT FITTED.

**T1.11 Collision arrives on the seed's ticks, not the clock's** [#5](https://github.com/pipspcrepair-ops/GalHack/issues/5) (M, high effort; after T0.7's PlayerTest split, whose LoopTest holds the drift rows, and T1.1's per-world context, which holds each world's streamer; T2.4's world ticks and T4.10's frame budget inherit it) [1 Dec status: OPEN · T1.11 · ready: the PlayerTest split (eca286a7) and T1.1 are in; not started, under the owner's 1 Dec usage pause]
- **The bug** (Director's trace, 1 Dec): one seed's two runs match to the tick until the sleeper crosses a streaming boundary (tick 1096 on seed 1298375719623781346). In that tick, the feet differ by 0.1 mm, the collision bodies by 89 against 75 and the tree colliders by 30 against 32. From there the streamer's pending work differs (60 against 20), and the runs part into different ore pits, base sites and death landings. This explains PlayerTest's 6 drift rows (now LoopTest's) and the run-to-run parts of playtest-list.md 939 and 943.
- **Cause:** TerrainStreamer builds a chunk's mesh and collision faces in one voxel job on a worker thread (`Task.Run`, `NeedFaces`) and applies both on the main thread within a wall-clock budget (`UploadBudgetMs`, 3 ms by Stopwatch; TerrainStreamer.cs around 617-644). Tree columns are built on the main thread under `UploadBudgetMs * 1.5` (TerrainStreamer.Solids.cs:80). The requests themselves come from `_Process`, around `Focus` (TerrainStreamer.cs:485, 538, 600-607), so they follow the frame rate. So the tick a chunk turns solid depends on frame rate, thread timing and machine load, not on the seed.
- **The rule:** what the simulation touches comes in on ticks; only what is drawn comes in on the clock.
  - Requests are made on the tick, from the interest points' simulation positions, never from the frame.
  - A chunk's collision, and its trees', goes live a fixed number of ticks after it was asked for, in request order, at most a fixed number per tick, so a boundary crossing can't pile onto one tick. Collision is applied apart from the mesh.
  - If a build isn't finished by its tick, that world's tick waits for it; other worlds' ticks don't.
  - Meshes and their upload stay on the wall-clock budget, since drawing never changes what happens.
  - One rule for every streamed solid (terrain, trees, places' collision when T4.8 streams it), on every world.
- **Not this task:** making the wait rare is T4.10's frame work. The lead in ticks is set so the minimum spec almost never waits.
- **Proof:**
  - Over random seeds, two runs, one at 60 Hz and one at 240 Hz with the machine loaded (the 4-core stand-in plus a busy process), match tick for tick through a walk, a bike ride and a flight that cross many streaming boundaries. A fingerprint of every body's position each tick is compared.
  - LoopTest's drift rows pass.
  - On the minimum-spec stand-in, the walk, bike and flight routes show no new frame spike from the wait (the frame check).

**T1.12 No NaN pixels** [#655](https://github.com/pipspcrepair-ops/GalHack/issues/655) (S, medium effort; no dependencies; a regression on test-build e469c8a8, and important to the owner, so it stays in Tier 1 while the other bugs of 1 Dec wait in Tier 7) — **DONE 1 Dec** (test-build 6c468aa7; FlashTest)
- **The bug** (owner, 1 Dec: "DISTANT FLASHES ARE BACK"): two black squares with white halos on the loading screen (seed 5841694049934971904). They are NaN pixels that the glow spreads, the same look as the far blobs fixed when the move to Forward+ landed (9cdd57cb). Suspects: the distant planets in the sky, or the roaming NPC ship.
- **The rule:** no shader writes a NaN or an infinity. The cause is fixed in the math that makes it: the input is bounded where that math needs it (a zero length normalised, a divide by a distance or depth that can reach zero, a power of a negative). The output colour is never clamped afterwards.
- **Builds:** a frame check that reads the lit picture before glow and fails on any NaN or infinite pixel, run over the loading screen, the sky with far planets, and the NPC ship near and far.
- **Proof:** a before shot on the owner's seed showing the squares, and the after shot without them. The check fails under a planted NaN and passes on 5 fresh seeds.

**T1.13 The bunker's site search is bounded** [#767](https://github.com/pipspcrepair-ops/GalHack/issues/767) (S, medium effort; no dependencies. A regression on test-build e6316a66: the thin-air merge, f435f1bd, made the way out breathe freely. It freezes the start, so the journey can't begin: Tier 1, not Tier 7. T7.3 changes `Bunker.FindSite` too and was already running on 1 Dec. Either may merge first, and the second rebases onto it) — **DONE 2 Dec** (test-build ba1e9a92: the free-air ceiling is worked out once, and spots over it are turned down before `Fit`; one budget of 1,000,000 candidates, set from the worst of 50 fresh seeds (989,153), covers both passes; the any-air site comes first, so the best found wins. Red seed 5903156049866327638: 765 s before, 74.6 s after on the stand-in, the same site; the same site as today's on all 61 of 64 worlds that today's search finishes. The full budget takes about 108 s on the stand-in. #738's two seeds don't reproduce on test-build: the start site comes 2.6 s and 2.7 s after the city)
- **The bug** (T7.3's agent, 1 Dec): on thin-air worlds, starting the game hangs on the main thread.
  - Seed 3868558042697269723 is temperate with a city start, and free air reaches only about 28 m up. It hung about 65 minutes, then fell back to a site without free air.
  - Seed 1097714950746032706 hung 93 s.
  - Big-city starts still generating after 120 s ([#738](https://github.com/pipspcrepair-ops/GalHack/issues/738); TabMenuTest, JetpackAlertTest). Traced here first: if the start is in `Bunker.FindSite`, it is this bug; if not, it gets its own task beside this one, on the journey's path. — **Closed 2 Dec, not reproduced:** both seeds predate T2.9 slice 3 and now make other worlds; on test-build ba1e9a92 the start site came 2.6 s and 2.7 s after the city, and both tests passed.
  - Seed 5903156049866327638 (Director, 2 Dec: an orange dwarf, temperate meadow, highlands and a perpetual storm, a city of 147 lots) never reached play in BaseBuildTest. It stalled after the city was laid out and before "start site:", until the 12-minute watchdog, on test-build 1079b6bf too.
- **Cause:** `FindSite` (Bunker.cs:208) decides whether to look for free air from the air at the world's sea level alone.
  - So a world whose free air ends below all the land in reach still runs the whole free-air pass. It tries every candidate before the any-air pass begins.
  - Each pass climbs the ladder: strict, then rough, then 38 degrees, then along steep sides (Bunker.cs:226-235). That is four `Search`es out to 130 rings, plus `AroundPlaces` round every place within 12 km.
  - `Fit` runs on each candidate before its air is checked (`AirDoes`, after `Fit`).
- **The rule:** the search's work has a fixed bound, the same on every world, and today's choice of site is kept.
  - **Free air outranks the ladder,** as today and as DESIGN.md asks: "A start site is chosen where the air breathes freely wherever its world's air allows it" (the air bullets). A free-air site on a rough rung beats an any-air site on the strict rung. Each ring keeps its best site by score.
  - **The free-air ceiling is worked out once,** from the world's air record. Air thins with height by one rule that depends only on height (`AirAt`, SurfaceZone.cs:171; the task confirms `WorldRules.ThicknessAt` only ever falls with height), so the height where free breathing ends is a number, not a search. Toxic air has no ceiling.
    - The ceiling is compared with the height of a standing eye over the way out: the candidate's ground, plus the stairs' rise, plus eye height, as `AirDoes` reads it. A candidate whose eye height there stands above the ceiling is turned down in the free-air pass before `Fit` runs.
    - If no land in reach lies below the ceiling, the free-air pass is skipped.
  - **One candidate budget covers the whole search:** every rung and `AroundPlaces`, in both passes. The task measures today's worst case and sets the budget, then lists it for the owner. When the budget runs out, the best site found so far wins.
  - The site rules don't change. T7.3's water check is one of them, as is the place in view.
  - Moving the search onto a worker (T2.4) doesn't fix this. A worker would hide the wait behind the loading banner, not end it.
- **Proof:**
  - Before, with the times recorded: seed 1097714950746032706 (about 93 s); seed 3868558042697269723, stopped at a 5-minute cap (about 65 minutes in the report).
  - After, on the minimum-spec stand-in, over 50 fresh seeds plus staged thin-air worlds (free air only below 10 m, below 30 m, and none; the staged worlds' seeds named in the report):
    - the whole search finishes within its budget;
    - every site keeps every site rule;
    - where land in reach lies below the free-air ceiling, the way out breathes freely;
    - on the fresh seeds, the chosen site matches today's wherever today's search finishes within 5 minutes.

---

## Tier 2: the world model
In slices, each merged on its own, within the budgets T0.4 set.


**T2.9 The galaxy from the game seed** [#6](https://github.com/pipspcrepair-ops/GalHack/issues/6) (M, medium effort; depends on T0.1a, and T1.4 so new air values feed one oxygen figure, not today's two; needed by T2.8a and T3.1a) — **slice 1 of 5 DONE 1 Dec** (test-build 5963196d; slices: 1 one star model, 2a star and air in the body's record, 2b sea, 2c rings, 3 the galaxy from the game seed, 4 every planet's axial tilt (owner, 1 Dec). Slice 1: StarModel per kind (temperature, radius, mass, brightness, outer slots; step 1's table, the rest proposed and listed for the owner), and every sky, system and far-galaxy point reads it; StarClass, SkyRig.ClassOf and the per-class tables gone; sun discs by solar-systems.md 6's rule under the owner's one sun scale; no star's high orbit nearer than a yellow dwarf's (298 km); sun energy capped at 1.6. GalaxyTest's one star model and high-orbit checks and SkyTest's sun rule red on e6316a66, green on 5 fresh galaxies. Slice 3 owns the rows for GalaxyTest's sky frame and missing star and SystemsTest's heavy world with no fold crystal) — **slice 2a DONE 1 Dec** (test-build e83eac17: PlanetSpec.Star and PlanetSpec.Air (kind and thickness) rolled once by PlanetSpec.Roll with today's hashes and the owner's ranges; a chosen start kind keeps its kind's air (about 18% of ice and lava starts used to roll airless), the thruster moon made airless before its roll; Cratered is terrain only; every body carries its system's star; barren worlds play the airless drone and airless planets redden no eclipse. SystemsTest's barren, star and shadow checks, MusicTest and AirTest red first, green on fresh seeds) — **slice 2b DONE 1 Dec** (test-build 6d5ff71c: PlanetSpec.Sea (level, land share, liquid) rolled once, level 0 for every body today, so nothing changes in play; every sea-level reader reads it, through one Wet rule, WorldMap.AboveSea and Celestial.Sea for the globe and orbit seam; lava and exotic glow by the record's liquid; the 1,060 m cap, the air's ceiling fade and cloud heights stay in the world's frame. SeaTest (a staged 4 m sea, 25% land, a lava sea) and AirTest red first, green on 5 fresh seeds) — **slice 2c DONE 1 Dec** (test-build f9d3a9d9: Orbiter.Ring (inner and outer edge, colour, band seed) decided by one rule after every moon is placed, the start world by the same rule, no moon ringed; every view reads the record; the random RingTilt and the ring literals gone; one ring look. Orbiter.Axis replaces RingNormal with all its readers: giants roll 5 to 30 degrees from their seed, the start keeps its axis, other planets and moons the pole, so no standable world's sun path or day changes. GlobeTest's rings check red first, green on 8 pairs. Slice 3 owns SkyTest's night-cloud world where the galaxy adds nothing) — **slice 3 DONE 1 Dec** (test-build a40ed018: the start is a set of requirements, found by StartPlace.Of from the seed's galaxy (Galaxy.Find, a rim G or K star) through the one generator, StarSystem.Generate; BuildContext.Start gone, worlds built with a SystemShare; orbit seeds from star and body, one galaxy frame per system, the ledger keyed by the game seed; the owner's start requirements: no crashed ships on the start world, only drive-less derelicts in its orbit (a "drive" tag for #746). Root fixes on the way: deposit salts above the kinds (fold crystal was dug as resin), the cold neighbour kept to the cold band (11 of 91,523 start systems failed their set, 0 after), the sky lists stars in jump reach first, SkyTest finds midnight where it looks. Its four rows red then green and off the list; seeds cited before this merge are pre-S3 (known-failures header). Left: the start found on a worker (below), slice 4's axial tilt)
- **Builds:** the galaxy made from the game seed, and guarantees as a set of requirements any system can carry into the one generator (ARCHITECTURE.md 2). The start's set: a G or K star, at the rim, the player's chosen world kind (DESIGN.md 1528), a 16 × 8 km world, a vacuum moon and the drive materials, and **no crashed ships on the start world** (owner, 1 Dec: "wrecked ships shouldn't be in the starter world POI list"; "That way the player needs to go out and explore to get what they need to leave the system"). Since wrecks carry their drives' materials (#746), one on the start world would hand over the warp metal without the trip to the moon. Like any requirement it is fixed before the roll: the start world's layer roll takes no value that brings a crashed ship (`crashed_freighter` and the `wreck_field` region, world-layers.md). **Its orbit too** (owner, 1 Dec: "Yes, orbit too"): the derelicts in the start world's orbit are only of kinds that never had a warp or fold drive, so by the same loot rule they carry no drive materials. solar-systems.md's start steps (step 3's chain scaling, step 5's first giant, step 8's start system, section 8's moon and drive-material rule) are requirements in that set.
- **Replaces:** the home system built by `SkySystem.For(spec)` beside `StarProfile.Of`; the start is generated like any other, and no generation step asks "is this the start".
- **One star model.** Today there are two: the galaxy's `StarKind` (12 kinds, shared/Galaxy/Core/Galaxy.cs:8, with only a brightness) and the system's `StarClass` (5 values, planet-surface/src/Sky/SkySystem.cs:8), which is what lights a world. `SkyRig.ClassOf` (SkyRig.cs:826) folds 12 into 5, so blue giants, pulsars, magnetars and black holes all become blue-white, and red giants become orange. `StarClass` and both mappings are deleted. Each star carries the physical numbers its class gives: temperature, radius, mass and brightness, from solar-systems.md step 1's star table. Subclasses and the wider spread are F7. Colour, light, its size in the sky, the zones and the worlds' temperatures all come from those numbers.
- **Each body's facts are rolled once, in its record** (owner's Empyrion review, 29 Nov), and everything reads them there:
  - **air is its own fact:** today it is rolled from size for every body but the home one (`StarSystem.Dress`, planet-surface/src/Sky/StarSystem.cs:900, from `PlanetSpec.VacuumChances`), then stored only as the `Cratered` modifier (`PlanetSpec.Roll`, planet-generator/src/Gen/PlanetSpec.cs:159-166), and read back from that name (`Airless`, PlanetSpec.cs:99; Game.Places.cs:50, GameData.cs:449, MusicScenes.cs:25, OrbitZone.Bodies.cs:42); the home spec skips `Dress` (StarSystem.cs:890-893). Air becomes a field of the body record, rolled by the same size rule for every body, the start included. A requirement fixes its fact before the roll, and the roll fills only the facts left unfixed: the start's world kind and its vacuum moon are requirements like any other, replacing `b == FuelMoon` (StarSystem.cs:900); an airless body's surface then follows from its heat (DESIGN.md 664): tidally heated, it keeps its lava or warmed ice (owner, 29 Nov: "the side that is more interesting", as the code does, StarSystem.cs:901); otherwise it is barren and cratered;
  - **its sea:** level, land-to-sea share and liquid kind (water today; lava, acid and methane through F7 and F11), replacing `WaterLevel => 0f` (shared/Terrain/PlanetTerrainSource.cs:53), so a lava sea never needs a path of its own;
  - **its rings:** the per-body ring values that already exist (`RingOuter`, StarSystem.cs:866-874; `RingNormal`, :605) become the only source: inner and outer radius, tilt from the body's equator and a band seed. The sky's random `RingTilt` (planet-surface/src/Sky/SkySystem.cs:270, flagged in solar-systems.md 6), which `RingNormal` is built from today, and the globe's own radii and shader literals (slice/src/Orbit/Globe.cs:822, 837) read them instead.
  - **its axial tilt, every planet's (slice 4; owner, 1 Dec: "I don't see why we can't have an axial tilt on planets. We could use it to feed a 'season' layer later"):** one rule for every planet, giants and the start world included, from its own seed, by solar-systems.md step 9: 5° to 30° usually, rarely 60° to 98°. Today only giants roll one (5° to 30°, slice 2c) and the start world keeps `StarSystem.Axis`; the start's own case goes. Near moons already ride their parent's equator (`OrbitPlanes`, the owner's 22 Nov orbit-plane rule, built), so they tilt with it. Other worlds' sun paths change; that is intended. The season layer the tilt feeds is later work (#734), not this slice.
- **Test starts by key:** `WorldChoice.Start` is a kind of start (starter, vacuum, moon, orbit, star) in T0.1a, because a `WorldKey` can't be known before today's galaxy is built from the start world. Once the galaxy comes from the game seed, `Start` takes a `WorldKey`, as ARCHITECTURE.md 9 says, and the kinds are resolved to keys in one place.
- **The start is found, not flagged.** Today the planet is chosen first and the star rolled to suit it (`SkySystem.PickStar`, SkySystem.cs:167-176), which can give a start a red dwarf, white or blue-white star. The start star is found by searching the galaxy's rim stars for one that can meet the start's set, then its system is generated carrying that set.
- **Closes:** SA A-6.1, A-6.2, A-5.3 (two wreck-seed schemes, dead `SystemSeed`); **MOONS: NO RINGS, SMALL ONES AIRLESS**: rings and air are rolled in the system model from the body's kind and size. This changes only how the planet's spec gets its values; T1.4's one oxygen figure already reads the spec.
- **Proof:** over fresh seeds and every world kind a player can choose, the start system meets every requirement in its set, on a rim G or K star found by the search, and its system matches what the galaxy gives that star. Another system made to carry the same set meets it too. A red giant, a white dwarf and a black hole each keep their own kind through to the sky (F1 then draws how a black hole lights). Small moons are airless and no moon has rings. Over fresh seeds, no reader reads air from `Cratered`, and every airless body that isn't tidally heated (StarSystem.cs:936's test) is barren and cratered; a ringed world's ring has the same radii and tilt from the ground and from orbit; every planet's axial tilt, the start world's included, falls in step 9's spread and is the same from the ground and from orbit; every reader of air, sea level and rings gets them from the body's record (a grep for `Has(Modifier.Cratered)` outside terrain, and for ring literals, comes up empty).

**T2.2 Each world its own World3D, and `WorldQuery`** [#7](https://github.com/pipspcrepair-ops/GalHack/issues/7) (L, high effort, 3 slices: a World3D per world with today's parking deleted; `WorldQuery` for every ray and shape query; one fixed frame and the A* grids per world; depends on T0.4 and Tier 1: worlds built from their own context (T1.1), things moved between worlds by handles (T1.2), and every world with every system (T1.4))
- **Builds:** every world in play gets its own physics space and scene. Every ray and shape query goes through that world's `WorldQuery`, with named masks.
- **Replaces:**
  - the direct `DirectSpaceState` calls (about 29 sites in slice and shared code);
  - the static `WorldRay` (Game/WorldRay.cs, about 23 to 27 uses, with its static `Ignored` list), so it doesn't survive as a second ray path;
  - ArmsHost's `RayCast3D` node;
  - the separate AI sight masks;
  - parking by clearing collision layers.
- **Builds the pause for a world's space** and moves `Park` and `ParkHome` onto it. Today's parking is deleted: `Spaceflight.Park` (Spaceflight.cs:481) is `SetProcess(false)` plus `Hold` (out of physics) plus `Shelve`, with the Run, Park and Prepare piece machinery and the `CanProcess()` skip at :493. T2.4 changes only what triggers a pause.
- **Frames:** `FrameAt` (Spaceflight.Jump.cs:260) switches the frame to the body whose reach you arrive in, and zones shift frames. That breaks "simulation positions never shift". Each world gets one fixed frame; an orbit world's is centred on the zone with a 32 km radius (owner, 30 Nov; ARCHITECTURE.md decision 10). A moon within about 26 km of its planet (the start world's near moon, 14 to 17 km) stays in the planet's orbit world. A moon past that becomes its own orbit world, and flying out of the parent's orbit towards it crosses into that world through the same seam path as the climb from the surface (Spaceflight.Seam.cs), never a second crossing path; the moon stays in view the whole way (DESIGN.md 163). `FrameAt` and the frame switch are deleted.
- **Also per world:** our own A* grids (`NavGrid`, `SpaceNav` and the town walking grid). Pathing leftovers wait on this: getting stuck indoors, cliffs.
- **Closes:** architecture review finding 1; SA B-B19, B-B20, A-2.2 (frame shifts).
- **Proof:** two occupied worlds never collide or hit each other's rays. Parking pauses a space without touching layers. A ship flown from the start orbit to a moon past 26 km crosses into the moon's orbit world with no jump in its position or in the moon's place in view, and lands on it; nothing in any orbit world is more than 32 km from its frame's centre.

**T2.3 Sleepers, the four cryopods and the local view** [#8](https://github.com/pipspcrepair-ops/GalHack/issues/8) (L, high effort, 5 slices: the sleeper object and shots' `Source`; claims and the faction record; the four pods and respawn; world things out of the suit; the breather; depends on T1.2, and T2.2 for per-world diggable bodies)
- **Builds:** a `Sleeper` object owning body, suit, pack, progress, tools, shots' `Source`, death bag and the open container. `Game` holds the list and "the local sleeper".
- **`Game.Zone` becomes the local sleeper's view world only.** Today it is the one "current world" (48 uses), and simulation reads it: creature contact bodies exist only on it (CreatureBodies.cs:80, 97, 255-271), and creatures' weapons fire into it (`SimArms.Zone => _host.Game.Zone`, SimArms.cs:67). T2.4 and T2.5 move those readers onto their own world.
- **Replaces:** `Game.Survivor` in simulation code: wildlife's one `Player`, towns' one "you", shots' `owner == 0` and static `You`, the crossing's `Carrier()`, death and aftermath.
- **Death makes a corpse** (ARCHITECTURE.md 3): the body becomes an ordinary world thing, a corpse held by its world with no claim, labelled with the sleeper's ID like a bag (it can rise as a Husk, DESIGN.md 682), and the sleeper gets a new body at respawn. This replaces today's single `Game.Body`, "the sleeper's body from the last death" (Game.Aftermath.cs:26-28), so each sleeper's every corpse is its own thing.
- **Offline sleepers are held records** (ARCHITECTURE.md 2): a sleeper who logs off leaves no body in a world, only a held record inside its holder's record (the structure they were in, or the world they left), like any thing in `things/`, at its local position. It keeps its local position and support, and moves with its holder; T2.7, which builds the child test, re-runs that test on it when its holder or support changes (ARCHITECTURE.md 2).
- **One `Ground` service per diggable body** (`Top`, `Natural`, voxels with their edits; an unstreamed chunk answered from the seed plus its edits, never "solid"), built here because placement needs it, and in the same merge every existing ground lookup this task can reach moves onto it (rule 8: nothing replaced stays live). Only `ArmsHost.SolidHit` and the cave sims are left, as known leftovers owned by T4.5, which folds them onto it.
- **One placement query** (ARCHITECTURE.md 6), used by every spawn, login, restore and fallback: given a holder, a point to be near and optionally a support, the nearest spot in the holder's frame clear of every shape, on that support if free, else under the same holder, read from the `Ground` service and structure shapes, not streamed collision. The sleeper's own record keeps only non-physical state (vitals, pack, progress, tech, respawn pod IDs, the home flag).
- **Builds the claims** (ARCHITECTURE.md section 3): every lasting thing carries its claim (a sleeper, the Sleepers faction, an NPC faction or none; a structure's is its core's, below), kept apart from where it is held. The Sleepers faction record holds only what isn't physical: charts and standing. Its index of claimed things by ID comes in T3.1b, once IDs exist; it never holds the objects. Today ownership is an owner string compared by name: `Structure.Owner = Building.DefaultOwner` (Vessel.Hulk.cs:84, BuildTool.Whole.cs:320, BlueprintLibrary.cs:157, Spaceflight.Hands.cs:230), read by `Vessel.IsPlayers` (Vessel.cs:201), `SleeperTool.Ours` (SleeperTool.cs:683), `StructureArea.Linkable` (StructureArea.cs:52) and Visor.cs:417; the string is also set in the shared building code: `Building.DefaultOwner = "player"` (prototypes/building/src/Structures/Building.cs:90), `Place(..., owner = DefaultOwner)` on every core placed (:145, :152), `Blueprint.Load` and `Build` defaulting it (Blueprint.cs:70, 318, 326, 346) and Designer.cs:24. The fold restore calls `Blueprint.Load` with no owner (Spaceflight.Fold.cs:470), so any restored structure with a core is stamped as the player's. A bag's "ours" is `Lootable.Yours` (Lootables.cs:54, 146, 156; InfoSections.cs:181). The claim field replaces the owner string, its setters and compares, and `Yours`, all deleted in the same merge, so there is never a second way to check ownership. **A structure's claim is its core's claim** (ARCHITECTURE.md 6, Wreck): with no core there is no claim, and "wreck" is just "no core" (DESIGN.md 964, 911, 1321). Placing a core claims; destroying or removing it unclaims; severed pieces have no core, so no claim. No separate field is set by hand. The core is carried in the blueprint and structure record, so the claim survives a crossing. Today shooting out a faction core changes nothing, because `CoreDestroyed` (PoiPlaces.Interact.cs:327-335) has no subscriber (SF #19); it goes, since the claim follows the core. `bag.Owner` (Lootables.cs:56, 157) stays as the bag's label (ARCHITECTURE.md 3), typed as the ID of whoever's things they were, of any kind (sleeper, person or creature), so the one generic bag (DESIGN.md 683) and the corpse check (SleeperTool.cs:644) match people and animals alike. "Ours" reads only the claim, never the label. T2.5's command-chair check, T3.3b's record fallback, T4.3's yield and T4.7's `Spill` all read the claim.
- **XP on the visor reads the local sleeper's own progress** (today `Progress.Earned` isn't joined to the visor's XP line).
- **Also:** all four cryopods are live, each the wake point of its own sleeper, with its own locker (owner decision 4). Each sleeper's record holds their respawn choices as pod IDs (start pod, home, others), with the home flag in the record, not on the shared block, recording when it was set (ARCHITECTURE.md 3). T3.3b's record fallback reads it: a claimed record whose world won't load goes to the structure holding the home pod, on a world that loads, most recently flagged by any sleeper of its claiming faction, else to the structure holding that faction's newest start pod on a world that loads (ARCHITECTURE.md 4c). Respawn is per sleeper, not hard-wired to the bunker (decided-vs-built.md 2.2), and a pod takes one waking sleeper at a time. The other respawn choices there (home base, a cryopod built on a structure, tent) are F8, built on this.
- **World things come out of the sleeper's models** (SA A-R3, S7, A-3.1 to 3.4). Today the suit's survival sim (`SurvivalSim`) holds the world's replicators, pods, bushes and food caches as bare positions and counters, `Death` keeps backpacks on one suit's clock, and charts and travel state sit in `Spaceflight` (`Charts.Mark` has no world). The survival sim keeps only vitals. Replicators, pods, caches and bags become world things, held by the world they're in, so they take frame shifts like anything else (A-3.3). Charts and standing go to the Sleepers faction record. There are no respawn devices yet: no respawn or healing block was ever built in the slice (the survival-vitals prototype has them only as fixed points, planet.json:62-63). Built cryopods come in F8, as world things the same way.
- **Room air comes off the suit too.** Today every room's air lives in the one sleeper's suit, with its own air clock (`_airOf`, `_roomsAir` and `_airClock`, Suit.cs:69-71, advanced at :255): two sleepers in one cabin each keep their own copy, people and creatures can't read it, it's never saved, and a room's air only moves while that sleeper stands in it. Each room's `RoomAir` is held by its structure or place, keyed by the room, advanced by its holder's tick from one game clock that T2.3 adds (one per game, beside today's per-world `SkyRig.Days`), never from a breather (today each suit keeps its own `_airClock`, so a room's air stops when its first sleeper leaves); T2.4 makes that clock the galaxy clock, with the structure's power and fuel timers, and T3.2 adds the event-ordered segments (ARCHITECTURE.md 4). The suit's `Breathe` (Suit.cs:253-300) moves out with it. T4.4 then makes these nested air volumes.
- **One breather model**, not a rule owned by the sleeper's suit (hold, tank, suffocation, from survival-vitals/data/vitals.json). One breather for everyone, built here in that shape: how much air it holds is the worn gear's. A sleeper's suit has a tank to top up; a person's rebreather or suit has an endless supply (owner, 29 Nov). Only sleepers are wired to it here; people and creatures are wired to it in F2, when people get their gear, so no town NPC suffocates before then. It breathes the air of the room it's in, held by that room's structure or place; T4.4 then answers which volume a point is in. Today a closed town room gives people air but not the sleeper: a closed place sets the suit's room to `Closed` with its RoomAir (Suit.cs:290-297), but `InSealedRoom` is set in `Suit.Tick` (Suit.cs:314) only from structure rooms or the bunker.
- **Closes:** OW#1 (respawn in the wrong world); SA A-R1 (A-1.1 to 1.9), A-R3 (A-3.1 to 3.4), A-6.3; `Harness.AddSleeper` goes live.
- **Proof:** two sleepers on the start world are both targeted, hurt and credited (on other worlds once T2.4 hooks their wildlife to every sleeper). Each wakes in their own pod. A sleeper who dies on a moon wakes in their own pod on the start world. Two sleepers in one cabin share one room air, and a person in that room reads it too. (Saving both is proven in T3.3b.)
- **A bag where the sleeper fell** ([#740](https://github.com/pipspcrepair-ops/GalHack/issues/740); LoopTest, 1 Dec): no bag is found where the sleeper died. If it is the death bag, it's this task's corpse and bag.

**T2.4 The world manager, interest points and freezing** [#9](https://github.com/pipspcrepair-ops/GalHack/issues/9) (L, high effort, 3 slices: the world manager split out of `Spaceflight` (Spaceflight.cs 775 lines, Worlds 297, plus parking); streaming and collision per point; wildlife, weather and places per point; depends on T2.2, T2.3, and T1.3 for simulation size from the game settings)
- **Builds:**
  - Each world keeps its interest points (ARCHITECTURE.md 2): a connected sleeper, a connected sleeper in a cabin on it, a destination held by each of today's one-at-a-time crossings (the climb's `Pending _pending`, Spaceflight.cs:82-83, and the jump's `Jumping`/`Target`) from "transition likely" until arrival or cancel, until T2.8a replaces the jump's hold with tracked crossings and the slot pool, and T2.8c replaces the climb's, and a committed tracked jump (ARCHITECTURE.md 2c) for its transit world and destination until arrival commits (T2.8b).
  - **Offline sleepers hold no world.** Only connected sleepers are interest points; an offline sleeper is a held record inside its holder's record (T2.3) and holds none of the 4 world slots. Logging in spawns the body by `Move` from wherever that held record now is.
  - NPC vessels are never interest points. Which crossings NPC ships take, and the rule that tracks one only when it carries anything of ours, come with T2.8a and T2.8b (jumps) and T2.8c (climbs and descents) (ARCHITECTURE.md 2c rule 1).
  - **Rebinds** room air, power and fuel (held by their structures since T2.3) to the galaxy clock.
  - **A connected sleeper in a cabin keeps every world up its chain in play.** Cabins nest to any depth (ARCHITECTURE.md section 2, owner 26 Nov), and a nested ship is a body in the cabin around it.
  - Streaming, collision, wildlife, weather hazards and places run per point. Collision is streamed apart from drawing. Large-scale weather (fronts, storm cells) is a pure function of seed and galaxy clock (ARCHITECTURE.md 8); only hazards near a point are simulated.
  - A world with no points freezes at once (owner). Until T3.4, other stars are still freed as they are today and the start system stays parked, so memory doesn't grow with every star visited. Known leftover until T3.2's world records: an offline sleeper's held record in a freed star's world is kept in the faction record meanwhile, never dropped. Freeing every world the same way comes in T3.4, once the change record (T3.2) and the safe ledger (T3.3b) can bring it back as it was.
  - **A world with an interest point is never freed.** Today `FreeAbroad` (Fold.cs:288, :303) frees every other star's system on every fold, so a second sleeper's fold would free the first sleeper's star.
  - Simulation size comes from game settings, not a client's display sliders.
  - **Wildlife population doesn't depend on the path walked** (A-2.8). The roll is keyed by the world and the patch's cell, not the patch origin the player happened to arrive at (`Rng.For(Fauna.Seed ^ (Origin.X*31 + Origin.Z), "population")`, WildlifePatch.cs:366). The refills (:453) are keyed by a running count, so they depend on the path too.
  - **One galaxy clock** that every world in play reads, so two sleepers on two worlds see the same sky (structure-audit 6.4: each world advances its own `SkyRig.Days` today). T3.2 adds the catch-up on it.
  - **The multi-world budget T0.4 measured:** every occupied world at the full rate, the budget split by the number of occupied worlds, a lower rate only for a whole outermost world that nobody occupies or a destination being prepared (a cabin has no rate of its own: it steps in lockstep with its outermost world, running or paused), the thread plan, and each world's share of `FramePacer`, `UploadBudgetMs` and `GcPacer`.
  - **Making a world ready never costs one long frame.** Approaching the moon today gives one frame of 18 to 24 ms when its terrain streamer is set up (`TerrainStreamer.SetWorld`, playtest-list.md, "Approaching the moon: one frame of 18-24 ms"). Setting up a world's streaming is split across frames, within the budget T0.4 sets.
  - **Finding the start runs on a worker.** T2.9 slice 3 finds the start on the main thread in `Game.Begin` (`StartPlace.Of`: the galaxy, the search, the system), which takes 50 to 650 ms behind the loading banner, the high end under load; T2.9 slice 3's brief said a worker above 50 ms. The bunker's site search (`Bunker.FindSite`, called from Game.Start.cs:33) is bounded first, by T1.13: a worker hides a wait, it doesn't end one. Finding the start moves onto a worker with the rest of world making when the world manager is split out of `Spaceflight`. The tests that set `Spaceflight` right after `AddChild` move with it (Director, 1 Dec; left out of T2.9 so a test re-plumb isn't folded into it).
- **Replaces:**
  - the one `Focus` and one weather `Observer`;
  - creature contact bodies made only on `Game.Zone` (CreatureBodies.cs:80, 97, 255-271): each world's wildlife has its own;
  - found by T0.4 (29 Nov): a place's creatures throw on a world with no player target (DeepSite.cs:487); `VoxelRadius` and `UploadBudgetMs` reach only the start world (others keep 5 and 3 ms); other bodies are built with no places catalogue;
  - `Streamer.CollisionRadius` set from one sleeper (Game.cs:925);
  - what triggers parking and freeing: one player's place today, interest points after (the pause itself is T2.2's);
  - the one `Away` and one `Orbit`.
- **Every world's flora and fauna come from its own layers too** (owner, 1 Dec), as its places do (T2.6): the world's `flora` and `fauna` values and its summed `bias` (world-layers.md, "Flora" and "Fauna") steer what the flora module and the bestiary roll for that world, on the start world, its moon and every other world alike. Today plants and creatures read only the bias (`WorldReading`), and no code reads the flora or fauna ids (layer-coverage.md). This task makes the bias and the roll per world, so each world's own plants and wildlife read its own roll, never the starter's; with the population keyed by world and cell (A-2.8, above). Reading the ids is F12 and F24.
- **Closes:** SA A-R2 (A-2.1, A-2.3 to 2.9; A-2.2, the frame shift, is T2.2), A-3.5 (world manager split out of `Spaceflight`), OW#6, OW#9's weather observer, OW#10's streaming and streamer settings (its shadow settings are T2.7).
- **A frozen or freed world's view nodes leave the drawn scene,** its lights included. Which lights cast shadows is T2.7's (engine-wide view state). A world entered again gets them back: RoundTripTest's third moon visit finds no lights in the moon zone (not yet traced) [#747](https://github.com/pipspcrepair-ops/GalHack/issues/747).
- **Proof:** two sleepers far apart on one world both have ground and life. A ship flown to a stormy moon is struck there, with the moon's hazards simulated round its sleeper, and its storms where seed and clock put them. Two sleepers on a moon are both targeted by its wildlife. A world nobody is on stops costing frame time. A sleeper who logs off aboard a ship holds no world, and their held record follows the ship. (Two sleepers at two stars is proven in T2.8a, which builds jumps per vessel.) On fresh seeds, the start world, a moon and another star's world each read their own summed flora and creature bias, and two worlds with different rolls read different values.
- **Note:** `ParkHome` and today's freeing of other stars stay until T3.4.
- **Widened (1 Dec sweep):** slice 2 makes the tile-streaming bookkeeping one piece (written three times today: InfraLayer, PoiLayer.Tiers, TerrainStreamer; code-audit.md #13); slice 3 moves `PersonView.Fader` and `Arrives` off statics, which each WildlifePatch overwrites (WildlifePatch.cs:225; structure-audit.md 1.12). Proof adds: two loaded worlds' people fade in and arrive by their own world's settings; the three streamers share one bookkeeping type, and the streaming routes still pass.

**T2.6 The places stack per world** [#10](https://github.com/pipspcrepair-ops/GalHack/issues/10) (L, high effort, 3 slices: places, ruins and hulks per world; caves and the underworld; sky traffic; depends on T1.1, T2.4, and T0.7's PlaceTest split, which its proofs use)
- **Builds:** `PoiPlaces`, `RuinLoot`, `Hulks`, `SkyTraffic`, `Caves` and `Underworld` made with each world, not once on the starter. The bunker gets no special rules.
- **Crashed ships carry their drives' materials** [#746](https://github.com/pipspcrepair-ops/GalHack/issues/746) (owner, 1 Dec: "In the instance where there's no vacuum in reach to obtain starsilver, we should have it on the loot table for crashed starships", then "Any crashed ship that would have had a warp engine, and fold crystal if it had a fold engine"): a crashed ship whose kind would have had a warp drive carries starsilver, the warp coils' metal, in its loot, and one whose kind would have had a fold drive carries fold crystal. It is a safety net for a sleeper stranded on a world with no vacuum moon (owner, 1 Dec). The ship's own kind decides, not what lies in reach, so it is one rule at every crash site. The loot table goes in now; the crash sites' forms wait on the NPC ship redesign (F13). The same rule works in reverse: a kind without that drive carries none of its material. A station's hold has no drive, so it rolls neither. T2.9 slice 3 gave derelict kinds a drive tag for this rule to read. In the Director's report of 1 Dec, an old shipyard in the start orbit rolled 3 fold crystal (seed 4914627600268693956). That goes against the owner's "the player needs to go out and explore to get what they need to leave the system".
- **Every world's places come from its own layers** (owner, 1 Dec: "the POI's populating ALL worlds are based around their layers"): what a world's layer roll names (its `hub`, `industry`, `farm`, `plant`, `poi`, `region` and `occ` summed by `WorldRoll.Combine`, and its `state`, which takes the last value; world-layers.md 8) decides which places it has and in what state, on the start world, its moon and every other world alike, never the starter's set.
- **Closes:**
  - OW#3, #18, #20; SA C-E2, C-E3 (C-E1, the bunker as the suit's only shelter, is T4.4);
  - InsideTest `--unseen` "nothing of a cave's sim in a place's dug rooms", which fails on plain batch2 (18 Nov): caves and the underworld bleed into places;
  - bases already keep creatures clear (`WildlifePatch.SyncBases`, WildlifePatch.cs:524, read by `WildSim.InBaseZone`); that comes with each world's wildlife. decided-vs-built.md 1.7 was stale. If creatures still spawn beside a base in play, it is traced as its own bug;
  - `SkyTraffic` (the lone trader or scout, playtest-list.md, "A LONE TRADER OR SCOUT IN THE START WORLD'S SKY") is made once, on the starter, today. It is made with each world instead, and reads how much traffic that world has from the world itself; none is a valid answer. What the traffic is (busy, empty, hostile) is feature F6, not this task.
- **Caves and undergrounds per world** (line numbers from test-build):
  - **The bunker is generated claimed by the Sleepers faction** (SA Root E), with a working core and a life-support pod on power, as the sleepers' first base (DESIGN.md 1529). "Our structures" then covers its marker, salvage, building, pods and air with no clause of its own. Its dug-out ground is a terrain stamp like any place's. Delete `Keep` and the bunker rules (`Game.Places.cs:66`; consumed at `PlaceFauna.cs:571, 639, 704`). Part of the cave bleed is already fixed: 4acacb45 makes `LoadedVoxels` read `PlanetTerrainSource.Dug` as rock. Rerun InsideTest `--unseen` first to see what still fails.
  - **`Underworld` serves every underground on a world,** not only the start town's (`Underworld.cs:68`, :102). `IncidentalTest.cs:206-211`, which counts only the start town's underworld, also counts a moon's.
  - **Life underground comes from the world's roster, not its air.** `Fauna = Zone.Wildlife.Airless || … ? null` (Game.Places.cs:50) assumes an airless cave is empty. It reads the roster instead; on airless worlds the roster is empty until vacuum fauna (owner: later).
  - **The underworld and ruin caches use the spawn distance** from the game settings (T1.3), not a fixed 90/150 m (Underworld.cs:44) and 70 m (RuinLoot.cs:25).
  - **Stamps are planned before a world's first chunk column is read.** Otherwise the `_columns` cache (`PlanetTerrainSource.cs:61`) bakes in no cave mouths, because `CaveMouths` returns null while `Stamps.Count == 0` (`CaveMouths.cs:45`, :54).
- **Proof:**
  - a moon and another star's world have their own towns, ruins, people and caves, rolled with their own profile;
  - on fresh seeds, every place on a world is one its own layer roll names: a key of that world's summed `hub`, `industry`, `plant`, `farm` or `poi` (the set `WorldRoll.Combine` keeps); across many seeds, worlds with different rolls get different mixes of places;
  - the world probe's places rows pass on every body;
  - InsideTest `--unseen` passes;
  - a moon's undergrounds are served by its own `Underworld`, and its cave mouths are in the first chunk columns read;
  - an airless world's caves take their life from its roster.
- **Widened (1 Dec sweep):** a read never builds: places are laid out or built only for interest points, never by a read during the load (test-audit.md, StartTest LoadQuiet; playtest-list.md@74c914fb 944). Proof adds: a load with no interest point near a place lays out and builds none (StartTest LoadQuiet rows pass).

**T2.5 Player systems read `thing.World`** [#11](https://github.com/pipspcrepair-ops/GalHack/issues/11) (L, high effort, 3 slices: arms and the tool; building and doors; the view bits (compass, map, music, markers, effects); depends on T2.3, T2.4, and T2.6, because weapons' fire lines and music read the world's places (SimArms.cs:111, 186; OW#3, #17))
- **Creatures' weapons fire into their own world,** not `Game.Zone` (SimArms.cs:67).
- **`Arming`'s statics become per world** (shared/Bestiary/Sim/Arming.cs:13-22: `Reach`, `Fire`, `BlowDamage`, `Masked`), set by each world's arms, not by closures on one ArmsHost. Unset today, armed creatures quietly fall back to melee (SF #21).
- **Moves onto the drawn world's view (rule 12):** `WindHowl` and `AmbientExposure`, made once as children of the starter with a fixed `Zone` today (Game.cs:384-387; WindHowl.cs:20, 65; OW#9).
- **Moves onto the sleeper's world:** suit, SleeperTool, BuildTool, ArmsHost, shots and effects (debris, gibs, blood), the doors' animator (`BlockDoors`), force fields, hover bikes, map, music and markers.
- **Deletes:**
  - `Spaceflight.TakeHands`, its "NO BUILDING IN ORBIT", its stand-in shot and its hand salvage (Spaceflight.Hands.cs:97). Orbit salvage runs on the ground path until T4.3 makes one yield formula;
  - `readonly SurfaceZone` fields everywhere;
  - `Game.Surface` uses outside world management.
- **Moved out, 2 Dec:** the compass in space is T7.10, its own small job (the owner asked twice).
- **Closes:**
  - OW#2, #4, #5, #11, #16's "home" checks against `Game.Surface` (`OnOtherBody`, Spaceflight.Moon.cs:37; its bunker marker, Visor.cs:415, is T4.6's), #12, #13, #14, #17, #19, #25, and OW#9's hits reaching you and its wind and exposure sound (its observer is T2.4, its shelter T4.4);
  - **NO WEAPONS IN SPACE** (the rest), **BUILDING IN ORBIT**, **DOORS GLITCH OFF-WORLD**;
  - the owner's to-do to block getting into command chairs on cores we don't own (a claim check).
- **Force fields stay per vessel:** power draw (`v.Power.AddLoad(Draw(v))`) and `PoweredFor` read the vessel's own power and wreck state, never the world's. The door hook that feeds fields across open doors (`BlockDoors.OpenDoors`) keeps working.
- **E always reaches doors and containers.** A held item never takes E from a door or a container. On vacarms, holding a blueprint off-world let the builder take the aim, and a wreck door's E prompt went blank at 3.0 m. The hands chain is Game/Game.cs:729-750. One E order comes from `WorldQuery`'s Use mask (T2.2).
- **Claiming a wreck** (a core in hand) moves into the building slice as ordinary core placement through the build tool, at the same reach as any E action. Today `Spaceflight.Claim` works at any range; vacarms made it UseReach+1, derelicts only.
- **Proof:**
  - weapons, the tool and building work in orbit, on a vacuum moon and at another star, and shots step in orbit;
  - doors on any ship open and animate cleanly off-world;
  - the suit reads the world you're on, including a frozen moon's temperature range;
  - a vacuum moon is silent, and a moon with air has its own wind;
  - OrbitTest's door and "box: take-all" step passes with a blueprint in hand.
- **Test lessons from vacarms (6aca3cad), reused here:**
  - in orbit the test's aim hit its own Skiff cabin at 2.1 m, so "0 hits" proved nothing: the sleeper floats clear before aiming;
  - TestRows needs a row that can be placed in space.
- **Note:** vacarms' MoonTest.Hands checks are reused here.

**T3.1a `WorldKey` everywhere, IDs and the seed helper** [#12](https://github.com/pipspcrepair-ops/GalHack/issues/12) (M, high effort; depends on T0.1a, T2.9)
- **Replaces:**
  - ledger zone names (`surface`, `moon<index>`, `star<n>/…`) and the `StartsWith` checks;
  - star and body list indices;
  - counter IDs;
  - reference-keyed persistent maps: `PoiSite`, `PlaceMemory`, `FlavourRuin`, creatures.
- **Builds:**
  - **the system tree of anchors** (ARCHITECTURE.md 4): system → barycentre → star or body → … → site, with a star, a barycentre (close binaries, circumbinary planets), a gap site between orbits, a rogue body and a black hole's inner systems each an anchor with its own orbital path. `WorldKey` is an anchor plus a layer, the layer a fact of its anchor. Which asteroid field or ring is part of an orbit world, and which is its own world, is settled in the tree. A fold arrives in orbit of a star, which is an anchor. A cabin's key is its structure's ID, a transit world's its jump's ID;
  - **opaque IDs** for everything that lasts, carrying no location: nothing reads where a thing is out of its ID, only from the record of what holds it;
  - `Seed(worldKey, siteId, purpose)` for every persistent roll;
- **Closes:**
  - OW#15, #21 to #24 (deposit, milestone, chart and species IDs);
  - SA A-R4 and A-R5, including A-5.1 (the same loot in every copy of a layout) and A-4.4 (creature drops rolled again).
- **Proof:** a reordered generator list doesn't remap anything, and nor does adding a companion star (F1) or a gap site. Two copies of one layout roll different loot. A structure that moves keeps its ID and its cabin's key.
- **Note:** the ledger's zone names live in Spaceflight.Worlds.cs, which T2.4's first slice moves into the world manager. That part of this task merges after that slice, so the two don't collide.
- **Widened (1 Dec sweep):** the seed helper becomes the one Rng and Hash; the RNG, Hash and SplitMix copies in 14 files go (code-audit.md #7). Proof adds: no other Rng or Hash type is left in the source, and one seed still gives one world across runs.

**T3.3a One ledger for many crossings** [#13](https://github.com/pipspcrepair-ops/GalHack/issues/13) (M, high effort; listed before T2.7, whose cabin freeing commits through it; depends on T1.2 (`Move` changes the holder at once), T2.3 (every sleeper is a holder), T2.4 (the world manager) and T3.1a (IDs); needed before T2.8a and T2.8c, whose proofs run two crossings at once)
- **Today:** the ledger has one commit, one plan and one "before" record (`_commit`, `_plan`, `_before`, ZoneLedger.cs:167, 194-196), so a second `Begin` while a commit is in flight overwrites the first. `Holders()` yields one sleeper record, the constant `ZoneLedger.Sleeper` (Spaceflight.cs:684-687). A second sleeper's crossing would throw or corrupt the first's, and items could be lost.
- **Builds:**
  - one commit queue on a worker, for durability only: dirty records flushed as shadow-paged snapshots, one at a time, each holding whole moves, so "one atomic write per crossing" (DESIGN.md 1726) applies to the snapshot, not to the timing of each handover (ARCHITECTURE.md 4c);
  - every sleeper as a holder, by ID;
  - the `Move` order: audit, detach, attach and mark dirty, in memory at once, with the thing put back if the attach fails; a sleeper stepping through a hatch never waits behind another world's record write;
  - a record is gone only when its holder reports it destroyed or departed as untracked traffic (death bags included);
  - **each storage container holds its own items** (owner, 29 Nov: "we still keep the single storage model, but we need proper tracking"). The structure's shared storage stays one store to the player and to every machine, but underneath it is the sum of its containers, each keyed by its cell. One fixed order, with no distances: containers are ordered by anchor cell (x, then y, then z), a stack that comes in fills the first container with room and splits across the next ones as they fill, and one that is taken comes out of the last container holding it. Today `SharedStorage` (shared/Items/Core/Storage.cs) is one pool with only a capacity, so when a container is destroyed the capacity shrinks and something spills only if the pool is now over it, bulkiest items first (`TakeOverflow`, VesselDamage.cs:192-195): a full container can drop nothing and an empty one can drop what it never held. From here a container that goes, destroyed or taken down with the sleeper tool (owner, 29 Nov: "same as destruction"), drops exactly what it held into one bag where it stood, and nothing if it was empty; every change to a structure's containers goes through one container-change path: damage (VesselDamage.cs:192-195), the sleeper tool taking a block (Construction/BuildTool.cs:796, 821, its `Spilled` event) or placing one (:745), replacing or upgrading in place (shared/Items/Bridge/BlockPlacer.cs:107), severing, and restoring a structure (Spaceflight.Fold.cs:481, Vessel.cs:238), which puts each container's saved contents back at its anchor cell and never re-fills by the order, replacing the overflow spill there and in `BlockPlacer.Sync` (BlockPlacer.cs:117-124); a container replaced or upgraded in place hands its contents to the new one at its cell (owner, 29 Nov), and anything that doesn't fit goes by the fill order, a bag only if no container has room; a piece severed off takes its containers and their contents with it, and they stay one store, lootable, even with no core (owner, 29 Nov); a machine is a holder (the ledger's): a run whose output has no room waits at its end with its inputs held by the machine and its output not yet made (owner, 29 Nov; today it refuses to start, Constructor.cs:367), resumes as soon as there is room by any means, and if cancelled returns its inputs by the fill order, a bag at the machine only if no container has room; `TakeOverflow` and the over-capacity state are deleted. Proof: fill a ship's containers from several machines and pickups, destroy a full one and an empty one, take a half-full one down with the sleeper tool, and sever a piece holding another: each bag holds exactly its container's contents, the empty one drops none, the severed piece keeps its own, and the structure's total plus the bags equals the count before; upgrading a full container keeps its contents; a reload keeps every container's own contents; a run held for room resumes when an item is taken out, and a cancelled one returns its inputs with nothing duplicated; a coreless severed piece is looted as one store. Every store is a list of containers: a structure's storage has its container blocks, while a pack, a device's own buffer (Device.cs:53, 78) or a bag is a store of one container with fixed or unbounded room (today `SharedStorage` serves them all, PlayerInventory.cs:86, Storage.cs:52 `Unbounded`). Capacity is derived from the containers and has no setter (today `CapacitySu` is set in VesselDamage, BlockPlacer, tests and staging), so nothing can set it.
  - the conservation audit (`Ledger.Audit`) runs inside `Move`, in memory, before the holder changes, instead of only printing (Spaceflight.cs:677, Jump.cs:251). A move that would lose or duplicate items is refused, so it never happens; nothing is rolled back later. A structure whose restore fails (Spaceflight.Fold.cs:473) stays as its own unchanged record inside the snapshot and never blocks the commit queue.
- **Proof (at the ledger, since the climb is still one crossing at a time until T2.8c: `Pending _pending`, Spaceflight.cs:82-83):** two `Begin`s queued through the harness both commit, with every count matching; a crossing commits while another world parks and frees (ARCHITECTURE.md 9); a sleeper steps through a hatch with no wait while another world's snapshot is being written; a forced loss is refused inside `Move` and the holder never changes; a forced failed restore stays its own unchanged record in the snapshot while the queue keeps committing.

**T2.7 Simulation and view apart, and cabins** [#14](https://github.com/pipspcrepair-ops/GalHack/issues/14) (M, high effort; depends on T2.2; T2.3 and T2.4, because a cabin is made, frozen and freed with its world; T2.5 and T2.6, so its budget is measured with places and per-world arms live; and T3.1a and T3.3a, because freeing a cabin commits its things through the ledger: today `Refresh` deletes any record whose holder isn't seen, unless it sits in a star zone (ZoneLedger.cs:127-137, `KeptInLedger` at Spaceflight.Fold.cs:446), and one commit slot would clash with a crossing)
- **Builds:**
  - Undrawn worlds run simulation only.
  - Engine-wide state (shader globals, environment, `AudioServer` buses) is written only by the drawn world's view.
  - **The drawn world is centred on the viewer** (ARCHITECTURE.md 2: "Simulation positions never shift. Only clients offset what they draw"; owner, 1 Dec, for the shadow shiver, T7.1). The view places what it draws relative to a draw origin near the camera, and moves that origin in one step when the camera strays past a set distance. Simulation positions, physics and records never see the offset. Every view reads one draw origin, so nothing drawn is left behind at a re-centring. Anything that works in world space reads the true position (the draw origin plus the drawn one), so a re-centring moves none of it. That covers shader globals, the terrain's drifting cloud shadows, wind, triplanar textures, picking from the camera, world-space particles, and any history from earlier frames (temporal antialiasing, motion vectors), which is shifted with the origin. Each client centres on its own viewer and the host's simulation never sees an offset, so it holds in multiplayer. Eclipses come from where the bodies really are (SkyRig's eclipse), not from the shadow map, so a far moon still darkens the sun.
  - **One cabin model for every structure** (ARCHITECTURE.md 2, owner 26 Nov):
    - a cabin is a physics space whose systems are its world's, made with its structure (world make, spawn, building, severing) from a pool, with no rate of its own: it steps in lockstep with its outermost world, running where the per-point sims run, paused elsewhere, freed only with its world or structure;
    - one inside-set per structure (a flood fill of its built shape, capped at its top, unchanged by damage) for membership and gravity;
    - a child: support decides first (the child of whatever holds its dominant support, through stacks; the world's ground makes it the world's), and enclosure (centre of mass in the inside-set) only for unsupported bodies; innermost wins; tested every tick with hysteresis past the set's edge and a hold on losing support (a hop or a stumble keeps its parent); `Move` only on a change;
    - splits, merges and destruction re-run the test on every child affected and commit the moves as one batch;
    - the one-sided seam: the cabin mirrors bodies up its chain within extent + hysteresis + v·dt as Jolt dynamic bodies with real mass, re-posed each tick, their velocity change returned to the real body as one impulse, `Ram` for damage only; a kinematic mover's move sweeps its world and each cabin it overlaps; mirrors collide only with cabin children and carry no gravity (contacts among outer bodies, the ground and the structure stay the outer world's); the outer world sees cabin children only as ray and hit targets, and area queries count each body once; ground is the streamer's shared shapes while the structure is fixed or landed; a cabin wakes when anything moving enters its extent, and moves its budget with its structure;
    - impacts (closing speed only) on the structure's copy act on the structure; its mass includes its cabin's children, summed up the chain;
    - gravity: the innermost structure that holds the body as a child or holds its centre of mass in its inside-set, while its core works, else outward (a bare point uses the inside-set alone).
  - Things aboard get `Outside = ship.World`, which T4.4's lookup uses as a cabin's parent.
  - **Cabins nest to any depth** (owner, 26 Nov: "A cabin can be inside a cabin can be inside a cabin"). `Outside` may itself be a cabin, and lookups walk the chain out to the first world that isn't one. Inner cabins are freed before outer ones, and a freed cabin commits the ships in it, each with its own record, into its ship's record.
  - **Bases have cabins like ships** (owner, 26 Nov). Today a base is walked on in its world (Vessel.cs:339-341); it joins the vessels' path. The core's mode decides nothing about worlds.
  - **Replaces:** `ParkedOn` and the `BodyKind.Base` checks (PhysicsWorld.cs:275, 285-363): a thing's parent is its world's structure; `CarryParked`'s carried mass becomes the chain sum.
  - **Replaces the sleeper's own boarding rule too** (owner, 29 Nov: walking back into a ship doesn't give its gravity back, though sitting in the command chair and getting up does). Today a sleeper joins a cabin only on touching a hull that isn't fixed (Survivor.cs:188-196), and a base is fixed, as is a ship switched to base mode once it comes to rest (`Anchor`, Vessel.Mode.cs:145-149, 186-199), so walking back into either leaves you in the world's gravity. The command chair joins directly (`PlaceAboard`, Survivor.cs:404-412), which is why sitting fixes it. Both go: boarding is the one child test, and a base or a ship in base mode is a structure with its cabin like any other.
  - **Things join and leave one at a time,** by the test, so nothing ever moves a crowd between worlds: not boarding, not a mode switch, not liftoff.
  - **The cross-chain rule** (ARCHITECTURE.md 6), in `WorldQuery`, the event spread and AI targeting: wherever a ray's segment overlaps a structure's extent the span is also tested in its cabin, in the structure's frame, both ways and to any depth; nearest hit wins. AI holds a target anywhere under the same outermost world.
  - The three `LightningFx` copies (weather, planet-surface, slice) become one view.
  - **Engine-wide render state has one owner, the drawn world's view.** Today it's written by many places:
    - `SunShadows.Apply` sets the directional shadow atlas, the soft shadow filter qualities and the viewport's positional atlas (SunShadows.cs:63-66). It runs only from `ApplyScene` on a settings or zone change (Game.Settings.cs:112-139).
    - `SkyRig` sets the sun's shadow opacity and enable, the night light's enable, and the shadow skew every frame (SkyRig.cs:94, 608-617), although SunShadows' doc says nothing else touches a light's shadow.
    - Global shader values: `shade_fill` (SkyRig.cs:687), `sky_ground` and `sky_ground_rect` (SkyLight.cs:337-392), `sky_field`, `planet_size`, and `weather_*` from three places (SurfaceWeather.cs:960-963, WeatherRig.cs:239-242, Spaceflight.Fold.cs:353). SurfaceZone.cs:339-343 zeroes them on entering a zone with no weather sim, so today they belong to whichever zone entered last, not the drawn one.
  - **Only the drawn world's lights cast shadows:** one per star you can see (binary and trinary systems, owner design; see F1), sharing the directional atlas by brightness; a stale light never takes part of it. The stale space sun once took half of it: SpaceSky.cs:208-209 creates it with shadows on, and :426 hides it only while share is 0. PopRoute.Edges' shadow-casting sun count after a landing becomes a check.
  - **Every drawn world's sky gets the shadow settings.** `Suns()` (Game.Settings.cs:125-133) walks only the starter, the current orbit and the space sun.
  - **Shaders:** nothing moves vertices from `CAMERA_POSITION_WORLD` in a shadow-casting shader, because in the shadow pass that is the light's eye. terrain.gdshader:946 and flora.gdshader:51-54 already follow the rule. water.gdshader:72 (`round_sink`) is brought under it too, and the merge gate's diff scan (T0.5) flags the pattern in any shader.
- **Closes:**
  - architecture review findings 5 and 7; OW#10's shadow settings (`Suns()`);
  - **DARK DISC AFTER RETURNING FROM ANOTHER PLANET**: engine-wide shadow and environment state left by a world that isn't drawn;
  - **PLANET TO SPACE**: the planet left behind showing a low-detail skin (with T3.4).

  Far trees and horizon voxels follow this rule when built.
- **Memory (T1.8, 30 Nov):** a Jolt space costs 12.9 MB whatever it holds: its two 5.7 MB broadphase blocks follow `max_body_pairs`, not `max_bodies`. A world today has 35 to 43 spaces, nearly all cabins holding 1 body each, so 450 to 550 MB of native memory per world. The pool's size counts against T1.8's aim.
- **Proof of the drawn-world offset:** across a re-centring, nothing drawn pops or jumps. Cloud shadows, wind, triplanar textures and particles stay put, and a pick from the camera hits the same thing before and after. Two clients far apart on one world draw about different origins against the one host frame. (T7.1 proves the shadows.)
- **Proof:** a sleeper walks off a landed ship, a flying ship and a base, then walks back aboard each without touching a chair: the powered core's gravity returns every time. T0.4's budget holds at the full stated peak (ARCHITECTURE.md 2b's gate): 4 occupied worlds, each at the full rate with all its per-world sims, each sleeper in a three-deep cabin chain, plus every structure's cabin within the per-point sims' range, with their seam mirrors. The four destination slots are added to the gate and measured again in T2.8c, once jumps and climbs per vessel exist. A sleeper on the dirt floor of an enclosed base stands at its 1 g and digs the floor; walking from deck to dirt and back along the seam changes world at most once each way, and hopping on the dirt inside the base changes nothing; a creature at the door pushes a crate on the deck and neither passes through the other. Liftoff: whoever stood on the deck goes, whoever stood on the dirt stays. A rat at the door can't shove a 2 t crate on the deck, and a cross-line push is applied once. A frigate cut in half sends each half's crew to its own cabin in one commit; a carrier with three frigates aboard accelerates as that heavy; a jetpacker high above a base deck reads the world's gravity, and a sleeper walking a powered ship's top in orbit stays at its 1 g. A barrel rolled into an open bay stops against the cargo. A raider chases a sleeper through the base door without letting go; a shot through a blown-out panel or across a roofless deck hits the crew. A pirate frigate's crew fight aboard it in flight with no sleeper aboard. Stepping out of a base and back in makes and frees nothing. After a return from another world, only the drawn world's suns cast shadows (PopRoute.Edges' shadow-casting sun count). The weather shader globals are the drawn world's, whichever zone was entered last. Drop a bag in a cabin, everyone leaves, come back: the bag is there and the counts match. **Mode switches** with sleepers and loose cargo aboard, each landed and in mid-air: base to flight and back, base to hover and back. Nothing aboard moves or changes world, and every count matches. A base switched to flight lifts off with everyone in it; a ship switched to base mode in mid-air falls with its crew still standing at 1 g. A creature walks in through a base door and out again, and a bag is carried out of a base and dropped outside: each changes world once.
- **Widened (1 Dec sweep):** wreck spawning becomes one path (SpawnDerelict, SpawnGroundWreck and SpawnWreck today; code-audit.md #10), so cabins are made at spawn in one place.

**T2.8a Jumps per vessel** [#15](https://github.com/pipspcrepair-ops/GalHack/issues/15) (M, high effort; depends on T3.3a, T2.3, T2.4, T2.9 (fold targets are star indices today, `FoldTo(int)`), T3.1a (targets are anchors), and T2.5, T2.6 and T2.7, so both sleepers can play at their stars; and T0.7's LandingTest)
- **Targets are anchors** (T3.1a's tree, from T2.9's galaxy), not list indices. A fold arrives in orbit of a star, which is an anchor.
- **Moves:** each vessel's jump, target and fold destination onto the vessel, replacing `Spaceflight.Jumping`, `Target` and `FoldTo` (Jump 282, Warp 308 and Fold 506 lines; WarpTest has about 260 checks).
- **Rules:** only the command-chair pilot cancels, with J, during the spool only. Everyone aboard gets the spool warning (owner, 25 Nov).
- **The destination's lifetime and slots** (ARCHITECTURE.md 2c rule 1): every tracked crossing (ARCHITECTURE.md 2c rule 1) takes one of four destination slots at "transition likely" (nearing the crossing, or a warp or fold spooling, DESIGN.md 169) and holds it until arrival or a stated cancel (the spool called off, the ship leaving the approach band, the re-check finding it untracked, or its source world freezing: before commit a crossing lives only while its source world runs; after commit its transit world, itself an interest point, carries it), whatever state its destination is in; while it does, its destination is an interest point. With no free slot, a jump waits in its spool. Until T2.8c builds climbs per vessel, today's single climb (`_pending`) takes one slot from this pool, and with none free it doesn't start its crossing: the vessel holds short of the 1,060 m crossing, as at any altitude cap, until a slot frees (never a freeze). The transit world, its interest point and arrival come with T2.8b.
- **NPC jumps cross by ARCHITECTURE.md 2c rule 1's one rule** (refining owner decision 2; owner, 29 Nov: accepted): every NPC jump leaves as untracked traffic unless the vessel carries anything of ours, which makes it a tracked jump. An NPC vessel is never itself an interest point. NPC climbs and descents come with T2.8c; both are rules F6 implements, since no core task builds an NPC jumper or climber.
- **Proof:** two sleepers jump their own ships to different stars at once, and both play there.
- **Lines up with INTERSTELLAR TRAVEL** (playtest-list.md, "INTERSTELLAR TRAVEL"; rules in solar-systems.md section 8). Before T2.8a to c and T2.9 are briefed, that entry's open jobs are checked against them, so jumps are built once, on this design.

**T2.8b The transit world** [#16](https://github.com/pipspcrepair-ops/GalHack/issues/16) (M, high effort; depends on T2.8a, T2.7 (passengers read `Outside`, which becomes the transit world))
- **Builds:**
  - **a jump as two ordinary `Move`s** (ARCHITECTURE.md 2c): source to transit at commit, transit to destination at arrival. The transit world's key is the jump's ID and it keeps records like any world, so nothing exists twice. Its record carries its jump (target anchor, time left);
  - commit takes the ship and its cabin, which holds everything that is its child at commit (ARCHITECTURE.md 2): sleepers inside or on the hull, cargo, and ships clamped on or parked inside;
  - **at arrival, everything the transit world holds moves to the destination** in the ship's frame, as one ledger batch, decided by "held in the transit world", never by being a sleeper: the ship, a sleeper who stepped out (so they arrive beside the ship), their death bag, a crate thrown out, a shuttle that undocked mid-tunnel;
  - **the transit world is an interest point** from commit until arrival commits, for every tracked jump (ARCHITECTURE.md 2c rule 1), through nested cabin chains;
  - **arrival waits** until the host's world is ready and every connected sleeper whose outermost world is the transit world (anyone who stepped out mid-tunnel included) has reported their client ready, up to a stated limit; after it, the host's arrival commits for everything held in the transit world in one batch, and a lagging client keeps drawing its tunnel until its destination has loaded, view only (a slower PC gets a longer tunnel, never a freeze);
  - the transit world has its own named facts (T1.4): no air and 0 g, so anyone outside the cabin reads them.
- **Closes:** ARCHITECTURE.md section 2c.
- **Proof:**
  - a passenger walks out mid-tunnel and arrives beside the ship; a crate thrown out, a bag dropped by a sleeper who died out there and a shuttle undocked mid-tunnel all arrive too, in one batch, with every count matching;
  - clamped ships arrive clamped;
  - a jump whose pilot steps out after commit, leaving the cabin empty, still arrives, with the pilot beside the ship;
  - **a nest arrives whole:** a carrier jumps with a frigate in its cabin and a shuttle in the frigate's, with a sleeper in the shuttle. All three arrive nested, and the sleeper's air and gravity are read up the chain throughout;
  - **nothing arrives Frozen.** The tunnel's `Hold` (Jump.cs:169) once left ships arriving "landed". ae0d775b's wake-on-turn covered it, but the root (`CheckLanding` settling after the hold) was never traced.
- **Note:** after a crash, the transit world loads like any world: rebuilt from its record, its tunnel resumed as an interest point, and arrival by the normal arrival `Move`. It is proven in T3.3b.


---

## Tier 3: identity, records and the safe ledger
World memory: worlds freed to their records, the start system included (owner, 26 Nov: core). T3.1a and T3.3a are listed in Tier 2, before the jumps: T3.1a can start as soon as T2.9 is in, and T3.3a needs it, because the jumps' proofs cross two sleepers at once. T3.1b follows T2.4. T3.2 onward follow T2.4. Freed worlds live in memory as records until T3.3b saves them, which comes before Tier 6.

**T3.1b References across worlds as IDs** [#17](https://github.com/pipspcrepair-ops/GalHack/issues/17) (M, high effort; depends on T3.1a, T2.3 and T2.4, because references are resolved through the world manager)
- **Builds:** the Sleepers faction's index of claimed things (structures, vessels, bags) by ID.
- **Replaces:** references to things in another world with IDs resolved through the world manager: AI targets, markers, `Opened` containers and the fold's `_ids` map keyed by object (Fold.cs:399, 466). A world out of play answers "not here", never a stale object.
- **Closes:** architecture review finding 12.
- **Proof:** a creature whose target crosses to another world outside its chain (another body, a jump) lets go; one whose target steps into a cabin of its own world keeps it. A container left open on a world that is then freed shows "not here", and so does a marker for a thing on it.

**T3.2 A change record per world, and the clock catch-up** [#18](https://github.com/pipspcrepair-ops/GalHack/issues/18) (L, high effort, 4 slices: the record and its storage; terrain, plants and deposits; places, caves and survival points; the clock catch-up; depends on T3.1a, T2.4, T2.6 (caves and places made per world), T2.7 (cabins, for the three-deep proof), and T1.5, because changes are stored against a world rebuilt from its seed)
- **Builds:**
  - Records for terrain edits per chunk, felled plants, mined deposits, deaths, place memory, salvage progress, touched rocks and things set down, plus the survival points and bags T2.3 moves out of the suit (replicators, pods, bushes, food caches, backpacks), and the air of places' closed rooms.
  - **Caves:** found caves and their deaths, by cell key. Today `Caves._caves` and `Underworld._spots` live only in nodes (`PlaceFauna.cs:584`, `Underworld.cs:37`), and which caves exist depends on the walk (:630-640). A freed world's caves would refill and its kills be undone, against the owner's "find things as you left them". The cave sims' time comes from the galaxy clock (`PlaceFauna.cs:640`, `Underworld.cs:113` copy the zone's).
  - **One catch-up path on T2.4's galaxy clock** (ARCHITECTURE.md 4). Every simulated thing stamps its last tick on the clock. Whenever it ticks again (thawed inside the grace, rebuilt from its record, a slow tick), it catches up over the elapsed time, after its state is complete, meaning after its folder is applied. Catch-up advances in segments ordered by events (fuel running out, a field going down, sunrise and sunset), outermost first, where each step catches up a linked set together: every volume joined to another by an opening (air equalises both ways) steps as one, so an inner volume venting into its parent changes the parent's air too (a world's own air is a reservoir no room changes: its make-up and pressure are its spec, and its temperature is a function of its spec, the position (biome, altitude, depth) and the galaxy clock, with the large-scale weather (itself a function of seed and clock) feeding it, read at the volume's own location by the live tick and the catch-up alike); a volume with no open link steps against its parent's path over the gap. Frozen, grace and rebuilt are one path (a paused cabin's state never stops), applied to every record, claimed or not: the sky's positions, running timers, and each structure's rooms' air together with its power and fuel timers, segment by segment (`RoomAir.Advance` already catches up from a clock, RoomAir.cs:26-36). So a generator that ran dry while away is accounted for, and a claimed base's rooms drift from the moment their power ran out. Large-scale weather is read from seed and clock, never caught up. Regrowth, decay and resource meteorites aren't built yet (DESIGN.md 706, 725); they are feature F9, on this path, and only they are limited to unclaimed records (DESIGN.md 1592).
- **Closes:** OW#7, SA B-B10 (salvage resets), A-6.4.
- **Proof:** leave a star, come back, and every change is as left, with the sky and timers moved on by the time away. A base whose generator runs dry an hour into a day away comes back with its rooms drifted from that hour on; a world thawed inside the grace advances by the same path and agree with a rebuilt one over the same elapsed time. Three deep (a shuttle in a frigate in a carrier, each with its own power and air), a live run and a caught-up one over the same gap agree.

**T3.4 The start system like any other** [#19](https://github.com/pipspcrepair-ops/GalHack/issues/19) (M, medium effort; depends on T3.2, T3.3a, T3.1b (nothing may hold a freed world's objects), T2.4, and T2.5 and T2.6, which remove the roughly 20 starter holds)
- **Builds:** freeing for every world: a frozen world stays loaded about 2 minutes, then is freed to its record, with a full collection spread over frames so its memory comes back (ARCHITECTURE.md 2b). Freeing hands the world's dirty records to T3.3a's commit queue as a snapshot; nothing in play waits on that write (ARCHITECTURE.md 4c).
- **Deletes:** `ParkHome`. The start system is frozen, kept about 2 minutes and freed like any star's.
- **No longer waits on T3.3b** (owner, 26 Nov). A world is freed to its in-memory record (T3.2) and rebuilt from it. Crash points for park and free come with T3.3b, whose proof already crashes at every step of a park and a free. The agent checks, when briefed, that freeing needs nothing else from T3.3b.
- **Closes:** rule 3, OW risk 7.
- **Proof:** fold away, come back, and the start world is as you left it. A sleeper who dies at another star after the start world was freed wakes in their pod, with their locker intact. Freeing a world gives its memory back to T0.4's freed figure, with no frame over budget.
- **Widened (1 Dec sweep):** NEW GAME frees the whole old game through the same free path (playtest-list.md@74c914fb 739: 1 to 6.4 GB held); proof adds an EscapeMenuTest memory check and WarpLevelTest's world state flat across loops with live weather (test-audit.md).

---

## Tier 4: one path per job
Each unifies a job and deletes the copies. Tier 4 needs only Tier 2, so it runs beside Tier 3 (26 Nov).

**T4.1 Harm** [#20](https://github.com/pipspcrepair-ops/GalHack/issues/20) (L, high effort, 2 slices; depends on T2.2 and T2.5, because both rewrite ArmsHost. Its arms part may fold into T2.5's arms slice instead.)
- **Builds:** one `Harm` event and an adapter per target kind, with one falloff and one health unit.
- **Must keep:** the owner's 17 Nov damage rules.
- **A blast is stopped by what stands between** (owner's Empyrion review, 29 Nov; DESIGN.md 886, toughness comes from what shields the core). Today `Damage.BlastInto` (prototypes/building/src/Structures/Damage.cs:153-178) hits every block in its radius whatever lies between, so a 1 m skin can't shield a device 2 m inside, and it leaves 25% at the edge (`1 - d/r*0.75`) where its comment says nothing. The blast is one field on one world-aligned 1 m lattice, each cell sampling whatever fills it (a block of any structure at any rotation, terrain, or nothing), filled outward from its centre in one pass: each cell receives the largest amount any face-neighbour nearer the centre passes it, a block takes what it receives up to what its hit points and resistance absorb and passes on the rest, an empty cell passes on all of it, and no cell holds more than the falloff allows at its distance (amount × (1 − d/r)), so it reaches zero at the radius. Every Harm adapter (blocks, people, creatures, loose things) reads the field at its target's cell.
- **The shield step is part of the one path and knows what hit it.** Today `VesselDamage.Shielded(point, amount)` (prototypes/slice/src/Vessels/VesselDamage.cs:76) takes no damage type, so every weapon drains a shield alike, and `Blast` (:93) runs the whole blast through it. Harm passes the damage type and the weapon's shield factor and penetration (weapon-ideas.md 1294, 1316) through the shield step, so a second shield path never appears.
- **Replaces:** the three blast copies, the two ram copies, both people sims' damage, and the per-target copies (`ArmsHost.World`, `PoiPlaces.Damage`, `WearPlant`).
- **No damage without a source** ([#789](https://github.com/pipspcrepair-ops/GalHack/issues/789); Director, 2 Dec): the starter Deck Barge's damage rises on each identical 4 s hop (0.00, then 0.06, then 0.09), with no impact reported (seed 4559583542025313009). The task finds where the damage comes from before fixing anything. Candidates are gear contact, a landing below the report threshold, and the weather. Whatever it is, it reaches the ship through T4.1's one Harm path, or else it is removed. A starter ship that takes damage on its own is on the journey's path.
- **Every hit and death says its source** ([#792](https://github.com/pipspcrepair-ops/GalHack/issues/792); Director, 2 Dec): a sleeper died once in Creative in VehicleGroundTest, and nothing in the log could say why. `Game.OnWeather` calls `Suit.Hit` for lightning or debris without a line, and `CheckDeath` logs nothing. The one Harm event carries its source, and every hit and every death logs it once, in play and in tests.
- **Bodies are a target kind** ([#784](https://github.com/pipspcrepair-ops/GalHack/issues/784); owner, 1 Dec: "The bodies can't be destroyed, either"). A corpse or a ragdoll takes Harm like any other thing and is destroyed when Harm spends it, as every target kind is. How a body looks as it breaks is proposed by the task for the owner.
- **Weather hits are Harm sources on every target kind.**
  - Today `Game.OnWeather` hurts the player from lightning and debris.
  - `VesselDamage.OnWeather` hurts blocks from lightning only.
  - planet-surface debris does no damage.
  - Nothing weather-borne hits people or creatures.

  Weather hits stay untelegraphed (owner, 24 Nov), and Harm never adds a warning.
- **`Source` is any thing's ID** (ARCHITECTURE.md rule 6): a sleeper, a person, a device such as a turret, a loose item such as a chain-exploding drum, or the world (weather). A source's claim is its own: a device's is its structure's core claim, a loose item's its own claim if any, the world's none. Harm compares the source's claim with the target's once, in the shared path, under the friendly-fire setting (off by default, DESIGN.md 1514), with self-harm as DESIGN.md 659 states. XP goes only when the source is a sleeper (turret kills give none, DESIGN.md 613).
- **Exposure is a Harm source too:** suffocation, cold, heat and radiation. Today the sleeper takes it through `Suit.Hit` with its own damage kind. "Doesn't breathe" is a breather supply (T2.3: none needed; `Species.Mechanical` today), read by Harm from the breather, never a flag of its own, so people and creatures use the same path when F2 wires them to it.
- **Every world thing is a target** (owner, 30 Nov: "EVERYTHING should be destructible, all blocks, all decos, all ground, trees, etc"; DESIGN.md "Shots damage everything", 17 Nov). Each gets its adapter on the one path, never a rule of its own:
  - the ground takes damage from shots as well as blasts, at places too (today bullets only mark it and craters never form at a place, ArmsHost.World.cs:30, 75-77);
  - rocks and crystals take shots (today `TreeAt` returns false, "never gives way", Surface/SurfaceZone.Felling.cs:203);
  - infrastructure (bridges, pylons, walls, poles) takes shots and blasts (today `HarmWorld` and `BlastWorld` know only places, wrecks, trees and plants, ArmsHost.World.cs:34-43, 53-77), with proto/blacktunnel's work re-cut from test-build as its first step (not merged; last commit 23 Nov; playtest-list.md "LEGACY STRUCTURES ONTO THE 1 M BLOCK STANDARD"): bridges, tunnel mouths, seawalls and railways as 1 m blocks (0d8a2323, 97aa813e), under-town drains breaking block by block (31c74506), poles and pylons felled as trees (588273b3, 19c663a3), and the black tunnel faces (df4b83e7);
  - every piece left of the old parts, and the far tier's library dressing (`DressFromDecoLibrary`, PoiLayer.cs:198), stands as blocks or Harm-able pieces, or is deleted.
  - every dressing piece, rugs and litter included, which shots miss today (`SceneryLayer`, Place.Deco.cs:381, 541; T4.8 puts them in the shot mask).
- **Closes:** SA B-B1, B-B2, B-B5 (all but the robbery's start-kit slice, which is F22's), B-B6, and B-B4's two ram copies (the fuel drum that spares townsfolk; fire and wind that never touch them; health in two units). B-B3 is T4.2; the bike half of B-B4 is T4.5.
- **Proof:** every source hurts every target kind by the same rule: a shot and a blast wear and break every block kind, every dressing piece, the ground at a place and away from one, a rock, a crystal, a tree and every infrastructure kind. With friendly fire off, a sleeper's shot and our turret's both spare a teammate, and so does any Sleepers-claimed device; a turret's kill gives no XP; lightning and an unclaimed chain-exploding drum hurt everyone in reach. A 1 m armour skin shields a device 2 m inside it from a blast outside, and rock over a bunker shields the room under it.

**T4.2 The block world** [#21](https://github.com/pipspcrepair-ops/GalHack/issues/21) (L, high effort, 3 slices: the shared interface and its surface query; doors and collapse; caches and flavour ruins as Places; depends on T4.1)
- **Builds:** one interface for `Structure` and `Place`.
- **Seal and cover from one measured rule** (owner's Empyrion review, 29 Nov). The seal report that T4.4 reads must not claim a face a part's shape leaves open. Today armour seals a face only when its shape covers it whole, but a device seals whatever its data lists (`AirtightFaces`, prototypes/building/src/Structures/Catalogue.cs:317), while `PartsCover` measures the same faces and finds them open: a thruster's sides cover 70% of the cell, yet thruster-t1 is listed airtight on five faces (building/data/components.json:100). Both come from the parts' measured shapes, and the data can only narrow them. Proof: a part with an open side leaks, and a room closed by it reads as open.
- **Unifies:** the three door systems, the two collapse rules and the copied cache-making.
- **Makes:** flavour ruins into Places.
- **A surface query on the interface:** ray to the real wall, solid behind, open floor in front. Its consumers:
  - creature cracks and lairs in places, which today are placed from room boxes and float (`WallCrack`, shared/Bestiary/Sim/PoiFauna.cs:992). Cave wall cracks were removed on 24 Nov (dcb7052d), so `CaveFauna`'s leftover `sim.Cracks` read (shared/Bestiary/Sim/CaveFauna.cs:56) is deleted;
  - cave sims, which use the voxel `ISolidSpace` through `SpaceMath` today, a working model for the query;
  - the owner's planned real holes;
  - the worm masses, which do this ad hoc today (PoiFauna.cs:1014 `Root`, :1037 `Faces`, through `ISolidSpace`/`SpaceMath`).

  Creature cracks stay their own nodes, never part of the damage look.

  The query:
  - runs read-only on a worker and never generates chunks (`Caves.Search` is `Task.Run`; `LoadedVoxels` returns solid for unbuilt chunks, `PlaceFauna.cs:707`);
  - can answer "this cell belongs to another body" (today's `Kept`/`Dug` test, `PlaceFauna.cs:704`);
  - works in a sim's local frame (integer `_offset`, `NearestCopy`/`Canonical`).
- **Wear stays paint.** Place cracks are surface paint, not damage (owner, 25 Nov):
  - age cracks are painted by the place shader by age, View/MeshBuild.cs:1249;
  - the weak-wall tell is a line figure on one face, Gen/Mesher.cs:914;
  - the unsafe-floor warning is painted round a hole, Gen/Arch/BuildingRooms.cs:400.

  HP damage is its own look, drawn on top. They never mean the same thing, so nothing is drawn twice.
- **Keep:** the hidden-room cracked panel, a secret wall with its own HP (PoiPlaces.Interact.cs:116, :180, :303; Place.Fixtures.cs:334, its draft dust). It survives the merge into one door, cache and collapse path.
- **Keep for later, untouched:** the in-wall crack network (Brain.Deep.cs:160-200, travel within 60 m). The colony half (PoiFauna.cs:176-198) may be superseded by the 24 Nov "insects are decoration" rule.
- **Part-work:** proto/nocracks acea648c, untested and not merged. Re-cut from test-build if it's used.
- **Closes:**
  - SA B-B3, B-B11 to B-B13;
  - **A DOOR WON'T OPEN AGAIN** (the bunker door), **WINDOWS LET YOU THROUGH**, **CORE STRUCTURE DOOR ANIMATION** (17 Nov);
  - SleeperToolTest "a door on someone else's structure is shot out of it", which fails on plain batch2 (18 Nov).
- **Proof:** a POI wall cracks like a ship's. One door behaves the same everywhere.
- **Widened (1 Dec sweep):** one `Int3` type, deleting the other two and the alias headers in 67 files (code-audit.md #4); the one interface is what F34's welding and plating onto places use; the shared solid query fixes a Skiff in place blocks reading 7 m deep (playtest-list.md@74c914fb 303). Proof adds: a Skiff parked on a place's blocks rests on them (VehicleGroundTest row passes); the source builds with one `Int3`.

**T4.3 Salvage** [#22](https://github.com/pipspcrepair-ops/GalHack/issues/22) (M, high effort; depends on T4.1, T4.2)
- **Builds:** one yield formula, with the claim check inside.
- **First step:** SleeperToolTest.cs:286-297, which asserts that a coreless block comes back whole (B-B8), is rewritten to the right rule. It fails until this task's fix.
- **Deletes:** the other six formulas and `SleeperTool.CutPlant`.
- **Closes:**
  - OW#26;
  - SA B-B7 to B-B9, including B-B8 (a coreless hulk taken apart 1:1);
  - SA C-F (four definitions of a wreck).
- **Proof:** the same block gives the same yield on the ground and in orbit.

**T4.4 Shelter and air: air volumes like cabin worlds** [#23](https://github.com/pipspcrepair-ops/GalHack/issues/23) (L, medium effort, 4 slices: volumes and the `Exposure` query; nesting and openings; life support on the power model; the shelter tests, with the bunker's hard-coded shelter deleted; depends on T4.2, T1.4 for the world's air, and T2.7 for ships' cabins)
- **The model (owner, 25 Nov: air follows the cabin worlds' logic).** A ship owns its cabin world and anything aboard reads the cabin, then `Outside`. Air works the same way:
  - **every sealed volume owns its air:** a ship's or base's room (the bunker's included) or a closed room in a place. It holds oxygen, temperature and pressure, and is kept with its structure or place;
  - **volumes nest:** each has a parent, another volume or the world's own air. A ship parked inside a sealed base room reads that room, which reads the planet;
  - **an opening is any boundary face that isn't airtight now,** read from the block world's seal report (T4.2): a breach, an open door with no holding field, or a failed field. It is never "a door is open". Door and bay force fields hold the air (DESIGN.md 1026; today `FieldDoors`, building Rooms.cs:29-30). Openings link a volume to its parent, and air equalises through them, so a holed room drains to its parent (vacuum in orbit);
  - **life support regulates oxygen and temperature in every enclosed space** of its structure (owner, 25 Nov): powered, a sealed room eases to full oxygen and 20 °C (slice.json `sealedRoomC`; owner, 25 Nov: 20 °C is fine), as `RoomAir.Advance` does today (RoomAir.cs:27-36); off, it holds a while, then drifts to its parent's. The device already exists: the life support pod (`HasLifeSupportPod` and `Vessel.LifeSupport`, Vessel.cs:146-160; playtest LIFE SUPPORT IN CORE STRUCTURES). It feeds the volumes on the power model; no new device. A place's closed room without one only shelters part of the way from the outside temperature, as today;
  - **area sources** such as the survival climate pod (9 m, fuelled) warm a radius in the open; they're not volumes.
- **Builds one lookup, "what am I inside"**, used by air here and by gravity in T4.5: for a point or a thing, the innermost structure and sealed volume it's in, then the parent. A volume's parent is the volume or structure around it; a structure's is the structure whose cabin it is in, else its world, whatever its core's mode. For a body, gravity comes from the innermost structure that holds it as a child or holds its centre of mass in its inside-set; for a bare point, from the inside-set alone (ARCHITECTURE.md 2), air from the innermost sealed volume; a thing's parent is its world's structure (no `ParkedOn`).
- **Builds:** one `Exposure(point)` query on that lookup: the innermost volume at a point, then its parents, then the world. Sleepers, people, creatures, weather and later fire (F3) all ask it. The air rule moves off the suit (`Suit.Outside`, Suit.cs about 142: no air below `SurfaceWeather.NoAir` density or above the 1,060 m ceiling) onto the world.
- **Closed rooms on every world:** places, ships and bases (occupied or not) answer the same closed-room question. Today room air is only `Place.Closed` (Places/Place.Air.cs:28) plus RoomAir's kinds (Player/RoomAir.cs:7), and the bunker is a hard-coded full shelter (Suit.cs:104). That rule is deleted: the bunker is a claimed base with a life-support pod on power (T2.6), so its rooms answer like any other.
- **Replaces:** the nine shelter tests, `RoomKind` and the suit's room check (`InRoom`, Suit.cs:211-235). `Breathe` already left the suit in T2.3.
- **Closes:** SA B-B14 (a 3 m hole counts as shelter), OW#9's `Shelter` and `Enclosed`, C-E1 (the suit's shelter check knows only the bunker).
- **Proof:**
  - one answer for wind, lightning, creatures, rain and the suit at the same spot;
  - two sleepers in one cabin read the same air; opening its door in orbit with the door's field up holds the air, and with the field down or unpowered drains it to vacuum for both;
  - a breach drains a room whatever its doors are doing;
  - a ship parked inside a sealed base room on an airless moon reads the room's air;
  - **three deep:** a sleeper in a shuttle with no air of its own, inside a frigate with its life support off, inside a powered carrier, reads the carrier's air. Opening the carrier's bay in orbit holds while its field is powered; cutting the field's power drains all three in turn;
  - with life support powered, a sealed room on an ice world or a lava world eases to full oxygen and 20 °C; with it off, the room holds, then drifts to the outside's;
  - T4.4 adds pressure to the room record. That a room's air is the same after a save and reload is proven in T3.3b.

**T4.5 Ground, gravity and vehicles** [#24](https://github.com/pipspcrepair-ops/GalHack/issues/24) (L, high effort, 3 slices: the gravity rule; the `Ground` service and the cave sims' one ground source; the bike and the seated state; depends on T2.2, T2.5 (the bike and digging moved per world), T2.7 (when cabins exist), T4.1 (`ArmsHost.SolidHit` rewritten) and T4.4, whose "what am I inside" lookup it reads)
- **Builds:**
  - `ArmsHost.SolidHit` and the cave sims folded onto T2.3's `Ground` service;
  - **one gravity rule, read from where a thing is** (like air, T4.4):
    - a world gives its own gravity: a planet or moon its own, the orbit zone 0 (OrbitZone.cs:166);
    - **gravity follows cabin-world logic** (owner, 25 Nov): inside a functioning ship or base you're at its core's fixed 1 g, whatever the world outside, so 1 g aboard on a high-g world. With a core off or unpowered, gravity comes from its parent, as air does: the structure it sits inside (a ship with its core off in a powered carrier gets the carrier's 1 g), else the world, turned into the ship's frame. Today `PhysicsWorld.GravityAt` falls back to the world only (PhysicsWorld.cs:222). Out on the hull there are no mag boots (owner, 26 Nov): only a hull's top is walkable, and off it you fall or float under the parent's gravity;
    - **bases too:** a base is walked on in its world, not a cabin (Vessel.cs:339-341), so people on a base get the world's gravity today and its core gravity does nothing. From T2.7 a base has a cabin like a ship, and the lookup covers anyone in or on it, dirt floor included, so one rule serves both. **Gravity follows the structure, air follows its sealed rooms** (owner, 25 Nov): a base's 1 g covers its inside-set (ARCHITECTURE.md 2: dirt floor, open decks and walled courtyards included, capped at its top, unchanged by damage), the same as a ship's. Blow the roof off and the air vents, but you stay at 1 g while the core runs; lose the core or its power and gravity drops to the parent's. The outside of its roof and walls is its outer hull, as on a ship;
    - **asteroids:** a diggable body's own gravity (ARCHITECTURE.md 2) is the world's gravity for anything on it;
    - characters already work this way (`PhysicsWorld.GravityAt`, PhysicsWorld.cs:215-222; power drops it, Vessel.Power.cs:38-41). Loose things in the cabin world don't: with the core off they get 0 g even on a planet (`CabinWorld.SetGravity`, StructureShapes.cs:167-173; T0.4 found on 29 Nov that it reads `World3D`, which is null once `OwnWorld3D` is set, so it sets nothing at all: `FindWorld3D()` is the call). One rule serves both;
    - everything reads gravity from where it is, through T4.4's lookup: bodies, creatures, loot, people's falls, flung trees, the bike and claimed wrecks. The hard-coded fallbacks go (Town.Falls.cs:39 `?? 9.8f`, Lootables.cs:100's standard gravity off a surface); `Units.StandardGravity` stays as the core's 1 g (T1.3);
  - the bike as a hover body in the shared physics;
  - one seated state.
- **Closes:**
  - **a bug today:** loose cargo in a cabin floats with the core off, even parked on a planet (StructureShapes.cs:167-173);
  - **a bug today:** loose things in a powered cabin in orbit drift instead of falling at 1 g, because loot reads its zone's gravity (0 in orbit, which is right in open space) and the world's down, never the ship's (Lootables.cs:100, 290); town falls default to 9.8 (Town.Falls.cs:39);
  - **a bug today:** a base's core gravity does nothing (see bases above);
- **Also closes:** SA B-B15 to B-B18, and B-B4's bike half (the bike rams nothing, through T4.1's one ram).
- **One ground source for cave sims too.** Today they read three:
  - the voxel store plus `Streamer.IsReady` (`PlaceFauna.cs:707`);
  - the analytic `planet.GroundHeight` (`PlaceFauna.cs:651`, `Underworld.cs:111`);
  - `Zone.GroundAt` (`PlaceFauna.cs:637`).
- **Ground edits reach every sim on that body.** `Edits.Edited` feeds only `Places.Dug` and `Wildlife.Dug` (`Game.Places.cs:54`, `SurfaceZone.cs:268`). A dug floor is never seen by a cave's `WNav`, which is built once (`PlaceFauna.cs:660`).
- **The bike keeps its feel.** The port must keep:
  - the probe reading the higher of ground and water, with lava not counted as water;
  - the shared spring (`HoverController.Cushion`: 1.2 Hz, damping 0.4, vertical only, push only);
  - `Follow` (tilt keeps heading, no self-turn);
  - hover lift only on a powered core.
- **Proof:** three deep, the innermost working core gives 1 g, and with its core off a ship takes the next one out, then the world. On a low-gravity moon the bike and creatures fall by the moon's gravity. A bag tossed in orbit drifts; tossed in a powered cabin it falls at 1 g, and with the core's gravity off it drifts. Aboard a powered base on a high-g world you're at 1 g, and still are after its roof is blown off, while its air vents. A ship with its core off parked in a powered carrier is at the carrier's 1 g. Aboard a powered ship on a high-g world you and its loose cargo are at 1 g; switch its core gravity off and both take the world's. PhysicsTest's HoverCushion no-roll check and its AcrossWater checks still pass.
- **Widened (1 Dec sweep):** one set of hover, gear and contact data (ship-handling Tunables and handling.json against PhysicsRules and physics.json today), and the dead flight engine deleted (code-audit.md #6). Proof adds: the bike and a ship hover, land and handle as before, read from one data file.
- **A landed vessel rests on its gear** [#769](https://github.com/pipspcrepair-ops/GalHack/issues/769) (the Director's report of T2.9 slice 3's runs, 1 Dec; with [#624](https://github.com/pipspcrepair-ops/GalHack/issues/624), WARP LANDINGS REST METRES UP):
  - A Skiff landing on a moon settled 8 m up, on one contact beside its pad (MoonTest, seed 4561025415003382029).
  - In the report, the pad is checked flat only within 4 m, and the Skiff with drives is longer. The task finds where that check lives first.
  - It shows more often now that start worlds have rocky moons, and the moon landing is the journey's second step.
  - **The readout** (T0.7's landing slice, Director, 2 Dec): the metres figure is `Vessel.AboveGround`, measured from the hull's origin. A Skiff standing correctly on its legs reads 3 to 5 m. So #624's "metres up" was mostly that figure, and #624 closes. What failed was "settled False", in flown landings since replaced by LandingTest's let-go, which settled on 5 fresh seeds and four bodies each. #769's "8 m up" is read the same way. Its failure is that it didn't settle.
  - **Every foot stands on its own ground** (same slice): a Skiff settles on the first foot to touch, at its full 1.4 m reach, and its other feet hang 0.3 to 0.5 m on uneven ground (seed 6531392017472807063: the start world +0.31; the moon +0.50 and +0.40). The gear is built for every leg to reach its own ground ("the leg telescopes onto its own ground", VesselFx.cs:125; PhysicsTest.cs:1761). LandingTest checks every foot.
  - **The rule:** a pad or landing site is checked flat over the vessel's whole footprint.
  - **Proof:** landings on fresh moons, and on worlds reached by warp (flown down from the high orbit the warp arrives in; warp and fold start and end only in space), settle on their gear.
  - **Also traced here:** [#768](https://github.com/pipspcrepair-ops/GalHack/issues/768), a MoonTest sleeper walking off a ledge with the Skiff about 13 m up. If the hull rests high, it is this bug; if not, it's the landing site.

**T4.6 Events, sound and markers** [#25](https://github.com/pipspcrepair-ops/GalHack/issues/25) (M, medium effort; depends on T2.7, T2.5, which moves markers onto the sleeper's world, and T3.1b, which builds the faction's index of claimed things that markers read)
- **Builds:**
  - one `WorldEvent`, which audio, AI hearing (`Noise`, `Gunfire`), visor cues and effects all subscribe to;
  - the four voice pools brought to one set of rules;
  - `SoundCues.Heard` (Game/SoundCues.cs:13-15) carries its world, so the visor shows only the cues of the viewer's chain, their cabins and the world around them (SA A-1.11);
  - every event has a subscriber or is deleted (SF #20 lists the unused ones);
  - one `Markers(world, viewer)` source, built from faction records (marks, discoveries, claimed things, respawn points) plus the viewer's own live scan pings; only transient scan results are filtered per viewer (DESIGN.md 621, 215; ARCHITECTURE.md 6). Places not yet discovered show only through a live scan, within its range and for its time (owner, 8 and 17 Nov). The bunker is a claimed structure, so it needs no marker rule of its own. The playtest marker entries (playtest-list.md's "Markers (places, deposits, the bunker, scanner pings)", "Compass marks discovered POIs", "POIs reveal in proximity", "Compass crowded by ore labels" and "SCANNER: PLACE MARKERS ALWAYS SHOWN": markers on the thing, discovered POIs, scanner pings) are built on this source, not each on their own.
- **Closes:** SA B-B21 to B-B24; OW#16's bunker marker (`Game.Bunker && Zone == Surface`, Visor.cs:415), on the one marker source.
- **Proof:** a fuel drum is heard by creatures and towns and shows on the visor. One marker shows the same in all three views. A mark one sleeper places shows for a teammate on another world; one sleeper's scan pings show only on their own visor.
- **Widened (1 Dec sweep):** one WAV encoder instead of eleven (code-audit.md #9). Proof adds: every generated sound plays through the one encoder, and none is silent or clipped.

**T4.7 Shared entry points** [#26](https://github.com/pipspcrepair-ops/GalHack/issues/26) (S, low effort; after T2.3, which builds the claims `Spill` takes)
- **Makes the shared paths the only way in:**
  - `Planet.Felled` private to `Fell`;
  - one inventory `Receive(bill, at, from)`;
  - `Spill` takes a claim.
- **First step:** ClimateTest.cs:466, which asserts the tornado felling bypass (B-B25), is rewritten to the right rule. It fails until this task's fix.
- **Closes:** SA B-B25 (a tornado-felled tree leaves a ship floating), B-B26 (overflow lost; a stranger's cargo becomes your bag).
- **Proof:** nothing floats after a tornado. A stranger's spill isn't "ours".

**T4.8 Everything solid** [#27](https://github.com/pipspcrepair-ops/GalHack/issues/27) (owner, 30 Nov: "We need to make sure all POI's and objects are collideable"; L, high effort; after T4.1, whose one Harm path breaks what this makes hittable (destruction lives there, never here), and T4.2, whose one interface places and structures share)
- **The bug:** the owner flew a ship straight through a new star port, then crashed the same ship into another POI. Ships and shots test the right layers (`Layers.VesselMask` and `SolidMask` = World|Hull|Flora, shared/Physics/Core/Layers.cs:47, Arms/ArmsHost.cs:108), but whether a place is solid depends on how it is drawn and where the player is:
  - far-drawn places have no collision (`PoiLayer.Tiered`, Surface/SurfaceZone.cs:269; tiers built with `Collision = false`, planet-surface/src/Poi/PoiLayer.Tiers.cs:163);
  - real collision exists only within a reach of the player (`BuildRadius` 320 plus 6 s of heading, capped at 760, PoiPlaces.cs:35, 48, 162; places behind are skipped, :178), so any other vessel meets nothing;
  - places stand one at a time with collision trickled in under 2.5 ms a step (PoiPlaces.cs:~221, Place.cs:160-175), so a fast ship arrives first; a star port is many separate part sites (PoiSiting.Types.cs:288-322), each waiting its turn in that queue;
  - a changed place out of range goes dormant with its bodies disabled while it is still drawn (Place.cs:737-745, 371);
  - infrastructure is solid only within 500 m or 6 s (planet-surface/src/Infra/InfraLayer.cs:66, 193, 262);
  - dressing that doesn't block people sits on `SceneryLayer` (Place.Deco.cs:381, 541), which neither ships nor shots test.
- **Solid:** anything drawn is solid to whatever can reach it. Collision belongs to the thing, not to its drawing tier or to the player: collision streams around every interest point and around every fight the host simulates, however far from any sleeper (ARCHITECTURE.md 2b: "Collision streams around every interest point, and around any fight the host simulates"; collision is streamed apart from drawing, so a fight nobody can see still collides). Within that, every moving body (sleepers, every vessel and bike, NPC ships in a fight, sky traffic) has a reach by its speed and its shots' range, and a place or piece inside any body's reach stands solid before that body or its shot can arrive; one that can't be made solid in time is built first, ordered by time to contact. A dormant place keeps its collision for as long as it is drawn. Every dressing piece is hit by shots and by ships; flat floor clutter (rugs, litter, flat rubble) stays walked over by people (DESIGN.md 1173) but is never passed by a shot or a hull.
- **Vehicles never sink into the ground or a place's blocks** ([#788](https://github.com/pipspcrepair-ops/GalHack/issues/788); VehicleGroundTest, 2 Dec): a Skiff flown skidding into the ground at a shallow angle ends 92 cm into it, and a Hover Rover set 0.4 m into a place's blocks is found 179 cm in (seed 5040287351171832058). A Skiff set into blocks reads 7 m deep (the known-failures row that had no task). A vessel resting or hitting is held out of every solid shape it meets.
- **Ragdolls meet shapes without being flung** ([#783](https://github.com/pipspcrepair-ops/GalHack/issues/783); owner, 1 Dec, with screenshot): a ragdolling body that meets a collision shape can be flung into the air, and sometimes stays caught there in mid-air.
  - **Cause, to find first:** a limb starting inside a shape and pushed out at once, or a shape with nothing drawn where the body rests. The ragdoll is `HumanRig.Doll` (shared/Bestiary/Rigs/HumanRig.Doll.cs).
  - **The rule:** a body falls onto what is really there and comes to rest on it, as a dropped bag would, never thrown by meeting a shape. Nothing undrawn holds it up (this task's "anything drawn is solid", and its converse).
  - **Proof:** before shots from the owner's kind of scene. Then bodies dropped against fences, wreck shapes, furniture and rocks on fresh seeds all come to rest on something drawn, with none rising above where they fell from.
- **Built vessels and the trees they stand in** [#771](https://github.com/pipspcrepair-ops/GalHack/issues/771) (the Director's report of T2.9 slice 3's runs, 1 Dec):
  - A tree's collider passed through a Skiff built over it, so 300 kN of thrust against 203 kN of weight gave no climb (GalaxyTest, seed 7975907262662262604).
  - It's on the journey's path: the ship has to leave the start world.
  - **Cause, to find first:** building already fells the trees under a footprint and its head room (`FellUnder`, BuildTool.Whole.cs:112, 144-172), so this tree should have gone. Candidates: `IntersectShape`'s 64-hit cap, trees streamed in after the build, or a test path that skips `BuildTool`. The fix goes where the cause is.
  - **This task's part:** a tree's collider is solid against hulls and never passes through.
  - **T4.1's part:** whether a hull breaks a tree, through its one Harm path and DESIGN's rule that heavy ships break trees by the trunk's strength.
- **Deletes:** the per-kind reach checks that decide solidity from the player (`BuildRadius`/`MostReach`, `SolidTiles`, `DressRadius` as a solidity gate), and `SceneryLayer` as a way out of the shot mask.
- **Proof:** over fresh seeds and every place kind, star ports first: an AI ship and the sleeper's ship flown at full speed into each place from far off hit it every time; two NPC ships fighting 3 km from any sleeper, among places, hit those places with their shots and with their hulls when one is downed; a shot at every generated piece, dressing included, hits it; a dormant place stops a ship. The check fails on any piece a hull passes or a shot misses. Owner's shot re-taken at the star port, before and after.

**T4.9 One walking grid from real shapes** [#28](https://github.com/pipspcrepair-ops/GalHack/issues/28) (L, high effort, 2 slices: the grid from real shapes with vehicles and bodies in it; then the movers and town furnishing on it; after T2.2, T4.2 and T4.8)
- **The bug:** creatures' and people's walking grids know only a place's own blocks; furniture, vehicles, trees and other bodies are missing, and fleeing steers with no path. People walk through vehicles, creatures go into walls, cluttered interiors break pathing (playtest-list.md@74c914fb 126, 295, 296, 297, 298, 411, 434, 436). Already in: furniture in the grids (9243797c), one mover in every state (4ef872ff, rounds to 16a1b243), nothing burrowing into walls (ecad7a6b); left: no vehicle or vessel footprint in any grid, walkers still ending inside blocks (BestiaryTest rows), 2.00% of bodies stuck indoors against the under-2% limit, and the FlightTest and CreaturesTest rows. T2.2 only moves the grids per world. The town furnishing flood (5.5 to 12 s, 866) is the same grid.
- **Builds:** one grid per world built from the same solid shapes T4.8 makes, updated as things move or break; flight uses the same solid query.
- **Proof:** over fresh seeds, a person crosses a cluttered room and a parked vehicle without passing through either; a fleeing creature paths out of a room instead of into a wall; a town furnishes inside the frame budget.

**T4.10 The frame budget** [#29](https://github.com/pipspcrepair-ops/GalHack/issues/29) (L, high effort, 3 slices, one per route: walk, bike, flight; after T2.7 and T4.8; owner rule: 16.7 ms on walk, bike and flight routes, on the minimum spec)
- **Why:** T0.5 took today's failing bike and flight frame checks as the baseline, and no task makes them pass (playtest-list.md@74c914fb 500, 867, 869, 870, 872, 876, 877, 879, 889, 892, 894; the FRAME BUDGET PASS). Insects cost 10 ms against the owner's "decoration" rule (868). The terrain, tree and shadow pop-in (472, 485, 702) is fixed (owner, 1 Dec; shadows to be rechecked by the owner). Partly done and never retested in play: 500, 872, 876, 877 (c82b1853, 88493613, 05c4afbb); the owner's retest of those needs nothing and comes first, whenever the owner plays, so the task cuts only what is still over.
- **Builds:** measure what costs most on each route, then cut the largest first; streaming budgets that keep pop-in from coming back.
- **Also owns** BuildTest's single-block remesh: 18.0 ms alone in a quiet window against the 16.7 ms limit [#752](https://github.com/pipspcrepair-ops/GalHack/issues/752) (Director, 1 Dec; an old failure, not from T1.7b slice 4).
- **Proof:** the walk, bike and flight frame checks pass, quiet and live, on the 4-core stand-in at the lowest preset; the pop-in routes stay clean in shots. BuildTest's single-block remesh passes under 16.7 ms in a quiet window.

---

## Tier 5: facts, not names

**T5.1 Data fields instead of name checks** [#30](https://github.com/pipspcrepair-ops/GalHack/issues/30) (M, medium effort)
- **Adds fields for:**
  - hand kind and item use, instead of IDs;
  - weather harm type, instead of a label;
  - one person role (`Role` and `Job` merged);
  - tags for place families, world layers and space-site kinds (`hollow_rock` and asteroid fields included).
- **Closes:** SA C-D1 to C-D7, G3, G4.
- **Proof:** a new vehicle, food, site kind or alien weather works from data alone.

**T5.3 Required means required** [#31](https://github.com/pipspcrepair-ops/GalHack/issues/31) (S, low effort; a clean-up for the gaps; after T2.5, when the last stand-ins are gone)
- **Why:** silent-failure-audit.md rule 4, optional must be declared.
- **Builds:** `#nullable enable` with warnings as errors in slice/src; every `T?` carries a one-line reason; required collaborators become constructor parameters, not settable fields; events with no subscriber are deleted.
- **Proof:** slice/src builds clean with it on, and a scan finds no `T?` without its reason.

---

## Saving, on the loop's path
(owner, 1 Dec): a journey of hours can't be finished without saving, so the saved game moves back before Tier 6. Its multiplayer parts (offline sleepers, logging in, two sleepers saved) come with it, since they share its records.

**T3.3b Crash safety and the saved game** [#33](https://github.com/pipspcrepair-ops/GalHack/issues/33) (L, high effort, 3 slices: crash points and reload; the game, faction and sleeper records with loading a game; the remaining structure records; depends on T3.2 (the per-world records), T2.4 (the galaxy clock), T3.3a, T3.1a, T3.1b (the faction's index of claimed things by ID), T2.4 (parking and freeing) and T2.8b (its proof crashes mid-tunnel))
- **Builds:**
  - the records ARCHITECTURE.md 4b lists that nothing writes today: `game` (seed, galaxy clock, mode and settings, the sleepers), `faction` (charts, standing, the index of claimed things by ID), `sleepers/<id>` (non-physical state only: vitals, pack, progress and tech, respawn choices as pod IDs and the home flag with when it was set), offline sleepers' bodies as held records inside their holders' records, like any thing in `things/`, and `manifest`. Today the ledger's sleeper record holds only the pack contents (Spaceflight.cs:687);
  - loading a game from disk;
  - **logging in:** the body is spawned by `Move` from wherever its held record now is, so one who logged off in a seat comes back wherever the ship has gone (ARCHITECTURE.md 2);
  - force field state (powered, field HP) saved with its vessel, which nobody has checked yet;
  - each room's air (oxygen, temperature, time unpowered; T4.4 adds pressure) saved with its structure;
  - each storage container's contents saved with its structure by anchor cell (T3.3a), never as one pool;
  - a claimed record whose world won't load goes (every physical thing placed whole beside the structure by the placement query; item stacks into its storage, overflow into a bag; a sleeper's things resolve to their faction) to the structure holding the home pod, on a world that loads, most recently flagged by any sleeper of its claiming faction; with no home pod, to the structure holding that faction's newest start pod on a world that loads; with neither, it stays as its own unchanged record until one exists. Unclaimed records stay as their own unchanged records. Nothing disappears, and nothing is keyed on core mode (ARCHITECTURE.md 4c, DESIGN.md 1726);
  - after a crash mid-jump, the transit world loads like any world: rebuilt from its record (which carries its jump's target anchor and time left), its tunnel resumed as an interest point, and arrival by the normal arrival `Move`;
  - devices restored;
  - records dirty-tracked and written in pieces off the main thread.
- **Closes:** OW#8, architecture review finding 3; `Harness.SaveAndReload` goes live. With T3.2 this is the save system: playtest "Saves" (playtest-list.md, "Saves"; the saves prototype isn't in the slice) is closed by these two, not built apart.
- **Proof:**
  - crash at every step of a park, a free, two crossings at once and a jump mid-tunnel, with a sleeper and a crate out in the transit world (the tunnel resumes and all arrive by the normal arrival); every count matches on reload;
  - a claimed record on a world that won't load comes back on the structure holding its faction's most recently flagged home pod on a world that loads, with none on the one holding its newest start pod on a world that loads, and with neither stays its own unchanged record; an unclaimed one stays its own unchanged record;
  - a sleeper who logs off in a seat and logs in after the ship has jumped spawns in that seat at the destination;
  - quit and load: the clock, mode, charts and standing, and each sleeper's vitals, level, tech, pack and world all match;
  - two sleepers are both saved and both come back;
  - a room's air, pressure included, is the same after a save and reload (moved from T4.4, 26 Nov);
  - **ships nested three deep** (a shuttle in a frigate in a carrier, with loose cargo in each) come back nested with every count matching, after a save and reload and after their cabins are freed and made again.

## Tier 6: the journey, end to end

**T6.1 The journey works** [#736](https://github.com/pipspcrepair-ops/GalHack/issues/736) (M, medium effort; the core's own proof; after T2.5, T2.6, T2.8a, T2.8b, T2.9, T4.1, T4.2, T4.4, T4.5, T4.8, T4.9, T4.10 and T3.3b, the tasks the journey crosses)
- **The point** (owner, 1 Dec): the goal at the top of this list. No other task proves the whole of it; each proves its own piece.
- **Builds:** JourneyTest, a test whose point is the chain, so it plays the whole route with one sleeper. Flying and waiting may be scripted; no step may be skipped or teleported past, and nothing on the route is placed for it that the world didn't make. It climbs and descends through the seam as it stands today and is re-run when T2.8c lands. It is one-way: coming back to a world as it was left is T3.4's proof.
- **Proof:** over 5 fresh seeds, the sleeper, following DESIGN.md "The first step off the start world":
  - builds a vessel, then climbs from the start world past the 1,060 m crossing and crosses to its moon under thrusters, lands, finds warp fuel there without a map marker, and mines starsilver and the other warp drive materials;
  - builds a warp drive, fuels it, explores the system by warp, its fuel spent, and warps to the system's high-gravity world;
  - mines fold crystal on the system's high-gravity world (DESIGN.md, "The first step off the start world"), not buying it from the start system's trader;
  - builds a fold drive, refines fold fuel, folds to another star, its fuel spent by distance, and lands on a world there;
  - on every world it lands on, finds that world's own places (the ones its layer roll names), weather, flora, wildlife and NPCs where its record has them, the flora and wildlife steered by that world's own layers (a vacuum moon has no weather or wildlife), never the starter's. The tool mines, a block can be built, and a weapon fires and hurts a target: that world's wildlife where it has some, otherwise one placed directly, as the test bar allows.
  - partway along (after the warp), it saves, quits and loads, and carries on from where it was, with its vessel, pack, vitals and the worlds as they were.
  A failure names the step and the world. The test joins the full gate (T0.5).
- **Traced before it starts:** on steep starts, LoopTest's sleeper falls into a valley and starves ([#739](https://github.com/pipspcrepair-ops/GalHack/issues/739)). If the start itself is the fault, the fix goes to the start's rules (T2.9's start requirements). If the test's walk is at fault, the walk is fixed.

## After the core: climb and descent
This comes after Tiers 1 to 6 (owner, 26 Nov): nothing in the core needs it, and no reported bug waits on it. The saved game (T3.3b) was here too until 1 Dec; it now sits before Tier 6.

**T2.8c The climb and descent between surface and orbit** [#32](https://github.com/pipspcrepair-ops/GalHack/issues/32) (M, high effort; depends on T2.8a, T2.8b, T2.7, T3.3a)
- **What:** the seam (Spaceflight.Seam.cs, 621 lines) becomes a vessel `Move`, like warp and fold. That covers both crossings it carries: surface and orbit, and (from T2.2) a planet's orbit and a far moon's orbit world.
- **Its view half goes under rule 12:** the sky fade, the environment swap, the wreck fade through `GeometryInstance.Transparency`, the sky's `eye_lift` and `HoldSurfaceBehind`.
- **NPC climbs and descents** follow ARCHITECTURE.md 2c rule 1: between two running worlds an ordinary `Move`, otherwise untracked unless they carry anything of ours.
- **Climbs and descents take destination slots** from T2.8a's pool: each asks at "transition likely" and holds short of the crossing while none is free (ARCHITECTURE.md 2c rule 1).
- **Replaces:** the one pending crossing (`Pending _pending`, Spaceflight.cs:82-83) with one per vessel.
- **Proof:** two sleepers climb and descend at once on one world without either's view affecting the other's, and every count matches afterwards for both (through T3.3a's queue). With jumps and climbs in place, T0.4's gate is measured at the full peak, the four destination slots and their transit worlds included (ARCHITECTURE.md 2b).

---

## Tier 7: live bugs off the loop's path
(owner, 1 Dec: "the most important thing is actually having a completeable game loop"). None of these blocks the journey (T6.1). They wait until it works, unless the owner pulls one forward. Most visible first. T7.3 was already running on 1 Dec, and the owner let it finish ("keep going with the jobs it's on for now"). T7.1's job found the cause and is parked (proto/shadow-shimmer) until T2.7 lands its fix. New jobs start in this list's order.

**T7.1 Shadows hold still** [#360](https://github.com/pipspcrepair-ops/GalHack/issues/360) (S, medium effort; after T2.7, whose drawn-world offset is the fix; owner, 1 Dec: "Draw centred on player", over an engine change or cross-faded shadows)
- **The bug** (owner, 1 Dec): "We have a problem with shivering shadows, especially around POI's".
- **Cause** (proto/shadow-shimmer 64a2fd86, 1 Dec; not merged): it isn't a regression, and it has been there since 32bc78d5 (5 Nov). The sun's shadow-casting light turns a little every frame. Godot's directional shadow stabilisation pins the shadow map's texel grid to the drawing's origin in the light's frame. Places are drawn 7 to 14 km from that origin, so each frame's turn slides the grid 0.5 to 1.2 m there, and every shadow edge jumps. The tests use the owner's shadow settings, so this is the game, not the tests.
- **The fix is T2.7's drawn-world offset:** the world is drawn centred on the viewer, so what the viewer stands near is drawn near the origin and the grid barely slides there. This task proves it. It merges the branch's `--view=shimmer` measurement, then sets the re-centring distance from that measurement so the slide near the viewer stays under a texel.
- **Not the fix:** turning the light in steps (the owner: a band-aid; long shadows jumped about once a second), turning stabilisation off (the shadows swim). Cross-fading two suns and a custom engine build were weighed and not chosen (owner, 1 Dec).
- **Proof:** the measurement counts the shadow-edge pixels that change per frame near places. It falls to the held-sun baseline (0.02 to 0.3%) on 3 worlds, at 60 and 240 Hz, with smooth movement, across a re-centring. There are before and after clips. The still-view check passes: with the sun frozen and the view and casters still, no shadow pixel changes over 10 s.

**T7.2 One body for the sleeper** [#638](https://github.com/pipspcrepair-ops/GalHack/issues/638) (S, medium effort; no dependencies; T2.3's corpse is whatever body the sleeper has, so it doesn't wait on this)
- **The bug** (owner, 1 Dec): "if a player is killed by a husk, the players husk body is actually an NPC body". The live sleeper is drawn by `CharacterModel` (prototypes/slice/src/Player/CharacterModel.cs), with suit pieces of its own, on the people's `HumanRig`. Its corpse and the Husk it becomes (`CharacterModel.Sleeper` and `Corpse`) are a `Figure` drawn by the people's figure builder in `Dress = "suit"`.
- **Builds:** the sleeper is drawn by the people's figure builder, wearing the suit, in every view: first person, third person, the paperdoll, the corpse and the Husk. `CharacterModel`'s own suit pieces are deleted.
- **Proof:** a sleeper killed by a Husk. Side-by-side shots of the live sleeper in first and third person, its corpse, the Husk it becomes and the paperdoll match in proportions and suit.

**T7.3 No water inside places** [#657](https://github.com/pipspcrepair-ops/GalHack/issues/657) (S, medium effort; no dependencies; T2.6, which makes the bunker an ordinary place, keeps the rule) — **DONE 1 Dec** (test-build 1079b6bf: one site check, PlanetTerrainSource.Floods, for the bunker and every place with rooms below ground; the cause was a river's sheet drawn in under its banks. StartTest's drawn-water check red on seed 4244570475043065355, SurfaceTest's Dug check 8 of 1,106 dug-out places flooded before, 0 of 965 over 50 fresh worlds after. No before shot of a flooded place: it needs a new view)
- **The bug** (owner, 1 Dec; rare): "the bunker is so close to water that there is water inside the bunker".
- **Cause, to confirm first:** `Bunker.FindSite` never checks the room against a lake's or river's surface above sea level. The Director also suspects the air job and T2.9's sea.
- **The rule:** one site check for every place with rooms below ground, the bunker included. No water surface (sea, lake or river) stands above the floor within the place's footprint and margin.
- **Proof:** a before shot from a seed where it happens. Over 50 fresh seeds, the site check finds no water surface above any dug-out place's floor, and there are shots inside the bunker on seeds where water lies near.

**T7.4 The fall alert reads harm's threshold** [#731](https://github.com/pipspcrepair-ops/GalHack/issues/731) (S, low effort; no dependencies; T4.1's one Harm path keeps it)
- **The bug:** the fall alert shows from 8 m/s, but harm starts at 15.5 m/s. That is two numbers for one fact.
- **Builds:** the alert reads harm's own threshold. The second number is deleted.
- **Proof:** a fall at 15 m/s gives no alert and no harm. A fall at 16 m/s gives both.

**T7.5 Burning debris is drawn** [#745](https://github.com/pipspcrepair-ops/GalHack/issues/745) (S, low effort; no dependencies)
- **The bug** (1 Dec weather trace): a `DebrisImpact` hurts within 8 m (Game.cs:846), but nothing in the slice draws the debris or its impact, and nothing ever did.
- **Builds:** `SurfaceWeather.Raise` draws a falling, burning chunk and an impact puff, beside the lightning case, so every weather hit is shown from one place. There is no lead-up before the hit (owner, 24 Nov).
- **Proof:** on a lava world in a fire storm, every `DebrisImpact` has a drawn impact at its point, with shots or a clip.

**T7.6 The world generator's rules hold on fresh worlds** [#760](https://github.com/pipspcrepair-ops/GalHack/issues/760) (M, medium effort; no dependencies; each line traced first)
- **The bugs** (Director, 1 Dec, from T1.7b slice 4's gate; try fails them too, so none comes from slice 4): SurfaceTest's rules for the generated world break on some fresh worlds (seen in pool runs, whose fresh worlds leave no replay seed).
  - Two spawns of one family come out as the same building (of any family: two airfields alike, two abandoned spaceports alike; F10's variety push builds on this rule) [#753](https://github.com/pipspcrepair-ops/GalHack/issues/753).
  - A sewage works serves no town [#756](https://github.com/pipspcrepair-ops/GalHack/issues/756).
  - A powered house has no wall left standing to take its drop [#757](https://github.com/pipspcrepair-ops/GalHack/issues/757).
  - A city street runs along the water's edge [#758](https://github.com/pipspcrepair-ops/GalHack/issues/758).
  - Water is drawn 1.66 m over its banks with a NaN level, beside a river [#759](https://github.com/pipspcrepair-ops/GalHack/issues/759). It is traced first against T2.9 slice 2b (6d5ff71c, the sea in the body record): if 2b caused it, slice 2b's owner fixes it as a regression. A river or lake keeps its own level above the sea.
  - A weather front differs between copies of one point across the wrap [#761](https://github.com/pipspcrepair-ops/GalHack/issues/761).
  - The ground under a place's pad isn't graded to its level (an abandoned spaceport's pad and fence pad, a survivor hamlet's) [#762](https://github.com/pipspcrepair-ops/GalHack/issues/762).
  - A road is painted on the ground far under a bridge or over a tunnel [#763](https://github.com/pipspcrepair-ops/GalHack/issues/763).
  - Heavy places and city towers, blocks and works stand on sand, some in the middle of a dune sea [#764](https://github.com/pipspcrepair-ops/GalHack/issues/764).
- **Builds:** each line traced to the rule that lets it through, and fixed there, in the generator, never by loosening the check.
- **Proof:** each line is shown red first on a seed where it happens, found by a sweep and kept as its replay seed. Then SurfaceTest's lines pass on those seeds and over 20 fresh ones.

**T7.7 Changing the detail distance re-ranges every batch** [#790](https://github.com/pipspcrepair-ops/GalHack/issues/790) (S, low effort; no dependencies; found by T1.7b slice 5, Director, 2 Dec)
- **The bug:** `TerrainStreamer.ApplyReach` reads each batch's layer from its node's name. A far chunk's second and later batches of a layer, and any redrawn chunk, get Godot's `@` names. So when the detail distance changes, those batches keep their old ranges.
- **Builds:** each batch carries its layer as data, never in its node name, and `ApplyReach` reads that.
- **Proof:** with the detail distance changed in play, every batch of every layer, first, later and redrawn, shows its new range. A planted `@`-named batch fails the old reading.

**T7.8 The night under thin cloud shows what the cloud lets through** [#795](https://github.com/pipspcrepair-ops/GalHack/issues/795) (S, medium effort; no dependencies; with [#730](https://github.com/pipspcrepair-ops/GalHack/issues/730) and [#748](https://github.com/pipspcrepair-ops/GalHack/issues/748))
- **The bug** (SkyTest, from T2.9's gates, 1 Dec): straight up under a thin night cloud layer, the night is not shown by what the cloud lets through.
  - Under broken cloud it's too dark: at cover 0.07 the night shows 72.1% of a clear sky's, at 0.16 it shows 89.3% (night seed 4003069793089481572).
  - Under a very thin layer it's too bright: at cover 0.01 it shows 124.7% of a clear sky's (night seed 6468962967813850858).
  - #748 was held as possibly T2.9 slice 3's night-cloud family. Slice 3 merged (a40ed018), and the night check still fails the same on test-build 4c6c6821 (Director, 2 Dec), so it is this task's.
  - Both fail the same way on test-build. The known-failures row ("THE NIGHT UNDER THIN BROKEN CLOUD") had no task until now.
- **Builds:** the night sky under cloud is the clear night times what the cloud lets through at that point, by one rule. It is never darker than that, and never brighter than a clear sky.
- **Proof:** SkyTest's night check passes on both seeds above and on fresh night seeds, red first on both.

**T7.9 Far ground follows steep land** [#796](https://github.com/pipspcrepair-ops/GalHack/issues/796) (S, medium effort; no dependencies)
- **The bug** (SteepGroundTest, Director, 2 Dec): on the arid canyon world 204876334 (variant 1), ring 2's drawn ground is 7.5 to 7.9 m off the true ground at the 95th percentile, against the check's 4.5 m (half the ring's spacing plus half a metre). Same on test-build. It showed in a pinned comparison run; the gate's fresh worlds passed.
- **Builds:** the cause found first, either the ring's sampling on steep land or the check's bound. The fix goes there.
- **Proof:** that world and fresh canyon worlds keep every ring within its stated error, red first on that world.

**T7.10 The compass only on a world** (S, low effort; no dependencies. Owner, 25 Nov: "It really makes no sense while in orbit, should only appear when on a world, and be tuned to the currently occupied world's poles"; again on 2 Dec: "we need to get rid of the compass while in space since it has no meaning there!". It was folded into T2.5 on 25 Nov, where it waited behind three tasks; it comes out as its own job)
- **The bug:** the visor draws the compass strip everywhere (`DrawCompass`, Visor.cs:181, 338). In orbit, `Spaceflight.Local` (Spaceflight.Readout.cs:62) turns it to the ground under you on the world you orbit, even in open space and beside a moon. On a world's surface it already reads that world's own poles.
- **Builds:** the strip is drawn only while the sleeper is on a world, on any world, and never in space. `Game.InOrbit` (`Zone is OrbitZone`, Game.Orbit.cs:18) covers flight above the crossing and the warp and fold arrival zones; the warp and fold crossings themselves are traced first. `Spaceflight.Local`'s compass uses go with it (Visor.cs:342 and 366). Markers in COMPASS mode (`MarkersInWorld` false, Visor.cs:361) ride the strip, so in space they show where they stand, as in WORLD mode (Planning's proposal; the owner may say otherwise).
- **Proof:** a visor check on the start world's surface, a moon's surface and another star's world shows the compass; in orbit over each, in open space, and during a warp and a fold it is gone, red first on today's build.

**T7.11 One star sky per system, seen through the air** (M, medium effort; after T1.4, which unifies the air figure (`Air.Thickness` and `DensityOf` already exist). Owner, 2 Dec: "If we went from space to a vac moon, the sky box should be the same, right?", then "whether or not we see the galaxy sky when on a world depends on atmospheric thickness and how lit up it is by the local sun")
- **Today:**
  - The space sky is not freed when you land. While you are in a system, its orbit and the surfaces you have been to stay parked (Spaceflight.Worlds.cs:227). Only an orbit made for a jump and never entered is let go.
  - Every world's sky bakes its own copy of the same star field: `new GalaxySky` per `SkyRig` (SkyRig.cs:289), each baking on a worker in `MoveTo` (shared/Galaxy/Engine/GalaxySky.cs:119). Space already binds the start world's copy (Spaceflight.Fold.cs:66, SpaceSky.cs:409), so the duplicates are each moon's and other world's own. A fold makes one more for the star it goes to (Spaceflight.Fold.cs:251), which is right.
  - An airless world's stars are drawn by the world's own sky shader (sky.gdshader), not space's (SpaceSky.cs), from its own copy of the stars. Whether the two look alike has not been seen side by side.
  - Stars show by day by a three-step table on the kind of air: none fully, thin at 0.35, any other none (`StarsByDay`, SkySystem.cs:82, 122). At night they show fully but for cloud (`max(1 - day, stars_by_day) * (1 - overcast)`, sky.gdshader:753). The air's thickness, already in `Density` (`DensityOf`), and the sun's brightness are not read.
- **Builds:**
  - **One star sky per system,** made once and shared by space and every world of it. A world's sky binds the system's, never bakes its own. A fold's new system makes its one sky, as today.
  - **How much of the star sky shows** is one figure from the air's thickness and how brightly the local sun lights that air (owner), replacing the `StarsByDay` table and the night term. No air shows the sky as space does, day or night. Confirmed by the owner (2 Dec, "Yes, that's correct"): the thickness at the sleeper's height; by day thin air shows the brightest stars and thick air none; at night every air shows them, dimmed by its thickness.
  - First, before the change: the space sky and an airless moon's sky shot from the same spot and direction, to see whether they match today.
- **Decided** (owner, 2 Dec: "I'll let you decide. If it sucks I'll have it refined"): ash, smog and other thick air follow the same figure with no case of their own, so the thickest dims the stars to nothing and the rest only dim them.
- **Proof:**
  - In a system, the star sky is baked once: landing on the start world, a moon and another world adds no bake and no new texture.
  - From an airless moon and from space just above it, the same direction shows the same stars at the same brightness, day or night.
  - On an airless, a thin-air and a thick-air world, by day and at night, the stars shown follow the figure the owner settles on, with less showing under thicker or brighter-lit air.

**T7.12 The warp and fold effect covers everything outside the hull** (S, low effort; no dependencies. Owner, 2 Dec: "celestial bodies draw over the warp/fold special effect they should draw behind the warp special effect")
- **The bug:** the jump's tunnel (`JumpView`) is a see-through sphere 60 m round the eye, drawn at the default draw order, 0, and writing no depth (JumpView.cs:30, 73). Everything in space it should cover is drawn later, at a higher order: bodies at 2 or 4 (SpaceSky.cs:316), rings at 3 and 5 (SpaceSky.cs:245, Globe.cs:926), a body's air at 10 (SpaceSky.cs:238), a near globe's ground and clouds at -2 to 2 (Globe.cs:1034-1035). Those above 0 draw on top of it. Whether a body's order matters depends on its material being see-through: SpaceSky.cs:89 is `blend_mix` with `depth_draw_always`, so it is in that pass. Its own comment says nothing outside the hull shows in the tunnel. This is read from the code; the first step is a shot of it from the cockpit, mid-jump with a body in view.
- **Builds:** one named draw order for space, in one place, in place of the numbers scattered through SpaceSky.cs and Globe.cs: the far sky, then bodies, rings and air in their present order, then the jump's tunnel over all of them. The cabin, drawn nearer than 60 m, stays in front of the tunnel.
- **Proof:** mid-warp and mid-fold, with a planet, a moon, a ringed giant and a near globe in view, none shows through the tunnel's cover, while the cockpit stays in front of it. Red first on today's build.

## Test upkeep, off the loop's path

(owner, 2 Dec: "You have the director wasting time on non-essential bug fixes"). A gate line or a test fault is placed here with a known-failure row and is not worked, unless it blocks the journey (then it goes with the task it blocks) or the owner pulls it forward. A gate line from a game bug goes to that bug's own task, not here.

**U1 Test upkeep** [#798](https://github.com/pipspcrepair-ops/GalHack/issues/798) (moved out of T0.7 on 2 Dec; after T6.1)
- **Why:** T0.3 is done, but the 30 Nov test audit (test-audit.md, rewrites 2 to 11) still finds tests that hide bugs: print-and-leave exits (FallTest's "not tried here"), `Check(true)` and vacuous ORs, silent skips, pinned seeds (GenTest seed 7) and counts checked instead of behaviour (test-coverage-audit.md). About 40 known failures on the playtest list have no cause or owner, against T0.3 and T0.5's rule that every known failure has both.
- **Builds:** split PlaceTest and PlayerTest; one LandingTest; split VehicleGroundTest, StartTest, ClimateTest and SurfaceTest (as T0.3 split WarpTest); replayable sweeps; frame budgets out of shared runs; stale fixtures fixed. Each known failure without an owner gets a traced cause and a task, or is fixed or deleted. Physics that differs run to run on one seed (playtest-list.md@74c914fb 939, 943) is traced first; if it is a seed root, it gets its own task after T1.5 (done).
- **Timing checks mark themselves** [#751](https://github.com/pipspcrepair-ops/GalHack/issues/751) (Director, 1 Dec, at T1.7b slice 4's gate). T0.5 step 3 reruns a scene that fails on timing alone in a quiet window, but today the gate does that only for scenes with a `<Scene>.quiet` marker file. The building project's BuildTest and terrain-digging's DigTest have none, so their timing lines were judged under load. A timing check is declared as one where it is written. Whenever a scene's timing check fails in the shared run, the gate reruns that scene quietly and judges its timing lines on the quiet run; its other lines are judged as usual. The marker files go, so none can be forgotten. Proof: a scene with a timing check and no marker, failing under load, is rerun quietly and judged on that run; and a scene failing one real check and one load-bound timing check keeps the real failure and passes the timing line.
- **A check with no rule behind it goes** (owner, 1 Dec, on small ruins out in the wilds: "I think that's fine"). SurfaceTest's "small ruins stand in the regions, not scattered" (at most 1 in 8 in the wilds; SurfaceTest.Plans.cs:127) tests no rule of the owner's, so it is deleted, not fixed [#765](https://github.com/pipspcrepair-ops/GalHack/issues/765).
- **Known failures still to trace** (Director, 1 Dec, from the PlayerTest split at eca286a7). Each gets a traced cause and a task, or is fixed. #738, #739 and #740 block the journey, so they moved to T1.13, T6.1 and T2.3 on 2 Dec:
  - E on a box opens a menu with no TAKE ALL (LoopTest; OrbitTest's cargo box on test-build). [#737](https://github.com/pipspcrepair-ops/GalHack/issues/737)
  - PlacePeopleTest's shot aimed at no one, and its push check, which swings from 0.84 to over 1.2 m with a few ticks of set-up. [#741](https://github.com/pipspcrepair-ops/GalHack/issues/741)
- **Proof:** every rewritten scene meets "A test counts only if" above; no known-failure row lacks a cause and an owning task; the gate passes 5 fresh seeds with the same results.

# Built on the core: features, not fixes

These came up during the reviews. They are **new behaviour or design work, not fixes to broken code**, so they are not part of the core work above. Each waits for the core tasks it names, then is briefed as its own feature, in this order (owner, 1 Dec: "that feature order sounds good"): five bands by what each adds to the game loop, and within a band by dependency, so nothing waits on a task written below it. DONE ones sit at the end.

## Band 1: rounding out the loop
What the survive, mine, craft and build loop is thin without.

**F8 Buildable cryopods and the healing booth** [#41](https://github.com/pipspcrepair-ops/GalHack/issues/41) (after T2.3 and T3.3b)
- **Today:** neither a respawn block nor a healing block exists (owner, 25 Nov: "We never made spawn blocks, or healing bays"). Empyrion uses a cloning bay and a medic station.
- **Our respawn point is one block: the cryopod we start the game in, reused** (owner, 25 Nov), built on any structure. Respawn only; the healing booth stays its own block (DESIGN.md 581: it restores all health). DESIGN.md 120, 614 and 909 say so.
- **Two pods exist today, so they become one:**
  - the bunker's `CryoPod` (Start/Bunker.cs:737), a hand-built node of boxes, 1.04 × 2.26 × 0.98 m (Bunker.cs:760-764), with its lid, cold light and number;
  - a deco `cryo-pod` (shared/Items/data/deco.json:236), 1 × 2.5 × 1 m, a POI dressing piece.

  The block is the bunker's pod made a block of 1 × 3 × 1 cells: its 4 cm roof and base lips are trimmed to fit 1 m. The bunker's four pods, built pods and POIs' cryo rooms (dead and frosted, as in the bunker) all use it, so the bunker's hand-built pod goes (with SA Root E: the bunker is a claimed structure like any other, T2.6).
- **Builds:**
  - the cryopod block on a structure's power: a respawn point a sleeper can choose, its ID added to their record's respawn choices, and flag as home in their own record, never on the shared block (ARCHITECTURE.md 3);
  - the healing booth, restoring health;
  - the rest of DESIGN.md 680's choices: the nearest built cryopod, searched over the faction's index of pods by the anchor of the outermost world first (a cabin counts as the world around it; a transit world as its jump's target anchor; a pod in a transit world isn't offered until arrival), by distance, then the same system from the anchor tree, then by galaxy route distance, the sleeper's own start pod, a survival tent, or a fresh start, which just adds a new start pod ID;
  - a pod takes one waking sleeper at a time.
- **Proof:** die on a moon with a cryopod built on your base there, choose it, and wake in it, the lid opening as in the bunker. Two sleepers flag different pods as home, and each wakes in their own. Two sleepers dying at once near one pod wake one at a time. The bunker's pods are the same block. A healing booth restores full health.

**F36 Survival gear** [#69](https://github.com/pipspcrepair-ops/GalHack/issues/69) (after T3.3a)
- **Builds:** food spoiling, replicators T2 and T3, survival-kit items, armour and boosters you can get (decided-vs-built.md 2.3, 2.6, 3.6).
- **Proof:** food spoils by its shelf life and lasts longer cold; T2 and T3 replicator food nourishes more and keeps longer; armour lowers damage taken by its figure; a booster's effect shows and wears off.

**F29 Carry limits** [#64](https://github.com/pipspcrepair-ops/GalHack/issues/64) (after T3.3a, which gives the pack a fixed room)
- **Builds:** the owner-approved volume and mass limits per container (playtest-list.md@74c914fb 139).
- **Proof:** a full pack refuses more, and its weight slows the sleeper by the rule.

**F33 The device round** [#66](https://github.com/pipspcrepair-ops/GalHack/issues/66) (after T3.3a and T4.1)
- **Builds:** capacitors (leak, volatile), teleporters, grav lifts, comms array, harvester, drills T1 to T3, refrigeration, auto-miner, sensors and turret kinds (one-metre-grid.md 10; decided-vs-built.md 2.10, 2.17); the blueprint gun replacing the blueprint factory (`factory`, blocks.json:92; DESIGN.md).
- **Proof:** on a built vessel and a base: a capacitor stores power, leaks it over time and blows when shot; a teleporter moves a sleeper between two pads; a grav lift carries one up a shaft; each drill tier mines its ore; the refrigerator slows spoiling; the auto-miner fills its container; a sensor triggers a door; each turret kind tracks and fires; the blueprint gun builds a saved blueprint.

**F35 Devices you haven't unlocked stay dark** [#68](https://github.com/pipspcrepair-ops/GalHack/issues/68) (after T2.3)
- **Builds:** an unlocked device works only for whoever unlocked it, even on a claimed wreck (one-metre-grid.md 10).
- **Proof:** a sleeper without the unlock can't use a device another has unlocked.

**F41 Build tool breadth** [#74](https://github.com/pipspcrepair-ops/GalHack/issues/74) (after T4.2)
- **Builds:** the full shape set (100+ against 8 today), three mirror axes, container drag and multi-select (decided-vs-built.md 3.3, 3.4, 3.11).
- **Proof:** each shape is placed and mirrored on all three axes.

**F37 Handheld weapons and tools** [#70](https://github.com/pipspcrepair-ops/GalHack/issues/70) (after T4.1)
- **Builds:** the breadth of handheld weapons, the multi-tool, chainsaw, detector, paint sprayer and Hijack Tool (decided-vs-built.md 2.7, 2.8; tech-tree-pacing.md 4).
- **Proof:** each weapon is made and hits by its own figures; the multi-tool switches its modes; the chainsaw fells a tree; the detector finds a buried deposit; the sprayer paints a block; the Hijack Tool takes a device.

**F45 Ammo counts** [#79](https://github.com/pipspcrepair-ops/GalHack/issues/79) (owner, 1 Dec; after T2.5's arms slice, which rewrites the arms host)
- **Today:** only a personal weapon in hand shows its count, in the hand line under the crosshair (loaded/magazine and reserve; prototypes/slice/src/Ui/Visor.cs:550-556).
- **Builds:** every weapon shows its ammo count, personal and vehicle alike: on its toolbar slot, at the slot's top, and in the HUD while it is equipped or selected from a command chair. One count source per weapon, read by both.
- **Proof:** a personal gun and a vessel turret each show the count on the slot and when equipped; firing and reloading change both at once.

**F38 Discovery and scanning** [#71](https://github.com/pipspcrepair-ops/GalHack/issues/71) (after T4.6, the one marker source)
- **Builds:** the discovery card, the scanning ladder (orbital scan, survey probe, signal leads; the system scan is F25's deep space scanner) and first-visit and loot XP (decided-vs-built.md 2.4, 2.5, 2.20). Any codex is checked against the no-written-text rule first.
- **Proof:** a first meeting shows the card; each scan finds what its rung says.

**F27 Group combat** [#62](https://github.com/pipspcrepair-ops/GalHack/issues/62) (owner: "essential"; after T4.1 and T4.6, whose events are what a group hears)
- **Already in:** proto/combat (320142a2, 13 Nov) and readable hit reactions (6a185d89).
- **Builds:** what is left of playtest-list.md@74c914fb 322, 323 and 324 (DESIGN.md 17): groups go hostile together, people seek cover, flank, pin and fall back, snipers on top floors, lookouts at windows, raiders lying in ambush in ruins.
- **Proof:** over fresh seeds, a raider group shouts and aims visibly before anyone fires, calls nearby allies who come, engages as one, one pins while others flank, and the group falls back when its leader drops; raiders lying in ambush in a ruin give their tell (a sound, a shadow, a glimpse) before the first shot.

**F28 World hazards** [#63](https://github.com/pipspcrepair-ops/GalHack/issues/63) (after T1.4, T4.1 and T4.4)
- **Builds:** a reader for the hazard layer (bad_air, heat and cold first, the top of layer-coverage.md 5), as one rule through the air figure, `Exposure` and Harm; unstable_wrecks collapse through the damage system (T4.2), not this rule.
- **Proof:** worlds rolled with each hazard show and apply it; none applies where the layer doesn't hold it.

**F55 Radiation is heard** [#787](https://github.com/pipspcrepair-ops/GalHack/issues/787) (owner, 1 Dec: "Radiation should be signalled to the player through geiger counter sounds, that intensify with background radiation"; M, medium effort: one radiation figure for every reader, then the sound; with F28, whose hazard layer adds radiation where it lies)
- **Today:**
  - The suit adds up the radiation at a point (Suit.cs:150-151): the world's background from `RadiationByArchetype` in the slice's climate data, plus the ground's own (`planet.RadiationAt`: craters and their rings), plus storm fallout. Space has its own figure (Spaceflight.cs:779).
  - The world's background has two homes. T1.4's finding: `Conditions.RadiationOf` and slice.json's `radiationByArchetype`, the second overwriting the first.
  - Wildlife's `World.Radiation` (WildlifePatch.cs:125) reads the archetype alone. So towns' temper (Town.cs:1325) and schools (Schools.cs:56) never see a blast.
  - A "geiger" sound hook exists in the place generator (Sites.cs:562), but nothing plays it.
- **Builds:**
  - **One background figure per world,** in its record, rolled from `Conditions.RadiationOf`. slice.json's `radiationByArchetype` is deleted, along with the suit's and WildlifePatch's reads of it.
  - **One radiation figure at a point:** that background, plus the ground's, plus fallout, plus F28's layer, plus space's background in orbit. The suit, wildlife, towns and schools all read it.
  - **A Geiger counter's clicks** for the sleeper, using the existing "geiger" sound kind. They follow the radiation where the sleeper stands, rising from a stray click in a faint background to a roar in a hot zone.
  - Sound only, no HUD text (owner: no UI summaries). DESIGN's Sound section gains a line for it.
- **Proof:**
  - Walking from clean ground into a hot blast, the click rate rises with the figure.
  - In space it ticks at space's background.
  - Two worlds with different backgrounds click at different rates.
  - A planted second home for the background fails the one-figure check.

**F17 Base Mode settles on what holds it** [#51](https://github.com/pipspcrepair-ops/GalHack/issues/51) (owner, 29 Nov; after T2.7, since a base keeps its cabin and its parent)
- **The rule** (DESIGN.md 12, "Settling"): switched to Base Mode, a structure settles in its parent's frame (T2.7's child test: the world, or the structure it stands in or on). Down is T2.7's gravity lookup read from its parent outward, never from the structure itself, so a ship inside an unpowered carrier takes the next gravity out. It turns about the pilot's command chair so that chair stands upright and keeps its heading (with nobody seated, about its core, by the core's own axes, DESIGN.md 1196: every structure has one). The upright pose starts where it stands, lifted along up only as far as it must to clear what it overlaps, then is swept straight down to the first contact with whatever supports it, terrain or a structure, so it stands clear on stilts over a slope (owner, 29 Nov: "stilts is fine") and settles in a cave or hangar on the floor, never the roof. Terrain is never cut and nothing is left inside anything. Settling is one visible motion to that rest pose, turning and coming down under gravity, as a switch in mid-air falls today. If no upright pose fits (a long hull under a low ceiling), the switch is refused and the console says why, as lift-off is. Landing gear plays no part. With no gravity at its position (space), it holds still where it is, as today. Switching to the mode it is already in does nothing (`SwitchMode`, Vessel.Mode.cs:107).
- **Today:** a structure in Base Mode falls, comes to rest on its landing legs at whatever tilt they leave it, and is anchored there (`TickMode` and `Anchor`, prototypes/slice/src/Vessels/Vessel.Mode.cs:145-149, 186-199).
- **Proof:** over fresh seeds, a ship landed tilted on a slope and switched to Base Mode ends with its chair upright and heading kept, touching the ground at its highest point beneath and with no block inside terrain; a ship on a carrier's deck settles upright on the deck by the carrier's gravity, and by the world's when the carrier's core is off; switched with nobody seated, it settles by its core; switched in a hangar, it settles on the floor; switched where no upright pose fits, it is refused with the reason shown; switched in space, it doesn't turn.

**F19 Losing the pilot's chair powers the core off** [#53](https://github.com/pipspcrepair-ops/GalHack/issues/53) (owner, 30 Nov; after T2.7, whose cabin chain says who is aboard which piece, and T4.1, whose Harm destroys the chair)
- **The rule:** when the command chair holding a structure's pilot is destroyed or severed from it (shot off, blown out, cut away with its piece), and no one else is left seated in a command chair of that structure, its core turns its power off (`PowerOn = false`, as the console's switch does), so the ship goes dead: it falls under gravity, drifts in space, its rooms hold and drift by the climate rules. Another seated pilot keeps it powered, with the pilot role passing to them as today (`VesselRoles`, prototypes/slice/src/Vessels/VesselRoles.cs:43). Power is switched back on by hand at the core's console, like any switched-off core.
- **Today:** losing the chair moves its pilot into any other chair left on the structure, however far away, and only if none is left stands them up (`Vessel.cs:670-683`, `SeatLost`, Survivor.cs:341); the power stays on. That jump to another chair goes: the pilot stays where the chair was, standing, or falls with a severed piece.
- **Proof:** over fresh seeds, a ship flown by its only pilot has the chair shot out, and separately severed: the core reads off, the ship falls on a planet and drifts in space, and the pilot stands where the chair was or rides the severed piece. With a second pilot seated, the same loss leaves it powered and the role with them.

**F16 Turning by weight spread** [#50](https://github.com/pipspcrepair-ops/GalHack/issues/50) (owner, 29 Nov; after T2.7, whose cabin chain holds what is docked, and T3.3a, whose containers hold their own contents)
- **The rule:** a ship turns at its gyro torque against its moment of inertia, not its mass, so a long spine turns slower than a compact ship of the same mass. The floor stays, so the heaviest capital ship still turns at a usable rate, and thrust still acts through the centre of mass, so neither thruster placement nor where cargo sits adds torque.
- **Inertia from every mass where it sits:** each block, each container with its own contents (T3.3a), and everything docked in its cabin chain at its offset.
- **Today:** turn rate is gyro torque / mass (HandlingModel.cs:149), though the physics body already has its mass properties (StructureBridge.cs:79), and cargo mass is spread evenly over the containers (StructureBridge.cs:77-78).
- **Proof:** two ships of equal mass and gyros, one long and one compact: the long one turns slower about its long axis's normal, and both show it in the console's turn rate.

## Band 2: trading and people
Early, by the owner's "we need to build trading first" (30 Nov).

**F20 Trading** [#54](https://github.com/pipspcrepair-ops/GalHack/issues/54) (owner, 30 Nov: "we need to build trading first"; after T3.3a, whose containers the screen trades from, and T2.3, whose claims say whose goods they are)
- **Builds:** the one trade screen (DESIGN.md 17, "Traders"): a group's leader or a trader on one side, the sleeper's pack and any docked or landed vessel's storage on the other; fragments as items; the galactic exchange's values; a trader's purse and stock that top up by the galaxy clock. A trade with nothing on one side is a gift or a demand, through the same screen.
- **Slice 1, fragments, needs nothing above and can land on its own** (owner, 30 Nov: "We'll need to add precursor fragments as an inventory item and added to loot tables too"). Today no fragment item exists. It adds:
  - one item, `precursor-fragment` (shared/Items/data/items.json): small, stacking, rare, with a value in the galactic exchange;
  - no recipe, constructor, deconstructor or salvage path that makes it (DESIGN.md 17, "The trade token": nobody alive can make or replicate it), checked by a test over every recipe and yield;
  - loot: entries in the cache pool (prototypes/poi-generator/data/loot.txt) tagged so ruins, vaults, wrecks and Precursor sites roll it and a hospital or farm rarely does; derelicts' cargo; and the purses that leaders and traders carry, dropped with their bodies (`BodyDrops`, prototypes/slice/src/Game/Game.Items.cs:364), sized by the group's rolled wealth.
  Proof for the slice: over fresh seeds, fragments turn up in vaults and wrecks more than in homes, a dead leader drops their purse, and nothing in any recipe or yield produces one.
- **Proof:** over fresh seeds, a sleeper trades with a town's leader and a station trader from the pack and from a landed ship's storage; totals before and after match to the fragment; a purse runs dry and tops up.

**F2 Places that fit their world** [#35](https://github.com/pipspcrepair-ops/GalHack/issues/35) (after T2.6, T1.4, T4.4)
- **Towns fit their world's air** (DESIGN.md 362): sealed habitats on vacuum and unbreathable-air worlds, with suits worn outside. On an airless test world only 67 of 150 town spots stood in closed rooms. NPC air comes back as part of this (owner, 24 Nov), not before.
- **Caves by world type:** `CaveStrength` (`PlanetTerrainSource.cs:766`) limits caves by region, not by archetype, and DESIGN.md doesn't say which archetypes have cave networks. Which do is the owner's call.
- **Vacuum fauna** (owner, 25 Nov: later): airless caves and undergrounds get their own life, through the roster T2.6 reads.
- **NPC air:** people wear rebreathers or suits where the air isn't breathable, and a worn one never runs out (owner, 29 Nov); the endless supply is the gear's, through the one breather (T2.3), so a person caught without one in a breach suffocates by the same rule (owner, 29 Nov); people don't suit up when a room breaches. Creatures are wired to the same breather here: a breathing animal in a breached room or on an airless world suffocates by the same rule (DESIGN.md, "People never run out"). Proof addition: a breached town room kills its unsuited people and animals and spares the suited. proto/npcair (a0a0da94, shelved) is a starting point, not a merge.
- **Proof:** a quiet town on a fresh vacuum world runs 15 minutes with no air deaths.

**F10 POI variety push** [#43](https://github.com/pipspcrepair-ops/GalHack/issues/43) (owner, 26 Nov; after T2.6, with F2)
- A large round of new place kinds and more variety within each, once places stand up on every world (T2.6) and fit their world's air (F2).
- **Starting lists:** the 15 heaviest missing references in layer-coverage.md section 5 (an observatory, school campus, ration depot, ministry hall and the rest, plus wall cities, hilltop keeps and toll gates), the everyday commerce kinds (playtest-list.md, "NEW PLACE KINDS"), "PLACE VARIETY AND OLD PARTS" and NPC gathering points (playtest-list.md), and the faction places by body plan (ship-forms.md, stations).
- **Colossal dead machines as landmarks** (owner, 26 Nov): giant machines half-buried in fields, walkers stalled on highways, huge towers and spheres over farms, and rare landmark towers in high-tech cities.
- Each new kind is built by rule from parts that exist (families, kits, room recipes), not by hand, and switches its world-layer values back on (layer-coverage.md: about 300 values are off because what they name isn't built).
- **Proof:** a contact sheet of the new kinds from fresh seeds on three world types; no two of a kind alike; LayersTest's "values not built yet" check shrinks by the values the round turns on.
- **Widened (1 Dec sweep):** the owner's 13 Nov layer values missing from world-layers.txt (trash_world, occupier, bonded, caste, slave_uprising, meteor_impact, weather_event; cemetery, mass_grave and toilet_block families; world-layers.md 10); the `kit` value picks the house kit; redoing existing place types, airport first (place-patterns.md 7, playtest "MANY POIs REDONE").

**F26 The gesture rig** [#56](https://github.com/pipspcrepair-ops/GalHack/issues/56) (placed before F22, which needs it; after T2.3 and T4.6)
- **Builds:** body-language-and-sound.md section 10's first 12 rules and +3 (the witness who runs to a guard and points), with section 7.4's rooms and portals for quiet sounds: the pressure and fear ladders, blending, hands up, guard and trader lines, startle and flee, the raider's taunt, children, grief, voice moods, quiet sounds. Rule 5's greeting wave and trader beckon use one form on every world, never a per-world dialect (owner, 30 Nov). The rig gains nod and head-shake acts for F22's Yes and No. Fixes the playtest items GESTURES DON'T READ and PEOPLE'S GESTURES.
- **One gesture set on every world** (owner, 30 Nov): deletes the per-world greeting form (`Gestures.FriendlyStyle`, shared/Bestiary/People/Gestures.cs:36, read at Places/Town.cs:1723, Surface/WildlifePatch.cs:279, `WildSim.GreetStyle`); culture keeps only size, tempo and distance.
- **One form per gesture per body plan, with accent applied at playback** (owner, 30 Nov: universal forms allow savings on procedural animation): the `Style` branches in the rig go (HumanRig.cs:33, 247, 546-547; HumanRig.Arms.cs:473, 547-564), and accent becomes two numbers applied to the one form (size and tempo). Measure the gesture solve's share of a busy town's frame first; if it is worth it, each gesture's form is baked once per body plan into a short pose track and replayed with the accent, instead of being solved every frame, with far people replaying it at a lower rate.
- **Proof:** over fresh seeds, a person climbs the fear ladder as a sleeper raises, aims and closes; a witness reacts to what it saw; a sound through a portal is heard and one through a wall is muffled.

**F21 The faction layer** [#55](https://github.com/pipspcrepair-ops/GalHack/issues/55) (owner, 30 Nov; after T2.6, whose places stand per world, T3.2, whose catch-up rolls what happened while a world was frozen, and F10's place kinds, checkpoints and toll gates among them)
- **Builds:** factions as a world layer (DESIGN.md 17, "Factions and the people on the ground"): territory on planets and in space, faction sites, one relation per faction and settlement rolled by rule, and the events relations make (tribute runs, clearances, raids, extermination), rolled into a world's past when it is made, run live while a sleeper is there, and rolled forward by the catch-up for unclaimed things only. Aftermath is placed through the ordinary dressing and place rules, never one-off scenes.
- **Proof:** over fresh seeds, worlds in faction space show aftermath on a first visit; a clearance and a tribute run play out live near a sleeper with nothing scripted; leaving and coming back after a long time finds a relation's events carried forward, and a sleeper's base untouched.

**F51 The bunker's keepers** [#750](https://github.com/pipspcrepair-ops/GalHack/issues/750) (owner, 1 Dec: flavour, later; after T2.9, whose start requirements it joins, T2.6, whose places it dresses, and F21, whose standing it sets)
- **The idea** (owner): "putting a little shrine at the top of the bunker stairs, and incense around the corners of the bunker chamber, and the locals on the starter world are a friendly disposition to the sleeper facton. It's a little flavor thing, that tells us why the chamber is so clean, and why the cryo pods weren't damaged. Culture would reflect a religions predisposition".
- **Builds, as rules:**
  - A creed value in world-layers.md's creed family (for example `sleeper_keepers`, "tending the sleepers' vault"). Its tags dress what it reveres: a small shrine where the way in meets the open, and incense at a room's corners.
  - The start world's layer roll requires it, as it requires no crashed ships.
  - It starts its people friendly to the Sleepers faction (F21's standing).
  - The bunker stays an ordinary place (T2.6); its dressing comes from the creed.
- **Proof:** on fresh seeds, the start world rolls the creed; the shrine stands at the top of the bunker's stairs and incense at the chamber's corners; and its people start friendly to the Sleepers.

**F22 Signals and demands** [#57](https://github.com/pipspcrepair-ops/GalHack/issues/57) (owner, 30 Nov; after F20, F21 and F26, the gesture rig)
- **Builds:** the seven-signal wheel (owner, 30 Nov: Wave, Yes, No, Trade, Hands up, Threaten, and Thumbs up, which thanks after a trade or gift and is otherwise answered by temper; `PlayerGesture`, shared/Bestiary/People/Gestures.cs:6, loses Beckon, Point, Stop and Thanks, with their answers folded into Yes, No and Thumbs up by context, with F26's nod and head-shake acts for Yes and No, DESIGN.md 59), Trade the open palm read by context as trade, demand or pay (DESIGN.md 17, "Signals"); the prompt naming the signal; pictograms over vessels and vessel behaviour as body language; the pressure rule extended to vessels and bases; demands by the one rule (territory, standing, strength, worth, temper) on sleepers and survivors alike; the base tribute delegation with its flag, crate and patience light; the offer held until contact breaks, the trade is made or violence breaks it; pilot-only signals for a vessel; the giver choosing what and how much to hand over, answered by the demander's temper; a sleeper's surrender; demands on the surrendered counted as robbery; each settlement's own standing; the marker key.
- **Today:** the wheel exists and is read by towns and wandering bands (`MakeGesture`, prototypes/slice/src/Game/Game.Gestures.cs:72; `Town.Heard`, Places/Town.Gestures.cs:22; `Brain.Gestured`, shared/Bestiary/Sim/Brain.Folk.cs:757), but NPCs barely react (owner, 30 Nov). First step, before any change: reproduce it from where the owner stands (playtest-list.md, "NPCS BARELY REACT TO GESTURES"). Leads, unconfirmed: most answers are a 2.6 s pose with no lasting effect (`Gestures.Answer`, shared/Bestiary/People/Gestures.cs:39: a wave or thanks changes nothing, a raider only taunts); people more than 6 m off who face away ignore it; only towns and bands hear it, not people in places, crews or ships. The fix makes every answer do something by the one rule here, never a per-gesture patch.
- **Proof:** over fresh seeds, a Vharn patrol on foot and a Reaver ship in flight each demand from a sleeper carrying goods and let an empty-handed or stronger one pass; paying through the screen moves exactly the demanded value; a sleeper pressures a trader into surrender and demands from them; a base in faction territory gets its delegation, then a raid when the crate stays empty; two sleepers in chairs see one screen, and only the pilot's signal counts.
- **Widened (1 Dec sweep):** a demand or robbery takes what the giver carries, never a slice of the start kit (Game.Gestures.cs:60; structure-audit.md B-B5).

## Band 3: world variety
Each world fuller and more its own.

**F11 Landscape mixing** [#44](https://github.com/pipspcrepair-ops/GalHack/issues/44) (owner, 26 Nov, widened 29 Nov from the Empyrion review; after T2.9, whose body record holds the sea it reads)
- **The idea:** the shape of the land and the look of the world are separate choices, so any landform can stand on any world type: canyons and mesas on an ice world, rolling temperate hills on a fungal one. A type reads by its look (DESIGN.md 4, "What Empyrion's worlds teach").
- **Today the type reaches into the shape in five places,** not one:
  - the terrain's random salts include the archetype and variant (TerrainModel.cs:210, LandformLayer.cs:80, Landforms.cs:194), so one seed gives different land on another type;
  - base relief (continent size, mountain and summit heights, ridges, hills, billow) lives per type in `ArchetypeDef` (Archetypes.cs:23-37), and its landform settings (terrace, dune, canyon, plateau, volcano, crater, rille, spire, shelf; :40-64) repeat `LandformRelief` (Landforms.cs:11-60): two homes for one shape;
  - terrain modifiers act twice: they edit the def (Archetypes.cs:93-106) and force landforms into the mix (Landforms.cs:224-227);
  - each archetype has its own landform odds (`Odds(...)` in Archetypes.cs);
  - biomes are a code switch on archetype and variant (BiomeRules.cs:30, 44-145; `RiverbankBiome` per variant), so a canyon on an ice world gets the wrong ground or none.
- **Builds:**
  - terrain salted by the seed alone; base relief rolled from a shared pool of relief families, with the archetype's odds a lean, not a limit;
  - one home for each shape setting (`LandformRelief`); the archetype's own style kept as an optional per-landform multiplier, so a world can have plain canyons or canyons in its own style; modifiers act only through landform weights;
  - biomes as data per archetype: criteria (climate, height, slope, latitude, landform) checked in order with a catch-all last, so any landform finds a biome on any type; the riverbank biome joins the table;
  - stamps that combine by add, subtract, highest or lowest, list the world sizes they may appear on, scale their tries by size and land share, carry overlap rules, and may belong to a biome (DESIGN.md 4);
  - humidity and temperature maps picked per world from a shared set;
  - the sea from T2.9's body record: dry forms of the water landforms (deltas, wetlands, fjords, rivers) for worlds with no liquid (dry beds, salt flats, frozen deltas), and lava, acid and methane seas and lakes as the same sea in another liquid; lakes held above sea level in closed basins;
  - scree at cliff feet and curvature-led ground cover (bare ridges, planted hollows);
  - wildlife still follows the landform (LandformFauna), so mixed land brings its matching creatures.
- **Proof:** a sheet of the same seed's land on six world types, with the same shape under six looks; every landform appears on at least three types across 50 fresh rolls; every cell of every roll gets a biome; no water landform holds liquid on a world without it; a lava-sea world's sea is read by hover, heat and the orbit globe through the one record.
- **Widened (1 Dec sweep):** the `crater_basin` stamp, visible from orbit (world-layers.md 10); polar caps for the north-south horizon repeat, never by bending the ground (playtest-list.md@74c914fb 158, 172).

**F54 Shores, banks and ground cover** [#786](https://github.com/pipspcrepair-ops/GalHack/issues/786) (owner, 1 Dec: "with flora, we also need more bushes and shrubs, and more dense grass. In addition to proper texturing of the ground and typing of plants along riparian biomes, where rives and lakes meet ground, as well as beaches of varying qualities for shorelines of oceans", then "Not to mention bluffs along where land meets ocean, too"; after F11, whose biome table, riverbank biome and sea record it reads, and T4.10, whose budget the cover fits; with [#611](https://github.com/pipspcrepair-ops/GalHack/issues/611); [#424](https://github.com/pipspcrepair-ops/GalHack/issues/424)'s swamps, run-off and ponds stay with F11)
- **Today:**
  - DESIGN.md asks for "riparian biomes along their banks: reeds, wetlands, denser life and easy water" (Rivers).
  - Biomes are a code switch, with one `RiverbankBiome` per variant (BiomeRules.cs). F11 makes them data, the riverbank biome included.
  - Coasts are one kind each: `Biome.Beach`, `Biome.Cliff`, `Landform.CoastalCliffs` and the coast cell flag (BiomeRules.cs around 121 and 166-232), plus salt-flat and obsidian coasts.
  - Grass, bushes and scrub are thin. Instanced cover exists (`flora_cover`), but its density has never been measured (#611).
- **Builds:**
  - **Ground cover:** more bushes and shrubs, and denser grass, by biome, within T4.10's budget on the minimum spec.
  - **Banks:** where rivers and lakes meet the ground, F11's riverbank biome gets its own ground texture, and its own plants from the world's flora.
  - **Coasts:** beaches of varying quality along ocean shores, for example sand, shingle, pebble or rock shelf. Bluffs where land meets the ocean. Each has its own ground texture. Which coast stands where is read from the land there by one rule the task proposes for the owner.
  - **Plant kinds** come from the flora module. New kinds are F24's.
- **Proof:**
  - Over 20 fresh worlds with seas, sheets of their coasts show beaches of several qualities and bluffs.
  - Every river and lake bank shows its ground and plants.
  - Clips of a walk through grass and scrub show the denser cover, within T4.10's frame budget on the minimum-spec stand-in.

**F24 Flora variety push** [#59](https://github.com/pipspcrepair-ops/GalHack/issues/59) (owner, 1 Dec; after T4.1, through which plants strike and are cut, T4.8, which makes every drawn thing solid, and F11's biome table)
- **Builds:** many more flora kinds per world from the one flora module; predatory and dangerous flora (snap, grab, sting, burn, spores, swallowing pits), each with its tell and its strike through Harm, avoided by animals, harvestable; mega flora (trees, fungi, stalks, growths hundreds of metres tall, alone or as forests, under the 1,060 m cap), solid, destructible and falling in pieces (DESIGN.md, "More flora, some of it dangerous, some of it huge").
- **Proof:** three fresh worlds of one type share no more than a set share of their flora; a predatory plant gives its tell, then strikes a sleeper who stays and misses one who steps away; a mega tree reads from orbit, blocks a ship, and falls in pieces when cut.

**F12 Fauna variety push** [#45](https://github.com/pipspcrepair-ops/GalHack/issues/45) (owner, 26 Nov; after T2.6 and T4.1)
- A large round of new creatures and more variety within each world's roster, once the roster is read per world (T2.6) and creatures take damage through one path (T4.1).
- **Wider base pool** (owner, 30 Nov: "the pool is actually quite small"): the bestiary has 20 surface forms and 4 place crawlers (shared/Bestiary/data/wildlife.json); places' lurkers and prowlers are mostly two of them (`stalker`, `strider`). Widen forms, parts and behaviours for all wildlife, and add the three kinds made for places (DESIGN.md 17, "Kinds made for places"): upright hunters (on the humanoid rig with animal parts, so walking, climbing and door opening come from the people's animation), person-sized clinging ambushers (the existing Crawler rig, sized up and given the place ambusher's job), and tentacled horrors (radial, headless, built on the Chain rig's tentacles), each with wide variety of its own.
- **Starting lists:** flocks and space creatures (decided-vs-built 2.22 and 3.13: schools and flyers are in, flocks and space life are not), vacuum fauna (F2), the aggressive enemies varied across body plans (playtest-list.md: "Same bugs everywhere"), and each landform's own creatures (DESIGN.md 312) as F11 mixes the land.
- **Proof:** three fresh worlds of one type share no more than a set share of their rosters (the owner sets the figure); every landform region has a creature fitted to it.
- **Domestic animals and mounts** [#535](https://github.com/pipspcrepair-ops/GalHack/issues/535) (DESIGN.md, "Domestic animals and mounts", owner, 13 Nov): stock, working beasts and pets exist but are rarely met; they are found wherever the rule puts them (farms and low-tech settlements, pets in homes, pack beasts with travellers and traders are left to F6, whose traffic they travel with), counted on fresh worlds, and people get on and off mounts.
- **Widened (1 Dec sweep):** dinosaurs, arachnids and mega-animals (DESIGN.md 17; world-layers.md 10); the fauna-id layer values read (layer-coverage.md).

**F23 Creatures only where they could get** [#58](https://github.com/pipspcrepair-ops/GalHack/issues/58) (owner, 30 Nov; no core task waits on it; with F12's new kinds to fill the rooms it frees)
- **Today:** a room's creature is checked only for turning room and headroom, and shrunk to fit (`PoiFauna.Fits`, shared/Bestiary/Sim/PoiFauna.cs:719; `DeepFauna.Fitted`, Core/DeepFauna.cs:261); place links carry no kind (`PlaceFauna`, Places/PlaceFauna.cs:143, from `Link`, poi-generator Gen/Assembler.cs:37). Long raptor-like hunters end up in cramped rooms and on ladder-only storeys (playtest-list.md, "PLACE CREATURES WHERE THEY COULDN'T GET").
- **Builds:** the reach rule (DESIGN.md 17, "Creatures are only where they could get"): each kind's way of moving (walks, climbs, clings, flies) as one species field; each link's kind (stair, ramp, ladder, hatch, shaft, drop) recorded where the generator makes it; the existing reach flood (`PlaceFauna.Reach`, Places/PlaceFauna.cs) extended per way of moving from the ways in, as the place stands, never a second path, and moved onto T4.9's grid when that lands; placement picks only among kinds that reach the room. Shrinking stays for size variety only. Reproduce first, from where the owner stood.
- **Proof:** over fresh seeds, before and after shots of a ladder-only storey and a cramped room; no walker on any storey its stairs don't reach; a collapsed stair cuts off the floors above for walkers on the next fill.

**F15 Hollow blooms** [#49](https://github.com/pipspcrepair-ops/GalHack/issues/49) (owner, 29 Nov; after F11's biome table, T2.6 and T5.1)
- **The design** (DESIGN.md 4, "Hollow blooms"): a Hollow bloom is a small biome on planets with a hard edge. Every creature and place that spawns inside it is Hollowed, and the Hollow is a coat of paint over everything in the patch: near-black with fluoro pink glow, the day-1 infested world's look (prototypes/wildlife/src/Game/WorldStyle.cs:40-50, Forest.cs:236-255 and 300-303, shaders/grass.gdshader's tip glow). A rare Hollow world is the same biome at its widest.
- **Today:** the Hollow is a whole-world flag (`World.Bloom = layers.HollowWorld`, WildlifePatch.cs:125-130), Hollowed creatures use a pale-green look (wildlife.json:435-449 `corruption`), and the POI generator builds its own Hollow blocks. The world layers already name a `hollow_region` stamp (world-layers.txt:539) that nothing reads.
- **Builds:**
  - the bloom biome, placed through the one `hollow_region` stamp in F11's biome table by every `hollow`-tagged world-layer value (today only `feature.hollow_basin` carries it; `feature.hollow_patch`, `fall.hollow_front`, `presence.hollow_shore` and `flora.hollow_overrun` get it too), sized by the value, with overrun the widest; zone gating stays (world-layers.md 72);
  - "in a bloom" is read once, when a thing spawns, at its anchor cell: a place straddling the edge is in or out as a whole, and a Hollowed creature that wanders out stays Hollowed; the bloom kinds (`bloom_scar`, `bloom_garden`) are placed only by `hollow`-tagged values, inside the bloom they place (today a lab leak and a dimensional tear place them too, world-layers.txt 269, 314), while `hollow_shrine`, a cult's shrine to the Hollow, stays wherever cults and creeds put it (304, 401, 414, 426, 541) and is Hollowed only if it stands in a bloom; every place in a bloom is Hollowed, and the "ring of Hollow animals" round an infested place (DESIGN.md 4, POI creatures) is the bloom itself;
  - one Hollow paint, applied by position to ground, flora, rock, creatures and places' surfaces, with a local pink fog and sky tint inside the patch; creature spawns and places read "in a bloom" from the biome, never from a world flag;
  - the orbit globe shows the patches.
- **Deletes:** the whole-world `HollowWorld`/`Bloom` flag as a separate path (a Hollow world is bloom coverage); the Hollow blocks: `BlockType.Growth`, `Material.Bloom` and `Flesh`, `Role.Growth` (poi-generator Gen/Blocks.cs), the growth, tendril, pod and GrowthSpot placement (Gen/States.cs:189-330, 514-532), their shapes and `Surface.Flesh` (Gen/Mesher.cs) and `FleshShader` (View/MeshBuild.cs:177-241); the pale-green corruption colours.
- **Proof:** over fresh seeds, blooms appear as hard-edged patches on several world types; every creature and place inside one is Hollowed and none outside is; no Hollow block type exists; a contact sheet from the ground and from orbit shows the pink and black look.

**F46 Time since the fall** [#80](https://github.com/pipspcrepair-ops/GalHack/issues/80) (owner, 1 Dec: "I'm not sure if we can feasibly do a mid-fall world. The question becomes how long ago the fall was"; after T0.8, so world-layers.txt can be rebuilt from the doc safely)
- **Today:** a few worlds roll `phase.falling` with `age.now` and `moment.still_going` (world-layers.txt), set by `WorldForce.MidCollapse`; a fall forced from the picker is taken as given, so a fall meant to be long past can be rolled as happening now (layer-coverage.md, "Mid-collapse"). Power stays on only on falling worlds (`States.PowerOff`, States.cs:33-46); POIs have four fixed ages (`RuinAge.Of`, Ruin.cs:27). `Falling` is also read by LayersTest, MatrixTest, StartScreen, WorldChoice, PoiTest, Decay.cs:80 (power) and planet-surface's WorldDress.cs:113-114 (wear), and `RuinAge.Falling` itself; each goes or reads the age instead.
- **Builds:** no mid-collapse (DESIGN.md, "Worlds that fell only lately"; world-layers.md): `phase.falling` and `moment.still_going` go, `age now` becomes `age fresh` (weeks to a few years, a few in every hundred, falls tagged `now` only); `WorldForce.MidCollapse` and its picker toggle go, and the picker forces an age instead. One time since the fall that wear, overgrowth, power and lights, place states, occupants and dressing all read, replacing the four fixed ages. Fresh aftermath (bodies, burnt-out blocks, abandoned luggage and vehicles, barricades) placed by the ordinary dressing rules.
- **Layers:** regenerate world-layers.txt from the doc (T0.8) in this merge; take `off` from `age fresh` and `theme eye_bloom`, and move `second_wind`'s `like:age.fresh*2` back out of `later`.
- **Proof:** over fresh seeds, a fresh world and a long-fallen one of the same type side by side, before and after shots: the fresh one shows near-intact buildings, barricades, bodies and some lights, the old one overgrowth and darkness; over 1,000 rolls of settled worlds, 2 to 6% are fresh.

**F48 Husk takeover by degree** [#81](https://github.com/pipspcrepair-ops/GalHack/issues/81) (owner, 1 Dec; after T2.6, whose people stand per world, and F46, whose rolled world state it sits beside)
- **Builds:** one takeover degree per world, from 1% to 100%, rolled with the world and leaned higher by galactic depth (DESIGN.md, "Husk worlds"). It sets two shares: how many of the world's POIs are overrun (read by the place's occupant roll; an overrun POI looks ordinary from outside, its Husks inside, deeper in and below, DESIGN.md "Husk signs and carriers") and the survivors met who turn out to be Husks (read by people spawning), plus Husk signs and the wrongness. A state, never a takeover played out live. The fully Husked, meaty world is later, not this task.
- **Proof:** over 1,000 rolls the degree spreads from 1% to 100% and rises with depth; on fresh worlds, the share of overrun POIs and the share of carriers among the survivors met each match the world's degree within a stated tolerance; an overrun POI's outside shot matches an ordinary one of its kind; and a low-degree world's carriers pass as ordinary people until found out.

**F7 The full breadth of stars and worlds** [#40](https://github.com/pipspcrepair-ops/GalHack/issues/40) (after T2.9)
- **Stars:** subclasses (G2, M4), luminosity classes (V dwarf, III giant) and brightness varied about ×0.6 to ×1.6 within a class, on T2.9's star model. The spread of the stellar classification used for variety (owner, 25 Nov: "using the qualities of classifications to increase the breadth of star types"): every subclass within each class, giants and supergiants, white dwarfs, and rarer kinds placed by region or as a system's notable feature (solar-systems.md step 1 and its special stars, such as red giants with thawing former ice worlds).
- **Worlds:** the 40 world types, each read from its zones (solar-systems.md, "Each of the 40 world types by position"). Today `StarSystem.TypeOf` gives six types by zone; the class comment (StarSystem.cs:108-111) lists the 40 types as not yet in.
- **Widened (1 Dec sweep):** the sky layer's values (rings, many moons and the rest, double suns being F1's; layer-coverage.md) read as bodies or events in the system model.

**F1 Many suns: binaries, trinaries and black holes** [#34](https://github.com/pipspcrepair-ops/GalHack/issues/34) (after T2.7, T2.9). Was T2.10.
- **Today:** the galaxy knows a star's companions (`Star.Companions` and `Star.Companion`, shared/Galaxy/Core/Galaxy.cs:20; the map shows "double" or "triple"). A system's model has one `Star` (planet-surface/src/Sky/StarSystem.cs:203), so every sky, sun direction, light and shadow comes from one star. There is no light model for a black hole.
- **Design:** DESIGN.md 181 and 196 ("double shadows and sunsets, shifting temperatures"); solar-systems.md 112 and 148 (close pairs circled by planets, wide pairs with planets round one star, combined brightness sets the zones) and 144 and 660 (black holes and neutron stars).
- **Builds:**
  - Every star is a body in the system model, orbiting the pair's centre of mass, drawn from the one source of truth (celestial bodies are real). Keys don't change: every star and barycentre is already an anchor in T3.1a's tree.
  - One light per star you can see, from its direction, with its colour and its brightness by distance. It drops out below the horizon or behind an eclipsing body. A wide companion is a bright point with negligible light.
  - The shadow budget is shared by brightness. The brightest sun gets most of the atlas, a second close sun casts a softer shadow of its own (double shadows), and a third lights without shadow unless the budget allows. Each preset sets how many suns cast shadows. At the lowest preset a second sun casts its shadow only if it fits the frame budget, measured in T0.4 (owner, 25 Nov).
  - **Black holes:** the accretion disc is the light source (a large, soft, warm light from the disc, mostly ambient, weak shadows), plus the lensing look.
  - **Neutron stars and pulsars:** dim point lights. A pulsar's sweep is a radiation event on its beat, not a light.
  - Heat and climate come from the same suns: zones from the combined brightness for a close pair, and temperature shifting as each sun rises, sets or is eclipsed.
- **Proof:** on a circumbinary world, two suns cross the sky on their own paths with two shadows. The same scene has one shadow at the lowest preset if T0.4 says so. A black-hole system is lit by its disc.

**F9 Regrowth, decay and resource meteorites** [#42](https://github.com/pipspcrepair-ops/GalHack/issues/42) (after T3.2)
- Designed (DESIGN.md 706, 725) but not built: no meteorite code exists, and nothing regrows but force fields.
- Built on T3.2's one catch-up path, so a world you come back to has regrown and decayed by the time away, touching only unclaimed records.
- **Widened (1 Dec sweep):** places never restock, except a maintenance sweep of a long-unvisited world (space-pois.md decision 4).

**F14 Space weather** [#48](https://github.com/pipspcrepair-ops/GalHack/issues/48) (after T1.4, T2.4 and T4.1)
- **Design:** ion storms (static on scanners, draining shields, a light show from orbit) and magnetar storms (shields and scanners out for a few seconds), DESIGN.md 213 and 202.
- **Builds:** space weather as facts of the world (star activity, fields), never of its layer (ARCHITECTURE.md 8), so an orbit's weather holds what those facts give. Large-scale storms are a pure function of seed and galaxy clock, like fronts on a surface; only their hazards near an interest point are simulated, as Harm sources (T4.1), never telegraphed.

**F3 Fire** [#36](https://github.com/pipspcrepair-ops/GalHack/issues/36) (planned, not started).
Fire (planned, not started) uses up a volume's oxygen through T4.4's air volumes. It is briefed only once these are in: T1.4 (wind and rain on every world), T2.7 (fire effects in the view only), T4.1 (burn damage through Harm), T4.2 (blocks and plants as burnable material), T4.4 (rain, wet and shelter put fire out), and T4.6 (crackle, smoke, AI hearing). Fire hits are never telegraphed.

**F18 Cloth flags, and every symbol a texture** [#52](https://github.com/pipspcrepair-ops/GalHack/issues/52) (owner, 30 Nov; after T1.4, which gives every world its wind, and T1.7, whose stand-off rule the cloth follows)
- **The bug:** many emblems don't line up with their flag (owner's screenshot, 30 Nov). Every emblem is a separate 3D piece placed at hand-tuned offsets beside the cloth (`Symbol`, shared/Deco/Core/Models/Dressing.cs:163, used for flags and banners in Dressing.Festival.cs:113, 128, 155-156, 318, 333, 345), so whenever the cloth is torn shorter, sags on its span or is turned, the two drift apart.
- **The rule:** a flag, pennant or banner is one cloth mesh with its emblem and colour bands painted into its texture by UV, so the emblem can't leave the cloth. The cloth moves in the world's wind (T1.4's one wind, by strength and direction at its position) through its vertex shader, pinned along the edge it hangs from; with no wind it hangs still. Signs, marks and every other symbol are painted into their surface's texture the same way (owner, 30 Nov: "this should be a texture, too"): one way to draw a symbol on a surface, cloth or rigid. A symbol that is an object in its own right, such as an emblem topping a pole, stays a 3D model, placed as an object and never laid against a surface (owner, 30 Nov).
- **Deletes:** every symbol piece laid on a surface (most of the 45 `Symbol` calls in Dressing.cs, Dressing.Festival.cs and Dressing.Story.cs), so `Symbol` is left only for symbols that stand as objects; the cloth `Panel` hull (Dressing.cs:98-111) becomes the one cloth mesh.
- **Where signs go** ([#447](https://github.com/pipspcrepair-ops/GalHack/issues/447)) moved to F53 (owner, 1 Dec). F18 is how a symbol is drawn on its surface; F53 is where each sign stands.
- **Proof:** a contact sheet of every flag, pennant and banner kind, whole, tattered, fallen and on a sagging span, and of every sign kind, from fresh seeds: every symbol on a surface sits inside its cloth or face, no symbol model is laid against a surface, and a pole's emblem stands on its pole; the cloth streams the way the world's wind blows and hangs still in calm; nothing z-fights (T1.7's check).

**F30 Fields in space and the high-orbit limit** [#65](https://github.com/pipspcrepair-ops/GalHack/issues/65) (after T3.1a and T2.2)
- **Builds:** rings, belts, trojan fields and the accretion disc as fields flown through and mined (solar-systems.md 5, and 8 item 12); the push back out at a sun, giant or black hole with its visor warning (8 item 15; DESIGN.md 5).
- **Proof:** a ship flies into a ring and mines a rock; flying at a sun past high orbit pushes it back with the warning.

**F50 Cloud shadows on everything** [#749](https://github.com/pipspcrepair-ops/GalHack/issues/749) (owner, 1 Dec: "Clouds should be able to cast shadows, too", then "Yes, on everything"; after T2.7, whose drawn-world offset world-space effects read through, and T1.4, which gives every world its weather)
- **Today:** only the terrain shader draws drifting cloud shadows (weather/shaders/terrain.gdshader). Buildings, places, vessels, plants, creatures and the sleeper get none.
- **Builds:** one cloud-shadow term from the same cloud field the sky draws, read by every sun-lit material, never a copy per shader. The job first checks what Godot already offers.
- **Proof:** under drifting cloud, one shadow edge crosses the ground, a building, a vessel and the sleeper together, lined up with its cloud overhead, on 2 worlds, in clips.

**F52 Better falling weather** [#777](https://github.com/pipspcrepair-ops/GalHack/issues/777) (owner, 1 Dec: "improved weather particles, for ash, rain, snow, hail, you name it"; after T2.7, whose drawn-world offset particles read through, T4.1, whose one Harm path hail hurts through, T4.4, whose one shelter lookup keeps them out of rooms ([#273](https://github.com/pipspcrepair-ops/GalHack/issues/273) stays there), and T4.10, whose budget they fit)
- **Takes in** [#596](https://github.com/pipspcrepair-ops/GalHack/issues/596) (falling rain) and the falling half of [#607](https://github.com/pipspcrepair-ops/GalHack/issues/607) (snowflakes in calm and in wind). Settling snow stays with #607. The eruption, its column and where ash comes from stay with [#606](https://github.com/pipspcrepair-ops/GalHack/issues/606); how ash falls is drawn here.
- **Today:**
  - `WeatherRig` (planet-surface/src/WeatherView/WeatherRig.cs) draws five emitters round the camera: rain, snow, grit, dust puffs and embers.
  - It reads the one `Sim.Current` and the wind at the camera (`Forces.AirAt`).
  - Ash is the snow emitter tinted grey by a share of the embers.
  - The weather prototype's `WeatherFx` (weather/src/Fx/WeatherFx.cs) is a second rig with its own emitters.
  - There is no hail in the weather model or in DESIGN.md.
- **Builds:**
  - **One rig and one conditions source,** with the wind from the shared lookup. If nothing still uses `WeatherFx`, it is deleted.
  - **Its own look and fall for each kind:**
    - rain: fine, faint and layered, slanted by the world's wind, as #596 asks;
    - snow: soft flakes in calm, fine driven snow in wind;
    - ash: its own grey flakes, not tinted snow;
    - hail: hard pellets that bounce;
    - dust and embers, also redone ("you name it").
  - **Hail adds no new weather state.** It is a thunderstorm's fall below a temperature threshold, one smooth step like the snow rule (`SnowBelow`, WeatherSim.cs around 524).
  - **Ash falls from the sources it has today** (a fire storm's embers, so nothing is lost), and from #606's vents once they exist.
  - **Hail hurts** (owner, 1 Dec: "Hail hurts").
    - Hail is a weather hit like lightning. T4.1 makes weather hits Harm sources on every target kind, so hail reaches each kind through that kind's own adapter, and through the armour other hits use. There is no hail-only damage code.
    - How much it hurts scales with how hard the hail falls.
    - Under T4.4's shelter, nothing is hit.
  - **No warning.** No warning or build-up before a hit (owner, 24 Nov). The other kinds are look and sound only.
- **Proof:**
  - Clips of each kind, from the ground and under a roof edge, on fresh worlds where it falls.
  - Wind slant matches the world's wind.
  - In a staged hailstorm, a sleeper, a creature and a parked vessel in the open take harm through T4.1's path. The same under a roof take none.
  - The fall stays within T4.10's budget on the minimum-spec stand-in in the heaviest storm.

**F53 The sign set in the world** [#785](https://github.com/pipspcrepair-ops/GalHack/issues/785) (owner, 1 Dec: "Warning signs can be out in the wilderness, but they should appear where they belong, too", then "we have a lot of signs, we put them where they contextually make sense! We have all these official signs and traveller signs, but they aren't used in game!"; L, medium effort, 3 slices: outdoor hazard and route signs with the warning posts; signs on rooms and places; traveller marks; after F18, which paints every symbol into its surface, and T7.6, beside whose generator checks on fresh worlds its checks sit; takes in [#447](https://github.com/pipspcrepair-ops/GalHack/issues/447) from F18)
- **Today:**
  - The approved set is in signs/ on the docs branch (draft 3; DESIGN.md "Signs" and "Marks and sigils"): 81 official signs, 39 traveller marks (27, plus 12 Husk and Hollow marks), the faction sigils, and the deck and zone markers. None of it is placed in the world.
  - Places show a generic box-built plate (#447). Signs from the set are shown only in the HUD: `Alerts.SignFor` gives the Husk, Hollow, hostile and wildlife signs (Alerts.cs:74).
  - Warning posts (`flavour_warning`) stand only in a ring round a blast whose ground is still hot (FlavourRuins.cs around 402). The ring ignores roads.
- **The rule:** every official sign and traveller mark is placed where its meaning is true, from real data, "so a warning means what it says", "wherever a warning would really go" (DESIGN.md, "Signs").
  - **One table** gives each sign or mark the context that puts it there. Each context is read from the system that owns its fact: rooms, air and pressure from the places and T4.4, hazards from the ground and F28's layer, Husks and Hollows from where they are. A context whose system isn't built yet joins the table when it is.
  - Examples DESIGN already gives:
    - radiation at a nuclear crater's edge;
    - a dish link always marked with a warning sign;
    - the survivors' "something wrong here" marks where Husks have warped a place;
    - the regional "Husks here" marks.
  - **Placement is by context, not by distance to a road.** A warning post in the wilderness stays. Where a road or track crosses into a posted hazard, a post also stands beside the way at its edge, facing whoever comes in.
  - **The level pips** come from the real hazard's strength.
  - **How a sign is made** varies by culture and tech level (the owner's list entry, #447: "varying by culture and tech level"), on DESIGN's surfaces: stencilled on walls and hulls, or plates on fences. The symbol never changes.
  - **Kept elsewhere:** faction sigils and the faction's paint-over stay with F21 and [#449](https://github.com/pipspcrepair-ops/GalHack/issues/449). The deck and zone markers stay with the places that are built with decks.
- **Test:**
  - SurfaceTest's "every place and ruin is on a road" stops asking it of warning posts (U1, with #765).
  - New checks:
    - every sign placed has its context there (no false warnings);
    - every context in the table that a fresh world holds gets its sign;
    - every road crossing into a posted hazard has its post.
- **Proof:**
  - A contact sheet of every sign and mark in place on fresh worlds, each beside what it marks.
  - Shots of a road post and a wilderness post at one hot blast.
  - The checks fail on a planted false sign and on a missing one.

## Band 4: ships and space

**F32 Shields** [#46](https://github.com/pipspcrepair-ops/GalHack/issues/46) (after T4.1; placed before F13, whose faction ships use them)
- **Today:** one ellipsoid covers the whole structure (`slice/src/Vessels/ShieldShell.cs`), and a broken shield comes back after a 15 s cooldown (`power.json` `shield`).
- **Builds:** the owner's 12 Nov rule: one bubble per generator, parts outside it unprotected, a generator fried at 0 until repaired, and bubbles that touch, on one structure or two, frying every generator involved (one-metre-grid.md 10; DESIGN.md, shields), for player and faction structures alike.
- **Proof:** a shield takes hits to 0 and its generator fries until repaired; a block outside every bubble takes damage while one inside doesn't; two touching bubbles both fry.

**F13 Faction ship and station forms** [#47](https://github.com/pipspcrepair-ops/GalHack/issues/47) (owner, 26 Nov; after T2.6's hulks per world, with F6)
- **The spec:** ship-forms.md. Each faction has its own body plans, several per size, shape first, livery last: Freeholder truss spines, Meridian hammerheads, Ledger pod rings, Reaver rams, Kessari lattices, Vharn segments, and Husk-hijacked hulls. Stations follow the same plans, scaled up. Crashes roll pose, breakup and age.
- **Today:** only the start sky's trader and scout have body plans (nine each, proto/skyship2, merged; owner: happy with them). Capital hulks, derelicts and stations come from one hull builder (`HullVessel`, proto/derelicts) whose faction shows only in livery (playtest-list.md, "FACTION STYLES IN THE SHIP AND STRUCTURE GENERATORS").
- **Samples (found 26 Nov, owner):** `ship-forms/capital-forms-sheet.jpg` is the forms sheet: five rolls each for Freeholders (raft, spine, pusher), Meridian (cross, hammerhead, twin), Exchange (wheel, seedpod, tandem), Reavers (ramsled, piggyback, welded), Kessari (tube, vanes, wheels), Vharn (wasp, centipede, beetle) and Husk-hijacked hulls of each, as liners, freighters, warships, carriers and miners of 62 to 167 m. `ship-forms/small-craft-sheet.png` is the start sky's craft (merged). Both have greyed twins (`capital-forms-grey.png`, `small-craft-grey.png`). **The code that made the capital sheet** is `prototypes/poi-generator/src/Gen/Arch/ShipForm*.cs` on branch `proto/shipforms`, pushed 26 Nov (35 commits past test-build, its tip a WIP on interiors). The work starts from it, not from the spec alone.
- **Interiors that work** (owner, 26 Nov): every ship of every size is a working vessel inside: crew and passenger quarters, operational areas, storage and drive spaces, budgeted by role and size and fitted inside the body plan. Spec and reference (Traveller deck plans, ideas only) in ship-forms.md, "Interiors that work". They carry the player's own working devices (weapons, shields spaced not to overlap, generators, thrusters and the rest), so a captured ship works as it is. Their shields follow F32, written above.
- **Gates:** ship-forms.md's four: the forms sheet (six faction forms plus a Husk, five rolls each, greyed), the crash sheet (12 sites), the silhouette check alongside the sheets, and the interiors sheet and check.

**F31 Orbit sites** [#60](https://github.com/pipspcrepair-ops/GalHack/issues/60) (after T3.1a, T2.6 and F13)
- **Builds:** orbit sites as records, the first 12 (space-pois.md 10 and 12), the records F25's scanner marks.
- **Proof:** over fresh seeds, a system's sites appear, are warped to and entered.

**F25 Deep space scanner** [#61](https://github.com/pipspcrepair-ops/GalHack/issues/61) (owner, 1 Dec; after F31, whose site records it marks, T3.1a, whose gap sites are anchors, T2.8a, which owns warp targets, and T4.6, the one marker source)
- **Builds:** a vessel device that scans the system and marks its deep-space sites as warp targets by the scanner marker rule; a visited site stays on the map; warp goes only to bodies and marked sites (DESIGN.md 5, "Flying in a system"; solar-systems.md 8, "Free flight").
- **Proof:** over fresh seeds, a ship without the scanner can warp only to bodies; with it, a scan marks the system's sites, a warp to one arrives there, and the site stays marked after the scan's markers time out.

**F39 Cyber modules and charged armour** [#72](https://github.com/pipspcrepair-ops/GalHack/issues/72) (after F31; placed by space-pois.md 9)
- **Builds:** cyber modules and charged combat armour (decided-vs-built.md 2.16; DESIGN.md), found only where space-pois.md 9 places them, never researched.
- **Proof:** each module is found where the rule places it and works when fitted.

**F42 Boarding and hijacking** [#75](https://github.com/pipspcrepair-ops/GalHack/issues/75) (after T2.7, T4.1 and F37, whose Hijack Tool it uses)
- **Builds:** boarding, hijacking and the alarm ladder (decided-vs-built.md section 4).
- **Proof:** a sleeper boards an NPC ship, raises the alarm ladder, and takes the chair.

**F49 NPC ships that work** [#76](https://github.com/pipspcrepair-ops/GalHack/issues/76) (owner, 1 Dec: not urgent, but essential once NPC ships are built properly; after F13, whose forms and interiors these are, T2.6's sky traffic per world, F19's chair and pilot rule, and F42's boarding and alarm ladder; alongside F6, whose traffic these ships are)
- **Today:** the start sky's trader or scout is decoration. It's flown by stick, burns fuel and is the old box on stilts (ship-forms.md; playtest-list.md, "A LONE TRADER OR SCOUT IN THE START WORLD'S SKY"). The owner's 16 Nov acceptance of its look is superseded: that set is redesigned too.
- **Builds:** DESIGN.md, "NPC ships work":
  - every component a ship needs to operate, and working rooms (crew quarters, galleys, engine rooms, control rooms and the rest; ship-forms.md), in its faction's style;
  - a command chair a person gets into and out of, and a cabin door to leave by;
  - a real NPC pilot who walks aboard, flies, lands and gets out at stops, with crew by role on bigger ships;
  - cargo rolled from a loot table, and some fuel in storage;
  - fuel that doesn't deplete while an NPC flies (owner: "specifically to simplify AI routines, one less thing to track too"), while everything else does; air from life support, not cargo; fuel burns as normal once a player takes the chair or the core.
- **Then the AI rules,** expanded and written into DESIGN.md before they're built: purpose, flight, landing and getting out, reactions, combat.
- **Proof:**
  - Over fresh seeds and every faction and role, a check finds every component the ship needs to operate and every room its role needs, all reachable from the door.
  - An NPC walks from a place through the door, takes the chair, flies, lands and gets out again.
  - Cargo differs by seed, and storage holds fuel.
  - After an hour of game time in NPC flight the fuel is unchanged, while a fight spends ammo and shield charge.
  - With nothing in the hold, the crew breathe from life support.
  - A sleeper opens the door by hand, and boarding raises the crew's alarm ladder.
  - A sleeper who takes the chair burns fuel.

**F6 Traffic that fits the world** [#39](https://github.com/pipspcrepair-ops/GalHack/issues/39) (after T2.6, T2.8a, T2.8b and T2.8c; with the faction ships in ship-forms.md and NPC pilots; it builds NPC jumps, climbs and descents under ARCHITECTURE.md 2c rule 1, which T2.8a to T2.8c state but have no NPC to prove on)
- How much traffic a world has, and what kind, varies a lot by world (owner, 25 Nov): some worlds are busy, some have none, and some have hostile ships.
- It comes from the world: its place on the journey to the core, the factions present, its towns and starport, and its occupancy.
- Pilots and crews are F49's, alongside this task. It builds on the lone trader's other open phases (playtest-list.md, "A LONE TRADER OR SCOUT IN THE START WORLD'S SKY": reactions, rim pirates and small traders), and each faction's own ships.

**F34 Welding** [#67](https://github.com/pipspcrepair-ops/GalHack/issues/67) (after T2.7, and T4.2, whose interface it uses)
- **Builds:** welding a coreless structure onto a ship, snap-welding a loose piece, and plating and welding onto places on the 1 m grid through T4.2's interface (one-metre-grid.md 10; playtest-list.md@74c914fb 522).
- **Proof:** a welded piece flies with the ship and comes away when cut.

**F43 Base invasions** [#77](https://github.com/pipspcrepair-ops/GalHack/issues/77) (after F21; the owner's build order puts invasions after enemy bases)
- **Builds:** invasions of bases and their sirens (decided-vs-built.md section 4), beyond F22's raid on a base that won't pay its tribute: F22 builds the one attack on a sleeper's base, and this adds invasions by the faction's own reasons and the siren. F21's raids are on settlements, rolled as world events, never on a sleeper's base.
- **Proof:** a base in faction territory is invaded by the rule, and its siren sounds.

**F56 Bodies named by their place, and the sleeper's own names** [#799](https://github.com/pipspcrepair-ops/GalHack/issues/799) (owner, 2 Dec: "they would be named by their star, followed by their number in orbit, and for a Moon they would be named by their star, the world number and their number- Sol 3, 1", "There shouldn't be a YOUR WORLD, that makes no sense, we have no world, not even the starter world", and "Players should be able to rename stars, worlds or moons or any other markers from maps"; M, medium effort, 2 slices: the names; renaming. Slice 2 after T4.6, the one marker source, whose faction records hold the new names)
- **Today:**
  - Stars have generated names (`GalaxyNames.Star`, shared/Galaxy/Core/Galaxy.cs:151).
  - Bodies are named in the order they are made, not by orbit (StarSystem.cs:629, 641, 703, 716, 750, 818, 824). The start world is always "world 1" wherever it circles. Others are "world N", "the warm giant", "a moon of world 2", "the near moon", "the sister moon". `Charts.Tidy` (Charts.cs:163) trims these for the maps, at 13 call sites.
  - The start world is called "YOUR WORLD" on the system map (MapLevels.cs:398, 461), in the flight readout (Spaceflight.Readout.cs:26) and in the warp list (Spaceflight.Warp.cs:96). `Charts.Bodies` (Charts.cs:114, 126) takes it as a label in place of the world's own name, with "Inner world" as the other label (MapLevels.cs:398). ChartTest.cs:181 and 184, MoonTest.cs:642 and FoldTest.cs:526 check for it.
  - Nothing can be renamed.
- **Slice 1, the names:**
  - A world is its star's name and its place counting out from the star: Sol 3. A moon adds its own place counting out from its world: Sol 3, 1.
  - The start world is named like any other. "YOUR WORLD", "Your world", "Inner world" and the "the …" names are deleted, along with `Charts.Bodies`' label parameter and `Charts.Tidy` and its 13 callers.
  - One name source, the system's own, read by every map, readout and list.
- **Slice 2, renaming:**
  - Clicking a star's, world's, moon's or marker's name on any map puts a cursor at its end. The sleeper deletes and types. Enter keeps the new name, and it stays from then on, through saves.
  - Planning's proposal: a new name is held in a record over the body's generated name, which stays underneath, and every reader shows it.
- **For the owner:**
  - Do gas giants count like any other world (as in Sol, where Jupiter is 5)? Do asteroid belts take a number, or stay outside the count?
  - The map's "YOU ARE HERE" mark shows where the sleeper is, not a name. Does it stay?
  - A moon of a moon (StarSystem.cs:750): Sol 3, 1, 1?
  - Is a new name the sleeper's own, or their faction's, seen by every member?
  - Does Escape, or clicking away, drop the edit? Is an empty name refused, and is there a length cap?
- **Proof:**
  - On 5 fresh systems, every world's number matches its place from the star and every moon's its place from its world. The start world is named like the rest, and no map, readout or list says "your world".
  - A world, a moon, a star and a marker renamed on the map show the new name in every view, and still after a save and load.

**F57 A living galaxy sky** (owner, 2 Dec: "We'll need to improve the galaxy sky, too. Stars should twinkle, distant pulsars would pulse, and overall higher resolution and vivid"; M, medium effort; after T7.11, whose one sky per system pays for the larger bake, and T4.10, whose frame budget it fits)
- **Today:** the star sky is baked per star into cube faces gridded 192 cells a side, up to 15 stars each, a 1024-wide star texture and 384-pixel glow faces (shared/Galaxy/Core/SkyView.cs:66-72). It holds still: nothing twinkles or pulses. The galaxy already rolls pulsars and magnetars (shared/Galaxy/Core/Galaxy.cs:8, GalaxyGen.cs:221, 261), but in the sky they are drawn as any other point.
- **Builds:**
  - **Stars twinkle,** each on its own beat from its id (owner confirmed, 2 Dec).
  - **Pulsars pulse** on a steady beat (DESIGN.md's pulsar row), each at its own rate rolled from its id (owner confirmed, 2 Dec).
  - **Higher resolution and more vivid:** sharper star points and glow, and stronger star and nebula colours, within the frame budget on the minimum spec.
- **Decided** (owner, 2 Dec: "I'll let you decide. If it sucks I'll have it refined"):
  - Stars twinkle only seen through air, as real stars do, as strongly as T7.11's air figure says. In space and from an airless world they hold still.
  - A pulsar's pulse in the sky keeps the beat of its radiation sweep (F1): one beat per pulsar, read by both.
- **Proof:** shots at the old and new resolution from the same spot; a short capture shows stars twinkling and a pulsar pulsing at its own rate; frame time on the minimum spec within budget.

**F58 Vessel weapons that aim and kick** (owner, 2 Dec: "We need an aiming cursor for vehicles and permit vehicle weapons to function. Each weapon should have a recoil value, the recoil makes a flying ship pivot around it's center point from the recoil, applied through rotational forcer. Hover wouldn't spin from recoil, it would just be pushed directly black against a flat plain directional force. A base wouldn't movie. Each type can have the camera shake, depending on the weapon", and "This is an important feature that adds complexity to ship builds, and give the player another reason to use hover mode when planet side"; then: "two different types of vehicle weapons - fixed mounts and turrets. We'd implement fixed mounts first, turrets later. Fixed mounts are triggered by the pilot. The turrets would be aimed by the AI against the closest hostile target, or by someone taking a gunner role from a command chair"; M, high effort, 3 slices: the cursor and fixed mounts that fire; recoil by core mode; turrets, later. After T4.1, whose one Harm path the shots land through. Slice 3 settles F5's "warship turrets that never fire")
- **Today:**
  - Fixed guns fire: the pilot picks a gun slot on the chair's toolbar and the trigger fires every gun of it along its block's facing (`StructureBar.Fire`, Vessels/StructureBar.cs:215; Game.Bar.cs:24). There are two, a Gatling gun and a rocket launcher (shared/Arms/data/mounted.json).
  - In a vessel the visor draws no crosshair or aim mark (`DrawCrosshair` is on foot only, Ui/Visor.cs:202).
  - Turrets don't fire or aim: they only switch on and off (slice.json:212; "turrets have no aim of their own in the slice yet", Vessel.Power.cs:80). mounted.json has no turret rows.
  - A weapon's `recoil` is a camera kick in degrees for hand guns (shared/Arms/Core/WeaponDef.cs:112); the mounted rows set it to 0. Nothing pushes a vessel when it fires. The physics takes an impulse at a point (`PhysicsWorld.AddImpulseAt`, shared/Physics/Core/PhysicsWorld.cs:203), but a flown vessel is a kinematic body (Vessel.cs:313) moved by its `VesselController` (shared/Physics/Core/VesselController.cs:73), and such a body takes only the push, never the turn: "hits never spin a flown ship".
- **Slice 1, aim and fire:**
  - **Fixed mounts only,** fired by the pilot.
  - **An aiming cursor in a vessel:** where the picked fixed mounts' shots will land, drawn on the visor.
  - Every weapon block on a vessel fires through the one shot path, and its count shows by F45's ammo count.
- **Slice 2, recoil:**
  - **A flown vessel takes a push at a point,** turn included, through its `VesselController`: the one way a recoil, a hit or a blast reaches a flown ship. Hits and blasts turn it too, by the same rule (owner, 2 Dec: "Yes!"), so the "hits never spin a flown ship" rule in `AddImpulseAt` goes.
  - **Each weapon row has a recoil force** in data, beside its camera shake, which is its own field.
  - **Flight mode:** each shot's recoil is an impulse at the gun, along its barrel, backwards. Pushed off the centre of mass (the owner's "center point"), it turns the ship about that centre as well as pushing it back. Heavy guns on one side firing the same way turn it hard; the same guns spread evenly round the centre push it straight back with little turn (owner). Planning's proposal: gyros fight the turn as they fight any other.
  - **Hover mode:** the recoil pushes it flat along the ground, away from where the gun fires, with no turn: a gun firing sideways pushes it sideways (owner, 2 Dec: "Yes!").
  - **Base mode:** nothing moves.
  - **Camera shake** for whoever is aboard, by the weapon (owner; DESIGN: "heavy guns shake the command chair"): more for heavier guns.
- **Slice 3, turrets** (later, after slices 1 and 2): a turret aims itself at the closest hostile target, or is aimed and fired by a sleeper who takes the gunner role from a command chair (F40's gunner station). The pilot doesn't aim them. Their recoil is the same push at the turret, along its barrel, pushing and turning the ship by the same rule (owner, 2 Dec: "Yes, absolutely").
- **Proof:**
  - In a vessel the cursor shows where the shots land: shots fired at a target under the cursor hit it.
  - A flyer with heavy guns on its roof firing forward pitches up and is pushed back; the same guns placed evenly round its centre of mass push it back with near no turn. Red first on today's build: no movement.
  - The same hull in hover mode is pushed flat along the ground away from its guns' fire, sideways for a gun firing sideways, with no turn; as a base it doesn't move.
  - A blast against one end of a flown ship turns it as well as pushing it.
  - Camera shake rises with the weapon's weight.

**F59 Blocks are heard and seen when they take damage** (owner, 2 Dec: "We'll also need a sound effect for block damage, like for impacts. Like, right now I can fly a ship directly into a structure, but there's no sound effect, or any visual effect other than the blocks being damaged or breaking entirely (disappearing)"; M, medium effort; after T4.1, whose one Harm path every hit comes through, and T4.10, whose budget the effects fit)
- **Today:**
  - A shot that hits a block makes a weapon's impact sound and a drawn impact (`ArmsHost`, Arms/ArmsHost.cs:883, 911; `Game.Shots.Impact`).
  - A crash, a blast and wear damage blocks through `VesselDamage` (Vessels/VesselDamage.cs:38, 149) with no sound and nothing drawn. A block that breaks just goes (`Lost`, VesselDamage.cs:179): no sound, no pieces, no dust.
  - The zone's sound kit has seven sounds (Dig, Ore, Clank, Place, Boom, Ping, Thunder; planet-surface/src/Fx/Sfx.cs:15). Digging already throws chunks and dust from one pooled `Debris` (planet-surface/src/Fx/Debris.cs).
- **Builds:**
  - **One feedback step on the damage report:** every hit a block takes, whatever its source (a crash, a shot, a blast), plays from the one place the damage lands, so no hit kind can be left silent.
  - **An impact sound** at the point struck, louder and lower for a harder hit. Planning's proposal: it sounds like what was struck (metal hull, armour, glass, stone, wood), from the block's own kind.
  - **A drawn impact:** sparks for metal, dust and chips for stone or concrete, splinters for wood, shards for glass, more for a harder hit.
  - **A block that breaks** gives a breaking sound and throws pieces in its own material and colour, from the pooled `Debris`, plus dust; the pieces fall and settle.
  - A ship scraping along a structure gives a steady scrape while it touches, not a string of separate hits.
  - Everything drawn and heard is made by code (no external assets), pooled and capped.
- **Proof:**
  - Flying a ship into a structure: each struck block sounds and shows its impact, a broken block bursts into pieces and dust, and a scrape is heard while the hulls rub. Red first on today's build: silent, nothing drawn.
  - A shot, a blast and a crash on the same block kind sound and look alike in kind, scaled by force.
  - Frame time holds within budget with a large crash on the minimum spec.

## Band 5: multiplayer and modes

**F4 Host and clients: real co-op** [#37](https://github.com/pipspcrepair-ops/GalHack/issues/37) (after T1.5, Tiers 2 and 3, T2.8c and T3.3b). Was T6.
- ARCHITECTURE.md section 9b stands on its own: `prototypes/coop` is deleted (owner, 2 Dec), and the archive tag archive/prototypes-2026-11 keeps it if needed.
- A client gets and loads everything under its sleeper's outermost world (every cabin in it, its own and others'), plus every destination that world holds as an interest point. Every networked object carries its `WorldKey`, and the per-key send filter checks it against that set, not against one world.
- The one-per-game UI statics (`Selection` and `GridView`'s drag and click state, Ui/GridView.cs:20-106) become per client.

This is the start of real co-op. It depends on Tiers 2 and 3, T2.8c and T3.3b.
- **Widened (1 Dec sweep):** torches seen by other players (`Torch` is local only; structure-audit.md 1.10); blueprint sharing (decided-vs-built.md section 4).

**F40 Crew stations** [#73](https://github.com/pipspcrepair-ops/GalHack/issues/73) (after F4)
- **Builds:** crew roles beyond pilot (decided-vs-built.md 2.12).
- **Proof:** a second player in a gunner's station aims and fires the ship's turrets while the pilot flies, and the turrets answer only to that station.

**F44 Difficulty and modes** [#78](https://github.com/pipspcrepair-ops/GalHack/issues/78) (late)
- **Builds:** relaxed survival, the creative workshop and every difficulty dial on the start screen (decided-vs-built.md 2.23).
- **Proof:** each dial changes its figure in play (hunger rate, enemy damage, loot), and relaxed survival keeps hunger and air from killing.

**F5 Placeholder decisions** [#38](https://github.com/pipspcrepair-ops/GalHack/issues/38) (owner; then S each). Was T5.2.
- **Decides:**
  - warship turrets that never fire;
  - raw parts with no use;
  - the placeholder numbers in places.json;
  - orbit fauna and Husks in derelicts, once orbit has a wildlife roster (vacuum fauna, later).
- **Closes:** SA C-H.
- **Widened (1 Dec sweep):** item names that don't match DESIGN (Mining and Plasma drill, Trail ration, Patch kit, Air cell; decided-vs-built.md 1.11); the owner decides which name wins.

**F47 Pickups and use in the HUD notifications** (owner, 16 Nov; S, low effort; no dependencies, so it isn't buried behind T4.7) — **DONE 1 Dec** (test-build b2f84698: one report point, SharedStorage.Changed from its single Change, so every add and take of the pack posts the item's icon, name and +/- count to the notices; the same item the same way sums into one line; the Sleeper tool's and salvage's own '+N' lines gone; a death drops the item lines. PackNotesTest: craft, gather, TAKE ALL, eat, fire and death, red on 3b46dbd2, green on 5 fresh seeds. Not reported: what's taken from a container or a remote toolbar slot without touching the pack; ammo shows once per reload)
- **Today:** the notifications area (`Ui/Alerts.cs`) shows only hazards and attacks; no gain or use of items is reported (playtest-list.md@74c914fb 332; DESIGN.md, "Notifications").
- **Builds:** every gain (pickup, gathering, the Sleeper tool taking a block back, salvage, loot, crafting output, trades) and every use (eating, drinking, medkits, ammo, fuel and materials spent) reported from the pack's own add and take, one report point each; T4.7's `Receive` later routes through the same point.
- **Proof:** picking up an item, gathering a block, crafting, eating and firing a gun each show one notification with the item and count; nothing gained or used goes unreported.
