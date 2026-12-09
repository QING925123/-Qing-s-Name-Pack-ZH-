using System.Collections.Generic;
using Verse;

namespace QingNameZH.Framework
{
    /// <summary>
    /// 中文名生成器：每个「生成器包」（pack.xml 里 &lt;type&gt;generator&lt;/type&gt;）保留一份独立词池，
    /// 生成角色时先按各包占比加权抽签选出一种风格，再从该包的词表里同时取姓、名、昵称。
    ///
    /// 为什么不合并词池：合并会让两套风格互串——同时开华夏 + 扶桑会生成「佐藤建国」。
    /// 现在的规则叫「整名同源」：一次生成只属于一个包，姓、名、昵称都来自同一个包，不跨包借词。
    ///
    /// 抽签规则（见 <see cref="CreateName"/>）：
    ///   1 总命中率 = 所有启用包占比之和，超过 100 按 100 处理；
    ///   2 命中后按各包占比归一化分配（华夏 5 + 扶桑 10 → 华夏 1/3、扶桑 2/3）；
    ///   3 未命中返回 null，调用方保持原版英文名（再交给翻译包处理）。
    ///
    /// 线程假设：只在主线程的生成流程里调用，词表构建完成后只读，无需加锁。
    /// </summary>
    internal sealed class NameGenerator
    {
        /// <summary>去重尝试次数：避免为了一个名字反复摇到已占用的词。</summary>
        private const int UniqueAttempts = 20;

        /// <summary>绰号池里挑到「性别不符」或「与名/姓重名」时的重试次数，用完就不配昵称。</summary>
        private const int NickPoolAttempts = 6;

        /// <summary>
        /// 明显男性向的绰号。女性小人抽到时跳过，免得「李婷」配一个「铁柱」。
        /// 只收最扎眼的那批，其余绰号男女通用。表里是中文词，非中文风格的包通常不会命中。
        /// </summary>
        private static readonly HashSet<string> MasculineNicks = new HashSet<string>
        {
            "铁柱", "铁蛋", "狗剩", "二狗", "铁头", "铁手", "莽汉", "壮汉", "铁塔", "秃头",
            "胡子", "烟鬼", "酒鬼", "铁匠", "木匠", "石匠", "瓦匠", "皮匠", "鞋匠", "屠夫",
            "樵夫", "船夫", "牧人", "马夫", "硬汉", "铁汉", "光棍", "老油条", "倔驴",
            // 亲属称谓里的男性辈分
            "大哥", "二哥", "三哥", "大叔", "二叔", "小舅", "表叔", "堂哥", "大伯", "二伯",
            // 江湖与行当
            "大侠", "少侠", "侠客", "剑客", "刀客", "镖师", "镖头", "捕快",
            "车把式", "挑夫", "轿夫", "脚夫", "摆渡人", "武生", "老生", "花脸",
            // 体格与脾性
            "大块头", "红脸汉", "络腮胡", "大胡子", "八字胡", "山羊胡", "和尚头", "板寸",
            "胖哥", "狗娃", "铁娃", "牛娃", "铁憨憨", "憨包", "二愣子", "愣头青",
            "犟牛", "老犟", "犟种", "拼命三郎"
        };

        /// <summary>
        /// 明显女性向的绰号。男性小人抽到时跳过，免得「王强」配一个「胖妞」。
        /// 同样只收最扎眼的那批，丫头片子、姐妹们这类。
        /// </summary>
        private static readonly HashSet<string> FeminineNicks = new HashSet<string>
        {
            "母老虎", "虎妞", "胖妞", "胖丫", "丫头", "幺妹", "小妹",
            "大丫", "二丫", "三丫", "四丫", "五丫", "六丫", "七丫",
            "大姐", "二姐", "三姐", "三婶", "四姑", "大姨", "二姨", "三姨",
            "姑妈", "姨妈", "舅妈", "婶子", "嫂嫂",
            "小辫", "麻花辫", "双辫", "柳叶眉"
        };

