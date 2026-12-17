# Working rules

These are the owner's rules for how work on GalHack is run: how Planning, the Director and the coding agents behave. Design rulings are in `decisions.md`. Check both before briefing a job or asking the owner anything. One line per rule: label, rule, the owner's words where we have them, date.

## Asking the owner

- **Components come from the directory, never memory** (owner, 14 Dec, after components were forgotten in craft talk). Any answer, brief or design about what a core structure carries walks device-sizes-table.md's component directory row by row and uses craft-design-rules.md 9's spec sheet. Run `python tools/components.py` before saying a component is or isn't built.
- **Run docfind before any claim about the docs** (owner, 14 Dec: "If it's so fucking difficult for you to keep track of things, then MAKE a fucking mechanism to assist you"). `python tools/docfind.py <words>` lists every doc section and owner ruling on a topic; a hook runs it on every owner message in GalHack sessions. Nothing is called "not documented", "new" or "missing" until docfind and the sections it names have been read. `docs-map.md` lists every doc's headings; rerun `python tools/docfind.py --map` after restructuring a doc.

- **Read decisions first**: before briefing, calling something new, or asking, search all of the docs for the topic and quote what is settled. Owner: "We talk about these things extensibly and THEN YOU FUCKING FORGET" (7 Nov 2026), repeated 15 Nov.
- **Check answers before asking**: a finding becomes a question only after a search of the docs and the saved owner answers shows no answer. Owner: "These have been particularly bad questions as these have already been answered" (4 Dec 2026). Apply the old answer and say it was settled.
- **Record answers the same day**: an answer given in chat goes into the docs that day (4 Dec 2026).
- **Audit flags are not asks**: a finding or an old DESIGN.md idea is a question for the owner, never a task. Owner: "A tutorial is not on the to do list" (1 Dec 2026). Ask each new item on its own line.
- **Owner asks are queued, not rushed**: an ask goes to Planning with the owner's exact words and the concrete behaviour, and is placed in the fix-list order like any other item. This replaces 14 Nov's "just fucking do what I ask now"; owner, 7 Dec: "I think this was a fault on my part, the demanding approach is harmful to the project. Hence, why I have you queuing and ordering work."
- **Don't bury owner asks**: a small ask gets its own line and its own small job, never folded into a big job that can stall (8 Nov 2026). A repeated ask is overdue.
- **Ask how Empyrion did it**: when the design doc is silent, check Empyrion's wiki or configs first, then use our own names and numbers. Owner: "our design doc is god" (Nov 2026). Unlock levels and costs count (14 Nov 2026).
- **Don't over-generalise**: apply only the specific ask. Owner: "you've taken it too far" (Nov 2026).
- **Idle rather than wander**: when a job finishes, start the next unfinished task on the journey path, never off-path work to fill time; with none ready, idling is acceptable (owner, 7 Dec 2026: "based on how much of the quota we tear through, idling isn't so bad"; replaces 15 Nov's "never idle"). Ask only real decisions.

## Planning and the fix list

- **Fix list is the order**: never invent where an item sits. Owner: "everything should be in the fix list order" (1 Dec 2026). Anything with no place goes to Planning.
- **Order by importance**: rank by what breaks the journey, never by what was raised today. Owner: "the most important thing is actually having a completeable game loop" (1 Dec 2026).
- **Journey path, not test upkeep**: gate lines and test fixes get a row and an owner behind the core, not a job, unless they block the journey. Owner: "You have the director wasting time on non-essential bug fixes" (2 Dec 2026).
- **Remarks are reports**: something said while watching a test window is placed first, not started as a job (1 Dec 2026).
- **Root fixes outrank the playtest list**: owner: "FIX CORE ISSUES FIRST" (25 Nov 2026). Other playtest bugs follow, but never ahead of the root-fix tier in progress.
- **Root fixes, not band-aids**: owner: "Bandaid solutions are an inappropriate approach" (25 Nov 2026). A structural bug gets a structural fix as its own job.
- **Catch one-world fixes at placement** (owner, 15 Dec: "Catch it at placement from now on", after asking why something that works on one world breaks on another). Every failure seen on one world is placed with the rule it breaks for every world, and the row says what the fix must make hold on any world, not on that seed. A fix that only makes one world pass (a special case, a threshold tuned to the seed, a test hook, a test that assumes its set-up instead of finding it) is sent back at placement, before a job starts. Its proof runs on fresh seeds across world types.
- **Hunt fragile premises**: before approving a rule, check for "never" or "always" premises the design contradicts, rules keyed on a mode, two paths for one job, and boundaries defined twice. Fix the model, not with an exception (26 Nov 2026).
- **Simplest rule**: prefer one fixed order or one path. Owner: "Is it the most simple approach? Complexity attracts bugs" (26 Nov 2026).
- **Old items get scrutiny**: an item over a week old is checked against code, commits and later decisions before it counts as open. Owner: "Anything over a week old should have extra scrutiny" (1 Dec 2026).
- **Status tags**: every list entry carries a status (FIXED, PARTLY, OPEN, SUPERSEDED, UNSURE) with the task and evidence. Work is flagged from the moment it starts (1 Dec 2026).
- **Flag tasks done**: mark each root-fix task DONE with date and sha as part of the merge. Owner: "Don't forget to flag entries as done" (29 Nov 2026).
- **GitHub Issues is the tracker**: each open task has an issue; status lives there, not in the frozen lists (1 Dec 2026).
- **Off-path issues are parked in the Later milestone** (Planning's name for it: Later: off the journey path) (owner, 7 Dec 2026: "Put off-path issues in a later milestone"): every open issue not linked from a core task (root-fix-tasks.md Tiers 0-6) or from a playtest entry a core task owns. Tier 7, the climb and descent, U1 and Bands 1-5 file their new issues there; an issue joins the queue when the owner pulls it forward or its task moves into the core.
- **Playtest list is sorted**: every report goes under its category beside similar entries, with priority and dependency (10 Nov 2026). Now frozen; see the tracker.
- **Dead code can go**: anything the test build no longer uses may be deleted. Owner: "Anything no longer need by test can be deleted" (2 Dec 2026). Rehome tests of live code first, archive with a tag first.

## Briefing agents

**How anything gets made** (owner, 14 Dec: "Would it help to establish flow when making things? Like, we first ask what is it … what was/is it's purpose … and then what's the size and scale"; "We should take lessons from what we learned, too. I had agents do this for a reason."; "Like, if we ignore our lessons, than what is the point of it? just going to make more trash"). Every POI, dungeon, NPC base, ship, hovercraft or base, hand-made or generated, goes through these steps in order. A brief shows its answer to steps 1 to 6 before anyone builds; a generator follows the same order.
1. **What is it?** A POI, dungeon, NPC base, ship, hovercraft or base. This picks the rule set: craft-design-rules.md for core structures; poi-kinds-spec.md and place-patterns.md for places; sealed-places-spec.md where the air is bad.
2. **What was or is it for?** Its role: a mining, cargo, fighter or utility ship, a frigate, a carrier, a player's flying base; a dark-site lab, a precursor temple, an office tower. The role sets the spec sheet's lines (craft-design-rules.md 9) or the room programme.
3. **What did our studies teach about it?** Read the lesson for this kind in full, at its section, not a summary: floorplan-refs 01 to 18 (12-layout-digest.md has "Rules for the generator" per building type), ship-forms, 09-empyrion-ship-plans.md, reference-photos. Cite the section in the brief. A summary that drops a lesson's rules is how the lesson gets lost.
4. **Who made it, and where does it stand?** Faction or people, tech level, era, and the world (gravity, air, danger), from world-layers.md and decisions.md. This changes the form: no skyscrapers on high-gravity worlds, sealed forms where the air is bad, squat-landers building without stairs.
5. **How big?** The scale rule (poi-kinds-spec.md "One scale rule"), tiers, and the lesson's own size ranges.
6. **What must it contain?** The spec sheet walked against the component directory, or the room programme from the lesson, filled in line by line.
7. **Greyed form, to the owner;** then **detail and livery, to the owner.**
**The proof measures the build against the lesson's numbers** (room sizes and counts, floor character, circulation, entrances), not against a summary of them.
**The resource directory** (owner, 14 Dec: "we need a proper directory that points agents to resources they need when discussing it"; "Make sure you set it up some ANYTHING that needs to make a place or core structure can see our lessons and requirements and rules, so they don't get ignored"). resource-directory.md lists, per topic, the rules, the lessons by source, the reference folders and the tools, and shares the signs, sigils and looks with every topic. `python tools/maker.py <topic>` prints the matching entries with live line numbers, the flow above, poi-kinds-spec rows, lessons-check verdicts and rulings; `--check` finds any entry that no longer resolves and any doc, lessons file or reference folder the directory doesn't name (owner, 14 Dec: "There is so much shit that touches on the designs, dude"; "world layers are important to design to"); world layers and the owner's words are shared by every topic, and each packet also sweeps every doc's headings for the topic. Hooks give the packet to every agent whose GalHack brief makes something, as it starts, and name the matching entries on every owner message; a user-level CLAUDE.md tells every GalHack session to use it.


- **Brief the point as a requirement**: find what the feature is for and make that a hard requirement with a proving check. "Where it can" lets agents skip the point (9 Nov 2026).
- **Agent effort**: low effort or a cheaper model for mechanical jobs, high for core systems and creative work. Owner: "the agent should be thinking deeper" (6 and 7 Nov 2026).
- **Two agents at once**: at most two agents run at a time, so the week's quota lasts and the owner can test and report through the week (owner, 7 Dec 2026: "I'd actually cap it to two agents rather than four. The quota is a cap"; replaces 8 Nov's "no caps"). A third, spare slot is only for a job the owner specifically asks an agent to do (like the riverbank study), started at once; no session fills it on its own call, and everything else goes in the queue, however small (owner, 16 Dec 2026, to Planning, on the riverbank study: "Do it now, we basically keep a third spare slot for this sort of incidental thing"; then, on the bunker marker job: "No man, the spare slot is for incidentals, not for works. Put it in the queue"; and "The third slots are for jobs I specifically ask an agent before"). Never let two agents edit the same files.
- **Token budget**: run only the scenes a change touches, once per change, no polling loops, short reports, narrow fresh agents, one gate per batch (6 Nov 2026).
- **Stale windows**: the owner judges from whatever window is on screen. After a fix merges, tell running agents to merge test-build before the next windowed run (8 Nov 2026).
- **Look at a failure before explaining it** (owner's idea, 17 Dec 2026): on an unexplained scene failure, replay it with `tools/test.ps1 -Window`, which saves the screen as each check fails to F:\Galhack test\fails, and look at the picture before forming a theory.
- **House rules in every brief**: scratch files in your own scratch folder, absolute paths everywhere, never run a script you did not write, stop and report if a permission check refuses something (6 Nov 2026); root fixes, not band-aids: fix the cause, never patch the one case, and a fix holds on every world, proved on fresh seeds of other world types; "every world" means every world the rule applies to, proved on a few fresh seeds of different types; when the root fix is bigger than the job, stop and report it so it is placed as its own job, never patch it and never grow the job into a rewrite (owner, 15 Dec: "Yes, add it to every brief", then "Yes, add that clause").
- **Agents never touch the main checkout**: use `git -C` on your own worktree, no checkout, reset or clean elsewhere, no writes to the main checkout (13 and 23 Nov 2026).
- **Agents never remove worktrees**: removing one follows a tools junction and deletes the shared SDK. The director does it, junction first (13 and 30 Nov 2026).
- **Use all the cores**: split heavy parallel work across threads only where it makes sense, and report per-core use. Owner: "Doesn't mean we have to use every thread" (18 Nov 2026).
- **Engine work is on the table**: never rule out an idea for needing engine work. Owner: "if we do need an engine rewrite, it should be considered" (7 Nov 2026). Bring it to the owner before starting.
- **Transparency**: the project says plainly it is vibe coded, in every public text (6 Nov 2026).

## Code standards

- **Tight code**: reuse, no copy-paste, delete what a change replaces, no speculative layers. Owner: "not bloat maxing" (13 Nov 2026).
- **Review structure at merge**: read every diff against the ARCHITECTURE.md merge checklist and reject one-case code even if tests pass. Owner: "I'm really disappointed that Claude allowed us into this situation" (25 Nov 2026).
- **Rebuild every project**: after a merge, build each project whose tests will run. A stale build once faked a crash. Rebuild the try folder when it moves, and never build in a worktree while a test runs from it (7 Nov, 9 Nov, 2 Dec 2026).

## Tests and proofs

- **A new world type every run**: each repeated test, capture or proof run gets a new seed and a world type not yet covered in that batch; a route that can reach only one world type is fixed first. "It should be a new seed on a different world type each time" (6 Dec 2026).
- **Random seeds**: never pin a seed or keep a known-good list. Owner: "I have no idea why you decided the waste time testing the same seed over and over for hours" (6 Nov 2026). Replay a failing seed once to reproduce and once to confirm.
- **Random-world failures at merge**: one or two failures on random worlds that are not crashes or start-blockers do not stop a merge; list them (7 Nov 2026).
- **Reproduce before fixing**: a visual proof starts with a "before" shot of the bug as the owner saw it, on at least 3 worlds. Owner: "shit tests give shit results" (30 Nov 2026).
- **A test counts only if** it checks one player-visible thing, sets up directly, reproduces the bug first, is stable on 5 fresh seeds and has no vacuous checks. Owner: "very, very few quality tests" (30 Nov 2026).
- **Check screenshots before sending**: open every image, check its age against the fixes, say which shots are from viewers. Never approve on a passing check. Owner: "Are you blind?" (6 and 14 Nov 2026).
- **A/B time box**: a small local change gets about 30 minutes, one seed, shots from outside framed on the thing. Owner: "2 hours on pod shots?" (24 Nov 2026).
- **Simple switch, no A/B**: a simple switch is made, smoke tested, merged and announced. Owner: "I don't see the point" (22 Nov 2026).
- **Small and visual jobs: built, looked at once, shipped**: one run and one look, no long test rounds. Owner, on the bunker's rooms: "youre done with it! this doesn't need any more tests!!!", "get it done, you've wasted hours on this shit", "you don't need to test test test test something like this!"; and "the agent doing testing was making it's own bugs and confusing itself" (16 Dec 2026). A failing check's own set-up is suspected first; failing by it twice, the check is dropped and noted. Planning reads it as not covering saves, co-op, physics or world making, which keep their proofs.

## Machine limits and runs

- **Max four runs**: at most 4 Godot runs machine-wide, all through the queue scripts, never the engine directly. Owner: "Time to gate how many test sessions are running, with a max of 4" (22 Nov 2026).
- **Windows in view**: Godot windows open centred on screen, never off-screen; agents drop `--position` from windowed runs. Owner: "I like seeing what's going on" (6 Nov 2026).
- **Hung processes**: every test scene has its own time limit and quits itself. A hang is reported, never killed. Give the owner stale process ids (7 Nov 2026). Check for leftover watcher loops before saying nothing is running (1 Dec 2026).
- **Stale queue pause**: a pause file naming a dead process id blocks all runs; remove it. Never remove an owner pause (1 Dec 2026).
- **Captures go to the capture drive** (F:), not the code drive (3 Dec 2026).

## Merging and test-build

- **One branch, test-build**: every reviewed branch merges into it and it is pushed after every merge. Owner: "Yes one branch but it should be test-build" (25 Nov 2026).
- **Main follows test-build**: every merge pushed to test-build goes to main too, by a plain push, never forced (18 Dec 2026, owner: "Dude, we are so, so far beyond main that test might as well be main"; replaces 14 Nov's "main moves only to a build the owner played and called good"). Merges still pass their gate first. The owner plays main from G:\GalHack ("Play Latest Main.cmd" pulls it, builds and plays), so a merge not pushed to main doesn't reach them. Old failing checks are a list, not a lock (14 Nov 2026).
- **Moving-picture check**: pop-in, shadow flicker and frame time are checked against the last build the owner called good, with the owner's settings. Owner: "IT looks like shit taken as a whole" (14 Nov 2026).
- **Full gate on the owner's word**: merges get only the quick gate with the task's own scenes. Owner: "Merge gates should only be 10 to 15 minutes long" and "only when I tell you" (29 Nov 2026).
- **Item pictures follow the looks**: a job that changes an item's look or a block shader runs `tools\item-pictures.ps1` after its last merge and commits what it writes; PicturesTest is in every gate and fails otherwise (the Director, 17 Dec 2026).
- **Pause when the owner plays**: pause the run queue and hold merges while they judge performance (14 and 25 Nov 2026).
- **Screenshots from the test build**: send shots taken from the test build (the try folder, saved to the capture drive), never from the main checkout, which is an older build agents don't touch, nor from a worktree that will be deleted (owner, 7 Dec 2026: "Okay"; replaces 6 Nov's "from main").

## Docs and pushing

- **Docs have one home**: every doc lives once on the docs branch, never in a code branch. Owner: "one point of truth for ALL branches" (26 Nov 2026). Stage files by name, never `git add -A` there.
- **Design doc sync**: the design doc is edited in git. A cheap, low-effort agent copies changes into the shared doc, never the reverse (6 Nov 2026).
- **Review before push**: draft doc changes in a staging worktree, have a fresh agent review every edit, report to the owner, push only on their go. Owner: "have it reviewed and report back to me BEFORE updating the docs" (1 Dec 2026).
- **Tell the Director only what changes their work**: a note for later work is just pushed. Owner: "He'll see it when he gets to it" (3 Dec 2026).

## API budget

- **API cap**: spend at most $180 of the pre-paid credit, "but no more than that" (3 Dec 2026). Every script adds its cost to one shared spend file, and a run that could pass the cap is refused. Prefer batch pricing, and state the estimate before a big run.
- **API paused**: no API runs until the owner says so. "New week. No need to run any more APIs for now" (6 Dec 2026). Local tools that make no API call still run. About $99 of the $180 was spent.
