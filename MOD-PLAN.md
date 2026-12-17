# Put In The Work — mod proposal

Research baseline is RimWorld 1.7.5028 rev893. See the [README](README.md) for the current playtest and its limits. The requested outcomes are proactive shortage management, individual job targeting, skill-aware assignment, post-battle recovery and useful training without a wider Work tab. The policies and release order below are proposals.

**Project requirement.** Target RimWorld 1.7 and Harmony 3 only. Validate gameplay assumptions against installed definitions, code and eventually observed behavior. Cover direct wood consumption and chemfuel production. Provide three simple presets, per-scenario modes grouped under master switches and emergency staffing limits by job. Exact thresholds, defaults and control behavior below remain provisional.

## The first playable test

A raid ends. Two colonists are bleeding. The surgeon is near the infirmary. A backup doctor is beside the more distant casualty. A wood generator has 11 fuel left and is the only source for the hospital circuit. A tree is marked for cutting. Outside are medicine, meals and stone blocks.

1. Estimate how long each patient can wait. If the surgeon cannot reach the distant patient in time, send the backup there. Account for medicine pickup. Keep the surgeon available for the other casualty. If someone needs rescue first, show that dependency and avoid assigning the same patient twice.
2. Check the circuit, battery reserve and actual demand. At the generator's nominal 22 fuel/day, 11 remaining means 12 in-game hours of fuel. It does not necessarily mean a blackout in 12 hours. With enough alternate generation, drop the medical urgency.
3. If usable logs exist, offer the generator's refuel job to an eligible worker. Refueling already brings fuel. Otherwise choose enough permitted trees to cover the deficit, recheck the logs that actually drop, then refuel. Do not prioritize every hauling or cutting job.
4. Leave exposed supplies to vanilla in this first test. Repeat the scenario in phase 3 with recovery enabled and verify spare workers can protect supplies while care continues. Once the patients stabilize and power is secure, ordinary work resumes. No priority cells changed.

The control is the same save with vanilla emergency work. Success means fewer avoidable missed deadlines or less player intervention, while preserving orders, normal needs and routine throughput. If vanilla makes the same choice, leave it alone.

## Research that drives the design

