using System;
using System.Collections.Generic;
using UnityEngine;

namespace NeedolinCustomMusic;

/// <summary>
/// 管理一次织忆弦针演奏的生命周期与选曲结果。
/// 一次演奏（IsPerforming 从 false 变 true 到结束）只选一次歌；
/// 演奏中切换到上/下旋律（Teleport / Memory 音源）时沿用同一首歌并保持播放进度。
/// </summary>
public static class NeedolinController
{
    private static bool _active;
    private static bool _selectionMade;
    private static AudioEntry? _selection;
    private static AudioSource? _playingSource;
    private static bool _applied;
    private static bool _amplifyMuted;

    private static readonly HashSet<AudioClip> CustomClips = new();

    public static bool Active => _active;

    public static void SetPerforming(bool performing)
    {
        if (performing == _active)
        {
            return;
        }

        _active = performing;
        if (performing)
        {
            BeginPerformance();
        }
        else
        {
            EndPerformance();
        }
    }

    private static void BeginPerformance()
    {
        _selectionMade = false;
        _selection = null;
        _playingSource = null;
        _applied = false;
        InputToggle.OnPerformanceStarted();
    }

    private static void EndPerformance()
    {
        InputToggle.OnPerformanceStopped();

        try
        {
            foreach (AudioSource source in GameAccess.GetHeroNeedolinSources())
            {
                if (source != null && source.clip != null && CustomClips.Contains(source.clip) && source.isPlaying)
                {
                    source.Stop();
                }
            }
        }
        catch
        {
            // ignored
        }

        RestoreAmplify();

        _selectionMade = false;
        _selection = null;
        _playingSource = null;
        _applied = false;
    }

    private static void RestoreAmplify()
    {
        if (_amplifyMuted)
        {
            GameAccess.SetAmplifyMuted(false);
            _amplifyMuted = false;
        }
    }

    public static void OnSceneChanged()
    {
        _active = false;
        _selectionMade = false;
        _selection = null;
        _playingSource = null;
        _applied = false;
        _amplifyMuted = false;
        InputToggle.Reset();
    }

    public static void Reset()
    {
        _active = false;
        _selectionMade = false;
        _selection = null;
        _playingSource = null;
        _applied = false;
        RestoreAmplify();
    }

    public static void Refresh()
    {
        // 无敌开关与灵丝开关都在每次使用时实时读取配置，无需额外状态切换。
    }

    public static void OnSettingsChanged()
    {
        // 当前正在进行的演奏保持已经选定的歌曲；下一次演奏使用新的设置。
        if (!_active)
        {
            _selectionMade = false;
            _selection = null;
            _applied = false;
        }
    }

    public static void Update()
    {
        NeedolinCustomMusicPlugin? plugin = NeedolinCustomMusicPlugin.Instance;
        if (plugin == null)
        {
            return;
        }

        InputToggle.Update();

        bool performing;
        try
        {
            performing = HeroPerformanceRegion.IsPerforming;
        }
        catch
        {
            performing = false;
        }
        SetPerforming(performing);

        if (!_active)
        {
            return;
        }

        plugin.Rules.LoadIfChanged();

        // OGG/MP3 异步加载完成后，如果本次演奏仍在继续，换掉还在播放的原版音乐
        if (_selectionMade && _selection != null && !_applied)
        {
            AudioClip? clip = plugin.Audio.EnsureLoaded(_selection);
            if (clip != null)
            {
                AudioSource? main = GameAccess.GetMainNeedolinSource();
                if (main != null)
                {
                    ApplySelection(main);
                }
            }
        }
    }

    /// <summary>由 StartSyncedAudio 的 Prefix 调用。返回 true 表示已接管播放并跳过原逻辑。</summary>
    public static bool TryReplace(AudioSource targetSource)
    {
        NeedolinCustomMusicPlugin? plugin = NeedolinCustomMusicPlugin.Instance;
        if (plugin == null || targetSource == null)
        {
            return false;
        }

        if (!_active)
        {
            _active = true;
            BeginPerformance();
        }

        ReplaceMode mode = plugin.ReplaceModeConfig.Value;
        if (mode == ReplaceMode.Disabled)
        {
            return false;
        }

        if (!_selectionMade)
        {
            plugin.Rules.LoadIfChanged();
            plugin.Audio.Scan();
            _selection = ChooseSelection(plugin, mode);
            _selectionMade = true;
            _applied = false;
        }

        if (_selection == null)
        {
            return false;
        }

        AudioClip? clip = plugin.Audio.EnsureLoaded(_selection);
        if (clip == null)
        {
            return false;
        }

        ApplySelection(targetSource);
        return true;
    }

