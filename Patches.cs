using System;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace NeedolinCustomMusic;

/// <summary>拦截织忆弦针开始播放音乐的唯一入口，替换成自定义音频。</summary>
[HarmonyPatch(typeof(OverrideNeedolinLoop), nameof(OverrideNeedolinLoop.StartSyncedAudio))]
public static class StartSyncedAudioPatch
{
    public static bool Prefix(AudioSource targetSource, AudioClip defaultClip)
    {
        try
        {
            bool replaced = NeedolinController.TryReplace(targetSource);
            return !replaced;
        }
        catch (Exception ex)
        {
            NeedolinCustomMusicPlugin.Log?.LogError($"[NeedolinCustomMusic] 替换织忆弦针音乐时出错：{ex}");
            return true;
        }
    }
}

/// <summary>追踪 HeroPerformanceRegion.IsPerforming 的切换，管理本次演奏与无敌状态。</summary>
[HarmonyPatch(typeof(HeroPerformanceRegion), "SetIsPerforming")]
public static class HeroPerformanceRegionPatch
{
    public static void Postfix(bool value)
    {
        try
        {
            NeedolinController.SetPerforming(value);
        }
        catch (Exception ex)
        {
            NeedolinCustomMusicPlugin.Log?.LogError($"[NeedolinCustomMusic] 处理演奏状态时出错：{ex}");
        }
    }
}

/// <summary>“弹琴时无敌”：演奏织忆弦针期间跳过主角受伤逻辑。</summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeDamage))]
public static class HeroTakeDamagePatch
{
    public static bool Prefix(HeroController __instance)
    {
        try
        {
            NeedolinCustomMusicPlugin? plugin = NeedolinCustomMusicPlugin.Instance;
            if (plugin != null && plugin.InvincibleWhilePlayingConfig.Value && HeroPerformanceRegion.IsPerforming)
            {
                return false;
            }
        }
        catch
        {
            // ignored
        }
        return true;
    }
}

/// <summary>让敌人/FSM 在弹琴无敌期间认为主角不可受伤，避免触发受击分支。</summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.CanTakeDamage))]
public static class HeroCanTakeDamagePatch
{
    public static bool Prefix(ref bool __result)
    {
        try
        {
            NeedolinCustomMusicPlugin? plugin = NeedolinCustomMusicPlugin.Instance;
            if (plugin != null && plugin.InvincibleWhilePlayingConfig.Value && HeroPerformanceRegion.IsPerforming)
            {
                __result = false;
                return false;
            }
        }
        catch
        {
            // ignored
        }
        return true;
    }
}

[HarmonyPatch(typeof(OneAxisInputControl), nameof(OneAxisInputControl.IsPressed), MethodType.Getter)]
public static class InputGetIsPressedPatch
{
    public static void Postfix(OneAxisInputControl __instance, ref bool __result)
    {
        InputToggle.PostfixIsPressed(__instance, ref __result);
    }
}

[HarmonyPatch(typeof(OneAxisInputControl), nameof(OneAxisInputControl.WasPressed), MethodType.Getter)]
public static class InputGetWasPressedPatch
{
    public static void Postfix(OneAxisInputControl __instance, ref bool __result)
    {
        InputToggle.PostfixWasPressed(__instance, ref __result);
    }
}

[HarmonyPatch(typeof(OneAxisInputControl), nameof(OneAxisInputControl.WasReleased), MethodType.Getter)]
public static class InputGetWasReleasedPatch
{
    public static void Postfix(OneAxisInputControl __instance, ref bool __result)
    {
        InputToggle.PostfixWasReleased(__instance, ref __result);
    }
}
