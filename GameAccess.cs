using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NeedolinCustomMusic;

/// <summary>
/// 通过反射访问游戏私有成员，用于：
/// - 复制 NeedolinTextOwner 的范围判定，以在“开始演奏前”判断能否与 NPC 交互；
/// - 获取/静音演奏家护符（amplified）音源；
/// - 找到主角身上的三个织忆弦针音源。
/// </summary>
public static class GameAccess
{
    private static FieldInfo? _regionInstanceField;
    private static FieldInfo? _regionCentreOffsetField;
    private static FieldInfo? _regionInnerSizeField;
    private static FieldInfo? _regionOuterSizeField;
    private static FieldInfo? _regionAmplifyField;
    private static FieldInfo? _regionAmplifyFadeField;

    private static FieldInfo? _ownerRangeCheckField;
    private static FieldInfo? _ownerCustomRangeField;
    private static FieldInfo? _ownerInsideTriggerField;
    private static FieldInfo? _ownerTextField;
    private static MethodInfo? _textGetCollectionMethod;

    private static readonly string[] HeroNeedolinSourceNames = { "Needolin", "Needolin Teleport", "Needolin Memory" };

    public static HeroPerformanceRegion? GetPerformanceRegion()
    {
        try
        {
            _regionInstanceField ??= AccessTools.Field(typeof(HeroPerformanceRegion), "_instance");
            if (_regionInstanceField?.GetValue(null) is HeroPerformanceRegion region && region != null)
            {
                return region;
            }
        }
        catch
        {
            // ignored
        }

        try
        {
            return UnityEngine.Object.FindFirstObjectByType<HeroPerformanceRegion>();
        }
        catch
        {
            return null;
        }
    }

    public static List<AudioSource> GetHeroNeedolinSources()
    {
        var result = new List<AudioSource>(3);
        try
        {
            HeroController? hero = HeroController.instance;
            if (hero == null)
            {
                return result;
            }
            Transform? sounds = hero.transform.Find("Sounds");
            if (sounds == null)
            {
                return result;
            }
            foreach (string name in HeroNeedolinSourceNames)
            {
                Transform? child = sounds.Find(name);
                AudioSource? source = child != null ? child.GetComponent<AudioSource>() : null;
                if (source != null)
                {
                    result.Add(source);
                }
            }
        }
        catch
        {
            // ignored
        }
        return result;
    }

    public static AudioSource? GetMainNeedolinSource()
    {
        List<AudioSource> sources = GetHeroNeedolinSources();
        return sources.Count > 0 ? sources[0] : null;
    }

    public static void SetAmplifyMuted(bool mute)
    {
        try
        {
            HeroPerformanceRegion? region = GetPerformanceRegion();
            if (region == null)
            {
                return;
            }

            _regionAmplifyField ??= AccessTools.Field(typeof(HeroPerformanceRegion), "amplifyAudioSource");
            if (_regionAmplifyField?.GetValue(region) is not AudioSource amp || amp == null)
            {
                return;
            }

            if (mute)
            {
                _regionAmplifyFadeField ??= AccessTools.Field(typeof(HeroPerformanceRegion), "amplifyAudioFadeRoutine");
                if (_regionAmplifyFadeField?.GetValue(region) is Coroutine routine && routine != null)
                {
                    region.StopCoroutine(routine);
                    _regionAmplifyFadeField.SetValue(region, null);
                }
                amp.mute = true;
                amp.volume = 0f;
                if (amp.isPlaying)
                {
                    amp.Stop();
                }
            }
            else
            {
                amp.mute = false;
                amp.volume = 0f;
                if (amp.isPlaying)
                {
                    amp.Stop();
                }
            }
        }
        catch
        {
            // ignored
        }
    }

