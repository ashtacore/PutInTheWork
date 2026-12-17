using System;
using System.Collections.Generic;

namespace PutInTheWork;

internal static class WorkSkillLevel
{
    internal static int? Average<TRecord, TSkill>(List<TRecord>? records, List<TSkill>? relevantSkills,
        Func<TRecord, TSkill> skillOf, Func<TRecord, int> levelOf)
    {
        if (records is null || relevantSkills is not { Count: > 0 })
            return null;

        int total = 0;
        int count = 0;
        foreach (TRecord record in records)
        {
            if (record is null || !relevantSkills.Contains(skillOf(record)))
                continue;

            total += levelOf(record);
            count++;
        }

        return count == 0 ? null : (int)Math.Round((double)total / count);
    }
}
