using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Networking;

namespace NeedolinCustomMusic;

public sealed class AudioEntry
{
    public string FileName = string.Empty;
    public string Stem = string.Empty;
    public string FullPath = string.Empty;
    public AudioClip? Clip;
    public bool Loading;
    public bool Failed;
}

/// <summary>
/// 扫描并加载 Audio 文件夹中的音频（.wav / .ogg / .mp3）。
/// WAV 用内置解码器同步加载；OGG/MP3 用 UnityWebRequest 异步加载。
/// 支持游戏运行时重新扫描文件夹（保持已加载的片段）。
/// </summary>
public sealed class AudioLibrary
{
    private static readonly string[] SupportedExtensions = { ".wav", ".ogg", ".mp3" };

    private readonly MonoBehaviour _host;
    private readonly ManualLogSource _log;
    private readonly List<AudioEntry> _entries = new();
    private readonly Dictionary<string, AudioEntry> _byName = new(StringComparer.OrdinalIgnoreCase);

    private int _loopIndex;
    private int _lastRandomIndex = -1;
    private float _volumeScale = 1f;
    private bool _reloadPending;
    private int _loadGeneration;

    public string Directory { get; }
    public IReadOnlyList<AudioEntry> Entries => _entries;

    /// <summary>自定义歌曲的采样音量倍率（1 = 原版）。修改后会在下一次空闲时重新加载音频。</summary>
    public float VolumeScale
    {
        get => _volumeScale;
        set
        {
            float clamped = Mathf.Clamp(value, 0.1f, 4f);
            if (Mathf.Approximately(clamped, _volumeScale))
            {
                return;
            }
            _volumeScale = clamped;
            if (_entries.Count > 0)
            {
                _reloadPending = true;
                _log.LogInfo($"[NeedolinCustomMusic] 弹琴音量已设为 {Mathf.RoundToInt(_volumeScale * 100f)}%，将在当前演奏结束后重新加载音频");
            }
        }
    }

    /// <summary>如果音量设置刚改过，重新生成所有已加载的 AudioClip。</summary>
    public void ReloadIfPending()
    {
        if (!_reloadPending)
        {
            return;
        }
        _reloadPending = false;
        ReloadAllClips();
    }

    private void ReloadAllClips()
    {
        _loadGeneration++;
        foreach (AudioEntry entry in _entries)
        {
            if (entry.Clip != null)
            {
                UnityEngine.Object.Destroy(entry.Clip);
                entry.Clip = null;
            }
            entry.Loading = false;
            entry.Failed = false;
        }
        _loopIndex = 0;
        _lastRandomIndex = -1;
        _log.LogInfo($"[NeedolinCustomMusic] 正在按 {Mathf.RoundToInt(_volumeScale * 100f)}% 音量重新加载音频");
        KickLoadAll();
    }

    public AudioLibrary(string directory, MonoBehaviour host, ManualLogSource log)
    {
        Directory = directory;
        _host = host;
        _log = log;
    }

    public void Scan()
    {
        var previous = new Dictionary<string, AudioEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (AudioEntry old in _entries)
        {
            previous[old.FullPath] = old;
        }

        _entries.Clear();
        _byName.Clear();

        try
        {
            if (!System.IO.Directory.Exists(Directory))
            {
                System.IO.Directory.CreateDirectory(Directory);
                _log.LogWarning($"[NeedolinCustomMusic] 已创建 Audio 文件夹：{Directory}");
                return;
            }

            IEnumerable<string> files = System.IO.Directory
                .EnumerateFiles(Directory, "*", SearchOption.AllDirectories)
                .Where(p => SupportedExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
                .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p, StringComparer.Ordinal);

            foreach (string path in files)
            {
                var entry = new AudioEntry
                {
                    FullPath = path,
                    FileName = Path.GetFileName(path),
                    Stem = Path.GetFileNameWithoutExtension(path),
                };

                if (previous.TryGetValue(path, out AudioEntry? old))
                {
                    entry.Clip = old.Clip;
                    entry.Loading = old.Loading;
                    entry.Failed = old.Failed;
                }

                _entries.Add(entry);
                _byName[entry.FileName] = entry;
                if (!_byName.ContainsKey(entry.Stem))
                {
                    _byName[entry.Stem] = entry;
                }
            }
        }
        catch (Exception ex)
        {
            _log.LogError($"[NeedolinCustomMusic] 扫描 Audio 文件夹失败：{ex}");
        }
    }

    public bool TryFind(string name, out AudioEntry entry)
    {
        entry = null!;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        string key = name.Trim();
        if (_byName.TryGetValue(key, out AudioEntry? found))
        {
            entry = found;
            return true;
        }

        foreach (string ext in SupportedExtensions)
        {
            if (_byName.TryGetValue(key + ext, out found))
            {
                entry = found;
                return true;
            }
        }

        return false;
    }

