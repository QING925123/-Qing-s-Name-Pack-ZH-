using System.Collections.Generic;
using Verse;

namespace QingNameZH.Framework
{
    /// <summary>
    /// Mod 设置。用「禁用列表」而不是「启用列表」：
    /// 新出现的包默认就是启用的，玩家只需要勾掉不想要的，不会因为新增包而漏装。
    ///
    /// 开关分三层，职责互不重叠：
    ///   1 全局总闸 enableTranslation —— 「启用所有名称翻译」，一键停掉全部翻译行为；
    ///   2 包级开关 disabledPackIds   —— 具体哪个名称包参与（基础包就是译名本体）；
    ///   3 行为细分 translateShuffledNames / translateSolidBios / onlyInChinese
    ///     —— 在包的层面上再收窄"翻译哪些名字"。
    /// 三者是「与」的关系：任何一层关掉都不产生翻译。
    /// </summary>
    public sealed class NameTranslationSettings : ModSettings
    {
        /// <summary>
        /// 补充包没设过概率时的默认风格占比。5 = 点缀，100 = 完全接管。
        /// 与 NameTranslationDictionary.Translate 里「settings 为 null」的分支共用，改这里一处即可。
        /// </summary>
        public const int DefaultPackChance = 5;

        /// <summary>全局总闸：关掉后一切翻译静止，不管包开没开。</summary>
        public bool enableTranslation = true;

        /// <summary>
        /// 内置基础包当前是否启用（运行时状态，不写存档）。
        /// 每次 RebuildDictionary 时由启用的包列表重算，供 NameTranslationApplier.IsActive 判断。
        /// 它保证「一个译名包都没开就连音译兜底都不跑」，不会出现无源凭空翻译。
        /// </summary>
        public bool basePackActive;

        /// <summary>是否替换随机名（NameBank：随机小人生成、随机改名等）。</summary>
        public bool translateShuffledNames = true;

        /// <summary>是否替换固定传记名（SolidBio：世界小人的固定姓名库）。</summary>
        public bool translateSolidBios = true;

        /// <summary>只在中文界面下生效，避免英文玩家看到中文名。</summary>
        public bool onlyInChinese = true;

        /// <summary>把没翻译到的英文名打到日志（排障用，默认开）。</summary>
        public bool logMissingNames = true;

        /// <summary>被玩家手动关闭的包 id。</summary>
        public List<string> disabledPackIds = new List<string>();

        /// <summary>
        /// 已经做过「首次加载判定」的包 id。
        /// 只用来实现「补充包默认关闭」：一个包第一次出现时按分组决定初始开关，
        /// 之后一律听玩家的，不再因为重扫或重载把玩家手动打开的包又关回去。
        /// </summary>
        public List<string> knownPackIds = new List<string>();

        /// <summary>
        /// 【已停用】旧版「全局生成概率」（0–100）。
        /// 现在每个生成器包各占一个比例（<see cref="packChances"/>），
        /// 由各包占比之和决定「这次要不要走风格包」，命中后再按占比选包，
        /// 所以不再有全局概率。字段与 Scribe 保留只为兼容旧存档，不读也不写；
        /// 存档里的旧值会在下次保存时原样写回，不影响任何生成逻辑。
        /// </summary>
        public int chineseNameChance = 5;

        /// <summary>
        /// 生成中文名时，有多大概率再配一个昵称（0–100），默认 10。
        /// 原版大多数小人只有名和姓、没有昵称，所以生成器不能人人带绰号，
        /// 否则一殖民地全是「铁柱」「二狗」，比原版还吵。
        /// 0 = 一律不带昵称；100 = 每个生成的中文名都带。
        /// 命中后只从抽中的那个包自己的 nick 池取，不再从名字派生——
        /// 包没提供 nickname 词表时宁可不配，也不跨包借词。
        /// </summary>
        public int nickChance = 10;

        /// <summary>
        /// 每个补充包的「风格占比」（包 id → 0–100），缺省 5。
        /// 现在有三种用途，都读同一张表，但含义略有不同：
        ///   生成器包 / 地名生成包：同类可用包的占比之和 = 总命中率（封顶 100%），
        ///                           命中后按占比在该类包之间归一化分配；
        ///   翻译风格包：查表译名时逐词使用的比例。
        /// 100 = 完全接管；50 = 一半走补充包、一半走基础包。
        /// 缺省 5 是刻意的：补充包是点缀，一开就盖掉全部译名会喧宾夺主，
        /// 想要更强的风格由玩家自己往右拖。
        /// 内置基础包永远兜底，不参与概率，也不写进这张表。
        /// </summary>
        public Dictionary<string, int> packChances = new Dictionary<string, int>();

