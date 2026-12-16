using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace PutInTheWork;

[StaticConstructorOnStartup]
internal static class WorkSkillOverlay
{
    private const float WorkBoxSize = 25f;
    private const float CornerOverhang = 2f;
    private static GUIStyle? levelStyle;

    static WorkSkillOverlay()
    {
        try
        {
            Install();
        }
        catch (Exception error)
        {
            Log.Warning($"[Put In The Work] Work skill levels unavailable. Check that Harmony 3 is active. {error.Message}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Install()
    {
        if (typeof(Harmony).Assembly.GetName().Version?.Major != 3)
            throw new InvalidOperationException("The loaded Harmony assembly is outside the supported major version.");

        MethodInfo original = typeof(WidgetsWork).GetMethod(nameof(WidgetsWork.DrawWorkBoxFor),
            [typeof(float), typeof(float), typeof(Pawn), typeof(WorkTypeDef), typeof(bool)])
            ?? throw new MissingMethodException(nameof(WidgetsWork), nameof(WidgetsWork.DrawWorkBoxFor));
        MethodInfo postfix = typeof(WorkSkillOverlay).GetMethod(nameof(Postfix),
            BindingFlags.Static | BindingFlags.NonPublic)!;
        new Harmony("ashtacore.putinthework.workskilllevels").Patch(original, postfix: new HarmonyMethod(postfix));
    }

    private static void Postfix(float x, float y, Pawn p, WorkTypeDef wType, bool incapableBecauseOfCapacities,
        bool __runOriginal)
    {
        if (!__runOriginal || Event.current?.type != EventType.Repaint ||
            incapableBecauseOfCapacities || p.WorkTypeIsDisabled(wType))
            return;

        int? level = WorkSkillLevel.Average(p.skills?.skills, wType.relevantSkills,
            static skill => skill.def, static skill => skill.Level);
        if (level is not int value)
            return;

        levelStyle ??= new GUIStyle
        {
            alignment = TextAnchor.LowerRight,
            fontSize = 8,
            fontStyle = FontStyle.Bold
        };

        // Use the cell margin to keep the digits farther from the check and passion flame.
        var label = new Rect(x + CornerOverhang, y + CornerOverhang, WorkBoxSize, WorkBoxSize);
        var shadow = new Rect(label.x + 1f, label.y + 1f, label.width, label.height);
        string text = value.ToStringCached();
        Color previousColor = GUI.color;
        try
        {
            GUI.color = Color.black;
            GUI.Label(shadow, text, levelStyle);
            GUI.color = Color.white;
            GUI.Label(label, text, levelStyle);
        }
        finally
        {
            GUI.color = previousColor;
        }
    }
}
