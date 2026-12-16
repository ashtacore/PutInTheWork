using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace PutInTheWork;

public sealed class OutlookTab : MainTabWindow
{
    private enum Page { Bleeding, Fuel, WorkRoles, WorkTrace }
    private const int WorkRoleColonistLimit = 512;
    private Page page;
    private Vector2 scroll;
    private Map? shownMap;
    private readonly List<Row> rows = [];
    private long displayedVersion = -1;
    private string? displayedTraceStatus;
    private ResolvedWorkRole<WorkGiverDef, WorkTypeDef>[]? workRoles;
    private int selectedRole;
    private long nextRoleRefresh;
    private float displayedWidth;

    public override Vector2 RequestedTabSize => new(
        Math.Min(860f, UI.screenWidth), Math.Min(470f, UI.screenHeight * 0.7f));

    public override void DoWindowContents(Rect inRect)
    {
        if (Find.CurrentMap is not { IsPlayerHome: true } map || map.GetComponent<MapOutlook>() is not { } outlook)
        {
            Widgets.Label(inRect, "Work Outlook is available on player home maps.");
            return;
        }

        if (shownMap != map)
        {
            shownMap = map;
            ResetRows();
        }

        int now = Find.TickManager.TicksGame;
        // A tab opened before the first tick can still show the current paused map.
        outlook.RefreshDue(now);
        DrawPageButton(inRect, 0, "Bleeding", Page.Bleeding);
        DrawPageButton(inRect, 1, "Fuel", Page.Fuel);
        DrawPageButton(inRect, 2, "Work roles", Page.WorkRoles);
        DrawPageButton(inRect, 3, "Work trace", Page.WorkTrace);

        float top = 38;
        if (page == Page.WorkRoles)
        {
            DrawRolePicker(inRect);
            top += 38;
        }

        var viewport = new Rect(inRect.x, inRect.y + top, inRect.width, inRect.height - top);
        float width = viewport.width - 18;
        RefreshRows(outlook, map, width);

        float height = 0;
        foreach (Row row in rows)
            height += row.Height;
        var view = new Rect(0, 0, width, height);
        Widgets.BeginScrollView(viewport, ref scroll, view);
        try
        {
            float y = 0;
            foreach (Row row in rows)
            {
                if (y + row.Height >= scroll.y && y <= scroll.y + viewport.height)
                {
                    bool locate = row.Target is { Spawned: true } target && target.Map == map;
                    float labelWidth = view.width - (locate ? 88 : 0);
                    Widgets.Label(new Rect(0, y, labelWidth, row.Height - 5), row.Message);
                    if (locate && Widgets.ButtonText(new Rect(view.width - 80, y, 80, 26), "Locate"))
                        CameraJumper.TryJumpAndSelect(row.Target!);
                }
                y += row.Height;
            }
        }
        finally
        {
            Widgets.EndScrollView();
        }
    }

    private void DrawPageButton(Rect bounds, int index, string label, Page destination)
    {
        float width = Math.Min(130, bounds.width / 4 - 6);
        if (Widgets.ButtonText(new Rect(bounds.x + index * (width + 6), bounds.y, width, 30), label)
            && page != destination)
        {
            page = destination;
            ResetRows();
        }
    }

    private void ResetRows()
    {
        scroll = default;
        displayedVersion = -1;
        nextRoleRefresh = 0;
    }

    private void DrawRolePicker(Rect bounds)
    {
        var roles = workRoles ??= WorkRoles.Resolve<WorkGiverDef, WorkTypeDef>(
            DefDatabase<WorkGiverDef>.GetNamedSilentFail, giver => giver.workType).ToArray();
        if (!Widgets.ButtonText(new Rect(bounds.x, bounds.y + 38, Math.Min(310, bounds.width), 30),
            roles[selectedRole].Name + " ▾"))
            return;

        var options = new List<FloatMenuOption>(roles.Length);
        for (int i = 0; i < roles.Length; i++)
        {
            int index = i;
            options.Add(new FloatMenuOption(roles[i].Name, () =>
            {
                selectedRole = index;
                ResetRows();
            }));
        }
        Find.WindowStack.Add(new FloatMenu(options));
    }

