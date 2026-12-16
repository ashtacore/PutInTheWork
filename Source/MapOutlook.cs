using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace PutInTheWork;

public sealed class MapOutlook : MapComponent
{
    private const int PatientLimit = 512;
    private const int BuildingLimit = 2048;
    private const int StackLimit = 4096;
    private const int ReservationLimit = 8192;
    private const int TraceLimit = 40;
    private int nextMedicalTick;
    private int nextFuelTick;
    private readonly Queue<WorkSample> trace = new(TraceLimit);

    internal Patient[] Patients { get; private set; } = [];
    internal FuelDevice[] Devices { get; private set; } = [];
    internal FuelStock Wood { get; private set; }
    internal FuelStock Chemfuel { get; private set; }
    internal int MedicalTick { get; private set; } = -1;
    internal int FuelTick { get; private set; } = -1;
    internal bool PatientsClipped { get; private set; }
    internal bool BuildingsClipped { get; private set; }
    internal int MixedFuelDevices { get; private set; }
    internal IEnumerable<WorkSample> Trace => trace.Reverse();
    internal long EmptyEmergency { get; private set; }
    internal long EmptyOrdinary { get; private set; }
    internal long IssuedSamples { get; private set; }
    private FuelDevice? priorityWood;
    private FuelDevice? priorityChemfuel;
    private Patient? priorityPatient;

    public MapOutlook(Map map) : base(map)
    {
    }

    public override void MapComponentTick()
    {
        int now = Find.TickManager.TicksGame;
        if (map.IsPlayerHome &&
            (now >= nextMedicalTick || now >= nextFuelTick))
            RefreshDue(now);
    }

    internal void RefreshDue(int now)
    {
        if (now >= nextMedicalTick)
        {
            nextMedicalTick = now + 120;
            RefreshPatients();
            MedicalTick = now;
        }

        if (now >= nextFuelTick)
        {
            nextFuelTick = now + 600;
            RefreshFuel();
            FuelTick = now;
        }
    }

    private void RefreshPatients()
    {
        var colonists = map.mapPawns.FreeColonistsSpawned;
        PatientsClipped = colonists.Count > PatientLimit;
        var tending = new HashSet<Thing>();
        foreach (Pawn pawn in colonists.Take(PatientLimit))
        {
            if (pawn.CurJob is { } job && job.def == JobDefOf.TendPatient &&
                job.targetA.Thing is { } target)
                tending.Add(target);
        }

        var patients = new List<Patient>();
        foreach (Pawn pawn in colonists.Take(PatientLimit))
        {
            if (!pawn.RaceProps.Humanlike || pawn.Dead || pawn.health.hediffSet.BleedRateTotal <= 0)
                continue;

            patients.Add(new Patient(pawn, Forecast.BleedingDeadline(HealthUtility.TicksUntilDeathDueToBloodLoss(pawn)),
                pawn.Downed, HealthAIUtility.ShouldBeTendedNowByPlayer(pawn),
                tending.Contains(pawn)));
        }

        Patients = patients.OrderBy(p => p.Ticks ?? int.MaxValue).ThenBy(p => p.Pawn.thingIDNumber).ToArray();
        priorityPatient = Patients.FirstOrDefault(p => p.Tendable && !p.TendJobObserved);
    }

    private void RefreshFuel()
    {
        var buildings = map.listerBuildings.allBuildingsColonist;
        BuildingsClipped = buildings.Count > BuildingLimit;
        MixedFuelDevices = 0;
        var devices = new List<FuelDevice>();
        foreach (Building building in buildings.Take(BuildingLimit))
        {
            if (building.GetComp<CompRefuelable>() is not { } fuel ||
                fuel.Props.fuelFilter is not { } filter)
                continue;

            bool wood = filter.Allows(ThingDefOf.WoodLog);
            if (!wood && !filter.Allows(ThingDefOf.Chemfuel))
                continue;
            if (filter.AllowedThingDefs.Take(2).Count() != 1)
            {
                MixedFuelDevices++;
                continue;
            }

            CompProperties_Refuelable props = fuel.Props;
            bool switchedOn = building.GetComp<CompFlickable>()?.SwitchIsOn != false;
            bool powered = !props.consumeFuelOnlyWhenPowered ||
                building.GetComp<CompPowerTrader>()?.PowerOn == true;
            double rain = !props.externalTicking && props.fuelConsumptionPerTickInRain > 0 &&
                map.weatherManager.RainRate > 0.4f && !map.roofGrid.Roofed(building.Position)
                    ? props.fuelConsumptionPerTickInRain * GenDate.TicksPerDay : 0;
            double burn = Forecast.DailyLoss(props.fuelConsumptionRate,
                !props.consumeFuelOnlyWhenUsed && !props.externalTicking && switchedOn && powered, rain);
            double unit = props.FuelMultiplierCurrentDifficulty;
            string mode = props.externalTicking ? "External consumption" :
                props.consumeFuelOnlyWhenUsed ? "Use-only" :
                props.fuelConsumptionRate <= 0 && rain <= 0 ? "Discrete or no continuous burn" :
                burn <= 0 ? "Paused" : "Continuous";
            if (!double.IsFinite(unit) || unit <= 0 || !double.IsFinite(burn))
            {
                mode = "Unsupported fuel rate";
                burn = 0;
            }

            devices.Add(new FuelDevice(building, wood, fuel.Fuel, props.fuelConsumptionRate,
                rain, mode, fuel.allowAutoRefuel,
                fuel.ShouldAutoRefuelNow && (fuel.Fuel <= 0 || props.allowRefuelIfNotEmpty),
                fuel.TargetFuelLevel,
                new FuelDemand(building.thingIDNumber, Math.Max(0, fuel.Fuel - props.minimumFueledThreshold),
                    Math.Max(0, burn), unit)));
        }

        var reservations = map.reservationManager.ReservationsReadOnly;
        bool reservationsClipped = reservations.Count > ReservationLimit;
        var reserved = new HashSet<Thing>();
        foreach (var reservation in reservations.Take(ReservationLimit))
        {
            if (reservation.Target.Thing is { } thing &&
                (thing.def == ThingDefOf.WoodLog || thing.def == ThingDefOf.Chemfuel))
                reserved.Add(thing);
        }

        Wood = ReadStock(ThingDefOf.WoodLog, reserved, reservationsClipped);
        Chemfuel = ReadStock(ThingDefOf.Chemfuel, reserved, reservationsClipped);
        AllocateFuel(devices, true, Wood);
        AllocateFuel(devices, false, Chemfuel);
        Devices = devices.OrderBy(d => d.Projection?.Hours ?? double.PositiveInfinity)
            .ThenBy(d => d.Building.thingIDNumber).ToArray();
        priorityWood = Devices.FirstOrDefault(d => d.Wood && d.Projection is { Needed: > 0 });
        priorityChemfuel = Devices.FirstOrDefault(d => !d.Wood && d.Projection is { Needed: > 0 });
    }

