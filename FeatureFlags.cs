namespace PlayerPeek;

/// <summary>
/// 功能开关的实际存储。PeekConfig 只是把这些字段暴露给 BaseLib 的设置界面，
/// 这样一来即使没有安装 BaseLib，模组也会以“全部开启”的默认值正常工作。
/// </summary>
internal static class FeatureFlags
{
    /// <summary>总开关。</summary>
    public static bool Enabled = true;

    /// <summary>鼠标悬停队友时显示其手牌。</summary>
    public static bool ShowHandOnHover = true;

    /// <summary>抽牌堆/弃牌堆/消耗堆界面里切换队友视角。</summary>
    public static bool PileSwitcher = true;

    /// <summary>查看队友状态时显示金币。</summary>
    public static bool ShowTeammateGold = true;

    /// <summary>空牌堆也能打开（抽牌堆/弃牌堆），且消耗堆按钮常驻显示。</summary>
    public static bool EmptyPileAccess = true;

    public static bool Active => Enabled;
}
