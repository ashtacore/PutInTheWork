using System;
using System.Collections.Generic;

namespace PutInTheWork;

internal enum WorkRoleStatus { Enabled, Off, Incapable, NoWorkSettings }

internal static class WorkRoles
{
    private static readonly (string Name, string Giver, bool Optional)[] roles =
    [
        ("Emergency tending", "DoctorTendEmergency", false),
        ("Ordinary tending", "DoctorTendToHumanlikes", false),
        ("Rescue to bed", "DoctorRescue", false),
        ("Rescue to bed (separate role)", "FSFDoctorRescue", true),
        ("Rescue to bed (fire response)", "FSFFirefighterRescue", true),
        ("Rescue across levels", "FSFMF_RescueDownedAcrossLevel", true),
        ("Feed patients", "DoctorFeedHumanlikes", false),
        ("Human surgery", "DoBillsMedicalHumanOperation", false),
        ("Refuel buildings", "Refuel", false),
        ("Haul to storage", "HaulGeneral", false),
        ("Cut designated plants", "PlantsCut", false),
        ("Finish construction frames", "ConstructFinishFrames", false),
        ("Deconstruct designated buildings", "Deconstruct", false)
    ];

    internal static IEnumerable<ResolvedWorkRole<TGiver, TCategory>> Resolve<TGiver, TCategory>(
        Func<string, TGiver?> findGiver, Func<TGiver, TCategory?> getCategory)
        where TGiver : class
        where TCategory : class
    {
        foreach (var (name, giverName, optional) in roles)
        {
            TGiver? giver = findGiver(giverName);
            if (giver != null || !optional)
                yield return new ResolvedWorkRole<TGiver, TCategory>(
                    name, giverName, giver, giver is null ? null : getCategory(giver));
        }
    }

    internal static WorkRoleStatus Status(bool? workActive, bool incapable) => (workActive, incapable) switch
    {
        (_, true) => WorkRoleStatus.Incapable,
        (true, false) => WorkRoleStatus.Enabled,
        (false, false) => WorkRoleStatus.Off,
        _ => WorkRoleStatus.NoWorkSettings
    };
}

internal sealed record ResolvedWorkRole<TGiver, TCategory>(string Name, string GiverName, TGiver? Giver,
    TCategory? Category) where TGiver : class where TCategory : class;
