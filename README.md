# 青的角色名称汉化补全【Qing's Name Pack ZH】

RimWorld **1.7** 角色名称汉化 Mod。把原版随机人名库（`NameBank`）与固定传记名（`SolidBioDatabase` / `PawnNameDatabaseSolid`）按名称包翻译成中文。

- packageId：`Qing.NameZH`
- 支持版本：仅 **1.7**
- 依赖：Harmony（`brrainz.harmony`）

## 和旧版汉化 Mod 的区别

旧版（1.2–1.6 的 PawnNameZH 一类）靠 `LoadedLanguage.LoadData` 的 Postfix 翻译 `stringFiles`。**1.7 已经不走那条路了**：名字文件经 `GenFile.LinesFromFile` → `Resources.Load<TextAsset>("Text/Names/…")` 读取，完全绕开 `LoadedLanguage.stringFiles`。

本 Mod 的注入点（全部在 1.7 实测）：

| 注入点 | 补丁 | 作用 |
|---|---|---|
| `SolidBioDatabase.LoadAllBios` | Postfix | ① 触发 `PawnNameDatabaseShuffled.BankOf` 让 cctor 跑完，拿到已填满的 `names` 表后整表翻译；② 重建 `allBios` 里的 `NameTriple`；③ 一次性输出覆盖率诊断 |
| `NameBank.AddNames` | Prefix（`ref IEnumerable<string>`） | 其他 Mod 运行期追加名字时同步翻译；cctor 阶段自动跳过，避免污染原文快照 |
| `PawnBioAndNameGenerator.GeneratePawnName` | Postfix（按参数名注入） | 生成阶段的唯一收口：`NameStyle.Full` 时先做生成包抽签，未命中再查字典翻译；`Numeric`（数字名）只翻译不抽签 |
| `PawnBioAndNameGenerator.GiveAppropriateBioAndNameTo` | Postfix | SolidBio（固定传记）小人自带名字，只做字典翻译，不参与生成包抽签 |

> 为什么生成包抽签点选在 `GeneratePawnName` 而不是 `GeneratePawnName_Shuffled`（1.6 时代的做法）：1.7 的 `GenerateFullPawnName` 会先看 creepjoiner / 异种 / PawnKind / 童年与成年经历 / 文化（`pawnNameMaker`，如 Corunan、Sophian）各自的 nameMaker，命中就直接走 `NameResolvedFrom`（RulePack 取名），**根本不进** `_Shuffled`。只在 `_Shuffled` 上挂补丁，那批角色换不成中文名，玩家把某个包拉到 100% 也换不全。旧补丁已移除，避免同一角色被抽两次签。

> 为什么不给 `PawnNameDatabaseShuffled` 的静态构造器打 Postfix：cctor 里要读 `Names/*` 文本资源，首次触发时机取决于加载顺序。一旦它早于 `Harmony.PatchAll` 跑完，Postfix 永远不会执行，而且**不会报错**。现在改为在 `LoadAllBios` 的 Postfix 里主动 `BankOf` 触发，时序完全可控。

翻译表**不走 `.Translate()` / 语言库**：名称包 CSV 直接构建 `Dictionary`。这样换语言、切换名称包、启用/禁用都是即时生效，不需要重启游戏，也不会和 Keyed 翻译冲突。

### 可逆与一致性

- 随机名：第一次应用前深拷贝原始 `List<string>[,]` 作为快照；恢复原文 = 从快照回填（同一个 list 实例，先 Clear 再 AddRange）。
- 固定传记名：`NameTriple` 不可变，只能重建实例。用两张 `ReferenceEqualityComparer` 字典维护「原实例 → 新实例」双向映射，保证 `SolidBioDatabase.allBios` 与 `PawnNameDatabaseSolid` 的 `solidNames` 指向同一个新实例，二次应用不会重复翻译，恢复时能换回原对象。
- 语言切换会触发 `PlayDataLoader.ClearAllPlayData()` + `LoadAllPlayData()`，`LoadAllBios` 会重跑；因为 `solidNames` 里存的仍是原实例，Postfix 会重新翻译，不会丢。

