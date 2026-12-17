using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace PutInTheWork;

internal enum CardKind { Suggestion, Blocked, Pending, Active }

internal sealed record WorkCard(int Id, CardKind Kind, Pawn? Worker, Thing Target, string Title, string Detail);

public sealed partial class WorkDispatch : MapComponent
{
    private const int DispatchRefreshTicks = 120;
    private const int DispatchPendingTicks = 1250;
    private const int DispatchCooldownTicks = Forecast.TicksPerHour;
    private const int DispatchTargetLimit = 12;
    private const int DispatchWorkerLimit = 64;
    private const int DispatchChecksPerTarget = 8;

    private DispatchMode dispatchMode;
    private int dispatchRefreshAt;
    private int dispatchNoticeUntil;
    private string dispatchNotice = "";
    private readonly Dictionary<int, int> dispatchCooldowns = new();
    private readonly Dictionary<int, DispatchJob> dispatchActive = new();
    private readonly Dictionary<Pawn, DispatchJob> dispatchIssued = new();
    private readonly List<DispatchProposal> dispatchProposals = new();
    private DispatchPending? dispatchPending;
    private WorkCard[] dispatchCards = [];

    public WorkDispatch(Map map) : base(map) { }

    internal DispatchMode Mode => dispatchMode;
    internal IReadOnlyList<WorkCard> Cards => dispatchCards;
    internal string Notice => Mode != DispatchMode.Monitor && WorkDispatchHook.Failure is { } failure
        ? failure : DispatchNow < dispatchNoticeUntil ? dispatchNotice : "";

