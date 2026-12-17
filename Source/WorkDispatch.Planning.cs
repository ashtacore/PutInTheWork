using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace PutInTheWork;

public sealed partial class WorkDispatch
{
    private static readonly WorkGiverDef? dispatchTend = DefDatabase<WorkGiverDef>.GetNamedSilentFail("DoctorTendToHumanlikes");
    private static readonly WorkGiverDef? dispatchRefuel = DefDatabase<WorkGiverDef>.GetNamedSilentFail("Refuel");
    private readonly DispatchScan dispatchScan = new(DispatchTargetLimit);

    private void DispatchPlan(int now)
    {
        var outlook = map.GetComponent<MapOutlook>();
        outlook.RefreshDue(now);
        var handling = new HashSet<Thing>();
        foreach (var colonist in map.mapPawns.FreeColonistsSpawned.Take(DispatchWorkerLimit))
            if (colonist.CurJob?.targetA.Thing is { } target && DispatchJobHandles(colonist.CurJob, target))
                handling.Add(target);
        var needs = outlook.Patients
            .Where(patient => !patient.TendJobObserved)
            .Select(patient => new DispatchNeed(patient.Pawn, null, (patient.Ticks ?? double.PositiveInfinity) / Forecast.TicksPerHour))
            .Concat(outlook.Devices.Where(device => device.Projection is { } projection && DispatchRules.FuelDue(projection.Hours))
                .Select(device => new DispatchNeed(device.Building, device.Wood ? ThingDefOf.WoodLog : ThingDefOf.Chemfuel,
                    device.Projection!.Value.Hours)))
            .Where(need => !handling.Contains(need.Target) &&
                !dispatchCooldowns.ContainsKey(need.Id) && !dispatchActive.ContainsKey(need.Id) &&
                dispatchPending?.Need.Id != need.Id)
            .OrderBy(need => DispatchRules.Rank(need.Fuel != null, need.Hours, need.Id));

        var workers = map.mapPawns.FreeColonistsSpawned.Take(DispatchWorkerLimit)
            .Where(pawn => DispatchWorkerSafe(pawn, allowBusy: true)).ToArray();
        var assigned = new HashSet<Pawn>();
        var fuelPromised = new HashSet<ThingDef>();
        foreach (var active in dispatchActive.Values)
            assigned.Add(active.Worker);
        if (dispatchPending is { } pending)
        {
            assigned.Add(pending.Worker);
            if (pending.Need.Fuel is { } fuel)
                fuelPromised.Add(fuel);
        }

        int blockedCards = 0;
        dispatchScan.Begin();
        foreach (var need in needs)
        {
            string? blocker = DispatchDemandBlocker(need, out var liveNeed);
            Pawn? worker = null;
            if (blocker == null && need.Fuel is { } fuel)
            {
                var stock = fuel == ThingDefOf.WoodLog ? outlook.Wood : outlook.Chemfuel;
                if (fuelPromised.Contains(fuel) || DispatchFuelCommitted(fuel))
                    blocker = $"Waiting for another {fuel.label} refill to clear.";
                else if (stock.Counted == 0 && !stock.Incomplete)
                    blocker = $"No uncommitted, permitted {fuel.label} in the last stock sample.";
            }
            if (blocker == null)
            {
                if (!dispatchScan.TryCheck(need.Id))
                    continue;
                worker = workers.Where(pawn => !assigned.Contains(pawn) && DispatchGiverFor(need, pawn) != null)
                    .OrderBy(pawn => DispatchRules.RankWorker(!DispatchIdle(pawn),
                        (pawn.Position - need.Target.Position).LengthHorizontalSquared, pawn.thingIDNumber))
                    .Take(DispatchChecksPerTarget)
                    .FirstOrDefault(pawn => DispatchCanDo(need, pawn));
                if (worker == null)
                {
                    dispatchScan.Failed(need.Id);
                    blocker = need.Target is Pawn { Downed: true }
                        ? "No eligible doctor can tend here. Check whether the patient needs rescue or a bed."
                        : need.Fuel != null
                            ? "No sampled worker can reach and reserve the device and usable fuel with their current work settings."
                            : "No sampled doctor can reach and tend with their current work settings.";
                }
            }

            if (blocker != null && ++blockedCards > DispatchTargetLimit)
                continue;
            if (worker != null)
            {
                assigned.Add(worker);
                if (need.Fuel is { } promisedFuel)
                    fuelPromised.Add(promisedFuel);
            }
            string detail = blocker ?? (DispatchIdle(worker!)
                ? "Eligible on the next ordinary work request."
                : "Worker is busy. Eligible after their current work ends.");
            var card = DispatchCard(liveNeed, worker == null ? CardKind.Blocked : CardKind.Suggestion, worker, detail);
            // A click spanning identical samples still belongs to the displayed proposal.
            foreach (var previous in dispatchCards)
                if (previous == card)
                {
                    card = previous;
                    break;
                }
            dispatchProposals.Add(new DispatchProposal(liveNeed, card));
        }
    }

