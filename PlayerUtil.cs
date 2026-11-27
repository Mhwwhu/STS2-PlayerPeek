using System;
using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;

namespace PlayerPeek;

/// <summary>
/// 联机玩家列表与相关的小工具。玩家列表直接取自左上角的队友状态面板容器，
/// 它只在真正的多人局里存在，因此单人局天然不会触发任何新 UI。
/// </summary>
internal static class PlayerUtil
{
    public static bool InMultiplayerRun => GetPlayers().Count > 1;

    public static List<Player> GetPlayers()
    {
        var result = new List<Player>();
        try
        {
            var run = NRun.Instance;
            var container = run?.GlobalUi?.MultiplayerPlayerContainer;
            if (container == null)
            {
                return result;
            }

            foreach (Node child in container.GetChildren())
            {
                if (child is NMultiplayerPlayerState state && state.Player != null && !result.Contains(state.Player))
                {
                    result.Add(state.Player);
                }
            }
        }
        catch (Exception e)
        {
            Log.Warn(ModEntry.LogPrefix + "GetPlayers failed: " + e.Message);
        }

        return result;
    }

    public static Player GetLocalPlayer(List<Player> players)
    {
        foreach (Player player in players)
        {
            if (LocalContext.IsMe(player))
            {
                return player;
            }
        }

        return null;
    }

    /// <summary>找出某个牌堆属于哪位玩家。</summary>
    public static Player FindOwner(CardPile pile, List<Player> players)
    {
        if (pile == null)
        {
            return null;
        }

        foreach (Player player in players)
        {
            var combat = player.PlayerCombatState;
            if (combat == null)
            {
                continue;
            }

            if (ReferenceEquals(combat.DrawPile, pile) ||
                ReferenceEquals(combat.DiscardPile, pile) ||
                ReferenceEquals(combat.ExhaustPile, pile) ||
                ReferenceEquals(combat.Hand, pile))
            {
                return player;
            }
        }

        return null;
    }

    public static string GetDisplayName(Player player)
    {
        try
        {
            string raw = PlatformUtil.GetPlayerNameRaw(RunManager.Instance.NetService.Platform, player.NetId);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                return raw;
            }
        }
        catch
        {
            // 平台名字拿不到时退回角色名，不影响功能
        }

        try
        {
            return player.Character != null ? player.Character.Title.GetFormattedText() : "?";
        }
        catch
        {
            return "?";
        }
    }
}
