# Put In The Work

Put In The Work is a RimWorld 1.7 playtest for bleeding care and direct refueling. The draggable panel on each home map lets you change modes without opening **Work Outlook**. Start with a separate test colony and Harmony 3 enabled.

| Mode | What happens |
| --- | --- |
| Monitor | The mod observes work and makes no new assignments. This is the default. |
| Predict | Review a proposed pawn and target. **Accept** lets the pawn take the task at the next eligible work opportunity. |
| Full Auto | The mod can assign eligible tending and direct refueling without a click. It does not create bills, designate trees, or change Work priorities. |

Use **Locate** to see the target. **Cancel** withdraws an accepted task before it starts. **Stop** interrupts the indicated mod-started job. Snooze, Cancel and Stop all set that target aside for one game hour. Vanilla can still assign the same work independently. Switching to Monitor withdraws pending requests and leaves current work running.

Dispatch selects targets when a pawn reaches ordinary tending or refueling in its normal work search. Higher-priority work can come first. Predict holds one accepted request for up to 30 in-game minutes. If a patient needs immediate care, give a direct order. Emergency tending and rescue remain under the game's control.

The playtest covers bleeding free colonists resting in beds and continuously burning, single-fuel wood or chemfuel devices with less than 24 hours remaining. The device's automatic refill trigger must allow refueling. The mod plans one refill per fuel type at a time. It does not gather or refine missing fuel.

The mode is saved per map. Pending requests and the record of which jobs the mod started are cleared on reload. Use normal game controls for jobs already running when you load a save.

## Work tab and detailed reports

With Harmony 3 enabled, the **Work** tab shows passion in the lower-left corner and skill level in the lower-right. A single flame means minor passion and a double flame means major passion. For work types with several relevant skills, the flames show the strongest passion and the number shows the rounded average level. The center still controls work priority.

- **Bleeding** sorts spawned free colonists by the game’s estimate of time until fatal blood loss. A current tending job indicates an attempt, not a guaranteed rescue. Refreshes every 120 game ticks.
- **Fuel** estimates one day of wood and chemfuel demand under current conditions. The first devices projected to run out receive the first share of counted stock in the estimate. No stock is reserved by this mod. Check the listed device, paths and refueling settings before acting. Refreshes every 600 game ticks.
- **Work roles** shows the category assigned to each supported responsibility and which free colonists have it enabled. Changes to work settings appear even while paused. The report checks basic capabilities. A specific bill, allowed area or reservation can still prevent a job.
- **Work trace** shows up to 40 recent work selections, reports their category when available and compares their targets with the last sampled priorities. A match does not guarantee job completion. Tracing requires Harmony 3.

The report does not forecast the power grid, future weather, refinery production, or how often a stove will be used. Use-only devices appear separately. Availability estimates exclude forbidden items and whole stacks with detected reservations. Unreachable stock and reservations beyond the scan limit may inflate the estimate. Data is rebuilt after loading. See [the plan](MOD-PLAN.md) for proposed automation and release criteria.

## Compatibility and playtesting

[FSF Complex Jobs](https://github.com/FrozenSnowFox/FSF_Complex_Jobs) and [RimHUD](https://github.com/Jaxe-Dev/RimHUD) are optional. Work Outlook reads the categories assigned by the loaded work definitions. With FSF enabled, compare Emergency tending, Feed patients and Human surgery. Turn Surgeon off for one capable colonist while keeping Doctor enabled, then reopen Work roles. The colonist should still show as enabled for tending and disabled for surgery. Restore your settings after the check.

## Build and test

Use the .NET 10 SDK, RimWorld 1.7 and the Harmony 3 Workshop files. The project defaults to the standard Windows Steam library. To use a different library, pass MSBuild properties RimWorldDir (the directory containing Assembly-CSharp.dll) and HarmonyDir (the directory containing 0Harmony.dll).

~~~powershell
dotnet build Source/PutInTheWork.csproj -c Release
dotnet run --project Tests/Forecast.Tests.csproj -c Release
~~~

Copy the built PutInTheWork folder containing About, Assemblies and Defs into your RimWorld Mods folder. Enable Put In The Work in the Mods menu and restart when prompted. Use a separate test profile while evaluating this prototype. Load Harmony before Core and this mod after Core. Work Outlook uses a separate main tab and does not modify the pawn inspector.

See [CONTRIBUTING.md](CONTRIBUTING.md) to report a bug or contribute. Original project files are available under the [MIT license](LICENSE).
