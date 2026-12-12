# Osty —《杀戮尖塔 2》独立角色模组（开发者协作手册）

当前模组版本为 `0.9.16`。

> 本文档面向模组开发组成员（程序 / 策划 / 美术 / 测试），涵盖环境搭建、代码架构、新增内容流程、STS2 引擎与 BaseLib 踩坑记录、协作规范及版本更新日志。

- **目标游戏版本**：《杀戮尖塔 2》（Slay the Spire 2）Windows Steam 公测版 `v0.115.0`（Godot `4.5.1` / `.NET 9.0`）
- **核心前置依赖**：`BaseLib >= 3.4.9`（Steam Workshop ID `3737335127`，含 `BaseLibCompatibilityHelper`）
- **模组 ID / 角色 ID / 根命名空间**：`Osty` / `OSTY-RIBWRIGHT` / `Osty`

---

## 目录

- [1. 开发者快速上手（环境与构建）](#1-开发者快速上手环境与构建)
- [2. 代码架构与核心模块导览](#2-代码架构与核心模块导览)
- [3. 新增内容标准流程（卡 / 遗物 / 能力 / 文本 / 美术）](#3-新增内容标准流程卡--遗物--能力--文本--美术)
- [4. 核心开发规范与踩坑清单（必读）](#4-核心开发规范与踩坑清单必读)
- [5. 实机自动化回归测试与本地部署](#5-实机自动化回归测试与本地部署)
- [6. Git 协作与仓库卫生规范](#6-git-协作与仓库卫生规范)
- [7. 更新日志（Changelog）](#7-更新日志changelog)

---

## 1. 开发者快速上手（环境与构建）

### 本地依赖

1. 安装《杀戮尖塔 2》Steam 公测分支 `v0.114.0` 与 `BaseLib 3.4.9`。
2. 安装 **Python 3**（用于执行 `tools/pack_localization.py` 校验 JSON 并生成 Godot 4.5.1 `Osty.pck`）。
3. 具备以下任意一种 C# 13 编译环境（`tools/build.ps1` 会自动检测）：
   - `.NET 9 SDK`（`dotnet build`）
   - Visual Studio 2022 BuildTools（内置 `csc.exe`，无 .NET SDK 时自动回退）
   - PowerShell 7（传入 `-UseEmbeddedRoslyn` 使用内置 Roslyn）

### 一键构建

在项目根目录执行（**跨机器务必通过 `-GameDir` 和 `-BaseLibDir` 传入你本机的路径**，不要修改脚本默认值提交到仓库）：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\build.ps1 `
  -GameDir "<你的Steam路径>\steamapps\common\Slay the Spire 2" `
  -BaseLibDir "<你的Steam路径>\steamapps\workshop\content\2868840\3737335127\BaseLib"
```

使用 PowerShell 7 时可加 `-UseEmbeddedRoslyn`：

```powershell
pwsh -NoProfile -File .\tools\build.ps1 -UseEmbeddedRoslyn `
  -GameDir "<你的游戏目录>" -BaseLibDir "<你的BaseLib目录>"
```

**构建流程做了什么**：
1. 编译 `src/**/*.cs` → `dist/Osty/Osty.dll`
2. 调起游戏自带 `SlayTheSpire2.exe --headless` 运行 `tools/prepare_visuals.gd`，将 `assets/` 下的 PNG/OGG 转为 Godot `.res`/`.ctex` 资源（遗物自动生成 `85×85` 小图、`256×256` 大图及 `#9852C7` 轮廓）
3. 运行 `tools/pack_localization.py` 校验中英 JSON 并打包为 Godot 4.5.1 GDPC v3 格式的 `dist/Osty/Osty.pck`
4. 再次调起 Godot 运行时执行 `verify` 阶段，逐一校验所有自定义贴图、音效、原版卡面与遗物图集引用是否存在（**零缺失才允许通过**）
5. 复制 `mod_manifest.json` 至 `dist/Osty/`

---

## 2. 代码架构与核心模块导览

```text
OstyPretendsDefect/
├── Osty.csproj              # .NET 9 类库工程（引用 sts2.dll / GodotSharp.dll / 0Harmony.dll / BaseLib.dll）
├── mod_manifest.json        # 游戏加载器读取的模组清单（含 version，不打入 .pck）
├── project.godot            # Godot 4.5.1 工程配置
├── src/
│   ├── ModEntry.cs          # 模组入口、Harmony.PatchAll 初始化
│   ├── Character/
│   │   ├── Ribwright.cs                 # 角色主体 (继承 PlaceholderCharacterModel)：属性/初始牌/遗物/音效/联机手势/动画
│   │   ├── RibwrightPools.cs            # 卡池 (91张)、遗物池 (12件)、药水池 (4瓶)
│   │   ├── OstyCastAnimationPatch.cs    # 缺独立 cast 片段时将 Cast 触发器平滑映射为原版 attack_poke
│   │   ├── OstyMerchantAnimationPatch.cs# 商店 55% 速敲指待机动画
│   │   └── OstyAncientDialoguePatch.cs  # 9 位先古之民 × 4 组中英对白 (共 36 组) 路由补丁
│   ├── Cards/
│   │   ├── OstyCard.cs                  # 基础卡类：Grow/Strip/Hit/BoneDamageVar/GrowthVar/金光条件封装
│   │   ├── GripTossCard.cs              # 抓握/投掷体系卡类封装
│   │   ├── StarterCards.cs              # 4 张初始牌 (戳击/防御/护卫/出击)
│   │   ├── CommonCards.cs / UncommonCards.cs / RareCards.cs
│   │   ├── Common/ Uncommon/ Rare/      # 抓握投掷、借骨骨债、多人专属子目录
│   │   └── Ancient/                     # 2 张先古牌
│   ├── Mechanics/
│   │   ├── BoneMassService.cs           # 骨量增生/拆骨/散架结算核心 (格挡→骨量→生命)
│   │   ├── BoneMassCombatState.cs       # 战斗级骨量状态 (ConditionalWeakTable<ICombatState, ...>)
│   │   ├── BoneTurnPatch.cs             # 回合起止钩子与状态重置
│   │   ├── DamagePreviewPatch.cs        # 伤害预览隔离标记 (DamagePreviewPatch.IsActive)
│   │   ├── GripTossService.cs / GripTossCombatState.cs / GripTossHooks.cs / ITossBehaviorCard.cs
│   │   └── BoneDebtService.cs / BoneDebtCombatState.cs
│   ├── Powers/              # 20 个专属能力与状态 (含 BoneMassPower 核心承伤拦截)
│   ├── Relics/              # 12 件专属遗物 (含 BoneRelics.cs 基类与 RelicStatus 反馈)
│   ├── Potions/             # 4 瓶专属药水
│   └── Visuals/
│       ├── OstyCombatSfxPatch.cs        # 拦截 CreatureCmd.ApplyDamageResults 补齐召唤物奥斯提受击护甲音
│       ├── OstyBattlePresentationPatch.cs # 随最大生命缩放体型 + 挂载待结算骨债提示
│       ├── OstyGripHandControl.cs / OstyHandAtlas.cs / OstyTossVisual.cs # 浮骨 HUD 与投掷轨迹表现
│       ├── CardGripOverlayHelper.cs / CardDebtChainVisualHelper.cs       # 手牌攥紧/债链覆盖层
│       ├── OstyDebtSfx.cs / OstyGripTossSfx.cs                           # 债务与投掷自定义 OGG/FMOD 音效
│       └── TouchOfOrobasPatch.cs        # 升级初始遗物替换逻辑 (指骨核心 → 幽火指骨核心)
├── Osty/
│   ├── localization/{zhs,eng}/          # 双语 JSON：cards / characters / powers / relics / potions / ancients / gameplay_ui
│   ├── scenes/ & shaders/               # Godot 场景与着色器
├── assets/
│   ├── images/{cards,relics,powers}/    # 卡面 (500×380)、遗物 (256×256)、能力图标 (128×128)
│   ├── source/{portraits,menu}/         # 初始卡面、角色头像、联机宝箱房 4 套手势源图
│   └── audio/                           # 6 个自定义 OGG 音效
├── tools/                               # build.ps1 / prepare_visuals.gd / pack_localization.py
└── workshop/workshop.json               # Steam 工坊发布元数据
```

### 核心数据规模与官方对齐约束

| 维度 | 现状规格 | 必须维持的约束 |
|---|---|---|
| 角色基础 | `75 HP` / `99 金币` / `3 能量` / `0 球位`；初始 `4戳击 4防御 1护卫 1出击` + `指骨核心` | — |
| 卡池总数 | **91 张**（`4 初始 / 20 普通 / 38 罕见 / 27 稀有 / 2 先古`）+ **3 张核心衍生牌**（骨块 / 借骨 / 骨债）+ **1 张联机衍生牌**（骨茧） | 严格对齐官方 STS2 角色 91 张配比（`32 攻 / 38 技 / 21 能`）：<br>稀有 `8 攻 / 9 技 / 10 能`；罕见 `11 攻 / 17 技 / 10 能`；普通 `10 攻 / 10 技 / 0 能`；**5 张多人专属牌**（3 罕见 + 2 稀有，单人自动过滤） |
| 遗物 | **12 件**（1 初始 + 1 升级初始 + 1 先古替换 + 3 普通 + 2 罕见 + 3 稀有 + 1 商店） | `85×85` 小图 + `256×256` 大图 + `#9852C7` 图鉴轮廓；大遗物名录需登记在 `tools/build.ps1` 的 `$largeRelics` |
| 能力 / 药水 / 对白 | 20 能力图标 / 4 瓶药水 / 9 位先古 × 4 组（36 组）双语对白 | 零缺失键、零回退占位图 |

---

## 3. 新增内容标准流程（卡 / 遗物 / 能力 / 文本 / 美术）

### 新增或重做卡牌 Checklist
1. **代码实现**：在 `src/Cards/` 对应目录继承 `OstyCard` 或 `GripTossCard`，标注 `[Pool(typeof(RibwrightCardPool))]`（多人专属卡覆写 `MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly`）。
2. **动态预览与金光**：有条件触发或本场/本回合首次加成的卡牌，覆写 `IsConditionalEffectActive` 以提供手牌金光提示；动态数值走 `CanonicalVars`（`Growth(...)`、`BoneDamageVar` 等），勿硬编码进文本。
3. **双语文本**：同步编辑 `Osty/localization/zhs/cards.json` 和 `eng/cards.json`（键名格式：`OSTY-<SNAKE_CLASS_NAME>.title` / `.description`）。
4. **卡面美术**：将 `500×380` RGB PNG 放入 `assets/images/cards/<portrait_name>.png`（文件名与构造参数一致，构建脚本自动转 `.res` 并校验）。
5. **回归用例**：在 `../verification/OstyV4Regression.cs` 中补充正常/升级/边界断言。

### 新增遗物 Checklist
1. 继承 `OstyRelic`（见 `src/Relics/BoneRelics.cs`），注意 `AfterCombatEnd` 重置单场/单回合视觉状态（`RelicStatus` / `DisplayAmount`）。
2. 将 `256×256` RGBA PNG 放入 `assets/images/relics/<icon_name>.png`，并将 `<icon_name>` 加入 `tools/build.ps1` 的 `$largeRelics` 数组。
3. 同步写入 `Osty/localization/{zhs,eng}/relics.json`（`.title` / `.description` / `.flavor`）。
4. 在 `OstyV4Regression.cs` 验证尺寸（85×85 & 256×256）与触发逻辑。

### 修改多人交互与音效 Checklist
- **多人 Ping 气泡**：位于 `Osty/localization/{zhs,eng}/characters.json` 的 `OSTY-RIBWRIGHT.banter.alive.endTurnPing` 与 `banter.dead.endTurnPing`（支持官方 `[jitter]` / `[sine]` / `[i]` BBCode）。
- **多人宝箱房手势**：源图位于 `assets/source/menu/icons/osty_{point,paper,rock,scissors}.png`，通过 `Ribwright.CustomArm*TexturePath` 注册。
- **角色音效路由**：
  - 选人 / 切场：`Ribwright.CharacterSelectSfx` / `CharacterTransitionSfx` → 复用 `ModelDb.Character<Necrobinder>()`（`necrobinder_select` / `wipe_ironclad`）。
  - 战斗内：攻击 `osty_attack`、施法/能力 `necrobinder_summon`、阵亡与骨量归零散架 `osty_die`、受击（骨量承伤与非 `Unblockable` 掉血）经 `OstyCombatSfxPatch` 调用 `SfxCmd.PlayDamage(VanillaOsty, totalImpact)` 播放 `enemy_impact_armor`。

---

## 4. 核心开发规范与踩坑清单（必读）

### 4.1 版本号更新铁律

- **每次修改前**：先读取本 `README.md` 第 3 行的当前模组版本。
- **每次修改后**：**只将最末一段数字 `+1`**（如 `0.9.2` → `0.9.3`），严禁跨段跳号或混用旧版本号序列。
- **必须同步的 5 处位置**：
  1. `README.md` 顶部当前版本号 + 文末「更新日志」新增条目
  2. `mod_manifest.json` 的 `"version"` 字段（游戏内显示的版本号唯一来源）
  3. `workshop/workshop.json` 的 `"changeNote"`
  4. 发布即装包文件名（`Osty-<version>.zip`）与包内 `安装说明.txt`
  5. 同步部署到游戏目录的 `mods/Osty/mod_manifest.json`

### 4.2 命名空间冲突铁律

- 本模组根命名空间为 **`Osty`**，与原版怪物 `MegaCrit.Sts2.Core.Models.Monsters.Osty` 重名。
- 任何引用原版奥斯提的 `.cs` 文件**必须**声明别名，禁止直接写 `Osty`：
  ```csharp
  using VanillaOsty = MegaCrit.Sts2.Core.Models.Monsters.Osty;
  ```

### 4.3 STS2 引擎 & BaseLib 实战踩坑记录

1. **`PlaceholderCharacterModel` 隐式回退陷阱**：
   - `Ribwright` 继承 `PlaceholderCharacterModel`（`PlaceholderID => "defect"`）。任何未显式覆写的属性（如过去的 `CharacterSelectSfx`、`CharacterTransitionSfx`）或 `characters.json` 缺失键都会静默回退到故障机器人（甚至生成不存在的 FMOD 路径如 `wipe_defect`）。新增角色级字段务必显式覆写并在实机测试中断言实际返回值。
2. **伤害预览期间严禁变更战斗状态**：
   - `BoneMassPower.ModifyHpLostBeforeOsty` 在悬停卡牌预览时也会被调用。所有副作用（如记录 `_pendingAbsorption`、计数变更）必须加 `if (!DamagePreviewPatch.IsActive)` 保护。
3. **跨 `await` 的状态校验与防递归**：
   - 一次效果链中途可能击杀所有敌人或结束战斗；每个 `await` 后应校验 `owner.CombatState == combat && !CombatManager.Instance.IsOverOrEnding`。
   - 限次标志位（如 `MoldChunkDrewThisCombat`、`SlipHandDrewThisTurn`、`ReToss` 防递归）必须在 `await` **之前**置位。
4. **私有方法 Harmony 补丁**：
   - `CreatureCmd.ApplyDamageResults` 在 `sts2.dll` 中为 `private`，Harmony 补丁须使用字符串名称 `[HarmonyPatch(typeof(CreatureCmd), "ApplyDamageResults")]`，不要使用 `nameof(...)`。
5. **原版奥斯提骨架无独立 `cast` 动画**：
   - STS2 `v0.114.0` 的奥斯提 Spine 骨架没有 `cast` 片段。`OstyCastAnimationPatch` 在 `NCreature.SetAnimationTrigger` Prefix 中改写为 `attack_poke`；由于 `CreatureCmd.TriggerAnim` 先播放 `CastSfx` 再调 `SetAnimationTrigger`，改写触发器不会吞掉施法音效。
6. **战斗内状态托管与旧档兼容**：
   - 所有战斗级自定义状态（骨量、抓握、骨债）必须挂在 `ConditionalWeakTable<ICombatState, ...>` 下，保证新战斗与退出续档自动干净复位。
   - 退役卡牌 `OstyBoneToss` 必须留在隐藏 `TokenCardPool`（`showInCardLibrary: false`），禁止直接删类，否则含旧卡的存档会加载报错。
7. **状态/诅咒伤害吸收边界**：
   - 骨量吸收敌方攻击以及可格挡的状态/诅咒伤害（灼伤、凋零、腐化等）；中毒、直接失血及 `ValueProp.Unblockable`（如召来）必须穿透骨量直接扣血，且 `OstyCombatSfxPatch` 不应对 `Unblockable` 扣血误播护甲受击音。
8. **大遗物图标回退坑**：
   - `OstyRelic.BigIconPath` 须使用 `fallbackLarge: true` 并校验 `ResourceLoader.Exists`，否则图鉴或详情页可能错误拿到 `85×85` 糊图。

### 4.4 本地化与策划文案规范

- `Osty/localization/zhs/*.json` 与 `eng/*.json` 保持键位 1:1 同步，**UTF-8（无 BOM）+ LF**。
- 中文与数字/变量之间**零空格**（例：`造成10点伤害`、`每场战斗首次打出时，抽1张牌`）。
- 关键词用 `[gold]...[/gold]` 标注；严格区分 `[gold]消耗[/gold]`（卡牌关键词 Exhaust）与普通动词 `消耗`（扣除骨量，不加 `[gold]`）。
- 不写 `（向上取整）` / `（向下取整）` / `rounded up` / `rounded down`。
- 策划设计原则：卡牌文本保持精炼，避免单卡塞入多重无关联收益，重点打磨组件间的跨卡联动；骨债默认惩罚锚点（`4` 骨自然违约 / `2` 骨无豁免掷出）不轻易削弱。

### 4.5 美术与原版资源提取提示

- **自定义贴图规格**：卡面 `500×380` RGB PNG；遗物 `256×256` RGBA PNG；能力图标 `128×128` RGBA PNG。
- **游戏本体原版素材**：STS2 磁盘上没有散装原版怪物/角色图，所有 Spine 骨骼与贴图均在 `SlayTheSpire2.pck` 中。如需提取原版怪物全身立绘作为画卡参考，须用 `SlayTheSpire2.exe --windowed`（非 `--headless`）配合透明 `SubViewport` 离屏渲染，且对含 `normal` / `phobia` 皮肤的怪物（如 `skulking_colony`、`the_obscura`）必须显式切换至 `"normal"` 皮肤，对含屏幕外预置槽位的怪物（如 `soul_nexus`）需剔除超界槽位。

---

## 5. 实机自动化回归测试与本地部署

### 运行全量实机回归

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ..\verification\check-v4.ps1 `
  -LogPath ..\verification\runtime-check-v0.9.2.log
```

- 回归套件在系统临时目录创建完全隔离的测试存档，**不会污染你自己的正式存档**。
- 编写新断言时的注意点：`OstyV4Regression.cs` 在单场战斗中连续跑多组用例，测试抽牌/受击时请注意：
  - 弃牌堆里先前打出的**锻掌**（`OstyRightHand`）会在单次增生 `≥5` 时自动回手，验证抽牌数请直接比对 `PileType.Draw` 差值而非仅看手牌数。
  - 验证骨量承伤前须先清空角色身上上一组测试残留的格挡与能力。

### 本地部署到游戏目录

1. **先确认 `SlayTheSpire2.exe` 已正常关闭**（严禁强杀正在运行的游戏进程）。
2. 将 `dist/Osty/` 下的 `Osty.dll`、`Osty.pck`、`mod_manifest.json` 覆盖到 `<GameDir>/mods/Osty/`，并确保 `mods/` 下没有第二个重复的奥斯提旧目录（如 `OstyPretendsDefect/`、`Osty？/`），顺手清理残留的 `*.TMP`。
3. 核对 `dist/Osty`、`mods/Osty`、`install/Osty` 与发布 zip 的 SHA-256 一致后再提测或发布。

---

## 6. Git 协作与仓库卫生规范

项目仓库为 [xuanling-science/Osty](https://github.com/xuanling-science/Osty)。在项目目录使用 Git for Windows 和 PowerShell 运行以下命令，支持 Windows PowerShell 5.1 与 PowerShell 7。

```powershell
.\tools\sync-git.ps1 -Action Pull
.\tools\sync-git.ps1 -Action Push -Message "说明本次修改"
```

`Pull` 要求工作区干净，只将本地 `main` 快进到远端。传入 `-Message` 时，`Push` 会提交项目内所有未被忽略的修改，然后推送到 `origin/main`。如果远端已有新提交，脚本会停下来保留本地改动。

要同时更新仓库中 `Osty/` 的即装文件，先构建，再用 `.\tools\sync-git.ps1 -Action Push -Message "说明本次修改" -PublishBuild`。脚本会核对构建与源码版本，并同步安装说明。

1. **推荐 `.gitignore`**：
   ```gitignore
   dist/
   bin/
   obj/
   .vs/
   .godot/
   *.TMP
   *.log
   *.zip
   ```
2. **禁止提交的文件**：
   - 游戏本体受版权保护的二进制/包体（`sts2.dll`、`SlayTheSpire2.pck`、FMOD `.bank`）与第三方依赖（`BaseLib.dll` / `BaseLib.pck`）。
   - 大体积打包产物（`dist/*.zip`、`dist/Osty/Osty.pck`）——玩家测试包统一上传至 GitHub Releases 或群文件。
3. **提 PR / 合入前自检**：
   - [ ] 已按 `README.md` 当前版本号末位 `+1` 同步更新版本与下方更新日志
   - [ ] `zhs` 与 `eng` 所有改动 JSON 均通过语法校验且中英键位完全对齐
   - [ ] `tools/build.ps1` 编译与 Godot 资源校验 0 错误通过
   - [ ] `verification/check-v4.ps1` 全量实机回归通过（含本次改动的专项断言）

---

## 7. 更新日志（Changelog）

> **协作约定**：每位开发者合入功能/数值/美术/修复改动并递增版本号后，请按下方模板在**本节最上方**追加一条版本记录，注明改动人/模块与关键影响点，方便组内同步。

<!-- 新版本记录模板（复制粘贴到最上方使用）：
### v0.9.x（YYYY-MM-DD）
- **改动人 / 范围**：
- **新增**：
- **平衡性调整**：
- **美术与音效**：
- **修复与底层优化**：
- **验证记录**：
-->

### v0.9.16（2026-12-12）

- 本次更新加入了每张卡牌的全新打出动作

### v0.9.14（2026-12-12）
- **多人实战 Bug 集中修复**：
  - **骨量承伤统一口径**：`BoneMassService.CanAbsorbDamage` 统一改为 `!props.HasFlag(ValueProp.Unblockable)`，彻底修复`荆棘`、`腐朽/瓦解`（`DisintegrationPower`）、`缠绕`、`火焰屏障`、`电击`、`炸弹`等全部可格挡伤害负面效果/能力绕过骨量的问题；所有真实直接扣血（`中毒`、`窒息`、`招手`、`懊悔`、骨债溢伤等 `Unblockable`）仍正确绕过骨量直接扣血。
  - **掷出选牌防队友抢扔卡死**：新增 `HandSelectionSyncPatch`（拦截 `NPlayerHand.Remove` 与 `RevalidateSelectionAfterStateChange`），当玩家已点选待确认的掷出手牌在确认前被队友「这是啥？扔了」先一步掷出时，立即从待确认区清理该牌并恢复手牌中其余可选牌的点选与确认状态；同时在 `GripTossCard.SelectHandAsync` 与 `蓄势待掷` 补入同帧重试兜底。
  - **宝箱房剪刀手势修复**：`prepare_visuals.gd` 与 `build.ps1` 补齐 `osty_scissors.png` 打包与校验，`Ribwright.CustomArmScissorsTexturePath` 改为独立剪刀手贴图 `res://Osty/icons/osty_scissors.ctex`（不再复用前指手势）。
  - **「这是啥？扔了」显示队友实时鼠标**：新增 `OstyAllyPeekRemoteCursorVisibilityPatch` 并在选牌弹窗打开期间将 `NGame.Instance.RemoteCursorContainer` 提至顶层（`ZIndex = 100`，关闭自动还原），同时取消被选者侧对鼠标移动事件的吞噬，奥斯提侧现在可直接在手牌最上层实时看到被选队友鼠标移动示意。
  - **多人画笔与瞄准线配色**：为 `Ribwright` 补全专属深紫色地图画笔 `MapDrawingColor`（`#6F2DA8`）与紫色多人瞄准线 `RemoteTargetingLineColor`（`#B47CFF`）；同时补齐 `OstyBoneCocoon` 的 `MultiplayerOnly` 标记。
- **验证记录**：`OstyV4Regression.cs` 补齐荆棘/腐朽骨量吸收、剪刀手势贴图尺寸、深紫画笔配色与 `OstyBoneCocoon` 多人标记断言，全量 V4 + M5 回归通过（`runtime-check-v0.9.14.log`）。

### v0.9.13（2026-12-11）
- **「这是啥？扔了」指向骨手视觉调整**：放大指向骨手尺寸（缩放 `0.58 → 0.82`）使其蓝色尾焰自然延伸超出屏幕顶部边界，同时略微提高指尖落点间距，确保放大后指尖依然完全不遮挡卡牌标题与信息。
- **验证记录**：全量 V4 + M5 回归通过（`runtime-check-v0.9.13.log`），同步发布至 GitHub 与 Steam 创意工坊。

### v0.9.12（2026-12-11）
- **「这是啥？扔了」联机弹窗稳定性与手柄体验补强**：
  - **官方手柄选牌接入**：牌槽改用原版 `NPreviewCardHolder` 并按 `NPlayerHand` 逻辑串联左右焦点环与 `NControllerManager`，支持手柄方向键/摇杆选牌、原生确认键掷出、原生悬停词条与音效，且手柄移动焦点同样实时同步指向骨手给队友。
  - **悬停防抖与动态抽牌乱序兜底**：悬停抬起时自动向下及两侧扩展命中区并柔化邻牌推开距离、加入 `45ms` 离牌缓冲防边界抖动与连发包；队友侧缓存最近一次远端悬停索引，3–4 人局动态抽牌乱序到达时可自动重新锁定指向。
  - **强版本一致与超时自动解锁**：`OstyAllyPeekHoverMessage` 增加协议版本号 `ProtocolVersion` 校验并结合 STS2 原生 `ModManager.GetGameplayRelevantModNameList()`（含模组 ID 与版本号）强校验；新增无不同步超时保护（队友侧 30 秒无悬停活动或 60 秒总上限自动解锁界面，奥斯提侧 60 秒总上限自动结束选牌并同步空选，最后 10 秒标题显示倒计时）。
- **验证记录**：`OstyV4Regression.cs` 补齐协议版本错配防护、联机强版本列表、动态抽牌乱序悬停重匹配与队友超时自动解锁断言，全量 V4 + M5 回归通过（`runtime-check-v0.9.12.log`）。

### v0.9.11（2026-12-11）
- **多人联机「这是啥？扔了」交互重做**：
  - 将「这是啥？扔了」（`OstyBorrowedWallPunch`）改为由**奥斯提亲自查看目标队友实时手牌并点选 1 张牌掷出**（新增 `OstyAllyHandPeekService`、`OstyAllyHandPeekScreen` 与 `OstyAllyPeekHoverMessage`）。
  - 奥斯提侧弹出全屏半透明选牌界面，居中提示「选择该玩家的一张手牌并掷出」，下半部分按原版手牌扇形实时展示该队友当前手牌与词条提示（骨茧灰显不可选），并复用宝箱房奥斯提指向骨手（`osty_point.ctex`）从屏幕上方伸出跟随指向当前悬停手牌。
  - 被选队友侧同步弹出锁定观看界面，居中提示「奥斯提正在选择一张手牌并掷出」，屏蔽所有鼠标/键盘操作，并基于 BaseLib `ICustomMessage` 实时同步显示奥斯提的悬停手牌与指向骨手动画；奥斯提点选完成后双方弹窗同步关闭并回到战斗执行既有伤害与跨主掷出结算。
  - 移除队友已点结束回合时的不可选限制，同时修复 2 人联机日志中发现的非战斗状态放弃游戏触发 `BoneCocoonService.HatchAllForHolderAsync` 访问空 `PlayerCombatState` 抛异常问题。
- **验证记录**：`OstyV4Regression.cs` 补齐 `OstyAllyPeekHoverMessage` 网络包序列化往返、选牌/观看双态弹窗初始化清理与脱战破茧安全断言，全量 V4 + M5 回归通过（`runtime-check-v0.9.11.log`）。

### v0.9.10（2026-12-11）
- **STS2 `v0.115.0` 适配与核心修复**：
  - 补齐 `BoneMassPower`、`AbsoluteBoneGuardPower`、`SharedMarrowPower` 对 `v0.115.0` `DamagePreviewTiming` 签名变更的适配，修复伤害绕过骨量问题。
  - 修复攥紧标记在抽/弃牌堆、地图、奖励等遮罩界面穿透显示（移除 `ZIndex = 3`、扩展隐藏条件并新增 `NCard.OnFreedToPool` 对象池清理），修复锁链解链动画池化残留与开关界面重播上锁动画，修复投掷特效/音效帧回调订阅时机与 `SubViewport` 初始化日志报错。
  - 角色图标 `osty.ctex` / `osty_outline.res` 对齐官方 `85×85` 尺寸，修复百科历史记录图标过大问题；中文选人界面与角色名称统一为「奥斯提」，并补齐 5 个原版事件与图鉴必需的 `characters.json` 双语键位。
- **机制与平衡调整**：
  - **绝对护持**：改为「本回合用于抵挡敌人攻击的骨量将在下回合开始时返还，首次触发下回合抽 1」，叠层可延续持续回合，并联动`认个主先`代承保骨。
  - **死攥不放**：叠层改为增加每张牌可保留的掷出次数（前 `{Amount}` 次）。
  - **碎骨合剂**重做为不消耗骨量触发 `{Triggers}` 次散架效果并对全体造成 `{Damage}` 伤；4 瓶专属药水全面接入 `CanonicalVars`/`DynamicVars` 支持药水倍率翻倍。
  - **破产重组**：移除升级后每张额外 `+4 格挡`；**以骨换契**：移除第二段消耗骨债增生 4 效果；**余盾化骨**：转化骨量时同步扣除对应格挡；**信用护甲**、**拆骨还债**与**握拳砸下**格挡改为 `ValueProp.Unpowered` 不受敏捷/脆弱影响（并补齐 `防御`/`死攥`/`握拳砸下` 的 `GainsBlock` 标记）。
  - **骨量散架与敌方回合**：奥斯提真实阵亡瞬间不结算散架效果（若由复活药水/遗物保命则正常结算）；敌方回合触发`不倒骨骸`立刻抽 2 并延后 1 点能量至下回合，`回旋指节`敌方回合能量同步延后。
  - **多人联机与骨茧**：修复 3–4 人选队友弹窗标题显示 `{AllyName}`；`骨茧`掷出或弃掉直接消耗并破茧，`五指连掷`不再强掷独立槽骨茧，纯投掷攻击牌温养归入降费；满手时借骨生成骨债直接进弃牌堆（移除溢出欠单记账竞态）；`借骨+`给债主增生 2；`这是啥？扔了`过滤空手队友并禁止交出骨茧；`认个主先`增加空目标安全兜底；浮骨手悬停提示纳入骨茧并移除逐张伤害列表防止溢出屏幕。
  - **其他修复**：修复 `TouchOfOrobasPatch` 返回可变实例、`骨算盘`/`灵火指骨核`第 1 回合额外回合防重复触发、`得力右臂`回手刷新数值、`OstyPortraitRenderer` 自释放与双语文案对齐。

### v0.9.9（2026-12-11）

- **Git 同步修复**：修复 Windows PowerShell 5.1 使用中文代码页时误判仓库目录的问题，并兼容中文安装说明路径。发布即装文件时，从安装说明本身读取要替换的旧版本号。

### v0.9.8（2026-12-11）
- **卡牌文案与词条提示修复**：
  - 修复`联合骨契`、`骨掌温养`与衍生牌`骨茧`牌面出现重复`消耗。`的显示 bug（移除 `cards.json` 中与 `CardKeyword.Exhaust` 自动追加冲突的手写消耗行，同时优化`骨茧`图鉴预览无空行显示）。
  - 新增右侧词条提示 **温养**（`OSTY-INCUBATE`），精简`骨掌温养`牌面描述为两行并同时挂载至`骨掌温养`与`骨茧`的 `ExtraHoverTips`。
- **验证记录**：`OstyV4Regression.cs` 新增全卡池防重复`消耗。`、`OSTY-INCUBATE` 词条与 `osty_bone_cocoon` 正式卡面断言，全量 V4 + M5 回归与三幕通关通过（`runtime-check-v0.9.8.log`）。

### v0.9.7（2026-12-11）
- **美术合入（多人联机重制卡面）**：合入 Codex 绘制的 6 张 `500×380` 新卡面资源（`osty_borrowed_wall_punch` 这是啥？扔了、`osty_shared_marrow` 认个主先、`osty_joint_guarantor` 联合骨契、`osty_lend_a_hand` 共业清算、`osty_covering_barrage` 骨掌温养、`osty_bone_cocoon` 骨茧），全面替换 v0.9.6 临时兜底卡面并重新打包 `Osty.pck`。
- **发版打包**：同步版本号至 `0.9.7`（`README.md`、`mod_manifest.json`、`workshop.json`）并生成 `Osty-0.9.7.zip` 即装包。

### v0.9.6（2026-12-10）
- **5 张多人联机专属牌全面重制**（基于《多人联机专属卡牌 重制设计案 v1.1》）：
  - **这是啥？扔了**（替换`借壁重拳`，罕见攻击 1/1 费）：造成 `4(7)` 伤并请 1 名未结束回合队友选交至多 1 张手牌，由奥斯提以未攥紧口径向目标跨主掷出（掷出加成/计数/增生/特殊抽牌/复掷归奥斯提，牌堆去向与骨债罚款归原主）。
  - **认个主先**（替换`骨肉同心`，稀有能力 2/1 费）：绑定 1 名队友；先过队友自身防护与原版召唤物后由奥斯提骨量代承剩余敌方攻击（支持`绝对护持`保骨与双奥斯提无循环接力），绑定队友每回合前 5 次出牌各使奥斯提能力来源增生 1。
  - **联合骨契**（替换`连带担保`，罕见技能 1/0 费，消耗）：向至多 2 名其他玩家抽牌堆随机洗入 1 张`借骨`（保持原相对顺序，无需队友弹窗）；借骨绑定放贷者，放贷者倒地暂不可打，打出后由放贷者承担`骨债`（支持满手欠单记账、离手补入与回合末违约结算）。
  - **共业清算**（替换`搭把手！`，罕见攻击 2/2 费，全体单段）：对全体敌人造成 `8(10)` 伤，所有存活玩家抽/手/弃牌堆每有 1 张状态或诅咒牌 `+2` 伤（上限 `8(10)` 张，牌面基础上限 `24/30`）；职业卡池更新为 `32 攻 / 38 技 / 21 能`。
  - **骨掌温养**（替换`弹幕援护`，稀有技能 1/0 费，消耗）+ 新增衍生技能 **骨茧**（`OstyBoneCocoon`，1 费消耗）：队友可将 1 张非骨茧手牌无副作用封存为奥斯提的骨茧（占 1 手牌格与独立专用攥位，五指满时仍可用且不加全局 `+3`），立即与己方回合末温养（每张原牌本战最多 3 次：首段伤害/首次格挡 `+2(3)` 或下次打出少花 1 费），离手/倒地时幂等破茧置顶原主抽牌堆。
- **验证记录**：`OstyV4Regression.cs` 同步更新卡池配比并补齐全部 5 张多人新牌与`骨茧`边界实机断言，全量 V4 + M5 回归与三幕通关通过（`runtime-check-v0.9.6.log`）。

### v0.9.5（2026-12-10）

- **攥紧手势**：食指至小指在弯曲时先朝玩家方向缩短，再沿各自的指位向下覆盖掌心。

### v0.9.4（2026-12-10）

- **攥紧手势**：放大、加粗收拢后的指骨，使其更明显地扣到掌心前方，并加入遮挡阴影，增强小尺寸下的可辨识度。

### v0.9.3（2026-12-10）

- **战斗 HUD 美术**：重绘为手心朝向玩家的冷象牙白骨手。尖指保留细小的骨节间隙，外浅内深的蓝焰从手腕向上包围骨手。攥牌时对应的手指朝玩家扣入掌心。

### v0.9.2（2026-12-09）
- **平衡性调整**（依据多人联机实战日志）：
  - **捏骨成块**（`OstyMoldChunk`）：保留 1 费、增生 `4(6)`、生成攥紧`骨块(+)`；新增「每场战斗首次打出时，抽 1 张牌」（`GripTossCombatState.MoldChunkDrewThisCombat`，同名牌共享，首次前亮金光）。
  - **手滑**（`OstySlipHand`）：保留 0 费与升级自选手牌/目标；抽牌改为「每回合首次通过手滑成功掷出时，抽 1 张牌」（`GripTossCombatState.SlipHandDrewThisTurn`，未掷出不消耗当回合额度，同名牌共享）。
  - **赖账重击**（`OstyDefaultStrike`）：违约触发易伤 `2 → 1` 层（基础/升级均为 1 层），保留 `7(10)` 伤害、`6(9)` 违约加伤与生成借骨。
  - **震慑挥手**（`OstyIntimidatingWave`）：升级版虚弱 `3 → 2` 层（保持 `2(2)` 层），保留升级后减力 `3` 与增生 `4`。
- **验证记录**：`OstyV4Regression.cs` 补齐 4 张牌专项断言，全量 V4 + M5 回归与三幕通关通过（`runtime-check-v0.9.2.log`）。

### v0.9.1（2026-12-09）
- **版本号规范统一**：确立以 `README.md` 为唯一基准的 `0.9.x` 末位递增规则（`0.9.0` → `0.9.1`）。
- **美术优化**：重绘全部 12 件专属遗物，提升 `85×85` 小图剪影与色块辨识度，并为专属遗物/药水图鉴加入统一深紫轮廓 `#9852C7`。

### v0.9.0 / v4.1.2–v4.1.5 集成（2026-12-09）
- **音效路由改造**：
  - `Ribwright.CharacterSelectSfx` / `CharacterTransitionSfx` 改用亡灵契约师官方音效（`necrobinder_select` / `wipe_ironclad`），修复原回退至 `defect_select` 与不存在的 `wipe_defect` 问题。
  - 新增 `OstyCombatSfxPatch` 补齐官方召唤物奥斯提护甲受击音（`enemy_impact_armor`），在 `BoneMassService.LoseAsync` 补齐骨量归零散架音效（`osty_die`），战斗攻击/施法/阵亡全面对齐官方召唤物奥斯提。
- **多人联机交互**：
  - `characters.json`（zhs/eng）实装多人回合结束 Ping 按钮双态动态气泡（存活 `[jitter]` 敲指拟声 / 倒地 `[sine]` 骨颤）。
  - 补齐并重绘多人宝箱房全套手背朝向骨手手势（指向/伸掌/握拳/争抢单食指）。

### v0.8.9 / v4.1.1（2026-12-08）
- **卡池重构与平衡**：完成 5 对稀有度互换（下放万骸残响/终末解体/死神催收/以骨换契/五指盈握至罕见，升格重做断响/锻掌/连噬/复掷/悬掷至稀有）；重做/调整倾手、焚骨、百手齐舞、拆骨造弹、回握、掷盾、漫天骨雨、骨甲硬化及 6 项卡牌边界体验优化。
- **遗物体系**：优化 10 件现有遗物反馈与结算时机（强力骨胶定向选攥 1 张、超频骨核跨回合共享回能），新增稀有遗物**骨相拓片**与商店遗物**当铺回执**。
- **美术合入**：合入 20 张 v4.1.1 新资源与 27 张重绘卡面，回归断言零回退。

### v0.8.0 / v4.0–v4.1.0（2026-12-08）
- **品牌与代码统一**：模组 ID、根命名空间、工程文件与资源路径由 `OstyPretendsDefect` 重命名为 `Osty`（角色 ID `OSTY-RIBWRIGHT`）。
- **内容完备**：补齐 91 张卡（含 2 先古、5 多人专属）、3 衍生卡、4 药水、9 位先古 36 组双语对白、统一遗物双规格并建立 V4 自动化回归套件。

### v0.6.x–v0.7.x（v2–v3，2026-12-06 ~ 2026-12-07）
- 实装抓握投掷（浮骨 HUD / 指位 / 骨块 / 回旋骨镖）与借骨骨债（违约 / 债链视觉 / 自定义 OGG 音效）体系，完善双语本地化与基础联机视觉。

### v0.4.x–v0.5.x（M2–M5，2026-12-06）
- 搭建独立角色框架、基础骨量承伤顺序、散架连锁、原版骨架/商店/火堆/选人复用，打通首次三幕通关与建筑师结局实机回归。
