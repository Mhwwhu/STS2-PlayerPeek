using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;

namespace PlayerPeek;

/// <summary>
/// 所有 Harmony 补丁集中在这里，逐个安装，某个补丁失败不会影响其它功能。
/// </summary>
internal static class Patches
{
    public static void Apply(Harmony harmony)
    {
        // 1) 悬停左上角队友头像 -> 显示队友手牌
        Bind(harmony, typeof(NMultiplayerPlayerState), "OnFocus", nameof(OnTeammatePanelFocus));
        Bind(harmony, typeof(NMultiplayerPlayerState), "OnUnfocus", nameof(OnHandPreviewExit));

        // 2) 悬停场上的队友角色 -> 显示队友手牌
        Bind(harmony, typeof(NCreature), "OnFocus", nameof(OnCreatureFocus));
        Bind(harmony, typeof(NCreature), "OnUnfocus", nameof(OnHandPreviewExit));

        // 3) 牌堆界面 -> 顶部玩家视角切换
        Bind(harmony, typeof(NCardPileScreen), "_Ready", nameof(OnPileScreenReady));

        // 4) 队友状态面板 -> 金币
        Bind(harmony, typeof(NMultiplayerPlayerExpandedState), "_Ready", nameof(OnExpandedStateReady));

        // 5) 打开设置界面时再尝试注册一次配置（BaseLib 可能比我们晚加载）
        Bind(harmony, typeof(NSettingsScreen), "_Ready", nameof(OnSettingsReady));

        // 6) 变牌通知：CardCmd.Transform 会调用 original.AfterThisWasTransformedInto(newCard)
        Bind(harmony, typeof(CardModel), "AfterThisWasTransformedInto", nameof(OnCardTransformed));

        // 7) 空牌堆也能打开：拦掉原版“牌堆为空 → 只弹气泡”的分支
        Bind(harmony, typeof(NCombatCardPile), "OnRelease", nameof(OnCombatPileRelease), prefix: true);

        // 8) 消耗堆按钮常驻：原版只在有牌时显示
        Bind(harmony, typeof(NExhaustPileButton), "Initialize", nameof(OnExhaustPileInitialize));
    }

    private static void Bind(Harmony harmony, Type type, string methodName, string patchMethodName, bool prefix = false)
    {
        MethodInfo original = AccessTools.Method(type, methodName, Type.EmptyTypes);
        if (original == null)
        {
            // 退回不限参数个数的查找
            original = AccessTools.Method(type, methodName);
        }

        if (original == null)
        {
            Log.Warn(ModEntry.LogPrefix + "patch target not found: " + type.Name + "." + methodName);
            return;
        }

        MethodInfo patch = AccessTools.Method(typeof(Patches), patchMethodName);
        if (patch == null)
        {
            Log.Error(ModEntry.LogPrefix + "patch method missing: " + patchMethodName);
            return;
        }

        try
        {
            if (prefix)
            {
                harmony.Patch(original, new HarmonyMethod(patch), null);
            }
            else
            {
                harmony.Patch(original, null, new HarmonyMethod(patch));
            }

            Log.Info(ModEntry.LogPrefix + "patched " + type.Name + "." + methodName + (prefix ? " (prefix)" : ""));
        }
        catch (Exception e)
        {
            Log.Error(ModEntry.LogPrefix + "failed to patch " + type.Name + "." + methodName + ": " + e.Message);
        }
    }

    // ---------- 手牌预览 ----------

    private static void OnTeammatePanelFocus(NMultiplayerPlayerState __instance)
    {
        ModEntry.Safe("OnTeammatePanelFocus", () =>
        {
            if (__instance == null || __instance.Player == null)
            {
                return;
            }

            HandPreviewOverlay.Show(__instance.Player, __instance.Hitbox);
        });
    }

    private static void OnCreatureFocus(NCreature __instance)
    {
        ModEntry.Safe("OnCreatureFocus", () =>
        {
            if (__instance == null)
            {
                return;
            }

            Creature entity = __instance.Entity;
            if (entity == null || !entity.IsPlayer || entity.Player == null)
            {
                return;
            }

            if (LocalContext.IsMe(entity))
            {
                return;
            }

            HandPreviewOverlay.Show(entity.Player, __instance.Hitbox);
        });
    }

    private static void OnHandPreviewExit()
    {
        ModEntry.Safe("OnHandPreviewExit", HandPreviewOverlay.RequestHide);
    }

    // ---------- 牌堆视角切换 ----------

    private static void OnPileScreenReady(NCardPileScreen __instance)
    {
        ModEntry.Safe("OnPileScreenReady", () =>
        {
            // 打开牌堆界面时收起手牌预览，避免浮层盖在牌堆上
            HandPreviewOverlay.Hide();
            PileScreenSwitcher.Attach(__instance);
        });
    }

    // ---------- 队友金币 ----------

    private static void OnExpandedStateReady(NMultiplayerPlayerExpandedState __instance)
    {
        ModEntry.Safe("OnExpandedStateReady", () => GoldBadge.Attach(__instance));
    }

    // ---------- 设置项 ----------

    private static void OnSettingsReady()
    {
        ModEntry.Safe("OnSettingsReady", () => ConfigBootstrap.TryInit(force: true));
    }

    // ---------- 空牌堆 / 消耗堆常驻 ----------

    /// <summary>返回 false 表示跳过原版逻辑（我们自己打开了空牌堆界面）。</summary>
    private static bool OnCombatPileRelease(NCombatCardPile __instance)
    {
        try
        {
            return !EmptyPileAccess.TryOpenEmptyPile(__instance);
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "OnCombatPileRelease: " + e.Message);
            return true;
        }
    }

    private static void OnExhaustPileInitialize(NExhaustPileButton __instance)
    {
        ModEntry.Safe("OnExhaustPileInitialize", () => EmptyPileAccess.EnsureExhaustPileVisible(__instance));
    }

    // ---------- 变牌事件 ----------

    /// <param name="__instance">被变化的原卡。</param>
    /// <param name="card">替换成的新卡。</param>
    private static void OnCardTransformed(CardModel __instance, CardModel card)
    {
        ModEntry.Safe("OnCardTransformed", () => TransformTracker.Record(__instance, card));
    }
}
