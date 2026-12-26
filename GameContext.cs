using System;
using System.Collections.Generic;
using GlobalEnums;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NeedolinCustomMusic;

/// <summary>一次演奏开始时的游戏状态快照，供规则引擎判定。</summary>
public sealed class GameContext
{
    public string ZoneName { get; }
    public string Room { get; }
    public bool IsDream { get; }
    public string CrestId { get; }

    private List<string>? _npcNames;

    public IReadOnlyList<string> NpcNamesInRange => _npcNames ??= NpcScanner.GetInteractableNamesInRange();

    public GameContext(string zoneName, string room, bool isDream, string crestId)
    {
        ZoneName = zoneName;
        Room = room;
        IsDream = isDream;
        CrestId = crestId;
    }

    public static GameContext Capture()
    {
        MapZone zone = MapZone.NONE;
        string room = string.Empty;
        bool dream = false;
        string crest = string.Empty;

        try
        {
            room = SceneManager.GetActiveScene().name;
        }
        catch
        {
            // ignored
        }

        try
        {
            GameManager? gm = GameManager.instance;
            if (gm != null)
            {
                zone = gm.GetCurrentMapZoneEnum();
                string sceneName = gm.GetSceneNameString();
                if (!string.IsNullOrEmpty(sceneName))
                {
                    room = sceneName;
                }
                dream = gm.IsMemoryScene();
            }
        }
        catch
        {
            // ignored
        }

        try
        {
            PlayerData? pd = PlayerData.instance;
            if (pd != null)
            {
                crest = pd.CurrentCrestID ?? string.Empty;
            }
        }
        catch
        {
            // ignored
        }

        return new GameContext(zone.ToString(), room, dream, crest);
    }
}

/// <summary>扫描当前场景中处于织忆弦针交互范围内的 NeedolinTextOwner，并返回可匹配的名称。</summary>
public static class NpcScanner
{
    public static List<string> GetInteractableNamesInRange()
    {
        var result = new List<string>();
        try
        {
            if (InteractManager.BlockingInteractable != null)
            {
                return result;
            }

            HeroPerformanceRegion? region = GameAccess.GetPerformanceRegion();
            if (region == null)
            {
                return result;
            }

            NeedolinTextOwner[] owners = Resources.FindObjectsOfTypeAll<NeedolinTextOwner>();
            foreach (NeedolinTextOwner owner in owners)
            {
                if (owner == null || !owner.gameObject.scene.IsValid() || !owner.isActiveAndEnabled)
                {
                    continue;
                }
                if (!GameAccess.IsOwnerInRange(owner, region))
                {
                    continue;
                }
                GameAccess.AddOwnerNames(owner, result);
            }
        }
        catch (Exception ex)
        {
            NeedolinCustomMusicPlugin.Log?.LogWarning($"[NeedolinCustomMusic] 扫描织忆弦针交互对象失败：{ex.Message}");
        }
        return result;
    }
}
