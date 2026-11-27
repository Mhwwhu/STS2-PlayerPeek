using System;
using MegaCrit.Sts2.Core.Logging;

namespace PlayerPeek;

/// <summary>
/// 把 PeekConfig 注册进 BaseLib 的设置菜单。
/// BaseLib 可能存在加载顺序问题（甚至完全没装），所以这里做惰性重试：
/// 只要注册成功一次就不再重复，失败也只记一条警告，功能保持默认开启。
/// </summary>
internal static class ConfigBootstrap
{
    private static bool _registered;
    private static bool _failedLogged;
    private static int _attempts;
    private static PeekConfig _instance;

    public static void TryInit(bool force = false)
    {
        if (_registered)
        {
            return;
        }

        // BaseLib 没装的话不要每次都去撞异常：最多试几次，设置界面打开时再强制重试
        if (!force && _attempts >= 5)
        {
            return;
        }

        _attempts++;

        try
        {
            _instance = new PeekConfig();
            BaseLib.Config.ModConfigRegistry.Register(ModEntry.ModId, _instance);
            _registered = true;
            Log.Info(ModEntry.LogPrefix + "config registered to BaseLib");
        }
        catch (Exception e)
        {
            if (!_failedLogged)
            {
                _failedLogged = true;
                Log.Warn(ModEntry.LogPrefix +
                         "BaseLib config UI unavailable (" + e.GetType().Name +
                         "), using built-in defaults (all features on)");
            }
        }
    }
}