        public override void ExposeData()
        {
            Scribe_Values.Look(ref enableTranslation, "enableTranslation", true);
            Scribe_Values.Look(ref translateShuffledNames, "translateShuffledNames", true);
            Scribe_Values.Look(ref translateSolidBios, "translateSolidBios", true);
            Scribe_Values.Look(ref onlyInChinese, "onlyInChinese", true);
            Scribe_Values.Look(ref logMissingNames, "logMissingNames", true);
            Scribe_Collections.Look(ref disabledPackIds, "disabledPackIds", LookMode.Value);
            Scribe_Collections.Look(ref knownPackIds, "knownPackIds", LookMode.Value);
            Scribe_Values.Look(ref chineseNameChance, "chineseNameChance", 5);
            Scribe_Values.Look(ref nickChance, "nickChance", 10);
            Scribe_Collections.Look(ref packChances, "packChances", LookMode.Value, LookMode.Value);

            // 存档里可能存着越界值（手改或旧版本），这里夹一下
            if (chineseNameChance < 0)
            {
                chineseNameChance = 0;
            }
            else if (chineseNameChance > 100)
            {
                chineseNameChance = 100;
            }

            if (nickChance < 0)
            {
                nickChance = 0;
            }
            else if (nickChance > 100)
            {
                nickChance = 100;
            }

            if (disabledPackIds == null)
            {
                disabledPackIds = new List<string>();
            }

            if (knownPackIds == null)
            {
                knownPackIds = new List<string>();
            }

            if (packChances == null)
            {
                packChances = new Dictionary<string, int>();
            }
        }

        /// <summary>
        /// 给「第一次见到的包」定初始开关：**补充包一律默认关闭**，只有内置基础包（译名本体）默认启用。
        /// 补充包是可选扩展（东方风格、第三方语料），默认全开会让玩家的名字池被意外改掉；
        /// 玩家在设置里勾选后，状态记进 <see cref="disabledPackIds"/>，重扫/重载都听玩家的。
        /// 每个包只判一次，判定结果留在 <see cref="knownPackIds"/>。
        /// </summary>
        internal void ApplyPackDefaults(IEnumerable<NamePack> packs)
        {
            if (packs == null)
            {
                return;
            }

            foreach (NamePack pack in packs)
            {
                if (pack == null || string.IsNullOrEmpty(pack.Id) || knownPackIds.Contains(pack.Id))
                {
                    continue;
                }

                knownPackIds.Add(pack.Id);

                if (!pack.IsBasePack && !disabledPackIds.Contains(pack.Id))
                {
                    disabledPackIds.Add(pack.Id);
                }
            }
        }

        /// <summary>读某个补充包的风格占比；没设过就返回 fallback（默认 <see cref="DefaultPackChance"/>）。</summary>
        public int GetPackChance(string packId, int fallback = DefaultPackChance)
        {
            if (string.IsNullOrEmpty(packId))
            {
                return fallback;
            }

            return packChances.TryGetValue(packId, out int value) ? Clamp01To100(value) : fallback;
        }

        /// <summary>写某个补充包的风格占比（自动夹到 0–100）。</summary>
        public void SetPackChance(string packId, int value)
        {
            if (string.IsNullOrEmpty(packId))
            {
                return;
            }

            packChances[packId] = Clamp01To100(value);
        }

        private static int Clamp01To100(int value)
        {
            if (value < 0)
            {
                return 0;
            }

            return value > 100 ? 100 : value;
        }

        public bool IsPackEnabled(string packId)
        {
            return !string.IsNullOrEmpty(packId) && !disabledPackIds.Contains(packId);
        }

        public void SetPackEnabled(string packId, bool enabled)
        {
            if (string.IsNullOrEmpty(packId))
            {
                return;
            }

            if (enabled)
            {
                disabledPackIds.Remove(packId);
            }
            else if (!disabledPackIds.Contains(packId))
            {
                disabledPackIds.Add(packId);
            }
        }
    }
}
