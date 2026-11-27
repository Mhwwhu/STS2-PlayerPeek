using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Audio.Debug;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Cards;
using MegaCrit.Sts2.Core.Rooms;

namespace PlayerPeek;

/// <summary>
/// 悬停队友时在屏幕角落弹出的小型手牌预览。
///
/// 数据：直接读 PlayerCombatState.Hand（联机时远端手牌在本地是有同步的 CardModel 的）。
///
/// 实时性有两层：
///  1) 事件：CardPile.CardAdded / CardRemoved / ContentsChanged，同一帧内合并成一次 diff；
///  2) 兜底：0.2s 轮询逐张比对 CardModel 引用与顺序，事件被 silent 掉、或顺序被外部改动时也能纠正。
///
/// 语义（离场/入场按牌的去向区分，动画各不相同）：
///  离场 - 弃牌/打出（去 Discard/Play 堆）→ 朝左下飞出并淡出
///        - 消耗（去 Exhaust 堆）→ 上飘 + 变暗 + 缩小
///        - 变化旧卡（已不属于任何牌堆）→ 原地缩小消失
///  入场 - 抽牌/添加/变化新卡 → 淡入 + 弹出
///        - 打出后回到手牌（短时间内同一个 CardModel 又出现，通常在队伍最右侧）→ 从左上滑回 + 淡入
///
/// 外观：只有卡牌 + 一行描边标题，没有底板/边框。
/// </summary>
internal static class HandPreviewOverlay
{
    private const string CardScenePath = "res://scenes/cards/card.tscn";
    private const float CardScale = 0.32f;
    private const float CardWidth = 300f;
    private const float CardHeight = 422f;
    private const float OverlapRatio = 0.62f;   // 相邻卡牌的水平间距占卡宽的比例

    private const float HideCheckDelay = 0.25f;
    private const float PollInterval = 0.2f;
    private const double ReturnWindowMs = 2500.0;   // 同一张牌离开后多久内回来算“回手”
    private const int VisualRefreshEveryTicks = 5;  // 每 5 次轮询（约 1s）刷一次卡面数据

    private const float MoveDuration = 0.18f;
    private const float PopDuration = 0.16f;
    private const float OutDuration = 0.20f;
    private const float ReturnDuration = 0.22f;

    /// <summary>离场动画的语义分类。</summary>
    private enum ExitKind
    {
        Fade,       // 去向不明（洗回牌库等）
        Discard,    // 弃牌 / 打出
        Exhaust,    // 消耗
        Transform,  // 变化：旧卡直接消失
    }

    private sealed class Entry
    {
        public CardModel Model;
        public NCard Node;
        public Control Slot;
        public Tween MoveTween;
        public Tween PopTween;
        public bool PendingReturn;
    }

    private sealed class LeftRecord
    {
        public CardModel Model;
        public double Time;
        public bool Returned;
    }

    private static readonly List<Entry> Entries = new List<Entry>();
    private static readonly List<LeftRecord> LeftRecords = new List<LeftRecord>();

    private static Control _root;
    private static Control _anchor;
    private static Control _cardArea;
    private static Label _header;
    private static Label _emptyLabel;
    private static Timer _hideTimer;
    private static Timer _pollTimer;
    private static Player _player;
    private static CardPile _pile;
    private static PackedScene _cardScene;

    private static bool _refreshQueued;
    private static int _pollTick;

    public static void Show(Player player, Control anchor)
    {
        ConfigBootstrap.TryInit();

        if (!FeatureFlags.Active || !FeatureFlags.ShowHandOnHover)
        {
            return;
        }

        if (player == null || anchor == null || !GodotObject.IsInstanceValid(anchor))
        {
            return;
        }

        // 队友才有意义；自己的手牌本来就在屏幕上
        if (LocalContext.IsMe(player))
        {
            return;
        }

        if (!CombatManager.Instance.IsInProgress && player.PlayerCombatState == null)
        {
            return;
        }

        if (_root != null && GodotObject.IsInstanceValid(_root) && ReferenceEquals(_player, player))
        {
            _anchor = anchor;
            Reposition();
            return;
        }

        Hide();
        Build(player, anchor);
    }

