using System;
using System.Collections.Generic;
using Verse;

namespace QingNameZH.Framework
{
    /// <summary>
    /// 中文地名生成器：把所有「地名生成器包」（pack.xml 里 &lt;type&gt;placegenerator&lt;/type&gt;）的词表
    /// 按用途分池，原版要生成派系名 / 定居点名 / 地标名 / 商船名时，
    /// 先按这一类地名下各包占比之和判断要不要接管，命中后再按各包占比挑一个包，
    /// 用那个包自己的词根拼出整名；不命中就保留原版英文结果。
    ///
    /// 与角色生成器（<see cref="NameGenerator"/>）共用同一套抽签规则：
    ///   总命中率 = 该类可用包的占比之和（封顶 100%）；
    ///   命中后按占比在包之间归一化分配（华夏 5 + 扶桑 10 → 1/3 : 2/3）；
    ///   拼名字的每个词根都只来自抽中的那个包，不跨包拼凑。
    ///
    /// 与角色生成器的分工：
    ///   - 角色生成器管人，词表是姓 / 名 / 绰号；
    ///   - 地名生成器管地方，词表是核心词 + 组合词（政体 / 地形后缀）。
    ///
    /// 线程假设：只在主线程的生成流程里调用，词表构建完成后只读，无需加锁。
    /// </summary>
    internal sealed class PlaceNameGenerator
    {
        /// <summary>「新」前缀只给派系名用，比例要低，否则满世界都是新财团。</summary>
        private const float FactionNewPrefixChance = 0.1f;

        /// <summary>
        /// 已判定命中后，因为重名 / 拼出空串而换一个候选的重抽次数。
        /// 包越少词表越小越容易撞名，但也别在这里无限循环。
        /// </summary>
        private const int CandidateAttempts = 8;

        /// <summary>原版地名种类的细分；同一个包可能只配其中几组词表。</summary>
        private enum PlaceKind
        {
            Settlement,
            Faction,
            Landmark,
            Ship
        }

        /// <summary>一个包在某一类地名上的词池：核心词 + 组合词；商船的 Suffix 为 null。</summary>
        private sealed class PackEntry
        {
            public NamePack Pack;
            public List<string> Core;
            public List<string> Suffix;
        }

        private readonly List<PackEntry> settlement = new List<PackEntry>();
        private readonly List<PackEntry> faction = new List<PackEntry>();
        private readonly List<PackEntry> landmark = new List<PackEntry>();
        private readonly List<PackEntry> ship = new List<PackEntry>();

        private NameTranslationSettings settings;

        /// <summary>没有任何可用词表时为 true，调用方应完全保持原版结果。</summary>
        public bool IsEmpty
        {
            get
            {
                return settlement.Count == 0 && faction.Count == 0
                       && landmark.Count == 0 && ship.Count == 0;
            }
        }

        /// <summary>已加载的包数量，仅用于日志与设置界面统计。</summary>
        public int PackCount
        {
            get { return settlement.Count + faction.Count + landmark.Count + ship.Count; }
        }

        /// <summary>
        /// 重建词池。传入的应当是「玩家已勾选」的包，调用方负责过滤，这里不再判断启用状态。
        /// </summary>
        public void Build(IEnumerable<NamePack> packs, NameTranslationSettings modSettings)
        {
            settlement.Clear();
            faction.Clear();
            landmark.Clear();
            ship.Clear();
            settings = modSettings;

            if (packs == null)
            {
                return;
            }

            foreach (NamePack pack in packs)
            {
                if (pack == null || pack.Kind != PackKind.PlaceGenerator)
                {
                    continue;
                }

                AddEntry(settlement, pack, pack.PlaceSettlementCore, pack.PlaceSettlementSuffix);
                AddEntry(faction, pack, pack.PlaceFactionCore, pack.PlaceFactionForm);
                AddEntry(landmark, pack, pack.PlaceLandmarkCore, pack.PlaceLandmarkSuffix);
                AddEntry(ship, pack, pack.PlaceShipNames, null);
            }
        }

