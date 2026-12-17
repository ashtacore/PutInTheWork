using System;
using System.Collections.Generic;
using System.Linq;
using PutInTheWork;

Equal<int?>(null, Forecast.BleedingDeadline(int.MaxValue), "No finite vanilla deadline");
Equal<int?>(0, Forecast.BleedingDeadline(-15), "Overdue vanilla deadline");
Equal<int?>(3000, Forecast.BleedingDeadline(3000), "Preserve an ordinary deadline");
Equal(12d, Forecast.HoursUntilEmpty(11, 22), "Half a day in the wood generator");
Equal(0d, Forecast.HoursUntilEmpty(0, 22), "Empty running consumer");
Equal(double.PositiveInfinity, Forecast.HoursUntilEmpty(0, 0), "Idle consumer has no deadline");

var sharedStock = Forecast.Allocate(
    [
        new FuelDemand(20, 11, 22, 1),
        new FuelDemand(10, 0, 2, 1),
        new FuelDemand(30, 100, 22, 1)
    ], 4);
Equal(10, sharedStock[0].Id, "Earliest deadline takes stock first");
Equal(2L, sharedStock[0].Allocated, "Empty torch gets two logs");
Equal(2L, sharedStock[1].Allocated, "Generator gets the remaining logs");
Equal(9L, sharedStock[1].Shortfall, "Generator shortfall stays with its device");
Equal(0L, sharedStock[2].Needed, "Surplus onboard stays with its device");
Equal(4L, sharedStock.Sum(d => d.Allocated), "Shared stock gets counted only once");

var matchedDeadlines = Forecast.Allocate([new(17, 1, 2, 1), new(3, 1, 2, 1)], 1);
Equal(3, matchedDeadlines[0].Id, "Stable ordering on equal deadlines");
Equal(1L, matchedDeadlines[1].Shortfall, "Uncovered tied device retains a shortfall");

var chemfuel = Forecast.Allocate([new(1, 1, 4.5, 2)], 0).Single();
Equal(2L, chemfuel.Needed, "Round up items after applying the live refill multiplier");
Equal(2L, chemfuel.Shortfall, "Zero available stock leaves the entire deficit");
Equal(0, Forecast.Allocate([], 10).Length, "No devices produce no allocations");
Equal(36d, Forecast.DailyLoss(2, false, 36), "Rain still consumes fuel while idle");
Equal(38d, Forecast.DailyLoss(2, true, 36), "Rain adds to ordinary consumption");
Equal(false, Forecast.HasTimedWorkRate("PodLauncher"), "No daily rate for discrete launches");
Equal(false, Forecast.HasTimedWorkRate("UnknownConsumer"), "No inferred daily rate for unknown uses");
Equal(true, Forecast.HasTimedWorkRate("FueledStove"), "Show the stove working rate");
Equal(true, Forecast.HasTimedWorkRate("FueledSmithy"), "Show the smithy working rate");

var vanillaGivers = new Dictionary<string, TestGiver>(StringComparer.Ordinal)
{
    ["DoctorTendEmergency"] = new("Doctor"),
    ["DoctorTendToHumanlikes"] = new("Doctor"),
    ["DoctorRescue"] = new("Doctor"),
    ["DoctorFeedHumanlikes"] = new("Doctor"),
    ["DoBillsMedicalHumanOperation"] = new("Doctor"),
    ["Refuel"] = new("Hauling"),
    ["HaulGeneral"] = new("Hauling"),
    ["PlantsCut"] = new("PlantCutting"),
    ["ConstructFinishFrames"] = new("Construction"),
    ["Deconstruct"] = new("Construction")
};
var vanillaRoles = Resolve(vanillaGivers);
Equal(10, vanillaRoles.Count, "All core roles are present and optional givers are omitted");
foreach (var (giver, definition) in vanillaGivers)
    Equal(definition.Category, vanillaRoles[giver].Category, $"Read the vanilla category for {giver}");

var splitGivers = new Dictionary<string, TestGiver>(vanillaGivers, StringComparer.Ordinal)
{
    ["DoctorRescue"] = new("FSFNurse"),
    ["FSFDoctorRescue"] = new("FSFRescue"),
    ["FSFFirefighterRescue"] = new("Firefighter"),
    ["FSFMF_RescueDownedAcrossLevel"] = new("FSFRescue"),
    ["DoctorFeedHumanlikes"] = new("FSFNurse"),
    ["DoBillsMedicalHumanOperation"] = new("FSFSurgeon"),
    ["HaulGeneral"] = new("FSFHauling"),
    ["Deconstruct"] = new("FSFDeconstruct")
};
var splitRoles = Resolve(splitGivers);
Equal(13, splitRoles.Count, "Optional rescue givers appear alongside the original");
foreach (var (giver, definition) in splitGivers)
    Equal(definition.Category, splitRoles[giver].Category, $"Read the split category for {giver}");

