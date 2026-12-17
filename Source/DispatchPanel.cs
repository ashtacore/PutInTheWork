using System;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace PutInTheWork;

public sealed partial class WorkDispatch
{
    private const int PanelWindowId = 0x50495457;
    private const float PanelWidth = 490f;
    private const float PanelHeaderHeight = 36f;
    private const string PanelScope = "Bleeding care and direct refuel";
    private static readonly Color PanelBackground = new(0.10f, 0.13f, 0.16f);
    private static readonly Color PanelBorder = new(0.32f, 0.41f, 0.46f);
    private static readonly Color PanelMuted = new(0.68f, 0.75f, 0.79f);
    private static readonly Color PanelAccent = new(0.42f, 0.84f, 0.79f);
    private static readonly Color PanelPending = new(0.98f, 0.80f, 0.47f);
    private static readonly Color PanelDanger = new(1f, 0.62f, 0.56f);

    private enum PanelAction { None, Drag, Monitor, Predict, Auto, Toggle, Stop, Locate, Accept, Snooze, Previous, Next }
    private readonly record struct PanelHit(Rect Rect, PanelAction Action, WorkCard? Card);

    private readonly PanelHit[] panelHits = new PanelHit[12];
    private int panelHitCount;
    private Action? panelDraw;
    private Rect panelRect;
    private bool panelVisible;
    private bool panelPresented;
    private bool? panelCollapsed;
    private bool panelMoved;
    private Vector2 panelPosition;
    private Vector2 panelDragOffset;
    private int panelMouseButton = -1;
    private PanelHit panelPress;
    private Rect panelPressWindow;
    private DispatchMode panelMode;
    private WorkCard? panelCard;
    private WorkCard? panelBrowse;
    private WorkCard? panelActive;
    private WorkCard? panelPending;
    private bool panelCanBrowse;
    private bool panelExpanded;
    private string panelNotice = "";
    private string? panelTitleSource;
    private string panelTitle = "";
    private string? panelNoticeSource;
    private string panelNoticeLabel = "";
    private float panelTextWidth;

    public override void MapComponentOnGUI()
    {
        var windows = Find.WindowStack;
        panelVisible = Find.CurrentMap == map && map.IsPlayerHome && WorldRendererUtility.DrawingMap &&
            !Find.UIRoot.screenshotMode.FiltersCurrentEvent &&
            !windows.NonImmediateDialogWindowOpen && !windows.AnyWindowAbsorbingAllInput &&
            (Find.MainTabsRoot.OpenTab == null || Find.MainTabsRoot.OpenTab == MainButtonDefOf.Inspect);

        if (!panelVisible)
        {
            panelPresented = false;
            panelMouseButton = -1;
            panelPress = default;
            return;
        }

        var input = Event.current;
        if (input.type != EventType.Repaint)
            return;
        // Mouse-up outside an ImmediateWindow is delivered to another window.
        // Cancel on lost capture, never synthesize a click from the polled state.
        if (panelMouseButton >= 0 && (!Input.GetMouseButton(panelMouseButton) ||
            (panelPress.Action != PanelAction.Drag && !panelRect.Contains(input.mousePosition))))
        {
            panelMouseButton = -1;
            panelPress = default;
        }
        else if (panelPress.Action == PanelAction.Drag && panelMouseButton == 0)
        {
            panelMoved = true;
            panelPosition = input.mousePosition - panelDragOffset;
        }
        if (panelMouseButton < 0)
            PanelRefresh(panelPresented && panelRect.Contains(input.mousePosition));

        float width = Mathf.Max(1f, Mathf.Min(PanelWidth, UI.screenWidth - 24f));
        float height = PanelHeaderHeight + (panelExpanded ? (panelCard == null ? 46f : 120f) : 0f)
            + (panelNotice.Length == 0 ? 0f : 23f);
        float top = 92f;
        var bar = Find.ColonistBar;
        var portraits = bar.DrawLocs;
        if (portraits != null && portraits.Count != 0)
        {
            float portraitHeight = bar.Size.y;
            for (int i = 0; i < portraits.Count; i++)
                top = Mathf.Max(top, portraits[i].y + portraitHeight * 1.8f + 12f);
        }

        float left = UI.screenWidth >= 1000 ? 154f : 12f;
        float right = UI.screenWidth >= 850 ? 170f : 12f;
        float maxX = Mathf.Max(0f, UI.screenWidth - width - right);
        float screenBottom = Mathf.Max(0f, UI.screenHeight - height - 8f);
        float maxY = Mathf.Min(screenBottom, Mathf.Max(top, UI.screenHeight - height - 188f));
        var position = panelMoved ? panelPosition : new Vector2((UI.screenWidth - width) * 0.5f, top);
        panelRect = new Rect(Mathf.Clamp(position.x, Mathf.Min(left, maxX), maxX),
            Mathf.Clamp(position.y, Mathf.Min(top, maxY), maxY), width, height);
        windows.ImmediateWindow(PanelWindowId, panelRect, WindowLayer.GameUI,
            panelDraw ??= PanelDraw, doBackground: false, shadowAlpha: 0f);
    }