    private static int DispatchNow => Find.TickManager.TicksGame;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref dispatchMode, "workDispatchMode", DispatchMode.Monitor);
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            if (dispatchMode is not (DispatchMode.Monitor or DispatchMode.Predict or DispatchMode.Auto))
                dispatchMode = DispatchMode.Monitor;
            dispatchPending = null;
            dispatchActive.Clear();
            dispatchIssued.Clear();
            dispatchCooldowns.Clear();
            dispatchProposals.Clear();
            dispatchCards = [];
            dispatchRefreshAt = 0;
            dispatchNoticeUntil = 0;
        }
    }

    internal void SetMode(DispatchMode mode)
    {
        if (!map.IsPlayerHome || mode == Mode ||
            mode is not (DispatchMode.Monitor or DispatchMode.Predict or DispatchMode.Auto))
            return;
        if (dispatchPending != null)
            DispatchFeedback("Accepted work withdrawn after the mode change.");
        dispatchMode = mode;
        dispatchPending = null;
        dispatchIssued.Clear();
        dispatchProposals.Clear();
        DispatchPublish();
        dispatchRefreshAt = 0;
    }

    public override void MapComponentTick()
    {
        if (!map.IsPlayerHome)
            return;

        int now = DispatchNow;
        if (Mode == DispatchMode.Monitor && dispatchActive.Count == 0 && dispatchCooldowns.Count == 0)
            return;
        if (dispatchPending is { } pending &&
            !DispatchRules.PendingIsValid(Mode, now, pending.ExpiresAt,
                DispatchWorkerSafe(pending.Worker, allowBusy: true)))
            DispatchReleasePending(now >= pending.ExpiresAt
                ? "Accepted work expired while waiting for ordinary work."
                : "Accepted work withdrawn because the worker is unavailable.");

        if (now < dispatchRefreshAt)
            return;

        dispatchRefreshAt = now + DispatchRefreshTicks;
        foreach (int id in dispatchCooldowns.Keys.ToArray())
            if (dispatchCooldowns[id] <= now)
                dispatchCooldowns.Remove(id);
        foreach (Pawn pawn in dispatchIssued.Keys.ToArray())
            if (dispatchIssued[pawn].IssuedAt != now)
                dispatchIssued.Remove(pawn);
        foreach (int id in dispatchActive.Keys.ToArray())
            if (!DispatchStillOwns(dispatchActive[id]))
                dispatchActive.Remove(id);

        if (dispatchPending is { } waiting && !DispatchCanDo(waiting.Need, waiting.Worker))
            DispatchReleasePending("Accepted work is no longer eligible or is already being handled.");

        dispatchProposals.Clear();
        if (Mode != DispatchMode.Monitor)
            DispatchPlan(now);
        DispatchPublish();
    }

    internal void Accept(WorkCard card)
    {
        if (Mode != DispatchMode.Predict || !map.IsPlayerHome || WorkDispatchHook.Failure != null)
            return;
        var proposal = dispatchProposals.Find(p => ReferenceEquals(p.Card, card));
        if (proposal == null || card is not { Kind: CardKind.Suggestion, Worker: { } worker } ||
            !DispatchCanDo(proposal.Need, worker))
        {
            DispatchFeedback("That suggestion changed. Choose a current suggestion.");
            dispatchRefreshAt = 0;
            return;
        }

        if (dispatchPending != null)
        {
            DispatchFeedback("Withdraw the waiting order before accepting another.");
            return;
        }

        var waiting = DispatchCard(proposal.Need, CardKind.Pending, worker,
            "Accepted. Waiting for this pawn’s next eligible ordinary work request.");
        dispatchPending = new DispatchPending(proposal.Need, worker, waiting, DispatchNow + DispatchPendingTicks);
        dispatchProposals.Remove(proposal);
        DispatchPublish();
    }

    internal void Snooze(WorkCard card)
    {
        if (Mode == DispatchMode.Monitor ||
            !dispatchProposals.Exists(p => ReferenceEquals(p.Card, card)))
            return;

        DispatchSuppress(card.Id);
        DispatchFeedback($"Snoozed {card.Target.LabelShort} for one game hour.");
        DispatchPublish();
    }

    internal void Stop(WorkCard card)
    {
        if (dispatchPending is { } waiting && ReferenceEquals(waiting.Card, card))
        {
            DispatchSuppress(card.Id);
            DispatchReleasePending("Accepted work withdrawn and target snoozed.");
            return;
        }
        if (!dispatchActive.TryGetValue(card.Id, out var active) || !ReferenceEquals(active.Card, card))
            return;
        if (!DispatchStillOwns(active) || active.Job.playerForced)
        {
            dispatchActive.Remove(card.Id);
            DispatchFeedback("That dispatch job has already ended or changed.");
            DispatchPublish();
            return;
        }

        DispatchSuppress(card.Id);
        dispatchActive.Remove(card.Id);
        active.Worker.jobs.EndCurrentJob(JobCondition.InterruptForced, startNewJob: false);
        DispatchFeedback($"Stopped dispatch for {card.Target.LabelShort}. Target snoozed for one game hour.");
        DispatchPublish();
    }

    private void DispatchFeedback(string message)
    {
        dispatchNotice = message;
        dispatchNoticeUntil = DispatchNow + DispatchPendingTicks;
    }

    private void DispatchSuppress(int id)
    {
        dispatchCooldowns[id] = DispatchNow + DispatchCooldownTicks;
        dispatchProposals.RemoveAll(p => p.Card.Id == id);
    }

    private void DispatchReleasePending(string message)
    {
        dispatchPending = null;
        dispatchRefreshAt = 0;
        DispatchFeedback(message);
        DispatchPublish();
    }

    private void DispatchPublish()
    {
        var cards = new List<WorkCard>();
        foreach (var active in dispatchActive.Values.OrderBy(a => a.Card.Id))
            cards.Add(active.Card);
        if (dispatchPending is { } waiting)
            cards.Add(waiting.Card);
        foreach (var proposal in dispatchProposals)
            if (!dispatchActive.ContainsKey(proposal.Card.Id) && dispatchPending?.Card.Id != proposal.Card.Id)
                cards.Add(proposal.Card);
        dispatchCards = cards.ToArray();
    }

    private sealed record DispatchProposal(DispatchNeed Need, WorkCard Card);
    private sealed record DispatchPending(DispatchNeed Need, Pawn Worker, WorkCard Card, int ExpiresAt);
    private sealed record DispatchJob(DispatchNeed Need, Pawn Worker, Job Job, int LoadId, int IssuedAt, WorkCard Card);
    private readonly record struct DispatchNeed(Thing Target, ThingDef? Fuel, double Hours)
    {
        internal int Id => Target.thingIDNumber;
    }
}