var enabledCategories = new HashSet<string>(StringComparer.Ordinal) { "Doctor", "FSFRescue", "Hauling" };
WorkRoleStatus ReadSetting(string giver) =>
    WorkRoles.Status(enabledCategories.Contains(splitRoles[giver].Category!), incapable: false);
Equal(WorkRoleStatus.Enabled, ReadSetting("DoctorTendEmergency"), "Doctor enables emergency tending");
Equal(WorkRoleStatus.Off, ReadSetting("DoBillsMedicalHumanOperation"), "Doctor does not enable the split surgeon category");
Equal(WorkRoleStatus.Off, ReadSetting("DoctorRescue"), "Rescue through nursing can be off");
Equal(WorkRoleStatus.Enabled, ReadSetting("FSFDoctorRescue"), "Separate rescue can be enabled independently");
Equal(WorkRoleStatus.Enabled, ReadSetting("Refuel"), "Refuel remains on in original Hauling");
Equal(WorkRoleStatus.Off, ReadSetting("HaulGeneral"), "General hauling reads its own split category");
enabledCategories.Add("FSFSurgeon");
Equal(WorkRoleStatus.Enabled, ReadSetting("DoBillsMedicalHumanOperation"), "A subsequent read sees the changed setting");
Equal(WorkRoleStatus.Incapable, WorkRoles.Status(true, incapable: true), "Incapability overrides an enabled category");
Equal(WorkRoleStatus.NoWorkSettings, WorkRoles.Status(null, incapable: false), "Missing work settings do not enable a role");

splitGivers.Remove("DoBillsMedicalHumanOperation");
splitGivers["PlantsCut"] = new(null);
splitGivers["UnrelatedMedicalBill"] = new("FSFSurgeon");
var missingRoles = Resolve(splitGivers);
Equal<TestGiver?>(null, missingRoles["DoBillsMedicalHumanOperation"].Giver, "A different surgery giver cannot fill a missing role");
Equal<string?>(null, missingRoles["DoBillsMedicalHumanOperation"].Category, "Missing surgery has no inferred Doctor category");
Equal<string?>(null, missingRoles["PlantsCut"].Category, "A loaded giver with no category remains unresolved");

Equal<int?>(null, SkillLevel(null, ["Mining"]), "Missing skill tracker leaves the corner blank");
Equal<int?>(null, SkillLevel([("Mining", 7)], null), "Missing relevant skill definitions leave the corner blank");
Equal<int?>(null, SkillLevel([("Mining", 7)], []), "Skillless work leaves the corner blank");
Equal<int?>(null, SkillLevel([("Mining", 7)], ["Shooting"]), "Absent records leave the corner blank");
Equal<int?>(0, SkillLevel([("Mining", 0)], ["Mining"]), "An existing skill at level zero is displayed");
Equal<int?>(7, SkillLevel([("Mining", 7), ("Cooking", 20)], ["Mining", "Shooting"]),
    "Absent and unrelated records are excluded from the average");
Equal<int?>(7, SkillLevel([("Mining", 4), ("Construction", 8), ("Crafting", 8)],
    ["Mining", "Construction", "Crafting"]), "All applicable records contribute to the rounded average");
Equal<int?>(8, SkillLevel([("Mining", 8), ("Construction", 9)], ["Mining", "Construction"]),
    "A .5 midpoint rounds down when the lower integer is even");
Equal<int?>(8, SkillLevel([("Mining", 7), ("Construction", 8)], ["Mining", "Construction"]),
    "A .5 midpoint rounds up when the upper integer is even");
List<(string Skill, int Level)> changingSkills = [("Mining", 12)];
List<string> changingWorkType = ["Mining"];
Equal<int?>(12, SkillLevel(changingSkills, changingWorkType), "Read current skill level");
changingSkills[0] = ("Mining", 13);
Equal<int?>(13, SkillLevel(changingSkills, changingWorkType), "A later read sees a changed level");
changingWorkType[0] = "Crafting";
Equal<int?>(null, SkillLevel(changingSkills, changingWorkType), "A later read sees changed relevant skills");