    private void PanelRefresh(bool hovered)
    {
        if (panelMode != Mode)
        {
            panelCollapsed = null;
            panelBrowse = null;
            hovered = false;
        }

        panelMode = Mode;
        var cards = Cards;
        var preferred = panelBrowse ?? (hovered ? panelCard : null);
        WorkCard? chosen = null;
        WorkCard? ranked = null;
        panelActive = null;
        panelPending = null;
        for (int i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            if (card.Kind == CardKind.Active)
                panelActive ??= card;
            else if (card.Kind == CardKind.Pending)
                panelPending ??= card;
            else if (ranked == null || (ranked.Kind == CardKind.Blocked && card.Kind == CardKind.Suggestion))
                ranked = card;

            if (preferred != null && PanelSameEntry(card, preferred))
                chosen = card;
        }

        if (panelBrowse != null)
            panelBrowse = chosen;
        panelCard = chosen ?? panelPending ?? panelActive ?? ranked;
        if (panelCard?.Kind == CardKind.Active)
            panelActive = panelCard;
        if (panelCard?.Kind == CardKind.Pending)
            panelPending = panelCard;

        panelCanBrowse = cards.Count > 1;
        panelExpanded = !(panelCollapsed ?? (panelMode == DispatchMode.Monitor || panelCard == null));
        panelNotice = Notice;
    }

    private static bool PanelSameEntry(WorkCard card, WorkCard other) =>
        card.Id == other.Id && card.Kind == other.Kind &&
        ReferenceEquals(card.Worker, other.Worker) && ReferenceEquals(card.Target, other.Target);

    // ImmediateWindow delivers pointer events in window-local coordinates.
    private void PanelHandlePointer(Event input)
    {
        var local = input.mousePosition;
        bool inside = new Rect(0, 0, panelRect.width, panelRect.height).Contains(local);
        if (!inside && panelMouseButton < 0)
            return;

        switch (input.type)
        {
            case EventType.MouseDown when inside || panelMouseButton >= 0:
                if (inside)
                {
                    panelMouseButton = input.button;
                    panelPress = default;
                    if (input.button == 0)
                    {
                        for (int i = 0; i < panelHitCount; i++)
                        {
                            if (!panelHits[i].Rect.Contains(local))
                                continue;
                            panelPress = panelHits[i];
                            panelPressWindow = panelRect;
                            panelDragOffset = local;
                            break;
                        }
                    }
                }
                input.Use();
                break;
            case EventType.MouseDrag when panelMouseButton >= 0:
                if (panelPress.Action == PanelAction.Drag)
                {
                    panelMoved = true;
                    panelPosition = panelRect.position + local - panelDragOffset;
                }
                input.Use();
                break;
            case EventType.MouseUp when inside || panelMouseButton >= 0:
                int button = input.button;
                input.Use();
                if (button == panelMouseButton)
                {
                    var press = panelPress;
                    panelMouseButton = -1;
                    panelPress = default;
                    if (panelPressWindow.Equals(panelRect) && press.Rect.Contains(local))
                        PanelInvoke(press);
                }
                break;
            case EventType.ScrollWheel when inside || panelMouseButton >= 0:
                input.Use();
                break;
        }
    }