        /// <summary>
        /// 尝试为一次原版地名生成给出中文名。
        /// 返回 false 表示这次不接管，调用方必须原样使用原版结果。
        /// </summary>
        /// <param name="rootPack">原版传进来的 RulePackDef，用来判断这是哪一类地名。</param>
        /// <param name="extantNames">场上已有的名字，用来避免重名。</param>
        /// <param name="name">生成成功时的中文名。</param>
        public bool TryCreate(RulePackDef rootPack, IEnumerable<string> extantNames, out string name)
        {
            name = null;

            if (rootPack == null || settings == null)
            {
                return false;
            }

            PlaceKind kind;
            if (!TryClassify(rootPack.defName, out kind))
            {
                return false;
            }

            List<PackEntry> pool = PoolFor(kind);
            if (pool.Count == 0)
            {
                return false;
            }

            // 先算这一类地名下所有可用包的占比之和，作为「这次要不要接管」的总命中率
            int total = TotalChance(pool);
            if (total <= 0)
            {
                return false;
            }

            // 和角色名一致：总概率封顶 100%，超过就是必定接管，包间仍按占比分配
            if (total < 100 && Rand.Range(0, 100) >= total)
            {
                return false;
            }

            // extantNames 可能是延迟枚举，先落地成集合，避免每个候选都重新枚举一遍
            HashSet<string> used = extantNames == null
                ? null
                : new HashSet<string>(extantNames, StringComparer.OrdinalIgnoreCase);

            // 已经命中，只是候选可能重名或拼出空串，换一个候选再试
            for (int attempt = 0; attempt < CandidateAttempts; attempt++)
            {
                PackEntry entry = PickEntry(pool, total);
                if (entry == null)
                {
                    break;
                }

                string candidate = Compose(entry, kind);
                if (string.IsNullOrEmpty(candidate))
                {
                    continue;
                }

                if (used != null && used.Contains(candidate))
                {
                    continue;
                }

                name = candidate;
                return true;
            }

            return false;
        }

        /// <summary>
        /// RulePackDef 名称 → 地名种类。用白名单而不是「以 Namer 开头」：
        /// 任务名（NamerQuestDefault）、神名（NamerDeity*）、仪式名（NamerRitual*）
        /// 这些也走同一个生成入口，但它们不是地名，不能被改写。
        /// </summary>
        private static bool TryClassify(string defName, out PlaceKind kind)
        {
            kind = PlaceKind.Settlement;
            if (string.IsNullOrEmpty(defName))
            {
                return false;
            }

            if (defName.StartsWith("NamerSettlement", StringComparison.OrdinalIgnoreCase))
            {
                kind = PlaceKind.Settlement;
                return true;
            }

            if (defName.StartsWith("NamerFaction", StringComparison.OrdinalIgnoreCase))
            {
                kind = PlaceKind.Faction;
                return true;
            }

            if (defName.StartsWith("NamerTrader", StringComparison.OrdinalIgnoreCase))
            {
                kind = PlaceKind.Ship;
                return true;
            }

            if (defName.StartsWith("NamerLandmark", StringComparison.OrdinalIgnoreCase)
                || string.Equals(defName, "Namer_Map", StringComparison.OrdinalIgnoreCase))
            {
                kind = PlaceKind.Landmark;
                return true;
            }

            return false;
        }

        private List<PackEntry> PoolFor(PlaceKind kind)
        {
            switch (kind)
            {
                case PlaceKind.Faction:
                    return faction;
                case PlaceKind.Landmark:
                    return landmark;
                case PlaceKind.Ship:
                    return ship;
                default:
                    return settlement;
            }
        }

        /// <summary>该类别下所有可用包的占比之和，即「总命中率」。</summary>
        private int TotalChance(List<PackEntry> pool)
        {
            int total = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                total += ChanceOf(pool[i]);
            }

            return total;
        }

        private int ChanceOf(PackEntry entry)
        {
            return settings == null
                ? NameTranslationSettings.DefaultPackChance
                : settings.GetPackChance(entry.Pack.Id);
        }

        /// <summary>
        /// 按占比抽一个包。<paramref name="total"/> 用真实总和而不是封顶后的 100，
        /// 这样占比之和超过 100 时各包仍能按比例精确分配。
        /// </summary>
        private PackEntry PickEntry(List<PackEntry> pool, int total)
        {
            if (total <= 0)
            {
                return null;
            }

            int roll = Rand.Range(0, total);
            PackEntry fallback = null;
            for (int i = 0; i < pool.Count; i++)
            {
                int chance = ChanceOf(pool[i]);
                if (chance <= 0)
                {
                    continue;
                }

                fallback = pool[i];
                if (roll < chance)
                {
                    return pool[i];
                }

                roll -= chance;
            }

            // 理论上走不到这里；真到了说明占比表被并发改过，退回最后一个可用包
            return fallback;
        }

        private static void AddEntry(List<PackEntry> target, NamePack pack, List<string> core, List<string> suffix)
        {
            if (core == null || core.Count == 0)
            {
                return;
            }

            // 核心词有了、组合词却是空的，拼出来是半截名字；当作作者没配这一类，跳过
            if (suffix != null && suffix.Count == 0)
            {
                return;
            }

            target.Add(new PackEntry { Pack = pack, Core = core, Suffix = suffix });
        }

        private static string Compose(PackEntry entry, PlaceKind kind)
        {
            if (entry.Core == null || entry.Core.Count == 0)
            {
                return null;
            }

            // 商船词表存的是整名，不再拼
            if (kind == PlaceKind.Ship || entry.Suffix == null)
            {
                return entry.Core.RandomElement();
            }

            string name = entry.Core.RandomElement() + entry.Suffix.RandomElement();
            if (kind == PlaceKind.Faction && Rand.Value < FactionNewPrefixChance)
            {
                name = "新" + name;
            }

            return name;
        }
    }
}
