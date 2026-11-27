using BaseLib.Config;

namespace PlayerPeek;

/// <summary>
/// BaseLib 设置项。BaseLib 会把这些静态属性绘制成开关，保存在
/// %APPDATA%\SlayTheSpire2\mod_configs\PlayerPeek.cfg 中，
/// 并在“设置 -> 模组配置”里显示。
/// </summary>
public class PeekConfig : SimpleModConfig
{
    [ConfigSection("队友信息 (Player Peek)", CollapsedByDefault = false)]
    public static bool Enabled
    {
        get => FeatureFlags.Enabled;
        set => FeatureFlags.Enabled = value;
    }

    public static bool ShowHandOnHover
    {
        get => FeatureFlags.ShowHandOnHover;
        set => FeatureFlags.ShowHandOnHover = value;
    }

    public static bool PileSwitcher
    {
        get => FeatureFlags.PileSwitcher;
        set => FeatureFlags.PileSwitcher = value;
    }

    public static bool ShowTeammateGold
    {
        get => FeatureFlags.ShowTeammateGold;
        set => FeatureFlags.ShowTeammateGold = value;
    }

    public static bool EmptyPileAccess
    {
        get => FeatureFlags.EmptyPileAccess;
        set => FeatureFlags.EmptyPileAccess = value;
    }
}