    private void PanelInvoke(PanelHit hit)
    {
        switch (hit.Action)
        {
            case PanelAction.Monitor: SetMode(DispatchMode.Monitor); return;
            case PanelAction.Predict: SetMode(DispatchMode.Predict); return;
            case PanelAction.Auto: SetMode(DispatchMode.Auto); return;
            case PanelAction.Toggle: panelCollapsed = panelExpanded; return;
        }

        var card = hit.Card;
        if (card == null || Mode != panelMode)
            return;

        // Never substitute a new snapshot for the card the player saw on mouse-down.
        var cards = Cards;
        for (int i = 0; i < cards.Count; i++)
        {
            if (!ReferenceEquals(cards[i], card))
                continue;

            switch (hit.Action)
            {
                case PanelAction.Previous:
                case PanelAction.Next:
                    int step = hit.Action == PanelAction.Previous ? -1 : 1;
                    panelBrowse = cards[(i + step + cards.Count) % cards.Count];
                    break;
                case PanelAction.Locate when card.Target.Spawned && card.Target.Map == map:
                    CameraJumper.TryJump(card.Target);
                    break;
                case PanelAction.Accept when Mode == DispatchMode.Predict && card.Kind == CardKind.Suggestion:
                    Accept(card);
                    var updated = Cards;
                    for (int j = 0; j < updated.Count; j++)
                    {
                        if (updated[j].Id == card.Id && updated[j].Kind == CardKind.Pending)
                        {
                            panelBrowse = updated[j];
                            break;
                        }
                    }
                    break;
                case PanelAction.Snooze when card.Kind is CardKind.Suggestion or CardKind.Blocked:
                    Snooze(card);
                    break;
                case PanelAction.Stop when card.Kind is CardKind.Active or CardKind.Pending:
                    Stop(card);
                    break;
            }
            return;
        }
        DispatchFeedback("That card changed. Review the current suggestion.");
    }

    private void PanelDraw()
    {
        if (!panelVisible)
            return;
        if (Event.current.type != EventType.Repaint)
        {
            if (panelPresented)
                PanelHandlePointer(Event.current);
            return;
        }

        panelPresented = true;
        panelHitCount = 0;
        var oldFont = Text.Font;
        var oldAnchor = Text.Anchor;
        var oldWrap = Text.WordWrap;
        var oldColor = GUI.color;
        try
        {
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleLeft;
            Text.WordWrap = false;
            GUI.color = Color.white;
            Widgets.DrawBoxSolidWithOutline(new Rect(0f, 0f, panelRect.width, panelRect.height),
                PanelBackground, PanelBorder, 1);
            float width = panelRect.width - 20f;
            PanelButton(PanelSlot(0f, 112f, width), "≡  Dispatch", "Drag to move. " + PanelScope + ".",
                PanelAction.Drag);
            PanelButton(PanelSlot(112f, 68f, width), "Monitor", "Watch active dispatch work. Changing modes clears accepted work still waiting to start.",
                PanelAction.Monitor, selected: panelMode == DispatchMode.Monitor);
            PanelButton(PanelSlot(180f, 67f, width), "Predict", "Review ranked suggestions. Accept queues work for the worker's next natural work request.",
                PanelAction.Predict, selected: panelMode == DispatchMode.Predict);
            PanelButton(PanelSlot(247f, 79f, width), "Full Auto", "Automatically tend bleeding patients and refuel devices when eligible. Stop stays available in every mode.",
                PanelAction.Auto, selected: panelMode == DispatchMode.Auto);
            PanelButton(PanelSlot(326f, 30f, width), panelExpanded ? "−" : "+",
                panelExpanded ? "Collapse details" : "Expand details", PanelAction.Toggle);
            if (panelActive is { } active)
                PanelButton(PanelSlot(356f, 53f, width), "Stop", active.Title, PanelAction.Stop, active, accent: PanelDanger);
            if (panelPending is { } pending)
                PanelButton(PanelSlot(409f, 61f, width), "Cancel", pending.Title, PanelAction.Stop, pending, accent: PanelPending);
            if (!panelExpanded && panelActive == null && panelPending == null)
            {
                var status = PanelSlot(356f, 114f, width);
                PanelLabel(status, panelCard == null ? "No action" : "Cards ready", PanelMuted);
                TooltipHandler.TipRegion(status, PanelScope);
            }

            if (panelTextWidth != width)
            {
                panelTextWidth = width;
                panelTitleSource = null;
                panelNoticeSource = null;
            }
            if (panelExpanded)
                PanelDrawDetails(width);
            if (panelNotice.Length != 0)
            {
                var rect = new Rect(10f, panelRect.height - 24f, width, 21f);
                PanelLabel(rect, PanelFit(rect, panelNotice, ref panelNoticeSource, ref panelNoticeLabel), PanelPending);
                TooltipHandler.TipRegion(rect, panelNotice);
            }
        }
        finally
        {
            Text.Font = oldFont;
            Text.Anchor = oldAnchor;
            Text.WordWrap = oldWrap;
            GUI.color = oldColor;
        }
    }

    private static Rect PanelSlot(float x, float size, float width) =>
        new(10f + x * width / 470f, 6f, Mathf.Max(1f, size * width / 470f - 4f), 24f);

