using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;

namespace PlayerPeek;

/// <summary>
/// 点击左上角队友头像弹出的状态面板里，额外显示该队友的金币。
/// </summary>
internal static class GoldBadge
{
    private static readonly string[] IconPaths =
    {
        "res://images/packed/sprite_fonts/gold_icon.png",
        "res://images/packed/common_ui/top_bar/top_bar_gold.png",
    };

    public static void Attach(NMultiplayerPlayerExpandedState panel)
    {
        ConfigBootstrap.TryInit();

        if (!FeatureFlags.Active || !FeatureFlags.ShowTeammateGold)
        {
            return;
        }

        if (panel == null || !GodotObject.IsInstanceValid(panel))
        {
            return;
        }

        if (panel.GetNodeOrNull<Control>("PlayerPeekGoldBadge") != null)
        {
            return;
        }

        Player player = ReadPlayer(panel);
        if (player == null)
        {
            return;
        }

        // 自己的金币在顶栏一直可见，这里只处理队友
        if (LocalContext.IsMe(player))
        {
            return;
        }

        var box = new HBoxContainer
        {
            Name = "PlayerPeekGoldBadge",
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        box.AddThemeConstantOverride("separation", 8);
        panel.AddChild(box);

        Texture2D icon = LoadIcon();
        if (icon != null)
        {
            var iconRect = new TextureRect
            {
                Texture = icon,
                CustomMinimumSize = new Vector2(30f, 30f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            box.AddChild(iconRect);
        }

        Label label = UiKit.MakeLabel(player.Gold.ToString(), 28, StsColors.gold);
        box.AddChild(label);

        var nameLabel = panel.GetNodeOrNull<Control>("%PlayerNameLabel");
        if (nameLabel != null)
        {
            void Reposition()
            {
                try
                {
                    if (!GodotObject.IsInstanceValid(box) || !GodotObject.IsInstanceValid(nameLabel))
                    {
                        return;
                    }

                    Vector2 global = nameLabel.GetGlobalRect().Position;
                    Vector2 panelOrigin = panel.GetGlobalRect().Position;
                    box.Position = new Vector2(global.X - panelOrigin.X + 4f,
                        global.Y - panelOrigin.Y + nameLabel.Size.Y + 6f);
                }
                catch
                {
                    // 布局失败就保持在 (0,0)，不影响功能
                }
            }

            Reposition();
            Callable.From(Reposition).CallDeferred();
            nameLabel.Resized += Reposition;
        }
        else
        {
            // 万一找不到名字标签，就贴在右上角
            box.AnchorLeft = 1f;
            box.AnchorRight = 1f;
            box.AnchorTop = 0f;
            box.AnchorBottom = 0f;
            box.OffsetLeft = -220f;
            box.OffsetRight = -40f;
            box.OffsetTop = 28f;
            box.OffsetBottom = 62f;
            box.GrowHorizontal = Control.GrowDirection.Begin;
        }

        void OnGoldChanged()
        {
            try
            {
                if (GodotObject.IsInstanceValid(label))
                {
                    label.Text = player.Gold.ToString();
                }
            }
            catch
            {
                // 忽略
            }
        }

        player.GoldChanged += OnGoldChanged;
        box.TreeExiting += () =>
        {
            try
            {
                player.GoldChanged -= OnGoldChanged;
            }
            catch
            {
                // 忽略
            }
        };
    }

    private static Player ReadPlayer(NMultiplayerPlayerExpandedState panel)
    {
        try
        {
            var field = AccessTools.Field(typeof(NMultiplayerPlayerExpandedState), "_player");
            return field?.GetValue(panel) as Player;
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "cannot read expanded-state player: " + e.Message);
            return null;
        }
    }

    private static Texture2D LoadIcon()
    {
        foreach (string path in IconPaths)
        {
            try
            {
                var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
                if (texture != null)
                {
                    return texture;
                }
            }
            catch
            {
                // 试下一个
            }
        }

        return null;
    }
}