    private static WorkCard DispatchCard(DispatchNeed need, CardKind kind, Pawn? worker, string reason)
    {
        string action = need.Fuel == null ? "Tend" : "Refuel";
        string deadline = double.IsPositiveInfinity(need.Hours) ? "Bleeding, time to death unknown" :
            need.Fuel == null ? $"Bleeding, estimated death in {need.Hours:0.#}h" :
            $"Estimated fuel remaining {need.Hours:0.#}h ({need.Fuel.label})";
        string title = worker == null ? $"{action} {need.Target.LabelShort}" :
            $"{worker.LabelShort}: {action} {need.Target.LabelShort}";
        return new WorkCard(need.Id, kind, worker, need.Target, title, $"{deadline}. {reason}");
    }

    private string? DispatchDemandBlocker(DispatchNeed need, out DispatchNeed liveNeed)
    {
        liveNeed = need;
        if (!need.Target.Spawned || need.Target.Map != map || need.Target.Faction != Faction.OfPlayer)
            return "Target is no longer available on this map.";

        if (need.Target is Pawn patient)
        {
            if (patient.Dead || !patient.IsFreeColonist || patient.health.hediffSet.BleedRateTotal <= 0)
                return "Patient no longer needs bleeding care.";
            int? ticks = Forecast.BleedingDeadline(HealthUtility.TicksUntilDeathDueToBloodLoss(patient));
            liveNeed = need with { Hours = (ticks ?? double.PositiveInfinity) / Forecast.TicksPerHour };
            if (!patient.InBed())
                return patient.Downed ? "Patient needs a bed or rescue before ordinary tending." :
                    "Waiting for the patient to rest in a bed.";
            return HealthAIUtility.ShouldBeTendedNowByPlayer(patient) ? null :
                "Vanilla tending is unavailable. Check the patient’s care settings.";
        }

        if (need.Fuel is not { } fuelDef || need.Target is not Building building ||
            building.GetComp<CompRefuelable>() is not { } fuel ||
            fuel.Props.fuelFilter is not { } filter || !filter.Allows(fuelDef) ||
            filter.AllowedThingDefs.Take(2).Count() != 1)
            return "Device no longer uses a supported single fuel.";

        var props = fuel.Props;
        bool burning = !props.consumeFuelOnlyWhenUsed && !props.externalTicking &&
            building.GetComp<CompFlickable>()?.SwitchIsOn != false &&
            (!props.consumeFuelOnlyWhenPowered || building.GetComp<CompPowerTrader>()?.PowerOn == true);
        double rain = !props.externalTicking && props.fuelConsumptionPerTickInRain > 0 &&
            map.weatherManager.RainRate > 0.4f && !map.roofGrid.Roofed(building.Position)
                ? props.fuelConsumptionPerTickInRain * GenDate.TicksPerDay : 0;
        double burn = Forecast.DailyLoss(props.fuelConsumptionRate, burning, rain);
        double hours = Forecast.HoursUntilEmpty(Math.Max(0, fuel.Fuel - props.minimumFueledThreshold), burn);
        if (!DispatchRules.FuelDue(hours) || !double.IsFinite(props.FuelMultiplierCurrentDifficulty) ||
            props.FuelMultiplierCurrentDifficulty <= 0)
            return "Device no longer has a supported fuel deadline under 24h.";

        liveNeed = need with { Hours = hours };
        if (!fuel.allowAutoRefuel)
            return "Automatic refueling is disabled on the device.";
        return fuel.ShouldAutoRefuelNow && (fuel.Fuel <= 0 || props.allowRefuelIfNotEmpty)
            ? null : "Waiting for the device’s vanilla refill trigger.";
    }