## 名称包

> 📘 完整的字段契约、格式规则、冲突语义与自测清单见 [`docs/名称包开发规范.md`](docs/名称包开发规范.md)。
> 同一份文档随 Mod 分发在 `QingNameZH/Docs/` 下，可直接复制粘贴的骨架在 `QingNameZH/Templates/`。本节只是速览。

任何 Mod（包括本 Mod 自己）都可以通过 `NamePacks` 目录提供名称包，**不需要额外 DLL**。

```
你的Mod/
└─ NamePacks/
   ├─ 我的名字包/            ← 一个子目录 = 一个包
   │  ├─ pack.xml            ← 可选，省略时用目录名
   │  └─ names.csv           ← 必需，可放多个 *.csv
   └─ 零散名字.csv           ← 直接放在 NamePacks 下的单个 csv 也算一个包
```

`pack.xml`：

```xml
<?xml version="1.0" encoding="utf-8"?>
<NamePack>
    <displayName>某某汉化包</displayName>
    <author>作者名</author>
    <description>简介，会显示在设置界面的悬停提示里。</description>
    <language>ChineseSimplified</language>
    <version>1</version>
    <!-- translator 翻译包（默认）/ generator 生成包 -->
    <type>translator</type>
    <!-- names 姓名页 / places 地名与组织名页 -->
    <category>names</category>
</NamePack>
```

`names.csv`：

```csv
# 以 # 或 // 开头的行是注释
# 格式：原文,译文   （只取前两列，多余的逗号会被忽略）
James,詹姆斯
Grey,格雷
"Smith, Jr.",小史密斯
```

规则：

- UTF-8 编码。带 BOM 也能读。
- 字段里要写英文逗号时用双引号包住，内部的双引号写两个 `""`。
- 同一个原文在**同一层**内出现多次 → 后写覆盖先写，并在设置界面显示冲突计数。
- **跨层不互相覆盖**：内置包是兜底层；其他 Mod 的包各自独立成层，按包内概率（默认 5%，可在设置里拖到 100%）逐层掷骰，先命中者胜。所以第三方包把概率调到 100% 时会完全接管它覆盖的那些键，调低则一半采用、一半回落内置译文。
- 编码错误不会静默：解码失败的行计入「编码异常行数」，日志会有警告。

另一种包类型是 `generator`（`<type>generator</type>`）：不翻译，直接生成中文姓名，数据是 `last.txt` / `first_male.txt` / `first_female.txt` / `nick.txt` 四个词表。细节见规范 §5。

第三种是 `placegenerator`（`<type>placegenerator</type>`）：同样不翻译，用「核心词 + 组合词」直接拼中文地名，数据是 `settlement_core/suffix`、`faction_core/form`、`landmark_core/suffix`、`ship` 七组词表。只接管原版走 `NameGenerator.GenerateName` 的派系、定居点、地标、商船命名，不改任务名与物品名。细节见规范 §5.6。

## 内置名称包

本 Mod 自带六个包，其中两个基础包**默认启用**；四个补充包（华夏、扶桑、希腊、赛博朋克）**默认关闭**，可在设置里分别勾选：

