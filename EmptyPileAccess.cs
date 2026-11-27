using System;
using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;

namespace PlayerPeek;

/// <summary>
/// 空牌堆访问。
///
/// 原版行为：
///   · 抽牌堆 / 弃牌堆为空时，点按钮只弹一个“空牌堆”气泡，界面不打开；
///   · 消耗堆为空时按钮直接不可见（<c>NExhaustPileButton._Ready</c> 里 Visible=false + Disable）。
///
/// 联机时我们想随时看队友的牌堆，所以这里：
///   · 空牌堆照样打开 <see cref="NCardPileScreen"/>（里面还能用视角切换条切到队友）；
///   · 消耗堆按钮常驻显示并保持可用（空的时候也能点开）。
/// </summary>
internal static class EmptyPileAccess
{
    /// <summary>
    /// 由 <c>NCombatCardPile.OnRelease</c> 的前置补丁调用。
    /// 返回 true 表示“这个空牌堆界面我已经打开了，跳过原版逻辑”。
    /// </summary>
    public static bool TryOpenEmptyPile(NCombatCardPile instance)
    {
        if (!FeatureFlags.Active || !FeatureFlags.EmptyPileAccess)
        {
            return false;
        }

        if (instance == null || !GodotObject.IsInstanceValid(instance))
        {
            return false;
        }

        if (CombatManager.Instance == null || !CombatManager.Instance.IsInProgress)
        {
            return false;
        }

        CardPile pile = ReadPile(instance);
        if (pile == null || !pile.IsEmpty)
        {
            // 有牌 → 交给原版逻辑
            return false;
        }

        try
        {
            // 已经开的就是这个空牌堆 → 再按一次应当关闭（保持原版的开关手感）
            NCapstoneContainer container = NCapstoneContainer.Instance;
            if (container?.CurrentCapstoneScreen is NCardPileScreen current &&
                ReferenceEquals(current.Pile, pile))
            {
                container.Close();
                return true;
            }

            if (NTargetManager.Instance != null && NTargetManager.Instance.IsInSelection)
            {
                NTargetManager.Instance.CancelTargeting();
            }

            NCardPileScreen.ShowScreen(pile, ReadHotkeys(instance));
            return true;
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "open empty pile failed: " + e.Message);
            return false;
        }
    }

    /// <summary>
    /// 由 <c>NExhaustPileButton.Initialize</c> 的后置补丁调用：
    /// 原版只在消耗堆非空时才显示按钮，这里改成常驻。
    /// </summary>
    public static void EnsureExhaustPileVisible(NExhaustPileButton button)
    {
        if (!FeatureFlags.Active || !FeatureFlags.EmptyPileAccess)
        {
            return;
        }

        if (button == null || !GodotObject.IsInstanceValid(button))
        {
            return;
        }

        if (button.Visible)
        {
            return;   // 有牌时原版已经显示好了
        }

        try
        {
            button.Visible = true;
            button.Enable();
            button.AnimIn();   // 从右侧滑入到正常位置
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "show exhaust pile button failed: " + e.Message);
        }
    }

    private static CardPile ReadPile(NCombatCardPile instance)
    {
        try
        {
            FieldInfo field = typeof(NCombatCardPile).GetField("_pile", BindingFlags.Instance | BindingFlags.NonPublic);
            return field?.GetValue(instance) as CardPile;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>三个子类各自 override 了 protected 的 Hotkeys，用来在打开界面后再按同一个键关闭。</summary>
    private static string[] ReadHotkeys(NCombatCardPile instance)
    {
        try
        {
            for (Type type = instance.GetType(); type != null; type = type.BaseType)
            {
                PropertyInfo property = type.GetProperty(
                    "Hotkeys",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

                if (property != null)
                {
                    return property.GetValue(instance) as string[] ?? Array.Empty<string>();
                }
            }
        }
        catch
        {
            // 拿不到就用空数组，界面仍可用返回按钮/ESC 关闭
        }

        return Array.Empty<string>();
    }
}
