using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace PutInTheWork;

[StaticConstructorOnStartup]
internal static class WorkDispatchHook
{
    private const string DispatchHarmonyId = "ashtacore.putinthework.dispatch";
    private static bool dispatchReady;
    internal static string? Failure { get; private set; }

    static WorkDispatchHook()
    {
        try
        {
            InstallDispatch();
            dispatchReady = true;
        }
        catch (Exception error)
        {
            DisableDispatch(error);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void InstallDispatch()
    {
        if (typeof(Harmony).Assembly.GetName().Version?.Major != 3)
            throw new InvalidOperationException("Dispatch requires Harmony 3.");

        var harmony = new Harmony(DispatchHarmonyId);
        var work = AccessTools.Method(typeof(JobGiver_Work), nameof(JobGiver_Work.TryIssueJobPackage),
            [typeof(Pawn), typeof(JobIssueParams)]) ?? throw new MissingMethodException(nameof(JobGiver_Work));
        var start = AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob))
            ?? throw new MissingMethodException(nameof(Pawn_JobTracker.StartJob));
        var cleanup = AccessTools.Method(typeof(Pawn_JobTracker), "CleanupCurrentJob")
            ?? throw new MissingMethodException("CleanupCurrentJob");

        harmony.Patch(start, postfix: new HarmonyMethod(typeof(WorkDispatchHook), nameof(AfterStart)));
        harmony.Patch(cleanup, prefix: new HarmonyMethod(typeof(WorkDispatchHook), nameof(BeforeCleanup)));
        harmony.Patch(work, transpiler: new HarmonyMethod(typeof(WorkDispatchHook), nameof(AtOrdinaryGiver)));
    }

    private static IEnumerable<CodeInstruction> AtOrdinaryGiver(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var original = AccessTools.Method(typeof(WorkGiver), nameof(WorkGiver.NonScanJob), [typeof(Pawn)]);
        var replacement = AccessTools.Method(typeof(WorkDispatchHook), nameof(DispatchOrVanilla));
        int index = codes.FindIndex(code => code.Calls(original));
        if (index < 0 || codes.FindLastIndex(code => code.Calls(original)) != index)
            throw new InvalidOperationException("Unexpected vanilla work-selection layout.");

        // Keep the call-site labels and exception markers on the first replacement instruction.
        // The existing stack holds the giver and pawn, followed by the work node and request.
        codes[index].opcode = System.Reflection.Emit.OpCodes.Ldarg_0;
        codes[index].operand = null;
        codes.Insert(index + 1, new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_2));
        codes.Insert(index + 2, new CodeInstruction(System.Reflection.Emit.OpCodes.Call, replacement));
        return codes;
    }

    private static Job? DispatchOrVanilla(WorkGiver giver, Pawn pawn, JobGiver_Work node, JobIssueParams request)
    {
        Job? vanilla = giver.NonScanJob(pawn);
        if (vanilla != null || !dispatchReady || node.emergency || request.ignoreQueue ||
            (giver.GetType() != typeof(WorkGiver_TendOther_Humanlike) && giver.GetType() != typeof(WorkGiver_Refuel)) ||
            pawn.CurJob != null || pawn.jobs?.DeterminingNextJob != true ||
            pawn.Map is not { IsPlayerHome: true } map)
            return vanilla;

        try
        {
            return map.GetComponent<WorkDispatch>()?.TryIssueDispatch(giver, pawn, request);
        }
        catch (Exception error)
        {
            DisableDispatch(error);
            return null;
        }
    }

    private static void AfterStart(Pawn ___pawn, Job newJob)
    {
        if (___pawn.Map is { IsPlayerHome: true } map)
            map.GetComponent<WorkDispatch>()?.ConfirmDispatchStart(___pawn, newJob);
    }

    private static void BeforeCleanup(Pawn ___pawn, JobCondition condition)
    {
        if (___pawn.Map is { IsPlayerHome: true } map)
            map.GetComponent<WorkDispatch>()?.ObserveDispatchEnd(___pawn, condition);
    }

    private static void DisableDispatch(Exception error)
    {
        dispatchReady = false;
        Failure = $"Hands-on dispatch unavailable ({error.GetType().Name}). Vanilla work remains in control.";
        Log.Warning($"[Put In The Work] {Failure} {error.Message}");
    }
}