    private static bool DispatchIdle(Pawn pawn) => pawn.CurJob == null ||
        pawn.CurJob.def == JobDefOf.Wait_Wander || pawn.CurJob.def == JobDefOf.GotoWander;

    private static bool DispatchOrderProtected(Pawn pawn) => pawn.Drafted ||
        pawn.CurJob?.playerForced == true || pawn.jobs.jobQueue.Count != 0 ||
        pawn.mindState.priorityWork.IsPrioritized;

    private bool DispatchWorkerSafe(Pawn pawn, bool allowBusy) =>
        pawn.Spawned && pawn.Map == map && pawn.IsFreeColonist && pawn.RaceProps.Humanlike &&
        !pawn.Dead && !pawn.Downed && !pawn.InMentalState && pawn.Awake() && pawn.jobs != null &&
        !DispatchOrderProtected(pawn) && (allowBusy || pawn.CurJob == null) &&
        (pawn.needs?.food is not { } food || food.CurCategory < HungerCategory.UrgentlyHungry) &&
        (pawn.needs?.rest is not { } rest || rest.CurCategory < RestCategory.VeryTired);

    private static WorkGiver_Scanner? DispatchGiverFor(DispatchNeed need, Pawn pawn)
    {
        var def = need.Fuel == null ? dispatchTend : dispatchRefuel;
        if (def?.workType is not { } category || def.emergency || !def.scanThings ||
            pawn.workSettings is not { EverWork: true, Initialized: true } settings || !settings.WorkIsActive(category) ||
            pawn.WorkTypeIsDisabled(category) || pawn.WorkTagIsDisabled(def.workTags) ||
            def.Worker is not WorkGiver_Scanner scanner ||
            scanner.GetType() != (need.Fuel == null ? typeof(WorkGiver_TendOther_Humanlike) : typeof(WorkGiver_Refuel)))
            return null;
        return settings.WorkGiversInOrderNormal.Contains(scanner) ? scanner : null;
    }

    private bool DispatchCanDo(DispatchNeed need, Pawn pawn) =>
        !dispatchCooldowns.ContainsKey(need.Id) && !dispatchActive.ContainsKey(need.Id) &&
        (need.Fuel == null || !DispatchFuelCommitted(need.Fuel)) &&
        !DispatchJobHandles(pawn.CurJob, need.Target) &&
        DispatchWorkerSafe(pawn, allowBusy: true) &&
        DispatchDemandBlocker(need, out _) == null &&
        DispatchGiverFor(need, pawn) is { } scanner && DispatchCanScan(need, pawn, scanner);

    private static bool DispatchJobHandles(Job? job, Thing target) => job != null &&
        job.targetA.Thing == target &&
        (job.def == JobDefOf.TendPatient || job.def == JobDefOf.Refuel || job.def == JobDefOf.RefuelAtomic);

    private bool DispatchCanScan(DispatchNeed need, Pawn pawn, WorkGiver_Scanner scanner)
    {
        Thing target = need.Target;
        if (target.IsForbidden(pawn) || target.Position.GetDangerFor(pawn, map) == Danger.Deadly ||
            scanner.MissingRequiredCapacity(pawn) != null || scanner.ShouldSkip(pawn, forced: false))
            return false;

        if (need.Fuel != null && !scanner.PotentialWorkThingRequest.Accepts(target))
            return false;
        if (need.Fuel == null && target is not Pawn { RaceProps.Humanlike: true })
            return false;

        Danger danger = scanner.MaxPathDanger(pawn);
        return pawn.CanReach(target, scanner.PathEndMode, danger == Danger.Deadly ? Danger.Some : danger) &&
            scanner.HasJobOnThing(pawn, target, forced: false);
    }

    private bool DispatchFuelCommitted(ThingDef fuel) =>
        dispatchActive.Values.Any(active => active.Need.Fuel == fuel && DispatchStillOwns(active)) ||
        dispatchIssued.Values.Any(issued => issued.Need.Fuel == fuel && issued.IssuedAt == DispatchNow);
}
