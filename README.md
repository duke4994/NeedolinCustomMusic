# NeedolinCustomMusic（织忆弦针音乐替换模组）

《空洞骑士：丝之歌》模组：在特定条件下，用自定义歌曲替换**织忆弦针（Needolin）**演奏时的音乐。

## 功能

- 暂停菜单中的模组设置（需要 [ModMenu](https://thunderstore.io/c/hollow-knight-silksong/p/silksong_modding/ModMenu/)）
- 自定义歌单：把音频放进 `Audio/` 即可使用
- 四种替换模式：按条件替换、歌单循环、歌单随机、不替换
- 用 `rules.json` 按区域、房间、梦境、纹章、NPC 等条件选歌，支持随机权重
- 可选“切换模式”：按一下持续演奏，再按一下或被打断时停止
- 可选关闭织忆弦针的灵丝消耗
- 可选演奏期间无敌
- 可调自定义歌曲音量（用于补偿战斗中音乐被压低）

> 本模组只播放普通音频文件；如果希望歌曲是游戏里织忆弦针的音色，可以用同目录的工具 **song2needolin** 先把 MIDI / 音频转换成针琴音色的 WAV，再放进本模组。详见[使用自己的音乐](#使用自己的音乐)。

---

## 目录

1. [安装](#安装)
2. [游戏内设置](#游戏内设置)
3. [使用自己的音乐](#使用自己的音乐)
4. [默认歌曲与用途](#默认歌曲与用途)
5. [自定义规则 rules.json](#自定义规则-rulesjson)
6. [故障排查](#故障排查)
7. [自行构建与发布](#自行构建与发布)
8. [版权与说明](#版权与说明)

---

## 安装

1. 确保已安装 **BepInExPack_Silksong 1.0.3**。
2. 安装 **ModMenu 1.0.0**（本模组依赖它提供游戏内设置菜单）。
3. 将本模组文件夹放到游戏目录的：

   ```text
   BepInEx/plugins/Duke-NeedolinCustomMusic/
   ```

模组运行时需要的文件：

```text
BepInEx/plugins/Duke-NeedolinCustomMusic/
├─ NeedolinCustomMusic.dll   模组本体
├─ rules.json                替换规则（可编辑）
└─ Audio/                    歌曲文件夹
   ├─ chanbingbing.wav
   ├─ qiuxu.wav
   ├─ ...
   └─ hanezevecaradhina.wav   （默认共 16 首）
```

项目根目录里的 `.cs` 源码、`thunderstore/` 等文件只用于自行构建，普通安装不需要。

默认歌曲使用拼音 / ASCII 文件名，在 `rules.json` 和日志中看到的也是这些文件名，对应关系见[默认歌曲与用途](#默认歌曲与用途)。

## 游戏内设置

暂停游戏（Esc）→ **选项（Options）** → **Mods** → **织忆弦针音乐**。

| 设置项 | 默认值 | 说明 |
|---|---|---|
| 替换模式 | 满足条件时替换 | 见下方说明 |
| 消耗灵丝 | 开 | 关闭后演奏织忆弦针不消耗灵丝 |
| 弹琴时无敌 | 关 | 开启后演奏期间免疫敌人和陷阱伤害 |
| 切换模式 | 关 | 开启后按一下持续演奏，再按一下或被打断时停止；关闭为原版按住演奏 |
| 弹琴音量 | 100%（原版） | 100% / 125% / 150% / 200% / 300%。用于补偿战斗中音量被压低；修改后会在当前演奏结束后自动重新加载音频 |

**四种替换模式：**

- **满足条件时替换**：按 `rules.json` 从上到下匹配，第一条所有条件都满足的规则生效，并在该规则的歌曲池里按权重随机选一首；没有匹配规则时使用游戏原版音乐。
- **歌单循环**：忽略条件，按 `Audio/` 中文件名顺序依次选歌，每次开始演奏选下一首，最后一首之后回到第一首。
- **歌单随机**：忽略条件，每次开始演奏从 `Audio/` 中随机选一首（尽量不与上一次相同）。
- **不替换**：保持游戏原版织忆弦针音乐。

设置保存在 `BepInEx/config/io.github.duke.needolincustommusic.cfg`，也可以直接编辑该文件。

> 选歌发生在每次开始演奏的瞬间；一首歌在播放期间会循环播放。演奏中切换到特殊旋律时沿用同一首歌并保持播放进度。

## 使用自己的音乐

### 方式一：直接放入音频

把 `.wav`、`.ogg` 或 `.mp3` 文件放进模组的 `Audio/` 文件夹即可。支持子文件夹（会递归扫描），同一文件名以先扫描到的为准。每次开始演奏时都会重新扫描 `Audio/`，新加入的文件通常不需要重启游戏；`rules.json` 修改后也会在下一次开始演奏时重新读取。

- **WAV**：使用模组内置的 PCM 解码器，支持 8 / 16 / 24 / 32 位整数和 32 位浮点、单声道 / 多声道。**最稳妥，推荐优先使用。**
- **OGG / MP3**：由 Unity 异步解码，进入游戏后会在后台加载，首次使用可稍等片刻；如果开始演奏时还没加载完，会先播放原版音乐，加载完成后切换。
- 音频不需要循环点；游戏会把整首歌循环播放，建议自己裁剪首尾静音或加淡入淡出，避免循环接缝处出现明显停顿或爆音。
- 歌单按文件名排序（不区分大小写）。

放好后有两种用法：

1. 在 `rules.json` 的 `songs` 中引用文件名（配合“满足条件时替换”模式）；
2. 或直接把替换模式改成“歌单循环 / 歌单随机”，播放 `Audio/` 中的所有歌曲，不需要改规则。

### 方式二：配合 song2needolin 转换成针琴音色（推荐）

想把 MIDI 或普通音频变成《丝之歌》织忆弦针的音色，可以使用同工作区的 **song2needolin** 项目（位于 `../song2needolin`）：

1. 按 song2needolin 的 `README.md` 安装 Python 依赖并启动它（`run.bat` 或 `python app.py`）。
2. 在它的网页界面中导入自己的 **MIDI** 或 **MP3 / WAV / FLAC 等音频**。MIDI 会直接按谱面合成；音频会先自动分轨、扒谱，可试听并逐音编辑。
3. 调整好后点击“保存并试听”，再点击“下载 WAV”；也可以直接到 `song2needolin/work/outputs/` 取 `<曲目id>_out.wav`。
4. 把导出的 WAV 复制到本模组的 `Audio/` 文件夹。
   - song2needolin 输出的是 44.1 kHz、单声道、16-bit WAV，正是本模组内置解码器支持的格式，可以直接播放。
   - 文件名建议用拼音或英文（避免 Thunderstore 打包或跨平台解压时中文文件名出问题）；如使用中文名，`rules.json` 的 `file` 必须与之一致。
5. 在 `rules.json` 中把该文件名写进某条规则的 `songs`，或切换到歌单模式。

> 注意：song2needolin 转换出的声音是游戏针琴音色，不是原曲的完整编曲音色；自动扒谱得到的音符也可能不完全准确，建议转换时试听并适当逐音修正。

## 默认歌曲与用途

默认 `Audio/` 中包含 16 首歌曲，`rules.json` 已按优先级配置好对应的区域 / 房间：

| 文件 | 歌名 | 默认用途 |
|---|---|---|
| `chanbingbing.wav` | 掺冰冰 | 游戏第一个房间 `Tut_01`（与秋绪等权随机） |
| `qiuxu.wav` | 秋绪 | 游戏第一个房间 `Tut_01`（与掺冰冰等权随机） |
| `xinghongguzuan.wav` | 猩红孤钻 | 特罗比奥 Boss 房 `Library_13` / `Library_13b`（与特罗比奥等权随机） |
| `tormentedtrobbio.wav` | 特罗比奥 | 特罗比奥 Boss 房 `Library_13` / `Library_13b`（与猩红孤钻等权随机） |
| `incisivebattle.wav` | 兽蝇 | 兽蝇 Boss 房 `Ant_19`（Chapel of the Beast，与野兽纹章同一房间） |
| `lastjudge.wav` | 末代裁决者 | 末代裁决者 Boss 房 `Coral_Judge_Arena` |
| `choralchambers.wav` | 圣咏殿 | 圣咏殿别名覆盖的 33 个房间 |
| `fleatopia.wav` | 蚤托帮 | 蚤托帮村落 `Aqueduct_05` |
| `fangluowan.wav` | 纺洛湾 | 区域 `PHARLOOM_BAY`（纺络湾 / 纺洛湾）或 `UNDERSEA`（外岛 / 地下海），与海愿等权随机 |
| `haiyuan.wav` | 海愿 | 同上，与纺洛湾等权随机 |
| `lostverdania.wav` | 翠庭 | 当前翠庭 `Clover_01` / `Clover_20`，以及翠庭梦境（失落的翠庭）13 个房间 |
| `bilewater.wav` | 腐汁泽 | 区域 `SWAMP`（腐汁泽） |
| `bellhart.wav` | 钟心镇 | 区域 `BELLTOWN`（钟心镇） |
| `highhalls.wav` | 高亭 | 区域 `HANG`（高庭 / 高亭） |
| `hanezevecaradhina.wav` | Hanezeve Caradhina | 区域 `ABYSS`（深渊） |
| `fudahuang.wav` | 赴大荒 | 区域 `WILDS`（远野）或 `SHELLWOOD_THICKET`（甲木林 / 壳木林） |

## 自定义规则 rules.json

`rules.json` 位于模组目录根下，UTF-8 编码的 JSON。规则从上到下依次判断，**第一条所有条件都满足的规则生效**（先写的优先）。

```json
{
  "version": 1,
  "rules": [
    {
      "name": "规则显示名（只用于日志）",
      "enabled": true,
      "conditions": {
        "zone": "圣堡",
        "room": "Library_13",
        "dream": true,
        "crest": "野兽纹章",
        "npc": "歇尔马"
      },
      "songs": [
        { "file": "chanbingbing.wav", "weight": 1 },
        { "file": "qiuxu.wav", "weight": 3 }
      ]
    }
  ]
}
```

### 匹配规则

- `rules` 数组从上到下检查，第一条匹配的规则生效。
- 同一条规则里，`conditions` 中出现的所有字段必须同时满足（AND）。
- 同一个字段写数组表示“任意一个满足即可”（OR），例如 `"zone": ["WILDS", "SHELLWOOD_THICKET"]`。
- 不写 `conditions` 或写 `{}` 的规则永远满足（兜底规则，建议放在最后）。
- `enabled: false` 可临时停用规则而不删除。
- 条件字段写错时，该规则会被标记为无效并停用，日志中会给出警告。
- 文件末尾的 `examples` 字段只是示例，不会被加载；复制到 `rules` 中才生效。
- 修改 `rules.json` 后，下一次开始演奏时自动重新读取，无需重启游戏；如果 JSON 写错，会保留上一次成功加载的规则并在日志报错。

### 条件字段

| 字段 | 类型 | 含义 |
|---|---|---|
| `zone` | 字符串或数组 | 当前所在大区域。可写英文 MapZone 枚举名（如 `"CITY_OF_SONG"`）或中文别名（见下表） |
| `room` | 字符串或数组 | 具体房间的场景名，如 `"Tut_01"`、`"Library_13"`；也可用下面的房间别名。不区分大小写 |
| `dream` | 布尔 | `true`：处于梦境 / 忆境（`GameManager.IsMemoryScene()`）；`false`：不在梦境 |
| `crest` | 字符串或数组 | 当前装备的纹章，可写中文或英文名称（见下表） |
| `npc` | 字符串或数组 | 当前**能用织忆弦针与之交互**的 NPC；匹配交互范围内 NPC 对象名或文本集合名 |

> `zone` 和 `room` 都可以写数组；数组表示“任意一个满足即可”。

### 中文区域别名（zone）

| 中文 | MapZone | 中文 | MapZone |
|---|---|---|---|
| 圣堡 | `CITY_OF_SONG` | 高庭 / 高亭 | `HANG` |
| 远野 | `WILDS` | 甲木林 / 壳木林 | `SHELLWOOD_THICKET` |
| 纺洛湾 / 纺络湾 | `PHARLOOM_BAY` | 外岛 / 地下海 | `UNDERSEA` |
| 灰沼 | `GREYMOOR` | 忆境 / 梦境 | `MEMORY` |
| 白愈厅 | `WARD` | 低语书库 | `LIBRARY` |
| 圣堡工厂 | `UNDERSTORE` | 机枢核心 | `COG_CORE` |
| 翠庭 | `CLOVER` | 钟心镇 | `BELLTOWN` |
| 骸底镇 | `BONETOWN` | 苔藓洞穴 | `MOSS_CAVE` |
| 苔栖乡 | `MOSSTOWN` | 深坞 | `DOCKS` |
| 风蚀长阶 | `JUDGE_STEPS` | 猎者小径 | `HUNTERS_NEST` |
| 罪石牢狱 | `THE_SLAB` | 腐殖渠 | `AQUEDUCT` |
| 摇篮圣所 | `CRADLE` | 忆廊 | `ARBORIUM` |
| 罪途 | `DUSTPENS` | 迷瘴 | `DUST_MAZE` |
| 雪灵山 | `PEAK` | 腐汁泽 | `SWAMP` |
| 沙噬虫道 | `CRAWLSPACE` | 深渊 | `ABYSS` |
| 火灵竹丛 | `WISP` | 巨扉圣门 | `FRONT_GATE` |
| 朝圣者憩所 | `PILGRIMS_REST` | 中途酒馆 | `HALFWAY_HOUSE` |
| 卡拉卡沙川 | `RED_CORAL_GORGE` | 阿特拉织巢 | `WEAVER_SHRINE` |
| 颓败教堂 | `BONECHURCH` | 溺亡海渊 | `KELP_FOREST` |
| 劫掠者堡垒 | `BAY_FORT` | | |

英文 MapZone 枚举名也可以直接使用（不区分大小写），例如 `MOSS_CAVE`、`WILDS`、`PHARLOOM_BAY`。

### 房间别名（room）

| 写法 | 实际匹配的场景 |
|---|---|
| `第一个房间` / `初始房间` / `开始房间` / `first_room` | `Tut_01`（游戏开局第一个房间） |
| `特罗比奥` / `特罗比奥boss` / `特罗比奥boss战` / `trobbio` / `trobbio_boss` | `Library_13`、`Library_13b`（特罗比奥 Boss 战房间） |
| `兽蝇` / `兽蝇boss` / `兽蝇boss战` / `beastfly` / `savagebeastfly` | `Ant_19`（Chapel of the Beast，第一次兽蝇与野兽纹章同一房间） |
| `末代裁决者` / `末代裁决者boss` / `末代裁决者boss战` / `lastjudge` / `last_judge` | `Coral_Judge_Arena`（末代裁决者 Boss 战房间） |
| `蚤托帮` / `蚤托邦` / `fleatopia` | `Aqueduct_05`（蚤托帮村落） |
| `圣咏殿` / `choralchambers` | `Song_01`、`Song_01b`、`Song_01c`、`Song_02`、`Song_03`、`Song_04`、`Song_05`、`Song_07`、`Song_08`、`Song_09`、`Song_09b`、`Song_10`、`Song_11`、`Song_12`、`Song_13`、`Song_14`、`Song_15`、`Song_17`、`Song_18`、`Song_19_Entrance`、`Song_20`、`Song_20b`、`Song_24`、`Song_25`、`Song_26`、`Song_27`、`Song_28`、`Song_29`、`Song_Enclave`、`Song_Enclave_Tube`、`Bellway_City`、`Bellshrine_Enclave`、`Hang_07`（共 33 个房间） |
| `翠庭梦境` / `失落的翠庭` / `失落翠庭` / `绿王子梦境` / `绿王子的梦境` / `lostverdania` / `grove` | `Clover_01b`、`Clover_02c`、`Clover_03`、`Clover_04b`、`Clover_05c`、`Clover_06`、`Clover_10`、`Clover_10_web`、`Clover_11`、`Clover_16`、`Clover_18`、`Clover_19`、`Clover_21`（共 13 个，绿王子在翠庭演奏《深邃挽歌》后进入的“失落的翠庭”） |

也可以直接写场景名（如 `"Tut_01"`、`"Library_13"`），或写数组；数组包含多个房间/别名时，任一匹配即满足该条件。

> 说明：翠庭当前区域（`Clover_01`、`Clover_20`）与翠庭梦境（失落的翠庭 13 个房间）是两组不同房间；`MapZone = MEMORY` 的其他忆境场景不在翠庭范围内。兽蝇第一次遭遇在 `Ant_19`；远野第二次兽蝇在 `Bone_East_08`，属于 `WILDS`，会命中远野区域规则。

### 纹章别名（crest）

| 写法（不区分大小写） | 内部标识 |
|---|---|
| 野兽 / 野兽纹章 / Beast / Warrior | `Warrior` |
| 猎手 / 猎人 / 猎手纹章 / Hunter | `Hunter` |
| 收割者 / 收割者纹章 / Reaper | `Reaper` |
| 漫游者 / 漫游者纹章 / 朝圣者 / Wanderer / Pilgrim | `Wanderer` |
| 女巫 / 女巫纹章 / Witch | `Witch` |
| 建筑师 / 建筑师纹章 / Architect / Toolmaster | `Toolmaster` |
| 萨满 / 萨满纹章 / Shaman / Spell | `Spell` |
| 远航者 / 远航者纹章 / Seafarer | `Seafarer` |
| 无披风 / Cloakless | `Cloakless` |
| Spinner | `Spinner` |
| Cursed | `Cursed` |

### NPC 别名（npc）

| 写法 | 匹配名称 |
|---|---|
| 歇尔马 / 谢尔玛 / 谢尔马 / Sherma | `Sherma` |

NPC 条件只在“能用织忆弦针交互”的范围内生效；也可以写 NPC 的对象名或文本集合名。示例写法见 `rules.json` 末尾的 `examples`。

### 歌曲与权重

`songs` 可以是字符串数组（权重默认 1），也可以是对象数组：

```json
"songs": [
  { "file": "chanbingbing.wav", "weight": 2 },
  { "file": "qiuxu.wav", "weight": 1 }
]
```

- `weight` 越大被随机抽中的概率越高（上例约 2:1）。
- `file` 写 `Audio/` 中的文件名（带或不带扩展名均可，带扩展名最稳妥）。
- 每次开始演奏时，在匹配规则内按权重随机抽一次；文件不存在或加载失败的歌曲会被跳过。

### 默认规则（按优先级）

| 顺序 | 规则 | 条件 | 歌曲（随机池） |
|---|---|---|---|
| 1 | 游戏第一个房间 | `room: Tut_01` | 掺冰冰 / 秋绪（等权） |
| 2 | 特罗比奥 Boss 战房间 | `room: [Library_13, Library_13b]` | 猩红孤钻 / 特罗比奥（等权） |
| 3 | 兽蝇 Boss 战房间 | `room: 兽蝇` → `Ant_19` | 兽蝇 |
| 4 | 末代裁决者 Boss 战房间 | `room: 末代裁决者` → `Coral_Judge_Arena` | 末代裁决者 |
| 5 | 圣咏殿 | `room: 圣咏殿`（33 个房间） | 圣咏殿 |
| 6 | 蚤托帮 | `room: 蚤托帮` → `Aqueduct_05` | 蚤托帮 |
| 7 | 纺络湾（含外岛） | `zone: [PHARLOOM_BAY, UNDERSEA]` | 纺洛湾 / 海愿（等权） |
| 8 | 翠庭 | `room: [Clover_01, Clover_20]` | 翠庭 |
| 9 | 翠庭梦境（失落的翠庭） | `room: 翠庭梦境`（13 个房间） | 翠庭 |
| 10 | 腐汁泽 | `zone: 腐汁泽` | 腐汁泽 |
| 11 | 钟心镇 | `zone: 钟心镇` | 钟心镇 |
| 12 | 高庭（高亭） | `zone: 高亭` | 高亭 |
| 13 | 深渊 | `zone: 深渊` | Hanezeve Caradhina |
| 14 | 远野与甲木林 | `zone: [WILDS, SHELLWOOD_THICKET]` | 赴大荒 |

房间规则都排在对应大区域规则之前，因此具体房间会优先匹配；如果你新增了范围较大的区域规则（如“处于圣堡时”），请把它放在更具体的房间规则之后，否则会抢先匹配。

## 故障排查

- 日志文件：`BepInEx/LogOutput.log`，搜索 `[NeedolinCustomMusic]`。
- 日志会打印已加载的音频数量、每条规则摘要，以及每次演奏的匹配结果（区域 / 房间 / 梦境 / 纹章 / 歌曲）。
- 规则 JSON 写错：日志会报错并保留上一次成功加载的规则。
- 找不到音频：日志会提示“引用了当前不存在的音频：xxx（应放在 Audio 文件夹）”。确认文件在 `Audio/` 中，且 `file` 与文件名一致。
- 没有替换音乐：检查替换模式是否为“满足条件时替换”、`rules.json` 是否匹配当前房间/区域、`Audio/` 是否为空；必要时重启游戏确认日志。
- OGG / MP3 第一次没生效：正在后台异步加载，稍等片刻或在开始演奏前先切换一次；WAV 是同步加载，最省心。
- 战斗里弹琴声音变小：游戏混音会压低音乐，可把“弹琴音量”调到 125%–300% 补偿。
- 游戏更新后模组失效：需要等待或自行用新版依赖重新构建模组。

## 自行构建与发布

普通使用不需要构建。若修改源码后需要重新打包：

```powershell
dotnet build
```

- 需要 **.NET 10 SDK**。
- 首次还原依赖需要访问 nuget.org、nuget.bepinex.dev 和 Silksong 模组源。
- 配置 `SilksongPath.props` 后，构建会自动把 DLL、`rules.json` 与 `Audio/` 部署到本机游戏的 `BepInEx/plugins/Duke-NeedolinCustomMusic/`。
- 构建同时会通过 `tcli` 生成 Thunderstore 包（`thunderstore/dist/`），打包内容与版本由 `thunderstore/thunderstore.toml`、`Directory.Build.props` 控制。

主要源码文件：

| 文件 | 作用 |
|---|---|
| `Plugin.cs` | 模组入口、BepInEx 配置项与 ModMenu 界面 |
| `Rules.cs` | `rules.json` 解析、别名与条件匹配 |
| `AudioLibrary.cs` | 扫描 / 加载 `Audio/` 中的 WAV、OGG、MP3 |
| `NeedolinController.cs` | 演奏生命周期与选歌、播放 |
| `Patches.cs` | Harmony 补丁（拦截原版织忆弦针音频） |
| `InputToggle.cs` | 切换模式 |
| `WavLoader.cs` | 内置 WAV 解码器 |
| `GameAccess.cs` / `GameContext.cs` | 读取游戏状态、区域、纹章、NPC |

## 版权与说明

- 《空洞骑士：丝之歌》相关音频、角色与名称版权归 **Team Cherry** 及相关权利人所有。
- 默认 `Audio/` 中的歌曲仅供本地个人使用；发布或分享整合包前请自行确认各歌曲的授权。
- 使用 song2needolin 转换得到的针琴采样来源于游戏原曲录音，**请勿随模组、整合包或公开仓库再分发这些游戏提取的音频**。
- 本模组依赖 BepInEx、Harmony 与 ModMenu，请遵循各自的上游许可。
