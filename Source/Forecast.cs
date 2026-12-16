using System;
using System.Collections.Generic;
using System.Linq;

namespace PutInTheWork;

internal static class Forecast
{
    internal const int TicksPerHour = 2500;
    internal const double HorizonDays = 1;

    internal static double DailyLoss(double nominal, bool running, double rain) =>
        (running ? nominal : 0) + rain;

    internal static bool HasTimedWorkRate(string defName) =>
        defName is "FueledStove" or "FueledSmithy";

    internal static int? BleedingDeadline(int vanillaTicks) =>
        vanillaTicks == int.MaxValue ? null : Math.Max(0, vanillaTicks);

    internal static double HoursUntilEmpty(double usableFuel, double burnPerDay) =>
        burnPerDay > 0 ? 24 * usableFuel / burnPerDay : double.PositiveInfinity;

    internal static FuelProjection[] Allocate(IEnumerable<FuelDemand> devices, long stock)
    {
        var results = new List<FuelProjection>();
        foreach (var device in devices.OrderBy(d => HoursUntilEmpty(d.UsableFuel, d.BurnPerDay))
                     .ThenBy(d => d.Id))
        {
            double hours = HoursUntilEmpty(device.UsableFuel, device.BurnPerDay);
            double deficit = Math.Max(0, device.BurnPerDay * HorizonDays - device.UsableFuel);
            long needed = (long)Math.Ceiling(deficit / device.FuelPerItem);
            long allocated = Math.Min(needed, stock);
            stock -= allocated;
            results.Add(new FuelProjection(device.Id, hours, needed, allocated));
        }

        return results.ToArray();
    }
}

internal readonly record struct FuelDemand(int Id, double UsableFuel, double BurnPerDay, double FuelPerItem);

internal readonly record struct FuelProjection(int Id, double Hours, long Needed, long Allocated)
{
    internal long Shortfall => Needed - Allocated;
}