    private static AudioEntry? ChooseSelection(NeedolinCustomMusicPlugin plugin, ReplaceMode mode)
    {
        NeedolinCustomMusicPlugin.Log?.LogInfo($"[NeedolinCustomMusic] 本次演奏开始，模式：{mode}");

        switch (mode)
        {
            case ReplaceMode.PlaylistLoop:
            {
                AudioEntry? entry = plugin.Audio.NextPlaylistLoop();
                if (entry == null)
                {
                    NeedolinCustomMusicPlugin.Log?.LogWarning("[NeedolinCustomMusic] 歌单为空，无法替换");
                }
                else
                {
                    NeedolinCustomMusicPlugin.Log?.LogInfo($"[NeedolinCustomMusic] 歌单循环 → {entry.FileName}");
                }
                return entry;
            }

            case ReplaceMode.PlaylistRandom:
            {
                AudioEntry? entry = plugin.Audio.NextPlaylistRandom();
                if (entry == null)
                {
                    NeedolinCustomMusicPlugin.Log?.LogWarning("[NeedolinCustomMusic] 歌单为空，无法替换");
                }
                else
                {
                    NeedolinCustomMusicPlugin.Log?.LogInfo($"[NeedolinCustomMusic] 歌单随机 → {entry.FileName}");
                }
                return entry;
            }

            case ReplaceMode.Condition:
            {
                GameContext context = GameContext.Capture();
                RuleDefinition? rule = plugin.Rules.FirstMatch(context);
                if (rule == null)
                {
                    NeedolinCustomMusicPlugin.Log?.LogInfo(
                        $"[NeedolinCustomMusic] 无匹配规则：区域={context.ZoneName} 房间={context.Room} 梦境={context.IsDream} 纹章={context.CrestId}");
                    return null;
                }

                AudioEntry? entry = plugin.Rules.PickSong(rule);
                if (entry == null)
                {
                    NeedolinCustomMusicPlugin.Log?.LogWarning(
                        $"[NeedolinCustomMusic] 规则「{rule.Name}」匹配，但歌曲文件不存在或加载失败");
                    return null;
                }

                NeedolinCustomMusicPlugin.Log?.LogInfo(
                    $"[NeedolinCustomMusic] 匹配规则「{rule.Name}」→ {entry.FileName}（区域={context.ZoneName} 房间={context.Room} 梦境={context.IsDream} 纹章={context.CrestId}）");
                return entry;
            }

            default:
                return null;
        }
    }

    private static void ApplySelection(AudioSource targetSource)
    {
        AudioEntry? entry = _selection;
        AudioClip? clip = entry?.Clip;
        if (clip == null)
        {
            return;
        }

        CustomClips.Add(clip);

        int resumeSamples = 0;
        if (_playingSource != null && _playingSource.clip == clip && _playingSource.isPlaying)
        {
            resumeSamples = _playingSource.timeSamples;
        }

        bool alreadyOnTarget = targetSource.clip == clip && targetSource.isPlaying;

        try
        {
            List<AudioSource> sources = GameAccess.GetHeroNeedolinSources();
            foreach (AudioSource source in sources)
            {
                if (source == null || source == targetSource)
                {
                    continue;
                }
                if (source.isPlaying)
                {
                    source.Stop();
                }
            }
        }
        catch
        {
            // ignored
        }

        if (_playingSource != null && _playingSource != targetSource && _playingSource.isPlaying)
        {
            _playingSource.Stop();
        }

        targetSource.volume = 1f;
        targetSource.loop = true;
        targetSource.clip = clip;

        if (alreadyOnTarget)
        {
            // 同一音源已经在播放这首歌：保留当前位置
        }
        else
        {
            if (resumeSamples < 0 || resumeSamples >= clip.samples)
            {
                resumeSamples = 0;
            }
            targetSource.timeSamples = resumeSamples;
            targetSource.Play();
        }

        _playingSource = targetSource;
        _applied = true;

        if (!_amplifyMuted)
        {
            GameAccess.SetAmplifyMuted(true);
            _amplifyMuted = true;
        }
    }
}
