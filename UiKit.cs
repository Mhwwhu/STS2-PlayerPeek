using System;
using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace PlayerPeek;

/// <summary>
/// 极简 UI 工厂：只用 Godot 原生控件 + 主题覆盖，避免依赖游戏里的场景资源。
/// </summary>
internal static class UiKit
{
    public static StyleBoxFlat PanelStyle(float alpha = 0.93f)
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.05f, 0.05f, alpha),
            BorderColor = new Color(StsColors.gold.R, StsColors.gold.G, StsColors.gold.B, 0.45f),
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ShadowColor = new Color(0f, 0f, 0f, 0.45f),
            ShadowSize = 8,
        };
        style.SetBorderWidthAll(2);
        style.SetContentMarginAll(10);
        return style;
    }

    public static Label MakeLabel(string text, int fontSize, Color color)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.65f));
        label.AddThemeConstantOverride("shadow_offset_x", 2);
        label.AddThemeConstantOverride("shadow_offset_y", 2);
        return label;
    }

    /// <summary>带描边的文字：没有底板时也能在杂乱的战斗背景上看清。</summary>
    public static Label MakeOutlinedLabel(string text, int fontSize, Color color)
    {
        Label label = MakeLabel(text, fontSize, color);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.92f));
        label.AddThemeConstantOverride("outline_size", 5);
        return label;
    }

    public static Button MakeButton(string text, Action onPressed, bool selected = false)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0f, 42f),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };

        Color border = selected ? StsColors.gold : new Color(1f, 1f, 1f, 0.18f);
        Color bg = selected ? new Color(0.24f, 0.19f, 0.07f, 0.96f) : new Color(0.09f, 0.085f, 0.09f, 0.94f);

        button.AddThemeStyleboxOverride("normal", ButtonStyle(bg, border));
        button.AddThemeStyleboxOverride("hover", ButtonStyle(new Color(0.16f, 0.14f, 0.1f, 0.98f), StsColors.gold));
        button.AddThemeStyleboxOverride("pressed", ButtonStyle(new Color(0.05f, 0.05f, 0.05f, 0.98f), StsColors.gold));
        button.AddThemeStyleboxOverride("focus", ButtonStyle(new Color(0f, 0f, 0f, 0f), StsColors.gold));
        button.AddThemeStyleboxOverride("disabled", ButtonStyle(bg, border));
        button.AddThemeColorOverride("font_color", selected ? StsColors.gold : StsColors.cream);
        button.AddThemeColorOverride("font_hover_color", StsColors.gold);
        button.AddThemeColorOverride("font_pressed_color", StsColors.gold);
        button.AddThemeColorOverride("font_disabled_color", StsColors.gold);
        button.AddThemeFontSizeOverride("font_size", 18);

        if (onPressed != null)
        {
            button.Pressed += onPressed;
        }

        return button;
    }

    private static StyleBoxFlat ButtonStyle(Color bg, Color border)
    {
        var style = new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7,
            CornerRadiusBottomRight = 7,
        };
        style.SetBorderWidthAll(1);
        style.ContentMarginLeft = 14;
        style.ContentMarginRight = 14;
        style.ContentMarginTop = 6;
        style.ContentMarginBottom = 6;
        return style;
    }
}