    private static void Build(Player player, Control anchor)
    {
        var globalUi = NRun.Instance?.GlobalUi;
        if (globalUi == null)
        {
            return;
        }

        var combat = player.PlayerCombatState;
        if (combat == null)
        {
            return;
        }

        var root = new Control
        {
            Name = "PlayerPeekHandPreview",
            MouseFilter = Control.MouseFilterEnum.Pass,
        };
        globalUi.AddChild(root);
        root.ZIndex = 60;

        var column = new VBoxContainer { Name = "HandColumn", MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 4);
        root.AddChild(column);

        _header = UiKit.MakeOutlinedLabel(
            $"{PlayerUtil.GetDisplayName(player)} · 手牌 {combat.Hand.Cards.Count}", 18, StsColors.cream);
        column.AddChild(_header);

        // 纯 Control 承载卡牌：位置由我们手动控制，便于做移动/增删动画
        _cardArea = new Control
        {
            Name = "CardArea",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        column.AddChild(_cardArea);

        _emptyLabel = UiKit.MakeOutlinedLabel("(空)", 18, StsColors.gray);
        _emptyLabel.Visible = false;
        _emptyLabel.Position = Vector2.Zero;
        _cardArea.AddChild(_emptyLabel);

        _root = root;
        _anchor = anchor;
        _player = player;
        _pile = combat.Hand;
        Entries.Clear();
        LeftRecords.Clear();
        _cardScene = null;
        _pollTick = 0;

        try
        {
            _cardScene = PreloadManager.Cache.GetScene(CardScenePath);
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "cannot load card scene: " + e.Message);
        }

        Subscribe();

        _hideTimer = new Timer
        {
            OneShot = true,
            WaitTime = HideCheckDelay,
            Autostart = false,
        };
        root.AddChild(_hideTimer);
        _hideTimer.Timeout += OnHideCheck;

        _pollTimer = new Timer
        {
            OneShot = false,
            WaitTime = PollInterval,
            Autostart = true,
        };
        root.AddChild(_pollTimer);
        _pollTimer.Timeout += OnPoll;

        Refresh(animate: false);
        Callable.From(SyncSize).CallDeferred();

        Log.Info(ModEntry.LogPrefix + "hand preview: " + PlayerUtil.GetDisplayName(player) +
                 " (" + combat.Hand.Cards.Count + " cards)");
    }

    // ---------- 订阅 / 退订 ----------

    private static void Subscribe()
    {
        if (_pile == null)
        {
            return;
        }

        _pile.CardAdded += OnPileCardAdded;
        _pile.CardRemoved += OnPileCardRemoved;
        _pile.ContentsChanged += OnPileContentsChanged;

        try
        {
            if (CombatManager.Instance != null)
            {
                CombatManager.Instance.CombatEnded += OnCombatEnded;
            }
        }
        catch
        {
            // 忽略
        }
    }

    private static void Unsubscribe()
    {
        if (_pile != null)
        {
            try
            {
                _pile.CardAdded -= OnPileCardAdded;
                _pile.CardRemoved -= OnPileCardRemoved;
                _pile.ContentsChanged -= OnPileContentsChanged;
            }
            catch
            {
                // 牌堆对象可能已经失效
            }
        }

        try
        {
            if (CombatManager.Instance != null)
            {
                CombatManager.Instance.CombatEnded -= OnCombatEnded;
            }
        }
        catch
        {
            // 忽略
        }
    }

    private static void OnPileCardAdded(CardModel card)
    {
        // 短时间内离开又回来 = 打出后回到手牌（或类似的回手效果）
        LeftRecord record = FindRecord(card);
        if (record != null && !record.Returned)
        {
            record.Returned = true;
            record.Time = NowMs();
        }

        QueueRefresh();
    }

    private static void OnPileCardRemoved(CardModel card)
    {
        // 此刻卡牌已经从手牌移除，还不知道去向；先只记录“离开时间”，去向在 Refresh 时按 card.Pile 判断
        LeftRecord record = FindRecord(card);
        if (record == null)
        {
            LeftRecords.Add(new LeftRecord { Model = card, Time = NowMs(), Returned = false });
        }
        else
        {
            record.Time = NowMs();
            record.Returned = false;
        }

        QueueRefresh();
    }

    private static void OnPileContentsChanged()
    {
        QueueRefresh();
    }

    private static void OnCombatEnded(CombatRoom _)
    {
        Hide();
    }

    private static void OnPoll()
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
        {
            return;
        }

