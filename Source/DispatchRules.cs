using System;
using System.Collections.Generic;

namespace PutInTheWork;

internal enum DispatchMode { Monitor, Predict, Auto }

// Revisit successful targets each refresh. Defer failed path searches until
// the remaining candidates have also had a turn, retaining deadline order.
internal sealed class DispatchScan(int limit)
{
    private readonly HashSet<int> failed = new();
    private int remaining;
    private bool deferred;

    internal void Begin()
    {
        if (!deferred)
            failed.Clear();
        deferred = false;
        remaining = limit;
    }

    internal bool TryCheck(int id)
    {
        if (failed.Contains(id))
            return false;
        if (remaining == 0)
        {
            deferred = true;
            return false;
        }
        remaining--;
        return true;
    }

    internal void Failed(int id) => failed.Add(id);
}

internal static class DispatchRules
{
    internal static bool CanRequest(DispatchMode mode, bool ordinary, bool natural, bool busy,
        bool protectedWork) => mode != DispatchMode.Monitor && ordinary && natural && !busy && !protectedWork;

    internal static bool PendingIsValid(DispatchMode mode, int now, int expiresAt, bool eligible) =>
        mode == DispatchMode.Predict && now < expiresAt && eligible;

    internal static bool Owns<T>(T issued, int issuedId, T? current, int currentId) where T : class =>
        ReferenceEquals(issued, current) && issuedId == currentId;

    internal static bool FuelDue(double hours) => hours >= 0 && hours < 24;

    internal static (bool Fuel, double Deadline, int Id) Rank(bool fuel, double deadline, int id) =>
        (fuel, deadline, id);

    internal static (bool Busy, int Distance, int Id) RankWorker(bool busy, int distance, int id) =>
        (busy, distance, id);
}
