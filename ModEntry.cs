using System;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace PlayerPeek;

/// <summary>
/// 模组入口。游戏读取 PlayerPeek.json 后调用 Init()。
/// </summary>
[ModInitializer(nameof(Init))]
public static class ModEntry
{
    public const string ModId = "PlayerPeek";
    public const string LogPrefix = "[PlayerPeek] ";

    public static readonly Harmony Harmony = new Harmony("sts2.playerpeek");

    public static void Init()
    {
        Log.Info(LogPrefix + "initializing (v" + typeof(ModEntry).Assembly.GetName().Version + ")");

        try
        {
            Patches.Apply(Harmony);
        }
        catch (Exception e)
        {
            Log.Error(LogPrefix + "failed to apply patches: " + e);
        }

        // 尽量早注册设置项；若 BaseLib 尚未加载，会在设置界面/首次使用功能时重试。
        ConfigBootstrap.TryInit();
    }

    internal static void Safe(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Warn(LogPrefix + what + " failed: " + e.GetType().Name + ": " + e.Message);
        }
    }
}