| 目录 | 显示名 | 类型 | 条数 | 内容 |
|---|---|---|---|---|
| `NamePacks\QING_Names` | 基础姓名包 | 翻译 | 23,754 | 随机名池（首名/姓氏/绰号）、固定传记名、帝国人名、猪人与废土人绰号、异象加入者 |
| `NamePacks\QING_Places` | 基础地名与组织包 | 翻译 | 734 | 派系城镇名、公司与企业名、星名与星名前缀、机械族名 |
| `NamePacks\QING_ChineseNames` | 东方风格：华夏 | 生成 | 9,747 | 姓氏 539（含复姓）/ 男名 4,480 / 女名 3,896 / 绰号 832，直接生成中文姓名 |
| `NamePacks\QING_JapaneseNames` | 东方风格：扶桑 | 生成 | 3,386 | 姓氏 800 / 男名 1,200 / 女名 1,200 / 绰号 186，直接生成日式中文姓名（默认关闭） |
| `NamePacks\QING_GreekNames` | 地中海风格：希腊 | 生成 | 1,120 | 姓氏 255 / 男名 395 / 女名 293 / 绰号 177，直接生成希腊式中译名（默认关闭） |
| `NamePacks\QING_CyberNames` | 风格：赛博朋克 | 地名生成 | 316 | 定居点核心 73 / 后缀 25、派系核心 62 / 政体 24、地标核心 49 / 后缀 38、商船 45，拼出「霓虹财团」「铬铁港」「数据链废墟」（默认关闭） |
| `NamePacks\QING_MedievalNames` | 中世纪风格：诺曼/日耳曼 | 生成 | 1,525 | 姓氏 360 / 男名 451 / 女名 460 / 绰号 254，诺曼与日耳曼风味中译名，称号只取特征、动物与象征类、不含职业（默认关闭） |

两个翻译包可以独立工作：只启用 `QING_Places` 时照样能翻译地名；两者同时启用时，同名 key 由 `tools\Build-NamePack.ps1` 保证译文一致（裁决表 + 跨包同步），不会出现「同一个词两种译法」。

生成包与翻译包互不干扰：翻译包把英文名换成中文，生成包则是干脆不用英文名。两者同时开时，按各自概率决定这次走哪条路。

生成包之间**不再合并**，而是各占一行的「生成占比」+ 抽签：抽中哪个包，姓、名、昵称就全部取自那个包。所有启用生成包的占比之和，就是新角色拿到风格名的总概率——华夏 5% + 扶桑 10% = 15%，命中后再按 1/3 : 2/3 在包之间分配。所以同时开华夏、扶桑也不会生成「佐藤 建国」这种串味名字，风格互斥的包可以一起开，靠比例调。占比之和超过 100 时等价于「必定走风格包」，仍按各自占比分配（华夏 100% + 扶桑 10% → 华夏约 91%、扶桑约 9%）；想完全独占，把其它生成包关掉或把它们的占比归零。

地名生成包是另一条路，也**不碰人名**。每个启用的地名包各占一行「生成占比」：这一类地名下所有包的占比之和决定这次要不要接管（封顶 100%），命中后再按占比选一个包，用那个包的词根拼出派系、定居点、地标与商船名；拼出来的每个词根都来自同一个包，不会两套地名混拼。没命中就保持原版英文。

**默认开关规则**：内置基础包（`QING_Names`、`QING_Places`）是译名本体，默认启用；其余一切——包括本 Mod 自带的四个风格补充包和所有第三方包——都算补充包，**默认关闭**，由玩家在设置里按需勾选。首次加载时判定一次，之后状态完全听玩家的，重扫/重载不会把已勾上的包又关掉。所有补充包的初始占比都是 5%。

## 设置

选项 → 模组设置 → 青的角色名称汉化补全：

- 三个页签：全局配置 / 姓名包 / 地名与组织名包。
- 总开关；随机名 / 固定传记名分别开关。
- **仅在中文界面下生效**：非中文语言时自动还原原文（默认开）。
- 名称包列表：内置基础包与补充包分区显示，勾选即启用/停用；可全选 / 全不选。
- 补充翻译包行内「风格占比」、生成包与地名包行内「生成占比」，改动立即生效，只影响之后新生成的角色 / 地名。
- 全局配置页「中文名生成」里的**昵称出现率**（默认 10%，0–100%）：生成中文名时有多少比例会再配一个昵称。昵称只取自抽中那个包自己的绰号表，不从名字派生；包没配绰号表就不配。原版大多数小人只有名和姓，所以默认只有一成带绰号；0% 就是纯姓名，100% 则每个都带。
- 诊断区：记录未翻译的名字（默认开）、重新扫描（改了名称包文件后用）、导出名字池覆盖率与未翻译名单（日志之外还会在 Config 文件夹生成 `QingNameZH-untranslated.txt`）。

## 编译与部署

