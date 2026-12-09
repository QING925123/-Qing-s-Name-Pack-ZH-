using System;
using System.Collections.Generic;
using QingNameZH.Utils;
using Verse;

namespace QingNameZH.Framework
{
    /// <summary>
    /// 把若干名称包整理成「基础底表 + 若干风格层」的结构。
    ///
    /// 为什么要分层：补充包是「翻译风格包」——同一批名字，它们给出另一种译法。
    /// 如果像以前那样合并成一张表（后者覆盖前者），那么开了补充包就等于永久替换，
    /// 玩家没法表达"三成角色用这种风格、七成还是原来的译名"。
    ///
    /// 查表规则（每个名字独立掷骰，所以同一个殖民地会自然混合两种风格）：
    ///   1 按顺序遍历风格层，某层含有该 key 且掷中它的占比，就用它的译法；
    ///   2 一层都没掷中（或都没这个 key），回落到内置基础包的底表；
    ///   3 底表也没有，返回原文。
    /// 占比 100 的层不消耗随机数，等同于"完全接管"。
    /// </summary>
    internal sealed class NameTranslationDictionary
    {
        /// <summary>内置基础包合并出来的底表：原文 → 译文，忽略大小写。</summary>
        public readonly Dictionary<string, string> Map;

        /// <summary>合并过程中出现的「同 key 不同译文」次数（含层内与跨层）。</summary>
        public readonly int ConflictCount;

        /// <summary>参与合并的包数量（含生成器包之外的翻译包）。</summary>
        public readonly int PackCount;

        /// <summary>补充包风格层，按包显示名的顺序排列。</summary>
        private readonly List<StyleLayer> layers;

        /// <summary>设置引用：风格占比在查表时实时读取，改滑块立即生效，不需要重建字典。</summary>
        private readonly NameTranslationSettings settings;

        /// <summary>合并后的条目数（底表 + 各风格层，供启动日志与设置界面统计显示）。</summary>
        public int EntryCount
        {
            get
            {
                int total = Map.Count;
                for (int i = 0; i < layers.Count; i++)
                {
                    total += layers[i].Map.Count;
                }

                return total;
            }
        }

        /// <summary>参与查表的风格层数量（供日志诊断）。</summary>
        public int StyleLayerCount
        {
            get { return layers.Count; }
        }

        private NameTranslationDictionary(
            Dictionary<string, string> map,
            List<StyleLayer> layers,
            NameTranslationSettings settings,
            int conflictCount,
            int packCount)
        {
            Map = map;
            this.layers = layers;
            this.settings = settings;
            ConflictCount = conflictCount;
            PackCount = packCount;
        }

        public static NameTranslationDictionary Empty()
        {
            return new NameTranslationDictionary(
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                new List<StyleLayer>(),
                null,
                0,
                0);
        }

        /// <summary>
        /// 构建译名表。settings 用来读每个补充包的风格占比（为 null 时按默认 5 处理）。
        /// 生成器包不参与译名表——它提供的是名字池，走 NameGenerator 那条路。
        /// </summary>
        public static NameTranslationDictionary Build(IEnumerable<NamePack> packs, NameTranslationSettings settings)
        {
            // 必须忽略大小写：游戏里的名字池混用多种大小写形式
            // （names.xml 里是 "AB"/"DeCarlo"，backstories.xml 里是 "Ab"/"Decarlo"），
            // 用 Ordinal 精确匹配会漏掉整整一批名字。名字翻译本就与大小写无关。
            Dictionary<string, string> baseMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<StyleLayer> styleLayers = new List<StyleLayer>();
            int conflicts = 0;
            int packCount = 0;

            if (packs == null)
            {
                return Empty();
            }

            foreach (NamePack pack in packs)
            {
                if (pack == null || pack.Kind != PackKind.Translator)
                {
                    continue;
                }

                packCount++;

                bool isBase = pack.IsBuiltIn;
                Dictionary<string, string> target = isBase
                    ? baseMap
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (string csv in pack.CsvFiles)
                {
                    int invalidLines;
                    List<string> lines = TextFileEncoding.ReadAllLines(csv, out invalidLines);
                    if (invalidLines > 0)
                    {
                        Log.Warning("[QingNameZH] 名称包 " + pack.DisplayName + " 的 " + csv + " 疑似不是 UTF-8，可能有 " + invalidLines + " 行乱码");
                    }

                    foreach (string line in lines)
                    {
                        if (!CsvLineParser.TryParse(line, out string key, out string value))
                        {
                            continue;
                        }

                        if (target.TryGetValue(key, out string old) && old != value)
                        {
                            conflicts++;
                        }

                        // 同层内仍然后者覆盖前者（同一份 CSV 里写两遍当然是后写赢），
                        // 跨层不再互相覆盖——那是风格层存在的意义。
                        target[key] = value;
                    }
                }

                if (!isBase)
                {
                    styleLayers.Add(new StyleLayer(pack.Id, target));
                }
            }

            return new NameTranslationDictionary(baseMap, styleLayers, settings, conflicts, packCount);
        }

        /// <summary>
        /// 查表；未命中返回原文。null 原样返回，供 NameTriple 的 Nick 空值使用。
        /// 补充包按各自占比逐层掷骰，先掷中者胜。
        /// </summary>
        public string Translate(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return raw;
            }

            for (int i = 0; i < layers.Count; i++)
            {
                StyleLayer layer = layers[i];

                // 先判该层有没有这个 key：占比查询与掷骰都放在后面，
                // 绝大多数名字只会命中基础包，不该为它多花两次字典查找 + 一次随机数。
                if (!layer.Map.ContainsKey(raw))
                {
                    continue;
                }

                int chance = settings == null ? NameTranslationSettings.DefaultPackChance : settings.GetPackChance(layer.PackId);
                if (chance <= 0)
                {
                    continue;
                }

                // 占比 100 的层完全接管，不消耗随机数，行为可预期
                if (chance < 100 && Rand.Range(0, 100) >= chance)
                {
                    continue;
                }

                return layer.Map[raw];
            }

            return Map.TryGetValue(raw, out string value) ? value : raw;
        }

        /// <summary>一个补充包贡献的风格层：包 id + 原文→译文（占比实时查 settings）。</summary>
        private sealed class StyleLayer
        {
            public readonly string PackId;
            public readonly Dictionary<string, string> Map;

            public StyleLayer(string packId, Dictionary<string, string> map)
            {
                PackId = packId;
                Map = map;
            }
        }
    }
}
