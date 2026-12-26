using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Logging;
using GlobalEnums;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NeedolinCustomMusic;

public sealed class SongChoice
{
    public string File = string.Empty;
    public double Weight = 1d;

    public double EffectiveWeight => Weight > 0d ? Weight : 1d;
}

public sealed class RuleDefinition
{
    public string Name = string.Empty;
    public bool Enabled = true;
    public bool Invalid;
    public List<string> Zones = new();
    public List<string> Rooms = new();
    public bool? Dream;
    public List<string> Crests = new();
    public List<string> Npcs = new();
    public List<SongChoice> Songs = new();
}

/// <summary>
/// 读取 rules.json，把条件字符串解析成游戏内置的区域 / 房间 / 纹章 / NPC 标识，并按顺序判定规则。
/// </summary>
public sealed class RuleEngine
{
    private readonly string _path;
    private readonly AudioLibrary _audio;
    private readonly ManualLogSource _log;

    private DateTime _lastWriteUtc;
    private bool _loaded;

    public List<RuleDefinition> Rules { get; } = new();
    public bool HasNpcConditions => Rules.Any(r => r.Enabled && !r.Invalid && r.Npcs.Count > 0);

    public RuleEngine(string path, AudioLibrary audio, ManualLogSource log)
    {
        _path = path;
        _audio = audio;
        _log = log;
    }

    /// <summary>文件发生变化（或尚未加载）时重新加载。返回是否真的重新读取了。</summary>
    public bool LoadIfChanged()
    {
        try
        {
            if (!File.Exists(_path))
            {
                if (_loaded)
                {
                    return false;
                }
                _loaded = true;
                _log.LogWarning($"[NeedolinCustomMusic] 找不到规则文件：{_path}");
                return false;
            }

            DateTime stamp = File.GetLastWriteTimeUtc(_path);
            if (_loaded && stamp == _lastWriteUtc)
            {
                return false;
            }

            string text = File.ReadAllText(_path, Encoding.UTF8);
            List<RuleDefinition> parsed = Parse(text, out string? error);
            if (error != null)
            {
                _log.LogError($"[NeedolinCustomMusic] 规则文件解析失败（保留旧规则）：{error}");
                _loaded = true;
                _lastWriteUtc = stamp;
                return false;
            }

            Rules.Clear();
            Rules.AddRange(parsed);
            _lastWriteUtc = stamp;
            _loaded = true;
            _log.LogInfo($"[NeedolinCustomMusic] 已加载规则文件：{Rules.Count} 条规则");
            foreach (RuleDefinition rule in Rules)
            {
                _log.LogInfo(
                    $"[NeedolinCustomMusic]   规则「{rule.Name}」：区域={string.Join(",", rule.Zones)} 房间={string.Join(",", rule.Rooms)} 梦境={rule.Dream?.ToString() ?? "-"} 纹章={string.Join(",", rule.Crests)} NPC={string.Join(",", rule.Npcs)} 歌曲={rule.Songs.Count}");
            }
            return true;
        }
        catch (Exception ex)
        {
            _log.LogError($"[NeedolinCustomMusic] 读取规则文件失败：{ex}");
            return false;
        }
    }

    private List<RuleDefinition> Parse(string text, out string? error)
    {
        error = null;
        var result = new List<RuleDefinition>();
        JToken root;
        try
        {
            root = JToken.Parse(text);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return result;
        }

        JArray? rulesArray = root as JArray ?? root["rules"] as JArray;
        if (rulesArray == null)
        {
            error = "缺少 rules 数组";
            return result;
        }

        int index = 0;
        foreach (JToken token in rulesArray)
        {
            index++;
            if (token is not JObject obj)
            {
                _log.LogWarning($"[NeedolinCustomMusic] 第 {index} 条规则不是对象，已跳过");
                continue;
            }

            var rule = new RuleDefinition
            {
                Name = ReadString(obj["name"]) ?? $"规则 {index}",
            };

            JToken? enabledToken = obj["enabled"];
            if (enabledToken != null && TryReadBool(enabledToken, out bool enabled))
            {
                rule.Enabled = enabled;
            }

            JObject? conditions = obj["conditions"] as JObject;
            if (conditions != null)
            {
                ParseConditions(conditions, rule);
            }

            ParseSongs(obj["songs"] ?? obj["song"], rule);

            if (rule.Invalid)
            {
                _log.LogWarning($"[NeedolinCustomMusic] 规则「{rule.Name}」包含无法识别的条件，已停用");
            }

            if (rule.Songs.Count == 0)
            {
                _log.LogWarning($"[NeedolinCustomMusic] 规则「{rule.Name}」没有配置可用歌曲，已停用");
                rule.Invalid = true;
            }

            result.Add(rule);
        }

        return result;
    }