    private void RefreshRows(MapOutlook outlook, Map map, float width)
    {
        if (page == Page.WorkRoles)
        {
            // Work settings can change while the game clock is paused.
            long now = Environment.TickCount64;
            if (now >= nextRoleRefresh || displayedWidth != width)
            {
                nextRoleRefresh = now + 250;
                displayedWidth = width;
                rows.Clear();
                AddWorkRole(map, workRoles![selectedRole], rows, width);
            }
            return;
        }

        long version = page switch
        {
            Page.Bleeding => outlook.MedicalTick,
            Page.Fuel => outlook.FuelTick,
            _ => outlook.IssuedSamples + outlook.EmptyEmergency + outlook.EmptyOrdinary
        };
        string? traceStatus = page == Page.WorkTrace ? WorkObserver.Status : null;
        if (displayedVersion == version && displayedTraceStatus == traceStatus && displayedWidth == width)
            return;

        displayedVersion = version;
        displayedTraceStatus = traceStatus;
        displayedWidth = width;
        rows.Clear();
        switch (page)
        {
            case Page.Bleeding:
                AddPatients(outlook, rows);
                break;
            case Page.Fuel:
                AddFuel(outlook, rows);
                break;
            case Page.WorkTrace:
                AddTrace(outlook, rows, width);
                break;
        }
    }

    private static void AddWorkRole(Map map, ResolvedWorkRole<WorkGiverDef, WorkTypeDef> role, List<Row> rows, float width)
    {
        if (role.Giver is not { } giver || role.Category is not { } category)
        {
            AddWrappedRow(rows, $"Work category unavailable for {role.GiverName}.", width);
            return;
        }

        AddWrappedRow(rows, $"{MapOutlook.WorkCategoryLabel(category)} · {giver.LabelCap} ({giver.defName})", width);
        AddWrappedRow(rows, "Enabled reflects work settings and basic incapability checks. " +
            "Job eligibility and surgery bill permissions are unassessed.", width);

        var colonists = map.mapPawns.FreeColonists;
        if (colonists.Count == 0)
            AddWrappedRow(rows, "No free colonists on this map.", width);
        if (colonists.Count > WorkRoleColonistLimit)
            AddWrappedRow(rows, $"Showing the first {WorkRoleColonistLimit} of {colonists.Count} free colonists.", width);

        foreach (Pawn pawn in colonists.Take(WorkRoleColonistLimit))
        {
            bool? active = pawn.workSettings is { Initialized: true } settings
                ? settings.WorkIsActive(category) : null;
            bool incapable = pawn.WorkTypeIsDisabled(category) || pawn.WorkTagIsDisabled(giver.workTags) ||
                giver.requiredCapacities.Any(capacity => !pawn.health.capacities.CapableOf(capacity));
            string status = WorkRoles.Status(active, incapable) switch
            {
                WorkRoleStatus.Enabled => "Enabled",
                WorkRoleStatus.Off => "Disabled (work off)",
                WorkRoleStatus.Incapable => "Disabled (incapable)",
                _ => "Disabled (no work settings)"
            };
            AddWrappedRow(rows, $"{pawn.LabelShort} #{pawn.thingIDNumber} · {status}", width);
        }
    }

    private static void AddPatients(MapOutlook outlook, List<Row> rows)
    {
        rows.Add(new Row($"Blood-loss snapshot at tick {outlook.MedicalTick}. " +
            "Estimates assume the same bleeding rate. Check doctor availability, travel and medicine.", 54));
        if (outlook.PatientsClipped)
            rows.Add(new Row("Colonist scan reached its limit. Deadlines cover the sampled colonists.", 44));
        if (outlook.Patients.Length == 0)
            rows.Add(new Row("No bleeding found in the colonists checked.", 32));

        foreach (Patient patient in outlook.Patients)
        {
            string deadline = patient.Ticks is { } ticks
                ? $"estimated fatal blood loss in {FormatHours(ticks / (double)Forecast.TicksPerHour)}"
                : "no finite blood-loss deadline";
            string action = patient.TendJobObserved ? "A colonist already has a tend job. Check that care starts in time." :
                !patient.Tendable ? "Check care permissions and whether wounds can be tended." :
                patient.Downed ? "Check immediate field tend or rescue to a medical bed." :
                "Check immediate tend and whether a doctor is already responding.";
            rows.Add(new Row($"{patient.Pawn.LabelShort} #{patient.Pawn.thingIDNumber}  ·  {deadline}\n{action}",
                64, patient.Pawn));
        }
    }