- [Adaptive Work Priorities](https://steamcommunity.com/sharedfiles/filedetails/?id=3792993740) learns from forced orders, Achtung, manual edits and optional mappings. Its cold test uses the last recorded signal for a pawn and work type. That is a poor measure of upcoming demand. It also has coverage guards and fire, siege and mass-casualty profiles. These can respond to events but still act on work categories. Keep its respect for player intent. Do not use silence as negative evidence.
- [FSF Complex Jobs](https://github.com/FrozenSnowFox/FSF_Complex_Jobs/tree/main/1.7/Ludeon/Core/Patches) uses XML to move existing work givers into new categories. Its [Nurse patch](https://github.com/FrozenSnowFox/FSF_Complex_Jobs/blob/main/1.7/Ludeon/Core/Patches/1295_FSFNurse_FSF.xml) moves feeding and its [Surgeon patch](https://github.com/FrozenSnowFox/FSF_Complex_Jobs/blob/main/1.7/Ludeon/Core/Patches/1290_FSFSurgeon_FSF.xml) moves operation bills. This exposes more switches but cannot decide which particular operation should train a backup.
- In 1.7 the humanlike think tree has emergency and ordinary work passes. Pawn_WorkSettings caches ordered work givers. JobGiver_Work.TryIssueJobPackage handles prioritized work and searches by giver priority, reachability, distance and sometimes scanner score. A WorkGiver can validate a specific thing or cell and produce a Job. Its JobDriver performs the work. The useful place to intervene is selection, before execution.
- DoctorTendEmergency already exists. HealthAIUtility.ShouldBeTendedNowByPlayerUrgent checks normal tend eligibility and fewer than 45,000 ticks to death from blood loss (18 game hours). Two patients inside that window can have very different deadlines. Coordinating several pawns and comparing time to first effective care are the opportunity.
- [Feeding incapacitated patients](https://rimworldwiki.com/wiki/Skills) awards no vanilla Medicine XP. Toils_Tend.FinalizeTend does award XP. Surgery uses recipe work skill and learning factors. Use actual learning opportunities. [Deconstruction](https://rimworldwiki.com/wiki/Deconstruct) generally refunds a definition-dependent fraction with rounding. The ordinary refund path does not use builder skill. Scarcity can change which salvage matters, while worker speed changes when it arrives. Construction can fail even on a wall.

## A small planner for each map

Use a standalone C# mod targeting the installed 1.7 runtime. Use XML for defaults and optional compatibility mappings. No dependency on either reference mod. Begin with free humanlike colonists on player home maps. Other pawn types retain their existing AI.

**Observe.** A MapComponent keeps compact records of active patients, consumers, stock, relevant designations, bills and available workers. Refresh emergencies on relevant changes with a bounded periodic check for missed events. Refresh slow forecasts less often. Use game lists and region queries. Avoid a map scan per pawn. Persist player policies with normal save data. Rebuild forecasts and assignments after load.

**Predict.** Track the threatened outcome, target, deadline range, shortfall, confidence and reason. For each deadline estimate slack as time remaining minus travel, pickup, prerequisite and work time, including a safety margin. Use the longest dependent sequence when jobs can run in parallel. Lower slack means less time to spare. Distinguish current usable stock, committed stock and uncertain future output. Do not promise the same logs to two generators. Use separate activation and recovery thresholds to avoid oscillation.

**Find feasible actions.** Work backward from the outcome. Prefer a direct fix. Expand only known short chains and expose the first possible step. Check live work type enablement, capabilities, schedules, allowed areas, danger, forbidden items, bill and care restrictions, reservations and path feasibility. Filter cheaply before path checks. Use existing designations and bills by default. If blocked, give one actionable reason, such as “No permitted trees marked” or “No reachable cold storage.” A future opt-in managed forestry area could authorize limited new cuts.

**Match workers.** Rank imminent preventable deaths first, then essential service failures, time-sensitive losses and routine work. Let prerequisites inherit urgency only when they can affect the outcome. Within each group prefer scarce feasible matches and least slack. Compare the improvement over the next available pawn. If either worker can fetch fuel but only one can treat a patient, assign that doctor first. For urgent care prefer timely effective treatment, then quality. For routine work weigh expected quality or failure cost, travel, training potential and time waiting. Prefer a passionate fast learner when the downside is small. Keep backup coverage across skills. Do not let an unreachable emergency consume the queue.

**Dispatch.** Start with a read-only trace of the vanilla decision and a proposed alternative. Prototype a narrow Harmony hook at the work-selection boundary. Preserve player orders and the emergency versus normal distinction. Never insert logistics into the emergency pass simply to beat sleep or food. For supported cases use the live giver's normal eligibility and target-specific job creation with forced mode off. Mirror outer scanner checks that a direct JobOnThing call would skip. Verify the returned target, bill, ingredients or fuel source where relevant. If the game chooses a different bill or target, decline the override. Avoid constructing speculative jobs for every candidate or discarding a vanilla job that already has side effects.

**Coordinate.** Offer a short-lived claim to one pawn per target or quantity. Actual reservations remain authoritative. On refusal, loss of eligibility, new orders, completion or timeout, release the claim and replan. Never hold a patient for a distant specialist while a nearby helper could save them. At first act only when a pawn requests work. Measure delay for busy pawns. A later emergency-only interrupt may be necessary for long routine jobs. Restrict it to tested resumable work, with cooldowns. Protect drafted pawns, queued commands, essential needs, active treatment and surgery. If a hook cannot be verified, leave vanilla in control and show the limitation.

**Rescue handoff.** Core DoctorRescue is ordinary work. Include the wait for an ordinary work request, carrying to a valid bed and the next eligible tend request in the deadline estimate. Use direct tending when already legal. Otherwise track pickup, delivery and renewed tend eligibility. Release the rescue assignment on delivery and immediately recalculate the best available doctor. Replan on a lost bed, dropped patient or intervening treatment. If the wait is unknown or unsafe, flag the need for a manual order immediately. Never report a pending rescue as care secured.

**Protect patient assignments.** For phase 2 test a narrowly scoped guard during automatic patient selection. Defer another doctor only when the preferred doctor can commit before the latest safe start and the alternative doctor has useful work elsewhere. Check the preferred doctor's current eligibility on every competing request. If availability is uncertain, a reservation fails or the safe window closes, allow the current eligible doctor through on that same request and rematch remaining patients. Never block self-care or forced work. If exclusive matching cannot be made safe, restrict this policy to recommendations.

**Prevent bypass.** A recommendation for the best surgeon means little if vanilla gives the bill to someone else first. Test both pawn polling orders. Use a narrow, temporary eligibility check for the exact managed bill or frame when a better worker can commit, with immediate fallback on expiry. A hard player-set minimum instead stays blocked and explains why. Avoid a global reservation patch.

### Power and fuel calculation

Propose an initial 24-hour reserve. Let players mark essential loads, suggesting lamps in rooms with medical beds for confirmation. Trace each marked load to its actual power network. Escalate only if losing generation threatens a required load after accounting for alternate supply and usable battery energy. Treat unknown connections as unverified. For each consumer subtract its own usable fuel from projected burn over the horizon, flooring at zero. Track the earliest individual refill separately from total colony supply. Allocate reachable uncommitted logs once, earliest threatened service first. Request cutting only for the remaining shortfall. If automatic refueling is disabled, respect that and warn. If merely below the trigger for a refill job, forecast the next eligibility check and reassess before dispatch. Do not bypass the threshold.

### One fuel budget across the colony

Discover supported consumers from live fuel components and filters. Classify continuous, use-dependent and discrete consumption separately. Exclude unrelated refuelable components. Read the loaded rates and active conditions rather than hard-coding this Core baseline.

| Consumer | Nominal rate per game day | Forecast adjustment |
|---|---:|---|
| Standing or wall torch | 2 wood | Include applicable exposure to rain |
| Campfire | 10 wood | Include applicable exposure to rain |
| Passive cooler | 10 wood | Check active state and remaining fuel |
| Wood-fired generator | 22 wood | Check actual consumption and grid need |
| Fueled stove | 160 wood while working | Estimate active time from cooking bills and recent use |
| Fueled smithy | 80 wood while working | Estimate active time from production bills and recent use |
| Chemfuel generator | 4.5 chemfuel | Include other commitments against the same stock |

For example, two torches, a campfire, a cooler, a wood generator and a stove working 10% of a day consume an estimated 62 wood that day before rain. Add a planned wood refinery batch and demand reaches 132 wood. Subtract onboard fuel per device and allocate free stock before scheduling collection. Show an uncertainty range for variable work and weather. A critical torch may deserve attention even with a healthy grid.

### Chemfuel supply chain

1. Use available chemfuel first. Estimate the shortfall by deadline, accounting for existing production and reserved output. Round up to whole batches only when planning new production.
2. Compare eligible existing biofuel refinery bills. Core converts 70 wood to 35 chemfuel with 2,000 base work, or 3.5 nutrition to 35 chemfuel with 2,500 base work. Scale work by labor speed. The organic recipe allows mixing. Raw meat is excluded by default but may be enabled. Respect recipe exclusions, actual ingredient filters, bill range, worker restrictions and repeat limits.
3. Protect food needed before the next usable harvest and wood committed to direct consumers. Compare the remaining alternatives by time to delivery and cost to other needs. Never assume all harvested plants qualify. If a bill could consume protected ingredients, verify the actual selection or decline automation. Do not silently edit or create a bill.
4. Schedule only required steps from permitted cutting, harvesting or butchering through ingredient collection, refining, delivery and refueling. Avoid duplicate hauling when an existing job carries the inputs. Recheck after each step. The Core refinery needs 170 W. Include that load and time to completion on its actual grid. If the refinery loses power before completion, seek existing fuel or an independently powered eligible refinery. Otherwise warn while intervention is still possible.

## Policies to add in order

| Area | Decision | Boundary or failure case |
|---|---|---|
| Bleeding and rescue | Compare death estimates with time to first tend, including medicine and transport. Reassess after each tend. | A closer competent pawn can beat an expert. Respect care policy and self-tend rules. Never assume a downed pawn is eligible for field tending. |
| Wood and power | Read actual fuel, consumption mode, allowed fuel and auto-refuel settings. Forecast network deficit with batteries and other suppliers. Account for intermittent consumers separately. | A one-day warning is a starting proposal. Do not spend labor on a disabled generator, disconnected lamp or unrelated circuit. Show uncertainty for weather-dependent supply. |
| Food and harvest | Compare accessible nutrition by diet with consumption and time to next edible output. Separate edible meals, ingredients and standing crops. Include cooking labor, bills, power, growth conditions and spoilage. | With rice available and no meals, check cooking capacity before harvesting. Do not double-count ingredients and future meals. Prepare for maturity without assigning unripe crops or demoting growers. |
| Recovery | Detect casualties and exposed goods continuously. Rank by avoidable loss before pickup, perishability, exposure, scarcity and destination. | A roof may stop deterioration without stopping rot. Recheck temperature, capacity, threats and forbiddance. Do not require a raid-end event. |
| Building and training | Prefer experts for quality-bearing furniture and costly or critical frames. Use cheap low-risk walls and designated deconstruction for practice. | Distinguish delivering materials from finishing the frame. Consider failure risk on rare-material walls. Only apply skill-based salvage rules if a mod actually adds them. |
| Surgery | Use the live recipe, bill constraints, surgeon success stat, medicine, applicable bed and room factors and resource value. Protect critical colonist procedures and scarce organs. | Do not promise exact success percentages for unknown outcome components. Use a configurable backup target and actual learning rate. A blocked high-stakes bill should explain the constraint. |

### Medical Training

Propose a separate per-prisoner opt-in alongside existing prisoner management. Keep recruitment and other interaction settings intact. Never infer eligibility from traits or recruitment difficulty. With training enabled, route eligible player-queued procedures to a trainee when supplies and coverage allow. If the colony has no spare lung and a lung harvest is ordered, prefer the best available surgeon. Recheck reserves and patient state before each procedure. Suspend training during emergencies, on release or recruitment, or when the player revokes it.

Creating new operations is a separate permission from choosing the surgeon. A later optional practice program could queue one valid peg-leg installation or removal at a time, rechecking anatomy, anesthesia, medicine, materials, recovery, skill goals and stop conditions after every operation. Make repetition limits and whether to continue after complications explicit. Show expected resource and colony consequences. Never create harvest bills from a stock shortage alone. Keep automatic bill creation off in the initial release.

## Player experience

Keep the vanilla Work tab. Enabled work defines who can help and ordinary priorities govern routine work. Keep observation as a developer diagnostic. Expose the following player controls. A small panel shows only active problems, assigned workers and blockers. Allow pause, dismiss until conditions change and exclude pawn or target. Example entries follow.

- “Iris is treating Lee. Bleeding may be fatal in 1.2 h. Morgan would arrive too late.”
- “Hospital generator has 12 h of fuel. Jo is cutting one marked tree. Refueling will follow once logs are available.”
- “Meals may run out in 8 h. Rice is available. Both cooking bills are suspended.”

### Automation controls

**Playtest decision.** During a busy colony session the player could not keep Work Outlook open to evaluate recommendations. The next playtest uses an always-accessible map control. Monitor observes, Predict offers actions for approval, and Auto acts without approval on supported cases. Keep the active job visible and stoppable when the mode changes. Begin with tending and direct refueling. The advanced presets below remain future options. Compare outcomes against Monitor before expanding automation.

| One-click preset | Behavior for enabled scenarios |
|---|---|
| Recommendations only (proposed default) | Show the reason and a one-time action for the specific target. Never dispatch automatically. |
| High priority only | Automate imminent preventable deaths, essential service failures and imminent food shortages. Recommend lower urgency work. |
| Full automation | Automate eligible actions at all urgency levels within existing permissions. |

Advanced settings group scenarios under master switches. For example, Resource depletion prevention contains Wood, Chemfuel and Food. Medical emergencies contains Rescue and Urgent tending. Recovery, construction and training get their own groups. Every predicted scenario has Disabled, Recommend or Automate. Show its effective behavior and whether it inherits the preset. Allow resetting an override to inherit. Changing a preset preserves custom choices and shows Custom when behavior differs. Recommendations only is a global ceiling. Switching off a group suppresses its alerts and actions without erasing children. Disabled does not suppress vanilla work or passive accounting needed by other forecasts.

Evaluate urgency per incident, including necessary prerequisites. A hospital power shortage may elevate the specific refinery batch. It cannot override an explicit Recommend or Disabled choice for a required scenario. Explain the blocked step without issuing a disabled recommendation. If another permitted route exists, use it. Recheck after urgency drops. Full automation never grants prisoner training consent or permission to create bills.

**Emergency staffing.** Offer an optional maximum per map and job across concurrent incidents, including doctors, rescuers, haulers, cutters and refinery workers. Default to no additional cap. Zero prevents automated dispatch for that role. Count distinct active workers on the emergency and pending assignments once, including manual and vanilla workers already helping. Apply the limit only to new mod assignments. Never cancel or suppress player or vanilla care to enforce a cap. Release slots on completion, refusal or reassignment. If the cap threatens a deadline, show the uncovered patient or task and offer a one-time manual response.

**Policy precedence.** A manual order supersedes mod assignments. For mod decisions apply live game restrictions, exclusions and explicit hard minimums before any approval or scoring. Training requires current consent. Accepting a recommendation approves one pawn, action and target for the displayed conditions only. Revalidate on acceptance and dispatch. Expire stale offers and release pending claims on policy change, revocation or reload. Let already-started vanilla jobs finish safely, especially operations. Revocation stops future training and cancels only unstarted mod-created training bills. Save their ownership if automatic bill creation is introduced. Never cancel player bills.

### RimHUD compatibility

**Project requirement.** Maintain compatibility with [RimHUD](https://github.com/Jaxe-Dev/RimHUD/wiki). Keep the colony report in an independent game window. Leave the pawn inspect pane, sizes, tabs, global play controls and map overlay untouched. Avoid a hard dependency on RimHUD. Any future optional widget should use its documented extension API.

The installed Workshop 1508850027 version 1.18.0.0 uses the root Assemblies folder for 1.7 and references Harmony 3.0.0.0. Inspection of its patch classes found UI and lifecycle hooks, including InspectPaneUtility, MainTabWindow_Inspect and MapInterface. No JobGiver_Work patch was evident. Static separation alone cannot verify visual compatibility.

Compare with and without RimHUD. Test integrated and floating layouts, resize the inspect pane, switch selected pawns and maps, and open and close the report. Check for overlapping controls, lost clicks, exceptions, stale reports and changes to work decisions. Record exact versions and runtime evidence before claiming compatibility.

### FSF Complex Jobs compatibility

Support [FSF Complex Jobs](https://github.com/FrozenSnowFox/FSF_Complex_Jobs) as an optional mod. Read each supported work giver’s current category after XML patches. Keep each responsibility separate even when several share one vanilla category. Check the Work tab again after edits, including when paused. A doctor with surgery disabled must remain unavailable for surgery. The observer reports category settings only. Future dispatch must also check the actual job, bill, allowed areas, reservations and pawn capabilities.

## Delivery gates

Target the installed Harmony 3.0.0.0 assembly for RimWorld 1.7 (Workshop 2009463077) as a dispatch dependency. Keep map observation independent of patch initialization. Validate hooks per supported build and policy. On incompatibility retain observation and explain why dispatch is unavailable.

**Proposed Auto acceptance criteria.** Before enabling each policy, replay matched saves with the same intervention rules and duration. Record missed preventable deadlines, manual orders, completed routine work per pawn-hour and 95th percentile simulation tick time. Require zero new preventable misses, no added interventions and a strict improvement in misses or interventions in a stressed scenario. Require at least 95% of baseline routine throughput in calm periods and at most 5% extra tick time under matched load. Repeat borderline measurements. These are proposed targets, not measured results.

Phase 2 must also pass both doctor polling orders, a failed preferred claim, delayed rescue with a busy carrier, competing fire and self-tend, partial fuel stock shared between two generators, changing battery supply and temporarily ineligible refueling. Test stale recommendations, exclusions, revoked permissions and reloads in each applicable phase.

Test all presets against routine and critical versions of the same shortage. Verify master off and restore, explicit overrides, urgency changes, two incidents sharing one doctor slot, manual work above the cap and save/load. Compare idle and busy stoves, rain exposure, a nearly empty torch alongside a full generator, meat enabled and excluded, insufficient nutrition, competing wood demand, partial batches and a refinery dependent on the generator it supplies.

1. **Feasibility and baseline.** Trace the installed 1.7 work passes, scanner checks, bill selection and reservations. Compare proposed decisions to vanilla without changing jobs or consuming game randomness. Record baseline tick cost and intervention counts. Stop and revise the hook if orders or normal fallback change.
2. **First playable release.** Implement bleeding and wood-powered hospital support together with direct wood forecasting, presets and staffing limits, with the status panel and existing designations. Test two patients, a distant expert, a busy doctor, an alternate grid supply, forbidden logs, no marked trees, duplicate claims and a changed player order. Require the right targets, zero unauthorized orders, no routine work priority changes and clean recovery. If busy pawns still miss preventable deaths, address interruption before claiming emergency automation.
3. **Food and recovery.** Add nutrition, harvest and exposure models. Enable automated chemfuel production only after shared food and wood accounting works. Until then forecast shortages and use existing chemfuel only. Test the day before harvest, a blocked stove, differently restricted diets, a freezer outage and ongoing combat. Measure lost nutrition, spoilage, unnecessary hauling and time without meals.
4. **Specialization.** Add construction, backup training and exact surgical bill routing. Test different polling orders, scarce materials, a novice, an unavailable expert and a second unrelated bill on the same patient. Verify XP in game. Add prisoner opt-in after exact bill ownership works.
5. **Compatibility and performance.** Test each release on Core alone, then with FSF and Adaptive separately and together. Resolve current work types from live defs. Observe priority changes without fighting them. Detect unsupported providers and fall back for their jobs. Check save/load, multiple maps, job cancellations, large colonies and sustained high game speed. Compare tick-time distributions, repeated job failures, claim churn, routine starvation and manual corrections against the same saves. Set a performance budget from baseline measurements.

Unit-test forecasts, stock allocation, deadline ordering and matching with deterministic snapshots. In-game tests must also cover actual job acquisition and completion. A correct recommendation alone does not pass. Record results for each tested combination separately.

## Evidence and limits

- Fuel baseline from installed Core ThingDefs_Buildings and RecipeDefs/Recipes_Production.xml. See [biofuel refinery](https://rimworldwiki.com/wiki/Biofuel_refinery), [fueled stove](https://rimworldwiki.com/wiki/Fueled_stove), [Harmony 3 documentation](https://harmony.pardeike.net/v3/) and [v3 source](https://github.com/pardeike/Harmony/tree/v3). No 1.6 compatibility layer is planned.

- Adaptive Work Priorities 1.7 reference, particularly Engine/ProposalEngine.cs, Engine/EmergencyManager.cs, Patches/Patch_StartJob_Net.cs and Model/SignalKind.cs.
- RimWorld 1.7 installation. Checked Version.txt, selected method calls and IL in Assembly-CSharp.dll, and Data/Core/Defs including ThinkTreeDefs/Humanlike.xml, WorkGiverDefs/WorkGivers.xml, ThingDefs_Buildings/Buildings_Power.xml, RecipeDefs/Recipes_Surgery_Misc.xml and RecipeDefs/SurgeryOutcomeEffectDefs.xml. No game code is bundled.
- [Modding tutorials](https://rimworldwiki.com/wiki/Modding_Tutorials) and [wood generator reference](https://rimworldwiki.com/wiki/Wood-fired_generator) supplement the installed build. Verify runtime behavior against the actual mod list before enabling automatic dispatch. Proposed thresholds, hook placement and compatibility remain provisional.
