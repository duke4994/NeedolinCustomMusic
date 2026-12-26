using System;
using System.Reflection;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace NeedolinCustomMusic;

/// <summary>
/// “切换模式”：游戏原本通过输入动作 DreamNail 的 IsPressed / WasPressed / WasReleased 判断织忆弦针的按住/松开。
/// 这里只在织忆弦针演奏期间修改该动作对外表现出的状态，让游戏以为按钮一直按着，
/// 第二次实际按下时合成一个松开（WasReleased）事件来结束演奏。
/// </summary>
public static class InputToggle
{
    private const int ReleasePulseFrames = 1; // WasReleased 在合成释放后保持为 true 的额外帧数

    private static bool _latched;
    private static bool _suppressUntilRelease;
    private static int _releasePulseStartFrame = -1;

    private static FieldInfo? _thisStateField;
    private static FieldInfo? _stateField;

    private static bool ToggleEnabled
    {
        get
        {
            NeedolinCustomMusicPlugin? plugin = NeedolinCustomMusicPlugin.Instance;
            return plugin != null && plugin.ToggleModeConfig.Value;
        }
    }

    private static PlayerAction? GetDreamNailAction()
    {
        try
        {
            InputHandler? handler = ManagerSingleton<InputHandler>.Instance;
            return handler?.inputActions?.DreamNail;
        }
        catch
        {
            return null;
        }
    }

    private static bool RawIsPressed(OneAxisInputControl action)
    {
        try
        {
            if (_thisStateField == null)
            {
                _thisStateField = AccessTools.Field(typeof(OneAxisInputControl), "thisState");
                if (_thisStateField != null)
                {
                    _stateField = AccessTools.Field(_thisStateField.FieldType, "State");
                }
            }
            if (_thisStateField == null || _stateField == null)
            {
                return false;
            }
            object boxed = _thisStateField.GetValue(action);
            return boxed != null && _stateField.GetValue(boxed) is bool pressed && pressed;
        }
        catch
        {
            return false;
        }
    }

    public static void OnPerformanceStarted()
    {
        if (ToggleEnabled)
        {
            _latched = true;
        }
    }

    public static void OnPerformanceStopped()
    {
        if (!_latched)
        {
            return;
        }
        _latched = false;
        PlayerAction? action = GetDreamNailAction();
        if (action != null && RawIsPressed(action))
        {
            _suppressUntilRelease = true;
        }
    }

    public static void OnSettingChanged()
    {
        if (!ToggleEnabled)
        {
            Reset();
        }
    }

    public static void Reset()
    {
        _latched = false;
        _suppressUntilRelease = false;
        _releasePulseStartFrame = -1;
    }

    public static void Update()
    {
        if (!ToggleEnabled)
        {
            Reset();
            return;
        }

        PlayerAction? action = GetDreamNailAction();
        if (action == null)
        {
            _latched = false;
            _suppressUntilRelease = false;
            return;
        }

        if (!RawIsPressed(action))
        {
            _suppressUntilRelease = false;
        }
    }

    private static bool IsDreamNailAction(OneAxisInputControl control)
    {
        PlayerAction? action = GetDreamNailAction();
        return action != null && ReferenceEquals(control, action);
    }

    private static bool ReleasePulseActive()
    {
        return _releasePulseStartFrame >= 0 && Time.frameCount - _releasePulseStartFrame <= ReleasePulseFrames;
    }

    public static void PostfixIsPressed(OneAxisInputControl __instance, ref bool __result)
    {
        if (!ToggleEnabled || !IsDreamNailAction(__instance))
        {
            return;
        }

        bool real = __result;
        if (_latched)
        {
            __result = true;
        }
        else if (_suppressUntilRelease && real)
        {
            __result = false;
        }
    }

    public static void PostfixWasPressed(OneAxisInputControl __instance, ref bool __result)
    {
        if (!ToggleEnabled || !IsDreamNailAction(__instance))
        {
            return;
        }

        bool real = __result;
        if (real)
        {
            if (_latched)
            {
                // 第二次按下：关闭切换，并合成一次松开事件
                _latched = false;
                _suppressUntilRelease = true;
                _releasePulseStartFrame = Time.frameCount;
                __result = false;
            }
            else if (_suppressUntilRelease)
            {
                __result = false;
            }
        }
        else if (_latched)
        {
            __result = false;
        }
    }

    public static void PostfixWasReleased(OneAxisInputControl __instance, ref bool __result)
    {
        if (!ToggleEnabled || !IsDreamNailAction(__instance))
        {
            return;
        }

        if (ReleasePulseActive())
        {
            __result = true;
            return;
        }

        if (_latched || _suppressUntilRelease)
        {
            __result = false;
        }
    }
}