    private void ParseConditions(JObject conditions, RuleDefinition rule)
    {
        foreach (JProperty property in conditions.Properties())
        {
            string key = property.Name.Trim().ToLowerInvariant();
            JToken value = property.Value;
            switch (key)
            {
                case "zone":
                case "zones":
                case "mapzone":
                case "mapzones":
                    rule.Zones.AddRange(ReadStringList(value).Select(NormalizeZone).Where(z => !string.IsNullOrEmpty(z)));
                    break;

                case "room":
                case "rooms":
                case "scene":
                case "scenes":
                    rule.Rooms.AddRange(ReadStringList(value).SelectMany(ExpandRoomAlias));
                    break;

                case "dream":
                case "isdream":
                case "memory":
                    if (TryReadBool(value, out bool dream))
                    {
                        rule.Dream = dream;
                    }
                    else
                    {
                        rule.Invalid = true;
                        _log.LogWarning($"[NeedolinCustomMusic] 规则「{rule.Name}」的 dream 必须是 true/false");
                    }
                    break;

                case "crest":
                case "crests":
                    rule.Crests.AddRange(ReadStringList(value).Select(NormalizeCrest).Where(c => !string.IsNullOrEmpty(c)));
                    break;

                case "npc":
                case "npcs":
                    rule.Npcs.AddRange(ReadStringList(value).Select(NormalizeNpc).Where(n => !string.IsNullOrEmpty(n)));
                    break;

                default:
                    rule.Invalid = true;
                    _log.LogWarning($"[NeedolinCustomMusic] 规则「{rule.Name}」包含未知条件字段：{property.Name}（支持 zone / room / dream / crest / npc）");
                    break;
            }
        }
    }

    private void ParseSongs(JToken? token, RuleDefinition rule)
    {
        if (token == null)
        {
            return;
        }

        if (token is JArray array)
        {
            foreach (JToken item in array)
            {
                AddSong(item, rule);
            }
        }
        else
        {
            AddSong(token, rule);
        }
    }

    private void AddSong(JToken token, RuleDefinition rule)
    {
        string? file = null;
        double weight = 1d;

        if (token.Type == JTokenType.String)
        {
            file = token.Value<string>();
        }
        else if (token is JObject obj)
        {
            file = ReadString(obj["file"]) ?? ReadString(obj["name"]) ?? ReadString(obj["song"]) ?? ReadString(obj["audio"]);
            JToken? weightToken = obj["weight"];
            if (weightToken != null && TryReadDouble(weightToken, out double w))
            {
                weight = w;
            }
        }

        if (string.IsNullOrWhiteSpace(file))
        {
            _log.LogWarning($"[NeedolinCustomMusic] 规则「{rule.Name}」中有缺少 file 的歌曲项，已跳过");
            return;
        }

        var choice = new SongChoice { File = file!.Trim(), Weight = weight };
        if (!_audio.TryFind(choice.File, out _))
        {
            _log.LogWarning($"[NeedolinCustomMusic] 规则「{rule.Name}」引用了当前不存在的音频：{choice.File}（应放在 Audio 文件夹；运行时新增的文件会被重新扫描）");
        }
        rule.Songs.Add(choice);
    }

    /// <summary>按文件顺序返回第一个满足所有条件的规则。</summary>
    public RuleDefinition? FirstMatch(GameContext context)
    {
        foreach (RuleDefinition rule in Rules)
        {
            if (!rule.Enabled || rule.Invalid)
            {
                continue;
            }
            if (Matches(rule, context))
            {
                return rule;
            }
        }
        return null;
    }