```powershell
dotnet build .\source\QingNameZH.csproj -c Release
powershell -NoProfile -File .\deploy.ps1
powershell -NoProfile -File .\deploy.ps1 -SkipBuild
powershell -NoProfile -File .\deploy.ps1 -ModPath "D:\some\other\Mods\QingNameZH"
```

`deploy.ps1` 六步：检查游戏进程（1.7 的进程名是 `RimWorld`）→ 编译 → XML 编码归一 → 拷 DLL 到 `QingNameZH\1.7\Assemblies\` → robocopy 镜像到游戏 Mods 目录 → 纠正 `Keyed` 目录大小写。加 `-DryRun` 只预览将要复制/删除的文件，不写盘。

- 引用程序集来自游戏根目录与 Harmony 工坊目录，路径在 `source\QingNameZH.csproj` 顶部（`GameDir` / `HarmonyDir`），换机器改这两行。
- `EnableDefaultCompileItems=false`：新增 `.cs` 必须写进 csproj 的 `<Compile Include>`。

## 数据来源与生成流程

两个翻译包合计 **24,488** 行（去重后 24,400 个不同的英文名），作者只有青茗。

英文原文取自游戏自带的明文资源（`<游戏根>\Assets.zip`，用 `tar -xf` 解压，`ZipArchive` 读不了）：

| 来源 | 英文 key 数 | 处理方式 |
|---|---|---|
| `Resources/Text/Names/First_Male` `First_Female` `Nick_Male` `Nick_Female` `Nick_Unisex` `Last` | 1,654 | 人工逐条精译 |
| 派系散件：Business / Celestial / CelestialPrefix·Suffix / EmpireTown / OutlanderTown / Imperial_* / Mech_Unisex / Nick_Unisex_Pig / Nick_Unisex_Waster / Creepjoiner_* | 1,441 | 人工逐条精译 |
| `Resources/Backstories/Solid/PlayerCreated/names.xml` 的 First / Last / Nick | 26,042 | 音译引擎生成（生僻随机名无法逐条人工翻） |
| `Resources/Backstories/Solid/PlayerCreated/backstories.xml` 内联的 First / Last / Nick | 412 | 人工定译 + 音译引擎兜底 |

生成链路（`tools\` 下三个脚本）：

```powershell
# 1. 从 Keys 清单 + 人工词典生成音译（结果落 _work\auto）
powershell -NoProfile -File .\tools\Transliterate-Names.ps1

# 2. 合并人工精翻（_work\translated）与音译产物，带跨池裁决表
powershell -NoProfile -File .\tools\Build-NamePack.ps1

# 3. 想预览音译效果
powershell -NoProfile -File .\tools\Transliterate-Names.ps1 -Preview 40
```

`Transliterate-Names.ps1` 的译法优先级：**人工词典 → 高频名词表（300+ 常见英文名）→ 词尾规则（-ey/-ie/-ia/-son/-ton…）→ 音节表最长匹配**。双写字母会先折叠（`Abbey` 的 `bb` 不再拆成两个音节），词尾静默 `e`/`h` 会被吞掉。

### 跨池同名裁决

同一英文词会同时出现在姓氏池、首名池、绰号池、星名池，而每个名称包内部都是 `原文→译文` 单一映射，必须挑一个主译法。`Build-NamePack.ps1` 顶部的 `$OVERRIDE` 表就是裁决表，当前 29 条（如 `Wolf` 取「沃尔夫」而非「孤狼」、`Snuff` 取「熄灭」而非「鼻烟」）。新增名称包若遇到同类冲突，改这张表即可。

两个内置包之间还会做一次对齐：裁决表没覆盖到的同名 key，以「基础姓名包」为准同步给「基础地名与组织包」，保证只启用其中一个包时译法也一样。

### 与游戏内覆盖 Mod 的关系

原版名字读取路径是 `GenFile.LinesFromFile` → `Resources.Load<TextAsset>("Text/Names/…")`，**不经过** `LoadedLanguage.stringFiles`。因此本 Mod 的翻译不会被其他 Mod 的语言包覆盖，本 Mod 也不会去改原版文件——两边的注入点完全错开。
