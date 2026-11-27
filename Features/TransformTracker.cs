using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Models;

namespace PlayerPeek;

/// <summary>
/// 变牌的确定性记录。
///
/// 所有变牌最终都会走 <c>CardCmd.Transform(...)</c>，它在把新卡放进牌堆后会调用
/// <c>original.AfterThisWasTransformedInto(replacement)</c>（以及 replacement 的
/// <c>AfterThisWasTransformedFrom</c>）。这是引擎自己给出的一一对应关系：
/// 战斗内变牌、事件变牌、卡牌打出后变形（TransformIntoAfterPlay）都覆盖。
///
/// 我们在这个方法上挂一个 Postfix 把 (原卡, 新卡) 记下来，UI 侧只按这张表去替换，
/// 不再根据“同一位置出现新卡”之类的启发式去猜，避免以后版本加新机制时误配。
/// </summary>
internal static class TransformTracker
{
    /// <summary>记录保留时长：只为覆盖“事件发生 → 下一帧 UI 刷新”这段窗口。</summary>
    private const double KeepMs = 4000.0;

    private sealed class Pair
    {
        public CardModel From;
        public CardModel To;
        public double Time;
        public bool Consumed;
    }

    private static readonly List<Pair> Pairs = new List<Pair>();

    /// <summary>由 Harmony 补丁调用：__instance 是原卡，card 是替换成的新卡。</summary>
    public static void Record(CardModel from, CardModel to)
    {
        if (from == null || to == null)
        {
            return;
        }

        double now = Godot.Time.GetTicksMsec();
        Prune(now);

        foreach (Pair pair in Pairs)
        {
            if (ReferenceEquals(pair.From, from) && ReferenceEquals(pair.To, to))
            {
                pair.Time = now;
                pair.Consumed = false;
                return;
            }
        }

        Pairs.Add(new Pair { From = from, To = to, Time = now });
    }

    /// <summary>查询某张旧卡被换成了哪张新卡（不消费，便于调用方先校验新卡是否真在手里）。</summary>
    public static bool TryGet(CardModel from, out CardModel to)
    {
        to = null;
        if (from == null)
        {
            return false;
        }

        Prune(Godot.Time.GetTicksMsec());

        for (int i = Pairs.Count - 1; i >= 0; i--)
        {
            Pair pair = Pairs[i];
            if (!pair.Consumed && ReferenceEquals(pair.From, from))
            {
                to = pair.To;
                return true;
            }
        }

        return false;
    }

    public static void Consume(CardModel from, CardModel to)
    {
        foreach (Pair pair in Pairs)
        {
            if (ReferenceEquals(pair.From, from) && ReferenceEquals(pair.To, to))
            {
                pair.Consumed = true;
                return;
            }
        }
    }

    private static void Prune(double now)
    {
        for (int i = Pairs.Count - 1; i >= 0; i--)
        {
            Pair pair = Pairs[i];
            if (pair.Consumed || now - pair.Time > KeepMs)
            {
                Pairs.RemoveAt(i);
            }
        }
    }
}
