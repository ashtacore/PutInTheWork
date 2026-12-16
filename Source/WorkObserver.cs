using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace PutInTheWork;

[StaticConstructorOnStartup]
internal static class WorkObserver
{
    internal static string Status { get; private set; } = "Work tracing unavailable";
    private static bool enabled;

    static WorkObserver()
    {
        try
        {
            Install();
            enabled = true;
            Status = "Work tracing active";
        }
        catch (Exception error)
        {
            Status = $"Work tracing unavailable ({error.GetType().Name}). Check that Harmony 3 is active.";
            Log.Warning($"[Put In The Work] {Status} {error.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Install()
    {
        if (typeof(Harmony).Assembly.GetName().Version?.Major != 3)
            throw new InvalidOperationException("The loaded Harmony assembly is outside the supported major version.");

        MethodInfo original = typeof(JobGiver_Work).GetMethod(nameof(JobGiver_Work.TryIssueJobPackage),
            [typeof(Pawn), typeof(JobIssueParams)]) ?? throw new MissingMethodException(nameof(JobGiver_Work));
        if (original.ReturnType != typeof(ThinkResult))
            throw new InvalidOperationException("Unexpected work-giver return type.");

        MethodInfo postfix = typeof(WorkObserver).GetMethod(nameof(Postfix),
            BindingFlags.Static | BindingFlags.NonPublic)!;
        new Harmony("ashtacore.putinthework").Patch(original, postfix: new HarmonyMethod(postfix));
    }

    private static void Postfix(JobGiver_Work __instance, Pawn pawn, ThinkResult __result)
    {
        if (!enabled)
            return;

        try
        {
            if (pawn.Map is { IsPlayerHome: true } map &&
                pawn.IsFreeColonist && pawn.RaceProps.Humanlike)
                map.GetComponent<MapOutlook>()?.Observe(pawn, __instance.emergency, __result.Job);
        }
        catch (Exception error)
        {
            enabled = false;
            Status = $"Work tracing stopped ({error.GetType().Name}).";
            Log.Warning($"[Put In The Work] {Status} {error.Message}");
        }
    }
}