foreach (var mode in Enum.GetValues<DispatchMode>())
foreach (bool ordinary in new[] { false, true })
foreach (bool natural in new[] { false, true })
foreach (bool busy in new[] { false, true })
foreach (bool protectedWork in new[] { false, true })
{
    bool expected = mode != DispatchMode.Monitor && ordinary && natural && !busy && !protectedWork;
    Equal(expected, DispatchRules.CanRequest(mode, ordinary, natural, busy, protectedWork),
        $"Request guard for {mode}, ordinary={ordinary}, natural={natural}, busy={busy}, protected={protectedWork}");
}

Equal(true, DispatchRules.PendingIsValid(DispatchMode.Predict, 89, 90, true), "Accepted work can wait for the next ordinary request");
Equal(false, DispatchRules.PendingIsValid(DispatchMode.Predict, 90, 90, true), "Acceptance expires at its deadline");
Equal(false, DispatchRules.PendingIsValid(DispatchMode.Predict, 89, 90, false), "A player order revokes acceptance");
Equal(false, DispatchRules.PendingIsValid(DispatchMode.Monitor, 89, 90, true), "Monitor withdraws waiting orders");
Equal(false, DispatchRules.PendingIsValid(DispatchMode.Auto, 89, 90, true), "Auto withdraws Predict commitments");

var issuedJob = new object();
Equal(true, DispatchRules.Owns(issuedJob, 123, issuedJob, 123), "The exact issued job is stoppable");
Equal(false, DispatchRules.Owns(issuedJob, 123, issuedJob, 456), "A recycled job reference loses ownership");
Equal(false, DispatchRules.Owns(issuedJob, 123, new object(), 123), "A matching ID alone does not confer ownership");
Equal(false, DispatchRules.Owns(issuedJob, 123, null, 0), "Ended jobs lose ownership");

Equal(true, DispatchRules.FuelDue(0), "Empty devices are in scope");
Equal(true, DispatchRules.FuelDue(23.99), "Refill under one day is in scope");
Equal(false, DispatchRules.FuelDue(24), "One full day is outside dispatch");
Equal(false, DispatchRules.FuelDue(double.PositiveInfinity), "Unknown fuel deadlines are outside dispatch");
Equal(false, DispatchRules.FuelDue(double.NaN), "Invalid fuel deadlines are outside dispatch");

var rankedDispatch = new[] { (true, 1d, 1), (false, 4d, 2), (false, 4d, 1), (false, 2d, 3) }
    .OrderBy(need => DispatchRules.Rank(need.Item1, need.Item2, need.Item3)).ToArray();
Equal((false, 2d, 3), rankedDispatch[0], "Earliest bleeding deadline leads dispatch");
Equal((false, 4d, 1), rankedDispatch[1], "Tied deadlines use the stable target ID");
Equal((true, 1d, 1), rankedDispatch[^1], "Refueling follows bleeding care");

var rankedWorkers = new[] { (true, 1, 1), (false, 16, 3), (false, 4, 5), (false, 4, 2) }
    .OrderBy(worker => DispatchRules.RankWorker(worker.Item1, worker.Item2, worker.Item3)).ToArray();
Equal((false, 4, 2), rankedWorkers[0], "Prefer a nearby idle worker with stable tie breaking");
Equal((true, 1, 1), rankedWorkers[^1], "An idle worker leads a closer busy worker");

var scan = new DispatchScan(12);
scan.Begin();
for (int id = 1; id <= 12; id++)
{
    Equal(true, scan.TryCheck(id), "First twelve access checks fit the scan budget");
    scan.Failed(id);
}
Equal(false, scan.TryCheck(13), "Thirteenth path check is deferred to bound cost");
scan.Begin();
for (int id = 1; id <= 12; id++)
    Equal(false, scan.TryCheck(id), "Persistent access failures yield to later targets");
Equal(true, scan.TryCheck(13), "Eligible thirteenth target gets a turn");
scan.Begin();
Equal(true, scan.TryCheck(1), "Previously blocked target is retried after a complete pass");

Console.WriteLine("All forecast, work-role, work skill level and dispatch rule checks passed.");

static int? SkillLevel(List<(string Skill, int Level)>? records, List<string>? relevantSkills) =>
    WorkSkillLevel.Average(records, relevantSkills, static record => record.Skill, static record => record.Level);

static Dictionary<string, ResolvedWorkRole<TestGiver, string>> Resolve(Dictionary<string, TestGiver> givers) =>
    WorkRoles.Resolve<TestGiver, string>(key => givers.GetValueOrDefault(key), giver => giver.Category)
        .ToDictionary(role => role.GiverName, StringComparer.Ordinal);

static void Equal<T>(T expected, T actual, string scenario)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{scenario}: expected {expected}, got {actual}.");
}

file sealed record TestGiver(string? Category);
