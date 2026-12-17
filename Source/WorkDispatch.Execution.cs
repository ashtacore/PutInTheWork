using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace PutInTheWork;

public sealed partial class WorkDispatch
{
    internal Job? TryIssueDispatch(WorkGiver giver, Pawn worker, JobIssueParams request)
    {
        if (Mode == DispatchMode.Monitor || (giver.def != dispatchTend && giver.def != dispatchRefuel) ||
            request.maxDistToSquadFlag != 0 || !worker.IsFreeColonist || worker.jobs == null ||
            !DispatchRules.CanRequest(Mode, ordinary: true, worker.jobs.DeterminingNextJob,
                worker.CurJob != null, DispatchOrderProtected(worker)) ||
            !DispatchWorkerSafe(worker, allowBusy: false) || worker.carryTracker?.CarriedThing != null ||
            worker.health.hediffSet.InLabor(true) ||
            dispatchIssued.TryGetValue(worker, out var offered) && offered.IssuedAt == DispatchNow)
            return null;

        if (Mode == DispatchMode.Predict)
        {
            if (dispatchPending is not { } pending || pending.Worker != worker ||
                !DispatchRules.PendingIsValid(Mode, DispatchNow, pending.ExpiresAt, eligible: true))
                return null;

            var expected = pending.Need.Fuel == null ? dispatchTend : dispatchRefuel;
            return giver.def == expected ? DispatchCreate(pending.Need, worker, giver) : null;
        }

        foreach (var proposal in dispatchProposals)
        {
            if (proposal.Card.Kind != CardKind.Suggestion || proposal.Card.Worker != worker ||
                giver.def != (proposal.Need.Fuel == null ? dispatchTend : dispatchRefuel))
                continue;

            if (DispatchCreate(proposal.Need, worker, giver) is { } job)
                return job;
        }
        return null;
    }

    private Job? DispatchCreate(DispatchNeed need, Pawn worker, WorkGiver giver)
    {
        if (dispatchCooldowns.ContainsKey(need.Id) || dispatchActive.ContainsKey(need.Id) ||
            dispatchIssued.Values.Any(issued => issued.Need.Id == need.Id && issued.IssuedAt == DispatchNow) ||
            (need.Fuel != null && DispatchFuelCommitted(need.Fuel)) ||
            DispatchDemandBlocker(need, out var liveNeed) != null ||
            DispatchGiverFor(liveNeed, worker) is not { } scanner || scanner != giver ||
            !DispatchCanScan(liveNeed, worker, scanner))
            return null;

        Job? job = scanner.JobOnThing(worker, liveNeed.Target, forced: false);
        if (job == null)
            return null;
        if (job.playerForced || job.targetA.Thing != liveNeed.Target ||
            !DispatchExpectedJob(liveNeed.Fuel, worker, job))
        {
            JobMaker.ReturnToPool(job);
            return null;
        }

        job.workGiverDef = scanner.def;
        var card = DispatchCard(liveNeed, CardKind.Active, worker, "Dispatch job in progress.");
        dispatchIssued[worker] = new DispatchJob(liveNeed, worker, job, job.loadID, DispatchNow, card);
        return job;
    }

    private bool DispatchExpectedJob(ThingDef? fuel, Pawn worker, Job job)
    {
        if (fuel == null)
            return job.def == JobDefOf.TendPatient;

        if (job.def == JobDefOf.Refuel)
            return DispatchFuelSource(worker, job.targetB.Thing, fuel);
        return job.def == JobDefOf.RefuelAtomic && job.targetQueueB is { Count: > 0 } targets &&
            targets.All(target => DispatchFuelSource(worker, target.Thing, fuel));
    }

    private bool DispatchFuelSource(Pawn worker, Thing? source, ThingDef fuel) =>
        source is { Spawned: true, stackCount: > 0 } && source.Map == map && source.def == fuel &&
        !source.IsForbidden(worker) && source.Position.GetDangerFor(worker, map) != Danger.Deadly &&
        worker.CanReserveAndReach(source, PathEndMode.ClosestTouch, Danger.Some);

    internal void ConfirmDispatchStart(Pawn worker, Job? newJob)
    {
        if (dispatchPending?.Worker == worker && DispatchOrderProtected(worker))
            DispatchReleasePending("Accepted work withdrawn after a player order.");

        if (newJob == null || !dispatchIssued.TryGetValue(worker, out var issued) ||
            !DispatchRules.Owns(issued.Job, issued.LoadId, newJob, newJob.loadID))
        {
            if (dispatchPending is { } waiting && DispatchJobHandles(worker.CurJob, waiting.Need.Target))
                DispatchReleasePending("Vanilla work is already handling the accepted target.");
            return;
        }

        dispatchIssued.Remove(worker);
        if (issued.IssuedAt != DispatchNow || !DispatchStillOwns(issued) || newJob.playerForced)
        {
            DispatchSuppress(issued.Need.Id);
            if (dispatchPending?.Need.Id == issued.Need.Id)
                DispatchReleasePending("Vanilla could not start the accepted job. Check access and reservations.");
            else
                DispatchPublish();
            return;
        }

        dispatchActive[issued.Need.Id] = issued;
        dispatchProposals.RemoveAll(proposal => proposal.Need.Id == issued.Need.Id);
        if (dispatchPending?.Need.Id == issued.Need.Id)
            dispatchPending = null;
        DispatchPublish();
    }

    internal void ObserveDispatchEnd(Pawn worker, JobCondition condition)
    {
        if (worker.CurJob?.targetA.Thing is not { } target ||
            !dispatchActive.TryGetValue(target.thingIDNumber, out var active) ||
            active.Worker != worker || !DispatchStillOwns(active))
            return;

        dispatchActive.Remove(target.thingIDNumber);
        if (condition != JobCondition.Succeeded)
            DispatchSuppress(target.thingIDNumber);
        dispatchRefreshAt = 0;
        DispatchPublish();
    }

    private bool DispatchStillOwns(DispatchJob active) =>
        active.Worker.Spawned && active.Worker.Map == map &&
        active.Worker.CurJob is { } current && current.targetA.Thing == active.Need.Target &&
        DispatchRules.Owns(active.Job, active.LoadId, current, current.loadID);
}
