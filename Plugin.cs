using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Silksong.ModMenu.Elements;
using Silksong.ModMenu.Models;
using Silksong.ModMenu.Plugin;
using UnityEngine.SceneManagement;

namespace NeedolinCustomMusic;

/// <summary>
/// 织忆弦针（Needolin）音乐的替换方式。
/// 枚举名用于配置文件；MenuName 用于游戏内设置菜单的显示文本。
/// </summary>
public enum ReplaceMode
{
    [ModMenuName("满足条件时替换")]
    Condition = 0,

    [ModMenuName("歌单循环")]
    PlaylistLoop = 1,

    [ModMenuName("歌单随机")]
    PlaylistRandom = 2,

    [ModMenuName("不替换")]
    Disabled = 3,
}

/// <summary>自定义歌曲的音量倍率。数值作用在音频采样上，用于补偿战斗/混音场景中的音量压低。</summary>
public enum VolumeBoostLevel
{
    [ModMenuName("100%（原版）")]
    Original = 0,

    [ModMenuName("125%")]
    Boost125 = 1,

    [ModMenuName("150%")]
    Boost150 = 2,

    [ModMenuName("200%")]
    Boost200 = 3,

    [ModMenuName("300%")]
    Boost300 = 4,
}

[BepInAutoPlugin(id: "io.github.duke.needolincustommusic")]
[BepInDependency("org.silksong-modding.modmenu")]
public partial class NeedolinCustomMusicPlugin : BaseUnityPlugin, IModMenuInterface
{
    public static NeedolinCustomMusicPlugin Instance { get; private set; } = null!;
    public static ManualLogSource Log { get; private set; } = null!;

    public ConfigEntry<ReplaceMode> ReplaceModeConfig { get; private set; } = null!;
    public ConfigEntry<bool> ConsumeSilkConfig { get; private set; } = null!;
    public ConfigEntry<bool> InvincibleWhilePlayingConfig { get; private set; } = null!;
    public ConfigEntry<bool> ToggleModeConfig { get; private set; } = null!;
    public ConfigEntry<VolumeBoostLevel> VolumeBoostConfig { get; private set; } = null!;

    public AudioLibrary Audio { get; private set; } = null!;
    public RuleEngine Rules { get; private set; } = null!;

    public string ModDirectory => Path.GetDirectoryName(Info.Location) ?? Paths.PluginPath;

    private void Awake()
    {
        Instance = this;
        Log = Logger;

        ReplaceModeConfig = Config.Bind(
            "织忆弦针",
            "替换模式",
            ReplaceMode.Condition,
            "满足条件时替换：根据 rules.json 的规则替换音乐并随机抽取歌曲；歌单循环：按 Audio 文件夹顺序循环播放导入的歌曲；歌单随机：随机播放导入的歌曲；不替换：保持游戏原版音乐。");

        ConsumeSilkConfig = Config.Bind(
            "织忆弦针",
            "消耗灵丝",
            true,
            "演奏织忆弦针时是否消耗灵丝。默认开启（与原版一致）；关闭后演奏不消耗灵丝。");

        InvincibleWhilePlayingConfig = Config.Bind(
            "织忆弦针",
            "弹琴时无敌",
            false,
            "演奏织忆弦针期间是否保持无敌（不受敌人与陷阱伤害）。默认关闭。");

        ToggleModeConfig = Config.Bind(
            "织忆弦针",
            "切换模式",
            false,
            "开启后按一下织忆弦针即持续演奏，再按一下或被打断时停止。默认关闭（与原版一致，按住演奏）。");

        VolumeBoostConfig = Config.Bind(
            "织忆弦针",
            "弹琴音量",
            VolumeBoostLevel.Original,
            "自定义歌曲的播放音量倍率。100% 为原版；游戏在战斗/混音场景中可能压低音乐时，可调到 125%~300% 进行补偿。修改后音频会自动重新加载，数值越高越可能产生轻微压缩失真。");

        Audio = new AudioLibrary(Path.Combine(ModDirectory, "Audio"), this, Logger);
        Audio.VolumeScale = ResolveVolumeScale(VolumeBoostConfig.Value);
        Audio.Scan();

        Rules = new RuleEngine(Path.Combine(ModDirectory, "rules.json"), Audio, Logger);
        Rules.LoadIfChanged();

        ApplySilkDrainSetting();
        ConsumeSilkConfig.SettingChanged += (_, _) => ApplySilkDrainSetting();
        ReplaceModeConfig.SettingChanged += (_, _) => NeedolinController.OnSettingsChanged();
        InvincibleWhilePlayingConfig.SettingChanged += (_, _) => NeedolinController.Refresh();
        ToggleModeConfig.SettingChanged += (_, _) => InputToggle.OnSettingChanged();
        VolumeBoostConfig.SettingChanged += (_, _) => Audio.VolumeScale = ResolveVolumeScale(VolumeBoostConfig.Value);

        new Harmony(Id).PatchAll();

        StartCoroutine(Audio.LoadAllRoutine());
        SceneManager.sceneLoaded += OnSceneLoaded;

        Logger.LogInfo(
            $"[NeedolinCustomMusic] 已加载：{Audio.Entries.Count} 首音频，{Rules.Rules.Count} 条规则；模组目录：{ModDirectory}");
        if (Audio.Entries.Count == 0)
        {
            Logger.LogWarning($"[NeedolinCustomMusic] Audio 文件夹为空或不存在：{Audio.Directory}");
        }
    }

    private void Update()
    {
        NeedolinController.Update();

        // 音量设置变化时，等本次演奏结束后重载音频，避免打断正在播放的歌曲。
        if (!NeedolinController.Active)
        {
            Audio.ReloadIfPending();
        }
    }

    public static float ResolveVolumeScale(VolumeBoostLevel level)
    {
        return level switch
        {
            VolumeBoostLevel.Boost125 => 1.25f,
            VolumeBoostLevel.Boost150 => 1.5f,
            VolumeBoostLevel.Boost200 => 2f,
            VolumeBoostLevel.Boost300 => 3f,
            _ => 1f,
        };
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        NeedolinController.Reset();
        InputToggle.Reset();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        NeedolinController.OnSceneChanged();
    }

    /// <summary>
    /// 用游戏自带的 CheatManager 开关关闭/恢复织忆弦针的灵丝消耗。
    /// 这个静态开关在游戏的织忆弦针 FSM 中由 CheckIsSilkDrainDisabled 使用。
    /// </summary>
    private void ApplySilkDrainSetting()
    {
        try
        {
            CheatManager.IsSilkDrainDisabled = !ConsumeSilkConfig.Value;
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"[NeedolinCustomMusic] 无法设置灵丝消耗开关：{ex.Message}");
        }
    }

    /// <summary>游戏内设置菜单中该模组的条目名称。</summary>
    public LocalizedText ModMenuName()
    {
        return LocalizedText.Raw("织忆弦针音乐");
    }
}
