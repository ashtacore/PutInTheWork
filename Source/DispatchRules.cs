using System;

namespace PutInTheWork;

internal enum DispatchMode { Monitor, Predict, Auto }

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
