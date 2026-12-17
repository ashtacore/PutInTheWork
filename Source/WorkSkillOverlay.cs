using System;
using System.Collections.Generic;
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
    private static GUIStyle? priorityStyle;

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
        MethodInfo transpiler = typeof(WorkSkillOverlay).GetMethod(nameof(ResizePriority),
            BindingFlags.Static | BindingFlags.NonPublic)!;
        var harmony = new Harmony("ashtacore.putinthework.workskilllevels");
        harmony.Patch(original,
            postfix: new HarmonyMethod(postfix), transpiler: new HarmonyMethod(transpiler));

        try
        {
            var background = AccessTools.Method(typeof(WidgetsWork), "DrawWorkBoxBackground",
                [typeof(Rect), typeof(Pawn), typeof(WorkTypeDef)]);
            harmony.Patch(background, transpiler: new HarmonyMethod(typeof(WorkSkillOverlay), nameof(MovePassions)));
        }
        catch (Exception error)
        {
            Log.Warning($"[Put In The Work] Keeping vanilla passion icons. {error.Message}");
        }
    }

    private static IEnumerable<CodeInstruction> MovePassions(IEnumerable<CodeInstruction> instructions)
    {
        // Keep vanilla's passion selection and skip conditions. Only redirect the two flame draws.
        var code = new List<CodeInstruction>(instructions);
        var draw = typeof(GUI).GetMethod(nameof(GUI.DrawTexture), [typeof(Rect), typeof(Texture)]);
        int FindIcon(string name) => code.FindIndex(i => i.operand is FieldInfo field &&
            field.DeclaringType == typeof(WidgetsWork) && field.Name == name);
        int minor = FindIcon("PassionWorkboxMinorIcon");
        int major = FindIcon("PassionWorkboxMajorIcon");
        bool CanReplace(int index) => index >= 0 && index + 1 < code.Count &&
            draw != null && code[index + 1].Calls(draw);
        if (!CanReplace(minor) || !CanReplace(major))
        {
            Log.Warning("[Put In The Work] Unrecognized Work box background. Keeping vanilla passion icons.");
            return code;
        }

        code[minor].operand = AccessTools.Field(typeof(SkillUI), nameof(SkillUI.PassionMinorIcon));
        code[major].operand = AccessTools.Field(typeof(SkillUI), nameof(SkillUI.PassionMajorIcon));
        code[minor + 1].operand = code[major + 1].operand =
            AccessTools.Method(typeof(WorkSkillOverlay), nameof(DrawPassion));
        return code;
    }

    private static void DrawPassion(Rect corner, Texture icon)
    {
        // Vanilla supplies the lower-right quadrant. Mirror it and use the same margin as the level.
        corner.x -= corner.width + CornerOverhang;
        corner.y += CornerOverhang;
        Color previous = GUI.color;
        try
        {
            GUI.color = Color.white;
            GUI.DrawTexture(corner, icon);
        }
        finally
        {
            GUI.color = previous;
        }
    }

    private static IEnumerable<CodeInstruction> ResizePriority(IEnumerable<CodeInstruction> instructions)
    {
        // Only replace the numeric label in DrawWorkBoxFor. Keep its color and input handling intact.
        var code = new List<CodeInstruction>(instructions);
        MethodInfo? label = typeof(Widgets).GetMethod(nameof(Widgets.Label), [typeof(Rect), typeof(string)]);
        bool IsLabel(CodeInstruction instruction) => label != null && instruction.Calls(label);
        int index = code.FindIndex(IsLabel);
        if (index > 0 && index == code.FindLastIndex(IsLabel)
            && code[index - 1].operand is MethodInfo { Name: nameof(GenString.ToStringCached) })
        {
            code[index].operand = typeof(WorkSkillOverlay).GetMethod(nameof(DrawPriority),
                BindingFlags.Static | BindingFlags.NonPublic)!;
        }
        else
            Log.Warning("[Put In The Work] Unrecognized Work box layout. Keeping the original priority label.");
        return code;
    }

    private static void DrawPriority(Rect rect, string text)
    {
        priorityStyle ??= new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 16 };
        rect.x -= 1f;
        rect.y -= 1f;
        GUI.Label(rect, text, priorityStyle);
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
            fontSize = 11,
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
