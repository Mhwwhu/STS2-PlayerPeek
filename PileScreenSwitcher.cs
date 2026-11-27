using System;
using System.Collections.Generic;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;

namespace PlayerPeek;

/// <summary>
/// 抽牌堆 / 弃牌堆 / 消耗堆界面顶部的“视角切换”条：点队友名字即可看队友的牌堆。
/// </summary>
internal static class PileScreenSwitcher
{
    private const string BarNodeName = "PlayerPeekPileSwitcher";

    public static void Attach(NCardPileScreen screen)
    {
        ConfigBootstrap.TryInit();

        if (!FeatureFlags.Active || !FeatureFlags.PileSwitcher)
        {
            return;
        }

        if (screen == null || !GodotObject.IsInstanceValid(screen))
        {
            return;
        }

        if (screen.GetNodeOrNull<Control>(BarNodeName) != null)
        {
            return;
        }

        CardPile pile = screen.Pile;
        if (pile == null || !pile.IsCombatPile)
        {
            return;
        }

        List<Player> players = PlayerUtil.GetPlayers();
        if (players.Count < 2)
        {
            // 单人局不需要切换
            return;
        }

        Player owner = PlayerUtil.FindOwner(pile, players);

        var center = new CenterContainer
        {
            Name = BarNodeName,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        center.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        center.OffsetLeft = 0f;
        center.OffsetRight = 0f;
        center.OffsetTop = 82f;
        center.OffsetBottom = 154f;
        screen.AddChild(center);

        var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Pass };
        pill.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(0.82f));
        center.AddChild(pill);

        var bar = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        bar.AddThemeConstantOverride("separation", 8);
        pill.AddChild(bar);

        Label caption = UiKit.MakeLabel("视角", 18, StsColors.gray);
        caption.VerticalAlignment = VerticalAlignment.Center;
        bar.AddChild(caption);

        foreach (Player player in players)
        {
            bool isCurrent = ReferenceEquals(player, owner);
            string suffix = LocalContext.IsMe(player) ? "（我）" : "";
            string text = PlayerUtil.GetDisplayName(player) + suffix;

            Button button = UiKit.MakeButton(text, null, isCurrent);
            button.Disabled = isCurrent;
            if (!isCurrent)
            {
                Player target = player;
                button.Pressed += () => Switch(screen, target);
            }

            bar.AddChild(button);
        }

        // 提示当前正在看谁的牌堆
        if (owner != null && !LocalContext.IsMe(owner))
        {
            Label tip = UiKit.MakeLabel("（队友视角）", 16, StsColors.gold);
            tip.VerticalAlignment = VerticalAlignment.Center;
            bar.AddChild(tip);
        }
    }

    private static void Switch(NCardPileScreen screen, Player target)
    {
        try
        {
            if (screen == null || !GodotObject.IsInstanceValid(screen) || target == null)
            {
                return;
            }

            CardPile source = screen.Pile;
            if (source == null)
            {
                return;
            }

            PileType type = source.Type;
            CardPile targetPile = CardPile.Get(type, target);
            if (targetPile == null)
            {
                return;
            }

            string[] hotkeys = ReadCloseHotkeys(screen);

            NCapstoneContainer container = NCapstoneContainer.Instance;
            if (container == null)
            {
                return;
            }

            // 先关掉当前界面，隔一帧再打开目标界面：
            // 避免旧界面的快捷键注销把新界面的绑定一起清掉。
            container.Close();

            Control host = NRun.Instance?.GlobalUi;
            if (host == null)
            {
                return;
            }

            var timer = new Timer
            {
                OneShot = true,
                WaitTime = 0.08,
                Autostart = true,
            };
            host.AddChild(timer);
            timer.Timeout += () =>
            {
                try
                {
                    if (GodotObject.IsInstanceValid(timer))
                    {
                        timer.QueueFree();
                    }

                    if (container.CurrentCapstoneScreen == null)
                    {
                        NCardPileScreen.ShowScreen(targetPile, hotkeys);
                    }
                }
                catch (Exception e)
                {
                    Log.Warn(ModEntry.LogPrefix + "switch pile screen failed: " + e.Message);
                }
            };
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "Switch failed: " + e.Message);
        }
    }

    private static string[] ReadCloseHotkeys(NCardPileScreen screen)
    {
        try
        {
            var field = AccessTools.Field(typeof(NCardPileScreen), "_closeHotkeys");
            if (field != null && field.GetValue(screen) is string[] hotkeys && hotkeys.Length > 0)
            {
                return hotkeys;
            }
        }
        catch
        {
            // 落到默认值
        }

        return Array.Empty<string>();
    }
}