    private void PanelDrawDetails(float width)
    {
        Widgets.DrawBoxSolid(new Rect(10f, PanelHeaderHeight, width, 1f), PanelBorder);
        if (panelCard is not { } card)
        {
            PanelLabel(new Rect(10f, 39f, width, 21f),
                panelMode == DispatchMode.Monitor ? "No active dispatch work" : "No dispatch action available", Color.white);
            PanelLabel(new Rect(10f, 59f, width, 18f), PanelScope, PanelMuted);
            return;
        }

        var (status, accent) = card.Kind switch
        {
            CardKind.Active => ("ACTIVE · IN PROGRESS", PanelAccent),
            CardKind.Pending => ("ACCEPTED · WAITING FOR WORK", PanelPending),
            CardKind.Blocked => ("BLOCKED", PanelDanger),
            _ => (panelMode == DispatchMode.Auto ? "AUTO · ELIGIBLE" : "SUGGESTED", PanelAccent)
        };
        var titleRect = new Rect(10f, 58f, width, 23f);
        var detailRect = new Rect(10f, 82f, width, 37f);
        PanelLabel(new Rect(10f, 38f, width, 19f), status, accent);
        PanelLabel(titleRect, PanelFit(titleRect, card.Title, ref panelTitleSource, ref panelTitle), Color.white);
        TooltipHandler.TipRegion(titleRect, card.Title);
        Text.Anchor = TextAnchor.UpperLeft;
        Text.WordWrap = true;
        GUI.BeginGroup(detailRect);
        try
        {
            PanelLabel(new Rect(0f, 0f, detailRect.width, detailRect.height), card.Detail, PanelMuted);
        }
        finally
        {
            GUI.EndGroup();
        }
        TooltipHandler.TipRegion(detailRect, card.Detail);
        Text.WordWrap = false;
        Text.Anchor = TextAnchor.MiddleLeft;

        float slot = width / 5f;
        PanelButton(new Rect(10f, 124f, slot - 4f, 25f), "Previous", "Previous dispatch card",
            PanelAction.Previous, card, enabled: panelCanBrowse);
        PanelButton(new Rect(10f + slot, 124f, slot - 4f, 25f), "Next", "Next dispatch card",
            PanelAction.Next, card, enabled: panelCanBrowse);
        PanelButton(new Rect(10f + 2f * slot, 124f, slot - 4f, 25f), "Locate", "Center the map on the target",
            PanelAction.Locate, card, enabled: card.Target.Spawned && card.Target.Map == map);
        if (card.Kind is CardKind.Suggestion or CardKind.Blocked)
            PanelButton(new Rect(10f + 3f * slot, 124f, slot - 4f, 25f), "Snooze", "Temporarily hide this target",
                PanelAction.Snooze, card);
        if (card.Kind == CardKind.Suggestion && panelMode == DispatchMode.Predict)
            PanelButton(new Rect(10f + 4f * slot, 124f, slot, 25f), "Accept",
                panelPending == null ? "Queue for the next natural work request" : "Cancel the waiting order to accept another",
                PanelAction.Accept, card, enabled: panelPending == null, accent: PanelAccent);
    }

    private static string PanelFit(Rect rect, string source, ref string? previous, ref string label)
    {
        if (previous != source)
        {
            previous = source;
            label = Text.ClampTextWithEllipsis(rect, source);
        }
        return label;
    }

    private static void PanelLabel(Rect rect, string label, Color color)
    {
        GUI.color = color;
        Widgets.Label(rect, label);
        GUI.color = Color.white;
    }

    private void PanelButton(Rect rect, string label, string tooltip, PanelAction action, WorkCard? card = null,
        bool selected = false, bool enabled = true, Color? accent = null)
    {
        bool hovered = Mouse.IsOver(rect);
        bool pressed = panelMouseButton == 0 && panelPress.Action == action && panelPress.Rect.Equals(rect);
        var color = accent ?? (selected ? PanelAccent : Color.white);
        Color fill = selected || pressed ? new Color(0.16f, 0.32f, 0.32f) :
            hovered && enabled ? new Color(0.22f, 0.29f, 0.34f) : new Color(0.15f, 0.19f, 0.23f);
        Widgets.DrawBoxSolidWithOutline(rect, fill, enabled && (selected || accent.HasValue) ? color : PanelBorder, 1);
        Text.Anchor = TextAnchor.MiddleCenter;
        PanelLabel(rect, label, enabled ? color : PanelMuted);
        Text.Anchor = TextAnchor.MiddleLeft;
        TooltipHandler.TipRegion(rect, tooltip);
        if (enabled && !selected)
            panelHits[panelHitCount++] = new PanelHit(rect, action, card);
    }
}