    public static bool IsOwnerInRange(NeedolinTextOwner owner, HeroPerformanceRegion region)
    {
        try
        {
            _ownerRangeCheckField ??= AccessTools.Field(typeof(NeedolinTextOwner), "rangeCheck");
            if (_ownerRangeCheckField?.GetValue(owner) is not NeedolinTextOwner.NeedolinRangeCheckTypes rangeCheck)
            {
                return false;
            }

            Vector2 centre = (Vector2)region.transform.position + ReadVector2(region, ref _regionCentreOffsetField, "centreOffset");

            switch (rangeCheck)
            {
                case NeedolinTextOwner.NeedolinRangeCheckTypes.Inner:
                    return InRect(owner.transform.position, centre, ReadVector2(region, ref _regionInnerSizeField, "innerSize"));

                case NeedolinTextOwner.NeedolinRangeCheckTypes.Outer:
                    return InRect(owner.transform.position, centre, ReadVector2(region, ref _regionInnerSizeField, "innerSize")) ||
                           InRect(owner.transform.position, centre, ReadVector2(region, ref _regionOuterSizeField, "outerSize"));

                case NeedolinTextOwner.NeedolinRangeCheckTypes.Custom:
                {
                    _ownerCustomRangeField ??= AccessTools.Field(typeof(NeedolinTextOwner), "customRange");
                    float customRange = _ownerCustomRangeField != null ? (float)_ownerCustomRangeField.GetValue(owner) : 0f;
                    return customRange > 0f && Vector2.Distance(centre, owner.transform.position) <= customRange;
                }

                case NeedolinTextOwner.NeedolinRangeCheckTypes.Manual:
                    return false;

                case NeedolinTextOwner.NeedolinRangeCheckTypes.Trigger:
                {
                    _ownerInsideTriggerField ??= AccessTools.Field(typeof(NeedolinTextOwner), "insideTrigger");
                    if (_ownerInsideTriggerField?.GetValue(owner) is TrackTriggerObjects trigger && trigger != null)
                    {
                        return trigger.IsInside;
                    }
                    return false;
                }

                default:
                    return false;
            }
        }
        catch
        {
            return false;
        }
    }

    public static void AddOwnerNames(NeedolinTextOwner owner, List<string> results)
    {
        try
        {
            Transform? t = owner.transform;
            for (int i = 0; i < 8 && t != null; i++, t = t.parent)
            {
                if (!string.IsNullOrEmpty(t.name))
                {
                    results.Add(t.name);
                }
            }
        }
        catch
        {
            // ignored
        }

        // NeedolinTextOwner.text 指向 LocalisedTextCollection（名称如 "Sherma"、"Sherma Citadel" 等）
        try
        {
            _ownerTextField ??= AccessTools.Field(typeof(NeedolinTextOwner), "text");
            object? field = _ownerTextField?.GetValue(owner);
            if (field == null)
            {
                return;
            }
            _textGetCollectionMethod ??= field.GetType().GetMethod("GetCollection", Type.EmptyTypes);
            object? collection = _textGetCollectionMethod?.Invoke(field, null);
            if (collection is UnityEngine.Object unityObject && unityObject != null)
            {
                if (!string.IsNullOrEmpty(unityObject.name))
                {
                    results.Add(unityObject.name);
                }
            }
            else if (collection != null)
            {
                PropertyInfo? nameProp = collection.GetType().GetProperty("name");
                if (nameProp?.GetValue(collection) is string name && !string.IsNullOrEmpty(name))
                {
                    results.Add(name);
                }
            }
        }
        catch
        {
            // ignored
        }
    }

    private static Vector2 ReadVector2(object obj, ref FieldInfo? cached, string fieldName)
    {
        try
        {
            cached ??= AccessTools.Field(obj.GetType(), fieldName);
            if (cached != null && cached.GetValue(obj) is Vector2 value)
            {
                return value;
            }
        }
        catch
        {
            // ignored
        }
        return Vector2.zero;
    }

    private static bool InRect(Vector2 position, Vector2 centre, Vector2 size)
    {
        float mult = 1f;
        try
        {
            if (GlobalSettings.Gameplay.MusicianCharmTool != null && GlobalSettings.Gameplay.MusicianCharmTool.IsEquipped)
            {
                mult = GlobalSettings.Gameplay.MusicianCharmNeedolinRangeMult;
            }
        }
        catch
        {
            // ignored
        }

        Vector2 half = size * (mult * 0.5f);
        Vector2 min = centre - half;
        Vector2 max = centre + half;
        return position.x >= min.x && position.x <= max.x &&
               position.y >= min.y && position.y <= max.y;
    }
}