    private FuelStock ReadStock(ThingDef def, HashSet<Thing> reserved, bool reservationsClipped)
    {
        var stacks = map.listerThings.ThingsOfDef(def);
        long counted = 0, forbidden = 0, committed = 0;
        foreach (Thing stack in stacks.Take(StackLimit))
        {
            if (stack.IsForbidden(Faction.OfPlayer))
                forbidden += stack.stackCount;
            else if (reserved.Contains(stack))
                committed += stack.stackCount;
            else
                counted += stack.stackCount;
        }

        return new FuelStock(counted, forbidden, committed, reservationsClipped || stacks.Count > StackLimit);
    }

    private static void AllocateFuel(List<FuelDevice> devices, bool wood, FuelStock stock)
    {
        var active = devices.Where(d => d.Wood == wood && d.Demand.BurnPerDay > 0)
            .ToDictionary(d => d.Demand.Id);
        foreach (FuelProjection projection in Forecast.Allocate(active.Values.Select(d => d.Demand), stock.Counted))
            active[projection.Id].Projection = projection;
    }

    internal void Observe(Pawn pawn, bool emergency, Job? job)
    {
        if (job is null)
        {
            if (emergency)
                EmptyEmergency++;
            else
                EmptyOrdinary++;
            return;
        }

        if (trace.Count == TraceLimit)
            trace.Dequeue();
        IssuedSamples++;

        Thing? target = job.targetA.Thing;
        var top = job.def == JobDefOf.TendPatient || job.def == JobDefOf.Rescue
            ? priorityPatient?.Pawn : null;
        bool matches = top != null && target == top &&
            (job.def == JobDefOf.TendPatient || priorityPatient!.Downed);
        if (job.def == JobDefOf.Refuel || job.def == JobDefOf.RefuelAtomic)
            matches = target != null && (target == priorityWood?.Building || target == priorityChemfuel?.Building);

        trace.Enqueue(new WorkSample(Find.TickManager.TicksGame, emergency, pawn.LabelShort, job.def.defName,
            job.workGiverDef?.defName ?? "unknown giver",
            WorkCategoryLabel(job.workGiverDef?.workType),
            target is null ? (job.targetA.IsValid ? job.targetA.Cell.ToString() : "none") :
                Describe(target),
            matches, priorityPatient is { } patient
                ? $"{(patient.Downed ? "tend or rescue" : "tend")} {Describe(patient.Pawn)}" : "none",
            priorityWood is { } wood ? Describe(wood.Building) : "none",
            priorityChemfuel is { } chemfuel ? Describe(chemfuel.Building) : "none",
            MedicalTick, FuelTick));
    }

    internal static string WorkCategoryLabel(WorkTypeDef? category) => category is null ? "unknown category" :
        !string.IsNullOrWhiteSpace(category.labelShort) ? category.labelShort :
        !string.IsNullOrWhiteSpace(category.label) ? category.label : category.defName;

    private static string Describe(Thing thing) => $"{thing.LabelShort} #{thing.thingIDNumber}";
}

internal sealed record Patient(Pawn Pawn, int? Ticks, bool Downed, bool Tendable, bool TendJobObserved);
internal sealed record FuelDevice(Building Building, bool Wood, double Onboard, double NominalBurn,
    double RainBurn, string Mode, bool AutoRefuel, bool TriggerReady, double RefillTarget, FuelDemand Demand)
{
    internal FuelProjection? Projection { get; set; }
}

internal readonly record struct FuelStock(long Counted, long Forbidden, long Reserved, bool Incomplete);
internal sealed record WorkSample(int Tick, bool Emergency, string Pawn, string Job, string Giver,
    string Category, string Target, bool Matches, string Patient, string Wood, string Chemfuel, int MedicalTick, int FuelTick);