    /// <summary>立刻返回已加载的片段；WAV 会在需要时同步加载，OGG/MP3 会启动异步加载并返回 null。</summary>
    public AudioClip? EnsureLoaded(AudioEntry entry)
    {
        if (entry.Clip != null)
        {
            return entry.Clip;
        }
        if (entry.Failed || entry.Loading)
        {
            return null;
        }

        if (IsWav(entry.FullPath))
        {
            try
            {
                AudioClip clip = WavLoader.Load(entry.FullPath, entry.Stem, _volumeScale);
                clip.name = entry.Stem;
                entry.Clip = clip;
                _log.LogInfo($"[NeedolinCustomMusic] 已加载音频：{entry.FileName} ({clip.length:0.0}s, {clip.frequency}Hz)");
                return clip;
            }
            catch (Exception ex)
            {
                entry.Failed = true;
                _log.LogError($"[NeedolinCustomMusic] 加载 WAV 失败：{entry.FileName}：{ex.Message}");
                return null;
            }
        }

        if (_host != null && _host.isActiveAndEnabled)
        {
            _host.StartCoroutine(LoadAsyncRoutine(entry));
        }
        return null;
    }

    public IEnumerator LoadAllRoutine()
    {
        // 先让游戏启动流程走完一帧
        yield return null;

        int generation = _loadGeneration;
        AudioEntry[] snapshot = _entries.ToArray();
        foreach (AudioEntry entry in snapshot)
        {
            if (generation != _loadGeneration)
            {
                yield break;
            }
            if (entry.Clip != null || entry.Failed)
            {
                continue;
            }

            if (IsWav(entry.FullPath))
            {
                EnsureLoaded(entry);
                yield return null;
            }
            else
            {
                yield return LoadAsyncRoutine(entry);
            }
        }
    }

    private IEnumerator LoadAsyncRoutine(AudioEntry entry)
    {
        if (entry.Clip != null || entry.Loading || entry.Failed)
        {
            yield break;
        }
        int generation = _loadGeneration;
        entry.Loading = true;

        string ext = Path.GetExtension(entry.FullPath).ToLowerInvariant();
        AudioType type = ext == ".ogg" ? AudioType.OGGVORBIS : AudioType.MPEG;
        string uri;
        try
        {
            uri = new Uri(entry.FullPath).AbsoluteUri;
        }
        catch (Exception ex)
        {
            entry.Failed = true;
            entry.Loading = false;
            _log.LogError($"[NeedolinCustomMusic] 无效的音频路径：{entry.FullPath}：{ex.Message}");
            yield break;
        }

        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(uri, type))
        {
            if (request == null)
            {
                entry.Failed = true;
                entry.Loading = false;
                yield break;
            }

            yield return request.SendWebRequest();

            if (generation != _loadGeneration)
            {
                yield break;
            }

            if (request.result != UnityWebRequest.Result.Success)
            {
                entry.Failed = true;
                _log.LogError($"[NeedolinCustomMusic] 加载音频失败：{entry.FileName}：{request.error}");
            }
            else
            {
                AudioClip? clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    entry.Failed = true;
                    _log.LogError($"[NeedolinCustomMusic] 解码音频失败：{entry.FileName}");
                }
                else
                {
                    ApplyGainToClip(clip);
                    clip.name = entry.Stem;
                    entry.Clip = clip;
                    _log.LogInfo($"[NeedolinCustomMusic] 已加载音频：{entry.FileName} ({clip.length:0.0}s, {clip.frequency}Hz)");
                }
            }
        }

        if (generation == _loadGeneration)
        {
            entry.Loading = false;
        }
    }

    private void ApplyGainToClip(AudioClip clip)
    {
        if (_volumeScale <= 1.0001f)
        {
            return;
        }

        try
        {
            int count = clip.samples * clip.channels;
            float[] data = new float[count];
            if (!clip.GetData(data, 0))
            {
                _log.LogWarning($"[NeedolinCustomMusic] 音频格式不支持音量提升（仅 WAV 或可解码 PCM 可调高音量）：{clip.name}；请保持 100% 或改用 WAV。");
                return;
            }
            for (int i = 0; i < data.Length; i++)
            {
                data[i] = WavLoader.BoostSample(data[i], _volumeScale);
            }
            if (!clip.SetData(data, 0))
            {
                _log.LogWarning($"[NeedolinCustomMusic] 无法写回音量提升结果：{clip.name}");
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning($"[NeedolinCustomMusic] 应用音量提升失败：{clip.name}：{ex.Message}");
        }
    }

    public AudioEntry? NextPlaylistLoop()
    {
        List<AudioEntry> list = _entries.Where(e => !e.Failed).ToList();
        if (list.Count == 0)
        {
            return null;
        }
        if (_loopIndex < 0 || _loopIndex >= list.Count)
        {
            _loopIndex = 0;
        }
        AudioEntry entry = list[_loopIndex];
        _loopIndex = (_loopIndex + 1) % list.Count;
        return entry;
    }

    public AudioEntry? NextPlaylistRandom()
    {
        List<AudioEntry> list = _entries.Where(e => !e.Failed).ToList();
        if (list.Count == 0)
        {
            return null;
        }
        if (list.Count == 1)
        {
            return list[0];
        }
        int index;
        do
        {
            index = UnityEngine.Random.Range(0, list.Count);
        }
        while (index == _lastRandomIndex);
        _lastRandomIndex = index;
        return list[index];
    }

    public void KickLoadAll()
    {
        if (_host != null && _host.isActiveAndEnabled)
        {
            _host.StartCoroutine(LoadAllRoutine());
        }
    }

    private static bool IsWav(string path)
    {
        return Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase);
    }
}