    private static void AddFuel(MapOutlook outlook, List<Row> rows)
    {
        rows.Add(new Row($"Fuel snapshot at tick {outlook.FuelTick}. The 24 h budget assumes current switch, " +
            "power and rain conditions. Device fuel deadlines describe fuel service only. Grid and batteries are unassessed.", 64));
        AddStock(rows, "Wood", outlook.Wood);
        AddStock(rows, "Chemfuel", outlook.Chemfuel);
        rows.Add(new Row("Stock counts cover spawned stacks, excluding forbidden stacks and whole stacks with a reservation. " +
            "Reachability, worker areas, other future uses and production are unassessed.", 62));
        if (outlook.BuildingsClipped || outlook.Wood.Incomplete || outlook.Chemfuel.Incomplete)
            rows.Add(new Row("Partial scan. Unchecked reservations may inflate available stock. " +
                "Allocations and shortfalls are estimates.", 56));
        if (outlook.MixedFuelDevices > 0)
            rows.Add(new Row($"{outlook.MixedFuelDevices} multi-fuel devices omitted from this two-stock forecast.", 40));
        if (outlook.Devices.Length == 0)
            rows.Add(new Row("No supported wood or chemfuel devices found.", 32));

        bool untimedHeadingAdded = false;
        foreach (FuelDevice device in outlook.Devices)
        {
            string material = device.Wood ? "wood" : "chemfuel";
            string next = !device.AutoRefuel ? "Auto-refuel off. Check the device’s refuel setting." :
                !device.TriggerReady ? "Automatic refuel trigger or device state is blocking a refill." :
                "Refuel trigger met. Check worker and stock access.";
            if (device.Projection is { } budget)
            {
                string supply = budget.Shortfall > 0
                    ? device.Wood
                        ? "Check accessible logs or existing tree-cut orders."
                        : "Check accessible chemfuel or an existing refinery bill."
                    : next;
                if (budget.Shortfall > 0 && !device.AutoRefuel)
                    supply = $"Auto-refuel off. {supply}";
                else if (budget.Shortfall > 0 && !device.TriggerReady)
                    supply = $"Refuel trigger blocked. {supply}";
                if (budget.Needed > 0 && device.RefillTarget <= 0)
                    supply = $"Refill target is zero. {supply}";
                rows.Add(new Row($"{device.Building.LabelShort} #{device.Building.thingIDNumber}  ·  " +
                    $"{device.Onboard:0.##} fuel onboard  ·  {FormatHours(budget.Hours)} until fuel threshold\n" +
                    $"{device.Demand.BurnPerDay:0.##} fuel/day ({device.RainBurn:0.##} from current rain). " +
                    $"24 h {material} items: {budget.Needed} needed, {budget.Allocated} from counted stock, " +
                    $"{budget.Shortfall} short.\n{supply}", 92, device.Building));
            }
            else
            {
                if (!untimedHeadingAdded)
                {
                    rows.Add(new Row("Devices outside the continuous budget", 34));
                    untimedHeadingAdded = true;
                }
                string use = device.Mode != "Use-only" ? "" :
                    Forecast.HasTimedWorkRate(device.Building.def.defName)
                        ? $"  ·  {device.NominalBurn:0.##} fuel/day while working."
                        : "  ·  Check fuel for each use.";
                string rain = device.RainBurn > 0 ? $" Current rain could burn {device.RainBurn:0.##} fuel/day." : "";
                rows.Add(new Row($"{device.Building.LabelShort} #{device.Building.thingIDNumber}  ·  " +
                    $"{device.Onboard:0.##} fuel onboard ({material})\n{device.Mode}{use}{rain}\n{next}",
                    92, device.Building));
            }
        }
    }

    private static void AddStock(List<Row> rows, string label, FuelStock stock) =>
        rows.Add(new Row($"{label}: {stock.Counted} counted, {stock.Forbidden} forbidden, " +
            $"{stock.Reserved} in reserved stacks.", 30));

    private static void AddTrace(MapOutlook outlook, List<Row> rows, float width)
    {
        rows.Add(new Row(WorkObserver.Status, 32));
        AddWrappedRow(rows, $"No-job returns this session: {outlook.EmptyEmergency} emergency, {outlook.EmptyOrdinary} ordinary. " +
            "The last 40 job results show proposals from the work giver. Compare action and target against the map outlook at that tick. " +
            "Worker eligibility and job start are unverified.", width);
        foreach (WorkSample sample in outlook.Trace)
        {
            string comparison = sample.Matches ? "Priority action and target matched" : "No priority action and target match";
            AddWrappedRow(rows, $"Tick {sample.Tick}  ·  {(sample.Emergency ? "emergency" : "ordinary")}  ·  " +
                $"{sample.Pawn}  ·  {sample.Job} ({sample.Giver}) → {sample.Target}\n" +
                $"Work category at proposal: {sample.Category}\n" +
                $"{comparison}. Patient @ {sample.MedicalTick}: {sample.Patient}\n" +
                $"Fuel @ {sample.FuelTick}: wood {sample.Wood}, chemfuel {sample.Chemfuel}", width);
        }
    }

    private static void AddWrappedRow(List<Row> rows, string message, float width) =>
        rows.Add(new Row(message, Text.CalcHeight(message, width) + 8));

    private static string FormatHours(double hours) =>
        hours is > 0 and < 0.1 ? "under 0.1 h" : $"{hours:0.#} h";

    private sealed record Row(string Message, float Height, Thing? Target = null);
}