        // 战斗结束 / 牌堆被替换（换战斗、读档）
        var combat = _player?.PlayerCombatState;
        if (combat == null || !ReferenceEquals(combat.Hand, _pile))
        {
            Hide();
            return;
        }

        _pollTick++;

        if (HasDrifted())
        {
            Refresh(animate: true);
            return;
        }

        // 手牌内容没变，但卡面可能变了（例如手牌里被升级/附魔），定期重刷视觉
        if (_pollTick % VisualRefreshEveryTicks == 0)
        {
            RefreshCardVisuals();
        }
    }

    /// <summary>和当前真实手牌逐张比对，判断是否需要刷新。</summary>
    private static bool HasDrifted()
    {
        var cards = _pile?.Cards;
        if (cards == null)
        {
            return false;
        }

        if (cards.Count != Entries.Count)
        {
            return true;
        }

        for (int i = 0; i < cards.Count; i++)
        {
            if (!ReferenceEquals(cards[i], Entries[i].Model))
            {
                return true;
            }
        }

        return false;
    }

    private static void RefreshCardVisuals()
    {
        foreach (Entry entry in Entries)
        {
            try
            {
                if (entry.Node != null && GodotObject.IsInstanceValid(entry.Node))
                {
                    entry.Node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
                }
            }
            catch
            {
                // 单张卡刷新失败不影响其它
            }
        }
    }

    private static void QueueRefresh()
    {
        if (_refreshQueued)
        {
            return;
        }

        _refreshQueued = true;
        Callable.From(() =>
        {
            _refreshQueued = false;
            if (_root != null && GodotObject.IsInstanceValid(_root))
            {
                Refresh(animate: true);
            }
        }).CallDeferred();
    }

    // ---------- 刷新（diff + 动画） ----------

    private static void Refresh(bool animate)
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root) ||
            _cardArea == null || !GodotObject.IsInstanceValid(_cardArea))
        {
            return;
        }

        var cards = _pile?.Cards;
        if (cards == null)
        {
            return;
        }

        double now = NowMs();
        PruneRecords(now);

        float cardW = CardWidth * CardScale;
        float cardH = CardHeight * CardScale;
        float step = cardW * OverlapRatio;

        // 1) 找出离场并把它们从列表里摘掉
        var leaving = new List<(Entry entry, ExitKind kind)>();
        for (int i = 0; i < Entries.Count; i++)
        {
            Entry entry = Entries[i];
            if (!ContainsReference(cards, entry.Model))
            {
                leaving.Add((entry, ClassifyExit(entry.Model)));
            }
        }

        foreach ((Entry entry, ExitKind _) in leaving)
        {
            Entries.Remove(entry);
        }

        // 候选人场
        var incoming = new List<CardModel>();
        foreach (CardModel card in cards)
        {
            if (card != null && IndexOfEntry(card) < 0 && !ContainsReference(incoming, card))
            {
                incoming.Add(card);
            }
        }

        // 2) 变化：只认引擎发出的 (原卡 → 新卡) 通知（CardModel.AfterThisWasTransformedInto），
        //    不做“同一位置出现新卡”这类猜测，避免版本更新引入新机制时误配。
        var stillLeaving = new List<(Entry entry, ExitKind kind)>();
        foreach ((Entry entry, ExitKind kind) in leaving)
        {
            if (!TransformTracker.TryGet(entry.Model, out CardModel replacement) ||
                replacement == null ||
                !ContainsReference(cards, replacement))
            {
                stillLeaving.Add((entry, kind));
                continue;
            }

            TransformTracker.Consume(entry.Model, replacement);
            RemoveReference(incoming, replacement);

            entry.Model = replacement;
            Entries.Add(entry);
            PlayTransform(entry, replacement);
        }

        // 3) 剩下的正常离场
        foreach ((Entry entry, ExitKind kind) in stillLeaving)
        {
            PlayOut(entry, kind, animate);
        }

        // 4) 回手：还在列表里，但刚刚离开过（打出后回手可能只隔一帧）
        foreach (Entry entry in Entries)
        {
            LeftRecord record = FindRecord(entry.Model);
            if (record != null && record.Returned)
            {
                entry.PendingReturn = true;
                LeftRecords.Remove(record);
            }
        }

        // 5) 入场：剩下的新牌（抽牌 / 添加 / 变化出来的新卡）
        foreach (CardModel card in incoming)
        {
            LeftRecord record = FindRecord(card);
            bool isReturn = record != null && record.Returned;
            if (record != null)
            {
                LeftRecords.Remove(record);
            }

            Entry entry = CreateEntry(card, cardW, cardH, isReturn);
            if (entry != null)
            {
                Entries.Add(entry);
            }
        }

        // 4) 按真实手牌顺序重排 + 移动到位
        var ordered = new List<Entry>(cards.Count);
        foreach (CardModel card in cards)
        {
            int index = IndexOfEntry(card);
            if (index >= 0)
            {
                ordered.Add(Entries[index]);
            }
        }

        Entries.Clear();
        Entries.AddRange(ordered);

        for (int i = 0; i < Entries.Count; i++)
        {
            Entry entry = Entries[i];
            float targetX = i * step;

            if (entry.PendingReturn)
            {
                entry.PendingReturn = false;
                PlayReturn(entry, targetX, animate);
            }
            else
            {
                MoveTo(entry, targetX, animate);
            }
        }

        // 5) 尺寸 / 文案 / 空手牌提示
        float width = Entries.Count > 0 ? cardW + (Entries.Count - 1) * step : 0f;
        _cardArea.CustomMinimumSize = new Vector2(width, cardH);

        if (_player != null)
        {
            _header.Text = $"{PlayerUtil.GetDisplayName(_player)} · 手牌 {cards.Count}";
        }

        if (_emptyLabel != null && GodotObject.IsInstanceValid(_emptyLabel))
        {
            _emptyLabel.Visible = Entries.Count == 0;
        }

        SyncSize();
    }

    private static Entry CreateEntry(CardModel card, float cardW, float cardH, bool isReturn)
    {
        if (_cardScene == null || _cardArea == null || !GodotObject.IsInstanceValid(_cardArea))
        {
            return null;
        }

        try
        {
            var slot = new Control
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                CustomMinimumSize = new Vector2(cardW, cardH),
            };
            slot.Size = new Vector2(cardW, cardH);
            slot.PivotOffset = new Vector2(cardW * 0.5f, cardH * 0.5f);
            slot.Position = Vector2.Zero;
            slot.Modulate = new Color(1f, 1f, 1f, 0f);
            slot.Scale = new Vector2(0.86f, 0.86f);
            _cardArea.AddChild(slot);

            var node = _cardScene.Instantiate<NCard>();
            // 卡牌场景根节点可能带满屏锚点，放进小槽位里会被拉伸，这里强制回左上角 + 固定尺寸
            node.SetAnchorsPreset(Control.LayoutPreset.TopLeft);
            node.Size = new Vector2(CardWidth, CardHeight);
            node.Position = Vector2.Zero;
            node.Scale = Vector2.One * CardScale;
            node.MouseFilter = Control.MouseFilterEnum.Ignore;
            slot.AddChild(node);

            node.Model = card;
            node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);

            var entry = new Entry { Model = card, Node = node, Slot = slot };
            PlayIn(entry, isReturn);
            return entry;
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "failed to build preview card: " + e.Message);
            return null;
        }
    }

    // ---------- 动画 ----------

    private static void PlayIn(Entry entry, bool isReturn)
    {
        Control slot = entry.Slot;
        if (slot == null || !GodotObject.IsInstanceValid(slot))
        {
            return;
        }

        KillTween(ref entry.PopTween);

        if (isReturn)
        {
            // 从上方滑回：只有 y / alpha / scale，x 交给 MoveTo
            slot.Modulate = new Color(1f, 1f, 1f, 0.45f);
            slot.Scale = new Vector2(0.94f, 0.94f);
            slot.Position = new Vector2(slot.Position.X, -18f);
        }

        Tween tween = slot.CreateTween();
        entry.PopTween = tween;
        tween.SetParallel(true);
        tween.TweenProperty(slot, "modulate:a", 1f, isReturn ? ReturnDuration : PopDuration);
        tween.TweenProperty(slot, "scale", Vector2.One, isReturn ? ReturnDuration : PopDuration);
        if (isReturn)
        {
            tween.TweenProperty(slot, "position:y", 0f, ReturnDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }

        tween.Finished += () =>
        {
            entry.PopTween = null;
            if (GodotObject.IsInstanceValid(slot))
            {
                slot.Modulate = new Color(1f, 1f, 1f, 1f);
                slot.Scale = Vector2.One;
            }
        };
    }

    private static void PlayReturn(Entry entry, float targetX, bool animate)
    {
        Control slot = entry.Slot;
        if (slot == null || !GodotObject.IsInstanceValid(slot))
        {
            return;
        }

        KillTween(ref entry.MoveTween);
        KillTween(ref entry.PopTween);

        if (!animate)
        {
            slot.Position = new Vector2(targetX, 0f);
            return;
        }

        // 从左上“飞回”到最右侧的新位置
        slot.Position = new Vector2(targetX - 28f, -22f);
        slot.Modulate = new Color(1f, 1f, 1f, 0.5f);
        slot.Scale = new Vector2(0.95f, 0.95f);

        Tween tween = slot.CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(slot, "position", new Vector2(targetX, 0f), ReturnDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(slot, "modulate:a", 1f, ReturnDuration * 0.7f);
        tween.TweenProperty(slot, "scale", Vector2.One, ReturnDuration);
        tween.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(slot))
            {
                slot.Modulate = new Color(1f, 1f, 1f, 1f);
                slot.Scale = Vector2.One;
            }
        };
    }

    /// <summary>
    /// 变化：直接调用原版“手牌变牌”特效（NCardTransformShineVfx），
    /// 它会在原地罩一层白光、换掉节点的 Model，再扫出一道亮光。
    /// 注意它会把卡牌节点在 1.0 附近做呼吸缩放，所以这里把显示缩放临时交给槽位承载。
    /// </summary>
    private static void PlayTransform(Entry entry, CardModel replacement)
    {
        Control slot = entry.Slot;
        NCard node = entry.Node;
        if (slot == null || !GodotObject.IsInstanceValid(slot) ||
            node == null || !GodotObject.IsInstanceValid(node))
        {
            return;
        }

        KillTween(ref entry.MoveTween);
        KillTween(ref entry.PopTween);

        slot.PivotOffset = Vector2.Zero;
        slot.Scale = Vector2.One * CardScale;
        node.Scale = Vector2.One;
        node.Position = Vector2.Zero;

        NCardTransformShineVfx vfx = NCardTransformShineVfx.Create(node, replacement, Array.Empty<RelicModel>());
        if (vfx == null)
        {
            node.Model = replacement;
            node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            RestoreDisplayScale(slot, node);
            return;
        }

        try
        {
            SfxCmd.Play("event:/sfx/ui/cards/card_transform");
        }
        catch
        {
            // 音效失败不影响功能
        }

        TaskHelper.RunSafely(FinishTransform(slot, node, vfx));
    }

    private static async Task FinishTransform(Control slot, NCard node, NCardTransformShineVfx vfx)
    {
        try
        {
            await vfx.PlayAnimation();
        }
        catch
        {
            // 动画被打断（比如卡牌中途被弃掉）时仍然要恢复缩放
        }

        RestoreDisplayScale(slot, node);

        try
        {
            if (GodotObject.IsInstanceValid(node))
            {
                node.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            }
        }
        catch
        {
            // 忽略
        }
    }

    private static void RestoreDisplayScale(Control slot, NCard node)
    {
        if (slot != null && GodotObject.IsInstanceValid(slot))
        {
            slot.PivotOffset = Vector2.Zero;
            slot.Scale = Vector2.One;
        }

        if (node != null && GodotObject.IsInstanceValid(node))
        {
            node.Scale = Vector2.One * CardScale;
        }
    }

    /// <summary>
    /// 消耗：直接调用原版“手中消耗”特效（NCardExhaustQuickVfx）——先蓄力、再爆散，
    /// 它自己会把卡牌节点从槽位里接管走并销毁。返回 false 表示退回到普通的淡出动画。
    /// </summary>
    private static bool PlayExhaustVfx(Entry entry, Control slot)
    {
        try
        {
            NCard node = entry.Node;
            if (node == null || !GodotObject.IsInstanceValid(node) || NCombatRoom.Instance == null)
            {
                return false;
            }

            NCardExhaustQuickVfx vfx = NCardExhaustQuickVfx.Create(node);
            if (vfx == null)
            {
                return false;
            }

            NDebugAudioManager.Instance?.Play("card_exhaust.mp3");
            TaskHelper.RunSafely(vfx.PlayAnimation());

            // 卡牌会被特效接管并销毁，槽位等它走完后再回收
            var cleanup = new Timer
            {
                OneShot = true,
                WaitTime = 1.4,
                Autostart = true,
            };
            slot.AddChild(cleanup);
            cleanup.Timeout += () =>
            {
                if (GodotObject.IsInstanceValid(slot))
                {
                    slot.QueueFree();
                }
            };

            return true;
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "exhaust vfx failed: " + e.Message);
            return false;
        }
    }

    private static void PlayOut(Entry entry, ExitKind kind, bool animate)
    {
        Control slot = entry.Slot;
        if (slot == null || !GodotObject.IsInstanceValid(slot))
        {
            return;
        }

        KillTween(ref entry.MoveTween);
        KillTween(ref entry.PopTween);

        if (!animate)
        {
            slot.QueueFree();
            return;
        }

        if (kind == ExitKind.Exhaust && PlayExhaustVfx(entry, slot))
        {
            return;
        }

        Vector2 from = slot.Position;
        Tween tween = slot.CreateTween();
        tween.SetParallel(true);

        switch (kind)
        {
            case ExitKind.Discard:
                // 朝弃牌堆（左下）飞出
                tween.TweenProperty(slot, "position", new Vector2(from.X - 80f, from.Y + 90f), OutDuration)
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.In);
                tween.TweenProperty(slot, "scale", new Vector2(0.78f, 0.78f), OutDuration);
                tween.TweenProperty(slot, "modulate:a", 0f, OutDuration);
                break;

            case ExitKind.Exhaust:
                // 上飘 + 变暗 + 缩小
                tween.TweenProperty(slot, "position", new Vector2(from.X, from.Y - 30f), OutDuration);
                tween.TweenProperty(slot, "scale", new Vector2(0.86f, 0.86f), OutDuration);
                tween.TweenProperty(slot, "modulate", new Color(0.45f, 0.4f, 0.4f, 0f), OutDuration);
                break;

            case ExitKind.Transform:
                // 原地缩小消失
                tween.TweenProperty(slot, "scale", new Vector2(0.5f, 0.5f), 0.16f)
                    .SetTrans(Tween.TransitionType.Back)
                    .SetEase(Tween.EaseType.In);
                tween.TweenProperty(slot, "modulate:a", 0f, 0.16f);
                break;

            default:
                tween.TweenProperty(slot, "position", new Vector2(from.X, from.Y + 12f), OutDuration);
                tween.TweenProperty(slot, "modulate:a", 0f, OutDuration);
                break;
        }

        tween.Finished += () =>
        {
            if (GodotObject.IsInstanceValid(slot))
            {
                slot.QueueFree();
            }
        };
    }

    private static void MoveTo(Entry entry, float targetX, bool animate)
    {
        Control slot = entry.Slot;
        if (slot == null || !GodotObject.IsInstanceValid(slot))
        {
            return;
        }

        if (!animate || Mathf.IsEqualApprox(slot.Position.X, targetX))
        {
            KillTween(ref entry.MoveTween);
            slot.Position = new Vector2(targetX, slot.Position.Y);
            return;
        }

        KillTween(ref entry.MoveTween);

        Tween tween = slot.CreateTween();
        entry.MoveTween = tween;
        tween.TweenProperty(slot, "position:x", targetX, MoveDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.Finished += () => { entry.MoveTween = null; };
    }

    private static void KillTween(ref Tween tween)
    {
        try
        {
            if (tween != null && tween.IsValid())
            {
                tween.Kill();
            }
        }
        catch
        {
            // 忽略失效的 tween
        }

        tween = null;
    }

    // ---------- 语义判定 ----------

    /// <summary>按卡牌当前所在的牌堆推断它是怎么离开手牌的。</summary>
    private static ExitKind ClassifyExit(CardModel model)
    {
        try
        {
            CardPile pile = model?.Pile;
            if (pile == null)
            {
                // 不再属于任何牌堆：变化的旧卡（或直接被移除）
                return ExitKind.Transform;
            }

            switch (pile.Type)
            {
                case PileType.Exhaust:
                    return ExitKind.Exhaust;
                case PileType.Discard:
                case PileType.Play:
                    return ExitKind.Discard;
                default:
                    return ExitKind.Fade;
            }
        }
        catch
        {
            return ExitKind.Fade;
        }
    }

    private static LeftRecord FindRecord(CardModel model)
    {
        if (model == null)
        {
            return null;
        }

        foreach (LeftRecord record in LeftRecords)
        {
            if (ReferenceEquals(record.Model, model))
            {
                return record;
            }
        }

        return null;
    }

    private static void PruneRecords(double now)
    {
        for (int i = LeftRecords.Count - 1; i >= 0; i--)
        {
            if (now - LeftRecords[i].Time > ReturnWindowMs)
            {
                LeftRecords.RemoveAt(i);
            }
        }
    }

    private static double NowMs()
    {
        return Time.GetTicksMsec();
    }

    private static bool ContainsReference(IReadOnlyList<CardModel> cards, CardModel model)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            if (ReferenceEquals(cards[i], model))
            {
                return true;
            }
        }

        return false;
    }

    private static void RemoveReference(List<CardModel> list, CardModel model)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], model))
            {
                list.RemoveAt(i);
                return;
            }
        }
    }

    private static int IndexOfEntry(CardModel card)
    {
        for (int i = 0; i < Entries.Count; i++)
        {
            if (ReferenceEquals(Entries[i].Model, card))
            {
                return i;
            }
        }

        return -1;
    }

    // ---------- 尺寸与定位 ----------

    private static void SyncSize()
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
        {
            return;
        }

        var column = _root.GetNodeOrNull<Control>("HandColumn");
        if (column == null || !GodotObject.IsInstanceValid(column))
        {
            return;
        }

        try
        {
            Vector2 min = column.GetCombinedMinimumSize();
            if (min.X < 1f || min.Y < 1f)
            {
                return;
            }

            if (!_root.Size.IsEqualApprox(min))
            {
                _root.Size = min;
            }

            Reposition();
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "SyncSize failed: " + e.Message);
        }
    }

    private static void Reposition()
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root) ||
            _anchor == null || !GodotObject.IsInstanceValid(_anchor))
        {
            return;
        }

        var globalUi = NRun.Instance?.GlobalUi;
        if (globalUi == null)
        {
            return;
        }

        _root.Position = ComputePosition(_anchor, globalUi, _root.Size);
    }

    private static Vector2 ComputePosition(Control anchor, Control globalUi, Vector2 size)
    {
        Rect2 anchorRect = anchor.GetGlobalRect();
        Vector2 uiOrigin = globalUi.GetGlobalRect().Position;
        Vector2 viewport = anchor.GetViewportRect().Size;

        float anchorX = anchorRect.Position.X - uiOrigin.X;
        float anchorY = anchorRect.Position.Y - uiOrigin.Y;

        float x = anchorX + anchorRect.Size.X + 12f;
        if (x + size.X > viewport.X - 8f)
        {
            x = anchorX - size.X - 12f;
        }

        float y = anchorY + anchorRect.Size.Y * 0.5f - size.Y * 0.5f;

        x = Mathf.Clamp(x, 8f, Mathf.Max(8f, viewport.X - size.X - 8f));
        y = Mathf.Clamp(y, 96f, Mathf.Max(96f, viewport.Y - size.Y - 12f));
        return new Vector2(x, y);
    }

    /// <summary>队友不再被悬停时调用，延迟一小段时间再判断，方便鼠标移到预览上查看。</summary>
    public static void RequestHide()
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
        {
            return;
        }

        if (_hideTimer != null && GodotObject.IsInstanceValid(_hideTimer) && !_hideTimer.IsStopped())
        {
            return;
        }

        _hideTimer?.Start();
    }

    private static void OnHideCheck()
    {
        if (_root == null || !GodotObject.IsInstanceValid(_root))
        {
            return;
        }

        try
        {
            var viewport = _root.GetViewport();
            if (viewport != null && _root.GetGlobalRect().HasPoint(viewport.GetMousePosition()))
            {
                // 鼠标移到预览卡牌上了，继续保持
                _hideTimer?.Start();
                return;
            }
        }
        catch
        {
            // 忽略：至少不会卡住不消失
        }

        Hide();
    }

    public static void Hide()
    {
        Unsubscribe();

        if (_root != null && GodotObject.IsInstanceValid(_root))
        {
            _root.QueueFree();
        }

        Entries.Clear();
        LeftRecords.Clear();
        _root = null;
        _anchor = null;
        _cardArea = null;
        _header = null;
        _emptyLabel = null;
        _hideTimer = null;
        _pollTimer = null;
        _player = null;
        _pile = null;
        _cardScene = null;
        _refreshQueued = false;
    }
}