        /// <summary>一个生成器包的全部词表。抽签抽中它，姓 / 名 / 昵称都只从这里取。</summary>
        private sealed class PackPool
        {
            public string PackId;
            public readonly List<string> Male = new List<string>();
            public readonly List<string> Female = new List<string>();
            public readonly List<string> Last = new List<string>();
            public readonly List<string> Nick = new List<string>();
        }

        private readonly List<PackPool> pools = new List<PackPool>();

        /// <summary>占比在生成时实时读取，改滑块立刻生效，不需要重建词池。</summary>
        private NameTranslationSettings settings;

        /// <summary>没有任何可用词表时为 true，调用方应回退到原版取名流程。</summary>
        public bool IsEmpty
        {
            get { return pools.Count == 0; }
        }

        /// <summary>已加载的生成器包数量，供日志诊断。</summary>
        public int PackCount
        {
            get { return pools.Count; }
        }

        /// <summary>已加载的词条总数，仅用于日志与设置界面统计。</summary>
        public int WordCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < pools.Count; i++)
                {
                    PackPool pool = pools[i];
                    total += pool.Male.Count + pool.Female.Count + pool.Last.Count + pool.Nick.Count;
                }

                return total;
            }
        }

        /// <summary>
        /// 重建词池。传入的应当是「玩家已勾选」的包，调用方负责过滤，这里不再判断启用状态。
        /// 每个包单独建池，绝不合并——合并会让不同风格的姓和名串在一起。
        /// </summary>
        public void Build(IEnumerable<NamePack> packs, NameTranslationSettings modSettings)
        {
            pools.Clear();
            settings = modSettings;

            if (packs == null)
            {
                return;
            }

            foreach (NamePack pack in packs)
            {
                if (pack == null || pack.Kind != PackKind.Generator)
                {
                    continue;
                }

                PackPool pool = new PackPool { PackId = pack.Id };
                Append(pool.Male, pack.MaleNames);
                Append(pool.Female, pack.FemaleNames);
                Append(pool.Last, pack.LastNames);
                Append(pool.Nick, pack.NickNames);

                // 加载器已经校验过必备词表，这里再兜一层：没有姓或没有任何名表的包直接跳过，
                // 否则它被抽中时会返回 null，白白吃掉一次风格命中的机会。
                if (pool.Last.Count == 0 || (pool.Male.Count == 0 && pool.Female.Count == 0))
                {
                    continue;
                }

                pools.Add(pool);
            }
        }

        /// <summary>
        /// 生成一个中文姓名。<paramref name="forcedLastName"/> 非空时必须沿用（原版用它给同一家族的成员统一姓氏）。
        /// <paramref name="nickChance"/> 是「再配一个昵称」的概率（0–100，来自设置页滑块）：
        /// 原版大多数小人只有名和姓，所以默认只有很小一部分生成名带昵称。
        /// 词表不足或这次没抽中任何风格时返回 null，调用方保持原版结果。
        /// </summary>
        public NameTriple CreateName(Gender gender, string forcedLastName, bool forceNoNick, int nickChance)
        {
            PackPool pool = PickPack();
            if (pool == null)
            {
                return null;
            }

            string first = PickFirst(pool, gender);
            if (string.IsNullOrEmpty(first))
            {
                return null;
            }

            // 强制姓氏优先（家族统一）；没有就用这个包自己的姓氏池
            string last = string.IsNullOrEmpty(forcedLastName) ? PickUnique(pool.Last) : forcedLastName;

            // 昵称必须独立：Verse.NameTriple.Nick 的 getter 在 nickInt 为空时会回退成
            // First 或 Last（按哈希二选一），界面上看起来就是「昵称栏继承了名或姓」。
            // 这里只从「同一个包」的绰号池取，绝不跨包借词，也不从名字派生——
            // 包没提供 nick.txt 时宁可不配昵称，也不拼一个别的风格的小名出来。
            string nick = null;
            if (!forceNoNick && nickChance > 0
                && (nickChance >= 100 || Rand.Range(0, 100) < nickChance))
            {
                nick = PickNick(pool, first, last, gender);
            }

            return new NameTriple(first, nick, last);
        }

        /// <summary>
        /// 按各包占比加权抽签，返回这次使用的风格；没抽中（或所有占比都是 0）返回 null。
        /// 总命中率 = 占比之和，上限 100；命中后按占比在包之间归一化分配。
        /// </summary>
        private PackPool PickPack()
        {
            if (pools.Count == 0)
            {
                return null;
            }

            int total = 0;
            for (int i = 0; i < pools.Count; i++)
            {
                total += ChanceOf(pools[i]);
            }

            if (total <= 0)
            {
                return null;
            }

            // 命中率封顶 100：各包占比之和超过 100 时，等价于「必定抽中风格包」
            // Rand.Range(0, 100) 返回 0..99，total=15 时恰好 15% 命中
            if (total < 100 && Rand.Range(0, 100) >= total)
            {
                return null;
            }

            // 分配用真实总和而不是封顶后的 100：占比之和是 120 时，
            // 两个包各 60 也必须各占一半，不能因为 roll 上限被截断而失衡
            int roll = Rand.Range(0, total);
            PackPool fallback = null;
            for (int i = 0; i < pools.Count; i++)
            {
                int chance = ChanceOf(pools[i]);
                if (chance <= 0)
                {
                    continue;
                }

                fallback = pools[i];
                if (roll < chance)
                {
                    return pools[i];
                }

                roll -= chance;
            }

            // 理论上走不到这里（各包占比之和恰好等于 total）；真到了说明占比表被并发改过，退回最后一个可用包
            return fallback;
        }

        private int ChanceOf(PackPool pool)
        {
            return settings == null
                ? NameTranslationSettings.DefaultPackChance
                : settings.GetPackChance(pool.PackId);
        }

        /// <summary>
        /// 挑昵称：只从这个包自己的绰号池取。性别不合、或与名 / 姓相同就重抽；
        /// 池为空、或连续几次都没抽到合适的，就不配昵称（返回 null）。
        /// </summary>
        private static string PickNick(PackPool pool, string first, string last, Gender gender)
        {
            if (pool.Nick.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < NickPoolAttempts; i++)
            {
                string candidate = PickUnique(pool.Nick);
                if (string.IsNullOrEmpty(candidate) || candidate == first || candidate == last)
                {
                    continue;
                }

                if ((gender == Gender.Female && MasculineNicks.Contains(candidate))
                    || (gender == Gender.Male && FeminineNicks.Contains(candidate)))
                {
                    continue;
                }

                return candidate;
            }

            return null;
        }

        /// <summary>按性别挑名字；性别未知或对应池为空时在男女池之间随机。</summary>
        private static string PickFirst(PackPool pool, Gender gender)
        {
            if (gender == Gender.Male && pool.Male.Count > 0)
            {
                return PickUnique(pool.Male);
            }

            if (gender == Gender.Female && pool.Female.Count > 0)
            {
                return PickUnique(pool.Female);
            }

            if (pool.Male.Count > 0 && pool.Female.Count > 0)
            {
                return PickUnique(Rand.Bool ? pool.Male : pool.Female);
            }

            return PickUnique(pool.Male.Count > 0 ? pool.Male : pool.Female);
        }

        /// <summary>随机取一个词，尽量避开已在小人身上用过的名字。</summary>
        private static string PickUnique(List<string> pool)
        {
            if (pool == null || pool.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < UniqueAttempts; i++)
            {
                string candidate = pool.RandomElement();
                if (!NameUseChecker.NameWordIsUsed(candidate))
                {
                    return candidate;
                }
            }

            // 全被占用了也无所谓，重名不致命，好过死循环
            return pool.RandomElement();
        }

        private static void Append(List<string> target, List<string> source)
        {
            if (source == null || source.Count == 0)
            {
                return;
            }

            foreach (string word in source)
            {
                if (!string.IsNullOrEmpty(word))
                {
                    target.Add(word);
                }
            }
        }
    }
}