    public AudioEntry? PickSong(RuleDefinition rule)
    {
        var valid = new List<(SongChoice Choice, AudioEntry Entry)>();
        foreach (SongChoice choice in rule.Songs)
        {
            if (_audio.TryFind(choice.File, out AudioEntry entry) && !entry.Failed)
            {
                valid.Add((choice, entry));
            }
        }
        if (valid.Count == 0)
        {
            return null;
        }

        double total = valid.Sum(v => v.Choice.EffectiveWeight);
        double roll = UnityEngine.Random.value * total;
        foreach ((SongChoice choice, AudioEntry entry) in valid)
        {
            roll -= choice.EffectiveWeight;
            if (roll <= 0d)
            {
                return entry;
            }
        }
        return valid[valid.Count - 1].Entry;
    }

    private static bool Matches(RuleDefinition rule, GameContext context)
    {
        if (rule.Zones.Count > 0 && !rule.Zones.Any(z => string.Equals(z, context.ZoneName, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (rule.Rooms.Count > 0 && !rule.Rooms.Any(r => string.Equals(r, context.Room, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (rule.Dream.HasValue && rule.Dream.Value != context.IsDream)
        {
            return false;
        }

        if (rule.Crests.Count > 0 && !rule.Crests.Any(c => CrestMatches(c, context.CrestId)))
        {
            return false;
        }

        if (rule.Npcs.Count > 0)
        {
            IReadOnlyList<string> names = context.NpcNamesInRange;
            bool matched = rule.Npcs.Any(npc => names.Any(name => name.IndexOf(npc, StringComparison.OrdinalIgnoreCase) >= 0));
            if (!matched)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CrestMatches(string required, string current)
    {
        if (string.IsNullOrEmpty(required) || string.IsNullOrEmpty(current))
        {
            return false;
        }
        return string.Equals(required, current, StringComparison.OrdinalIgnoreCase) ||
               current.StartsWith(required + "_v", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadString(JToken? token)
    {
        if (token == null || token.Type == JTokenType.Null)
        {
            return null;
        }
        if (token.Type == JTokenType.String)
        {
            return token.Value<string>();
        }
        return token.ToString();
    }

    private static IEnumerable<string> ReadStringList(JToken token)
    {
        if (token is JArray array)
        {
            foreach (JToken item in array)
            {
                string? s = ReadString(item);
                if (!string.IsNullOrWhiteSpace(s))
                {
                    yield return s!;
                }
            }
        }
        else
        {
            string? s = ReadString(token);
            if (!string.IsNullOrWhiteSpace(s))
            {
                yield return s!;
            }
        }
    }

    private static bool TryReadBool(JToken token, out bool value)
    {
        value = false;
        if (token.Type == JTokenType.Boolean)
        {
            value = token.Value<bool>();
            return true;
        }
        if (token.Type == JTokenType.String)
        {
            return bool.TryParse(token.Value<string>(), out value);
        }
        return false;
    }

    private static bool TryReadDouble(JToken token, out double value)
    {
        value = 1d;
        if (token.Type == JTokenType.Float || token.Type == JTokenType.Integer)
        {
            value = token.Value<double>();
            return true;
        }
        if (token.Type == JTokenType.String)
        {
            return double.TryParse(token.Value<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
        return false;
    }

    // ---------------------------------------------------------------------
    // 条件别名解析
    // ---------------------------------------------------------------------

    private static readonly Dictionary<string, string> ZoneAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["圣堡"] = "CITY_OF_SONG",
        ["高庭"] = "HANG",
        ["高亭"] = "HANG",
        ["远野"] = "WILDS",
        ["甲木林"] = "SHELLWOOD_THICKET",
        ["壳木林"] = "SHELLWOOD_THICKET",
        ["纺洛湾"] = "PHARLOOM_BAY",
        ["纺络湾"] = "PHARLOOM_BAY",
        ["外岛"] = "UNDERSEA",
        ["地下海"] = "UNDERSEA",
        ["灰沼"] = "GREYMOOR",
        ["忆境"] = "MEMORY",
        ["梦境"] = "MEMORY",
        ["白愈厅"] = "WARD",
        ["低语书库"] = "LIBRARY",
        ["圣堡工厂"] = "UNDERSTORE",
        ["机枢核心"] = "COG_CORE",
        ["翠庭"] = "CLOVER",
        ["钟心镇"] = "BELLTOWN",
        ["骸底镇"] = "BONETOWN",
        ["苔藓洞穴"] = "MOSS_CAVE",
        ["苔栖乡"] = "MOSSTOWN",
        ["深坞"] = "DOCKS",
        ["风蚀长阶"] = "JUDGE_STEPS",
        ["猎者小径"] = "HUNTERS_NEST",
        ["罪石牢狱"] = "THE_SLAB",
        ["腐殖渠"] = "AQUEDUCT",
        ["摇篮圣所"] = "CRADLE",
        ["忆廊"] = "ARBORIUM",
        ["罪途"] = "DUSTPENS",
        ["迷瘴"] = "DUST_MAZE",
        ["雪灵山"] = "PEAK",
        ["腐汁泽"] = "SWAMP",
        ["沙噬虫道"] = "CRAWLSPACE",
        ["深渊"] = "ABYSS",
        ["火灵竹丛"] = "WISP",
        ["巨扉圣门"] = "FRONT_GATE",
        ["朝圣者憩所"] = "PILGRIMS_REST",
        ["中途酒馆"] = "HALFWAY_HOUSE",
        ["卡拉卡沙川"] = "RED_CORAL_GORGE",
        ["阿特拉织巢"] = "WEAVER_SHRINE",
        ["颓败教堂"] = "BONECHURCH",
        ["溺亡海渊"] = "KELP_FOREST",
        ["劫掠者堡垒"] = "BAY_FORT",
    };

    public static string NormalizeZone(string raw)
    {
        string value = raw.Trim();
        if (Enum.TryParse(value, true, out MapZone zone))
        {
            return zone.ToString();
        }
        return ZoneAliases.TryGetValue(value, out string? mapped) ? mapped : value;
    }

    private static readonly string[] LostVerdaniaRooms =
    {
        "Clover_01b", "Clover_02c", "Clover_03", "Clover_04b", "Clover_05c", "Clover_06",
        "Clover_10", "Clover_10_web", "Clover_11", "Clover_16", "Clover_18", "Clover_19",
        "Clover_21",
    };

    private static readonly Dictionary<string, string[]> RoomAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["第一个房间"] = new[] { "Tut_01" },
        ["初始房间"] = new[] { "Tut_01" },
        ["开始房间"] = new[] { "Tut_01" },
        ["first_room"] = new[] { "Tut_01" },
        ["特罗比奥"] = new[] { "Library_13", "Library_13b" },
        ["特罗比奥boss"] = new[] { "Library_13", "Library_13b" },
        ["特罗比奥boss战"] = new[] { "Library_13", "Library_13b" },
        ["trobbio"] = new[] { "Library_13", "Library_13b" },
        ["trobbio_boss"] = new[] { "Library_13", "Library_13b" },
        ["兽蝇"] = new[] { "Ant_19" },
        ["兽蝇boss"] = new[] { "Ant_19" },
        ["兽蝇boss战"] = new[] { "Ant_19" },
        ["beastfly"] = new[] { "Ant_19" },
        ["savagebeastfly"] = new[] { "Ant_19" },
        ["末代裁决者"] = new[] { "Coral_Judge_Arena" },
        ["末代裁决者boss"] = new[] { "Coral_Judge_Arena" },
        ["末代裁决者boss战"] = new[] { "Coral_Judge_Arena" },
        ["lastjudge"] = new[] { "Coral_Judge_Arena" },
        ["last_judge"] = new[] { "Coral_Judge_Arena" },
        ["蚤托帮"] = new[] { "Aqueduct_05" },
        ["蚤托邦"] = new[] { "Aqueduct_05" },
        ["fleatopia"] = new[] { "Aqueduct_05" },
        ["翠庭梦境"] = LostVerdaniaRooms,
        ["失落的翠庭"] = LostVerdaniaRooms,
        ["失落翠庭"] = LostVerdaniaRooms,
        ["绿王子梦境"] = LostVerdaniaRooms,
        ["绿王子的梦境"] = LostVerdaniaRooms,
        ["lostverdania"] = LostVerdaniaRooms,
        ["grove"] = LostVerdaniaRooms,
        ["圣咏殿"] = new[]
        {
            "Song_01", "Song_01b", "Song_01c", "Song_02", "Song_03", "Song_04", "Song_05",
            "Song_07", "Song_08", "Song_09", "Song_09b", "Song_10", "Song_11", "Song_12",
            "Song_13", "Song_14", "Song_15", "Song_17", "Song_18", "Song_19_Entrance",
            "Song_20", "Song_20b", "Song_24", "Song_25", "Song_26", "Song_27", "Song_28",
            "Song_29", "Song_Enclave", "Song_Enclave_Tube", "Bellway_City", "Bellshrine_Enclave",
            "Hang_07",
        },
        ["choralchambers"] = new[]
        {
            "Song_01", "Song_01b", "Song_01c", "Song_02", "Song_03", "Song_04", "Song_05",
            "Song_07", "Song_08", "Song_09", "Song_09b", "Song_10", "Song_11", "Song_12",
            "Song_13", "Song_14", "Song_15", "Song_17", "Song_18", "Song_19_Entrance",
            "Song_20", "Song_20b", "Song_24", "Song_25", "Song_26", "Song_27", "Song_28",
            "Song_29", "Song_Enclave", "Song_Enclave_Tube", "Bellway_City", "Bellshrine_Enclave",
            "Hang_07",
        },
    };

    public static IEnumerable<string> ExpandRoomAlias(string raw)
    {
        string value = raw.Trim();
        if (RoomAliases.TryGetValue(value, out string[]? mapped))
        {
            return mapped;
        }
        return new[] { value };
    }

    private static readonly Dictionary<string, string> CrestAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["野兽"] = "Warrior",
        ["野兽纹章"] = "Warrior",
        ["Beast"] = "Warrior",
        ["Warrior"] = "Warrior",
        ["猎手"] = "Hunter",
        ["猎人"] = "Hunter",
        ["猎手纹章"] = "Hunter",
        ["Hunter"] = "Hunter",
        ["收割者"] = "Reaper",
        ["收割者纹章"] = "Reaper",
        ["Reaper"] = "Reaper",
        ["漫游者"] = "Wanderer",
        ["漫游者纹章"] = "Wanderer",
        ["朝圣者"] = "Wanderer",
        ["Wanderer"] = "Wanderer",
        ["Pilgrim"] = "Wanderer",
        ["女巫"] = "Witch",
        ["女巫纹章"] = "Witch",
        ["Witch"] = "Witch",
        ["建筑师"] = "Toolmaster",
        ["建筑师纹章"] = "Toolmaster",
        ["Toolmaster"] = "Toolmaster",
        ["Architect"] = "Toolmaster",
        ["萨满"] = "Spell",
        ["萨满纹章"] = "Spell",
        ["Spell"] = "Spell",
        ["Shaman"] = "Spell",
        ["远航者"] = "Seafarer",
        ["远航者纹章"] = "Seafarer",
        ["Seafarer"] = "Seafarer",
        ["Spinner"] = "Spinner",
        ["Cloakless"] = "Cloakless",
        ["无披风"] = "Cloakless",
        ["Cursed"] = "Cursed",
    };

    public static string NormalizeCrest(string raw)
    {
        string value = raw.Trim();
        return CrestAliases.TryGetValue(value, out string? mapped) ? mapped : value;
    }

    private static readonly Dictionary<string, string> NpcAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["歇尔马"] = "Sherma",
        ["谢尔玛"] = "Sherma",
        ["谢尔马"] = "Sherma",
        ["sherma"] = "Sherma",
    };

    public static string NormalizeNpc(string raw)
    {
        string value = raw.Trim();
        return NpcAliases.TryGetValue(value, out string? mapped) ? mapped : value;
    }
}
