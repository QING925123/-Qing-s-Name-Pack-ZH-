using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using Verse;

namespace QingNameZH.Framework
{
    /// <summary>
    /// 名称翻译的应用层。负责三件事：
    ///  1. 随机名（NameBank.names）的快照、应用、回滚；
    ///  2. 固定传记名（SolidBioDatabase.allBios + PawnNameDatabaseSolid.solidNames）的应用与回滚；
    ///  3. 后续通过 NameBank.AddNames 追加的名字的即时翻译。
    ///
    /// 设计要点：
    ///  - NameBank.names 是 private List&lt;string&gt;[,]，用反射拿；首次捕获原文快照，之后原位替换，
    ///    所以「恢复原文 / 换包重放」都是幂等的，不会二次翻译。
    ///  - SolidBio 的 NameTriple 是只读对象，只能 new 新实例；用「原实例 → 新实例」两张表保证
    ///    allBios 与 solidNames 里指向同一个人的引用被换成同一个新实例。
    ///  - 所有方法都做了空值与重复应用保护，可以在设置界面反复调用。
    /// </summary>
    internal static class NameTranslationApplier
    {
        private static readonly FieldInfo NameBankNamesField =
            typeof(NameBank).GetField("names", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo SolidNamesField =
            typeof(PawnNameDatabaseSolid).GetField("solidNames", BindingFlags.Static | BindingFlags.NonPublic);

        private static NameTranslationSettings settings;
        private static NameTranslationDictionary dictionary;

        /// <summary>中文名生成器（由「生成器包」的词表构建），可能为 null。</summary>
        private static NameGenerator generator;

        /// <summary>中文地名生成器（由「地名生成器包」的词表构建），可能为 null。</summary>
        private static PlaceNameGenerator placeGenerator;

        /// <summary>NameBank 原文快照；null 表示还没捕获过。</summary>
        private static List<string>[,] nameBankSnapshot;
        private static bool nameBankSnapshotCaptured;

        /// <summary>是否已经尝试过捕获快照。用来区分「还没轮到」和「试过但失败」。</summary>
        private static bool nameBankCaptureAttempted;

        /// <summary>反射缺字段的警告只打一次，避免每次 RebuildDictionary 刷屏。</summary>
        private static bool reflectionWarningLogged;

        // 引用相等比较：NameTriple 没有重写 Equals，但显式指定更安全
        private static readonly Dictionary<NameTriple, NameTriple> OriginalToTranslated =
            new Dictionary<NameTriple, NameTriple>(ReferenceEqualityComparer.Instance);

        private static readonly Dictionary<NameTriple, NameTriple> TranslatedToOriginal =
            new Dictionary<NameTriple, NameTriple>(ReferenceEqualityComparer.Instance);

        public static void Initialize(NameTranslationSettings modSettings, NameTranslationDictionary dict)
        {
            if (!reflectionWarningLogged)
            {
                reflectionWarningLogged = true;

                if (NameBankNamesField == null)
                {
                    Log.Error("[QingNameZH] 反射找不到 NameBank.names，随机名翻译已禁用。请把这条日志和游戏版本一起反馈给作者。");
                }

                if (SolidNamesField == null)
                {
                    Log.Error("[QingNameZH] 反射找不到 PawnNameDatabaseSolid.solidNames，固定传记名的玩家内容表不会翻译。");
                }
            }

            settings = modSettings;
            dictionary = dict;
        }

        public static void UpdateDictionary(NameTranslationDictionary dict)
        {
            dictionary = dict;
        }

        /// <summary>
        /// 当前是否应当生效。三道门全部通过才会翻译：
        ///   1 全局总闸 enableTranslation（「启用所有名称翻译」）；
        ///   2 至少有一个启用的内置基础译名包（basePackActive）——
        ///     没有译名表就没东西可翻，这时连日志都不该刷；
        ///   3 若勾了 onlyInChinese，当前界面语言必须是中文。
        /// </summary>
        public static bool IsActive()
        {
            if (settings == null || !settings.enableTranslation || !settings.basePackActive)
            {
                return false;
            }

            if (settings.onlyInChinese && !IsChineseActive())
            {
                return false;
            }

            return true;
        }

        public static bool IsChineseActive()
        {
            LoadedLanguage lang = LanguageDatabase.activeLanguage;
            string folder = lang?.folderName;
            if (string.IsNullOrEmpty(folder))
            {
                return false;
            }

            return folder.StartsWith("ChineseSimplified", StringComparison.OrdinalIgnoreCase);
        }

        public static string Translate(string raw)
        {
            return dictionary?.Translate(raw) ?? raw;
        }

        /// <summary>
        /// 按启用包集合重建生成器词表。传进来的应当已经过滤过启用状态。
        /// 每个包各自成池、互不合并，所以这里必须把 settings 一起传进去：
        /// 包池建好后只读，占比在生成时实时读取，改滑块不用重建词表。
        /// </summary>
        public static void UpdateGenerator(List<NamePack> enabledPacks)
        {
            NameGenerator next = new NameGenerator();
            next.Build(enabledPacks, settings);
            generator = next;
        }

        /// <summary>按启用包集合重建地名生成器词池。传进来的应当已经过滤过启用状态。</summary>
        public static void UpdatePlaceGenerator(List<NamePack> enabledPacks)
        {
            PlaceNameGenerator next = new PlaceNameGenerator();
            next.Build(enabledPacks, settings);
            placeGenerator = next;
        }

        /// <summary>设置界面用的统计：生成器词条数（未加载生成器包时为 0）。</summary>
        public static int GeneratorWordCount
        {
            get { return generator == null ? 0 : generator.WordCount; }
        }

        /// <summary>启动日志用的统计：加载了多少个生成器包。</summary>
        public static int GeneratorPackCount
        {
            get { return generator == null ? 0 : generator.PackCount; }
        }

        /// <summary>启动日志用的统计：地名生成器加载了多少组词池。</summary>
        public static int PlaceGeneratorPackCount
        {
            get { return placeGenerator == null ? 0 : placeGenerator.PackCount; }
        }

        /// <summary>
        /// 地名生成是否应当生效。它与角色名的三道门不完全一样：
        /// 地名包只产名字、不提供任何译名，所以**不要求**有启用的基础译名包；
        /// 但仍然受总开关与「仅在中文界面下生效」约束。
        /// </summary>
        public static bool IsPlaceGenerationActive()
        {
            if (settings == null || !settings.enableTranslation)
            {
                return false;
            }

            if (settings.onlyInChinese && !IsChineseActive())
            {
                return false;
            }

            return placeGenerator != null && !placeGenerator.IsEmpty;
        }

        /// <summary>
        /// 给原版已经生成好的整名补一次生成包抽签，命中返回 true 并替换。
        ///
        /// 1.7 的取名路径比 1.6 长：GenerateFullPawnName 先看 creepjoiner / 异种 /
        /// PawnKind / 童年成年经历 / 文化（Corunan、Sophian 这类）各自的 nameMaker，
        /// 命中就走 NameResolvedFrom（RulePack），压根不经过 GeneratePawnName_Shuffled。
        /// 只在 _Shuffled 上挂补丁会漏掉这一大批角色，玩家把某个包拉到 100% 也换不全，
        /// 所以真正的抽签点在 GeneratePawnName 这个收口上。
        ///
        /// 概率作用在「整个姓名」上：命中就整名替换（姓、名、绰号全部取自同一个包），
        /// 不命中就完全保持原版结果，避免「中文名字配英文姓氏」这种半截风格。
        /// </summary>
        public static bool TryGenerateChineseName(ref Name name, Pawn pawn, string forcedLastName, bool forceNoNick)
        {
            if (!(name is NameTriple) || pawn == null || !pawn.RaceProps.Humanlike)
            {
                return false;
            }

            if (settings == null || generator == null || generator.IsEmpty || !IsActive())
            {
                return false;
            }

            try
            {
                // 掷骰在生成器内部：先按各包占比之和（封顶 100%）判断这次是否走风格包，
                // 命中后再按各包占比挑一个包。
                NameTriple generated = generator.CreateName(pawn.gender, forcedLastName, forceNoNick, settings.nickChance);
                if (generated == null)
                {
                    return false;
                }

                // 生成器给的就是中文，译名库对中文 key 不会命中，不需要再翻译一次
                name = generated;
                return true;
            }
            catch (Exception ex)
            {
                // 挂在原版取名流程上，异常外泄会打断角色生成，必须兜住
                Log.Error("[QingNameZH] 生成中文名时出错，已保留原版取名：" + ex);
                return false;
            }
        }

        /// <summary>
        /// 原版生成派系名 / 定居点名 / 地标名 / 商船名之后，试着换成中文地名。
        /// 由 Patch_NameGenerator_GenerateName 的 Postfix 调用。
        /// 返回 false 时原版结果必须原样保留。
        /// </summary>
        public static void TryReplacePlaceName(RulePackDef rootPack, IEnumerable<string> extantNames, ref string result)
        {
            if (string.IsNullOrEmpty(result))
            {
                return;
            }

            try
            {
                PlaceNameGenerator current = placeGenerator;
                if (current == null || !IsPlaceGenerationActive())
                {
                    return;
                }

                string generated;
                if (current.TryCreate(rootPack, extantNames, out generated))
                {
                    result = generated;
                }
            }
            catch (Exception ex)
            {
                // 和角色名一样：这个方法挂在原版生成流程上，异常外泄会让世界生成直接中断
                Log.Error("[QingNameZH] 生成中文地名时出错，已回退原版地名：" + ex);
            }
        }

        // ============================================================
        // 随机名（NameBank）
        // ============================================================

        /// <summary>
        /// 由 Patch_SolidBioDatabase_LoadAllBios 的 Postfix 调用（它先 BankOf 触发
        /// PawnNameDatabaseShuffled 的 cctor，保证这里拿到的 names 已被原版填满）：
        /// 捕获快照后立刻应用翻译。
        /// </summary>
        public static void CaptureAndApplyNameBank()
        {
            try
            {
                List<string>[,] names = GetNameBankNames();
                if (names == null)
                {
                    return;
                }

                if (!nameBankSnapshotCaptured)
                {
                    nameBankCaptureAttempted = true;
                    CaptureSnapshot(names);
                }

                if (nameBankSnapshotCaptured && settings != null && settings.translateShuffledNames && IsActive())
                {
                    ApplyFromSnapshot(names);
                }
            }
            catch (Exception ex)
            {
                Log.Error("[QingNameZH] 应用随机名翻译失败：" + ex);
            }
        }

        /// <summary>后续通过 AddNames 追加的名字：在进入 NameBank 之前翻译。</summary>
        public static void TranslateAddedNames(ref IEnumerable<string> namesToAdd)
        {
            if (namesToAdd == null)
            {
                return;
            }

            if (!nameBankSnapshotCaptured)
            {
                // 还没捕获过快照：说明还在 cctor 阶段（LoadAllBios 的 Postfix 尚未跑），
                // 此时交给 CaptureAndApplyNameBank 统一处理，避免污染快照。
                if (!nameBankCaptureAttempted)
                {
                    return;
                }

                // 之前试过捕获但没成功（例如当时名字库还是空的），借这次追加补一次，
                // 否则从这一刻起所有追加名都不会被翻译。
                CaptureAndApplyNameBank();
                if (!nameBankSnapshotCaptured)
                {
                    return;
                }
            }

            if (settings == null || !settings.translateShuffledNames || !IsActive() || dictionary == null || dictionary.Map.Count == 0)
            {
                return;
            }

            List<string> translated = new List<string>();
            foreach (string name in namesToAdd)
            {
                translated.Add(dictionary.Translate(name));
            }
            namesToAdd = translated;
        }

        /// <summary>热重载 / 切换包后重新应用随机名。</summary>
        public static void ReapplyNameBank()
        {
            try
            {
                List<string>[,] names = GetNameBankNames();
                if (names == null || !nameBankSnapshotCaptured)
                {
                    return;
                }

                RestoreNameBank(names);
                if (settings != null && settings.translateShuffledNames && IsActive())
                {
                    ApplyFromSnapshot(names);
                }
            }
            catch (Exception ex)
            {
                Log.Error("[QingNameZH] 重新应用随机名翻译失败：" + ex);
            }
        }

        /// <summary>恢复随机名原文。</summary>
        public static void RestoreNameBank()
        {
            List<string>[,] names = GetNameBankNames();
            if (names != null)
            {
                RestoreNameBank(names);
            }
        }

        private static List<string>[,] GetNameBankNames()
        {
            if (NameBankNamesField == null)
            {
                return null;
            }

            try
            {
                NameBank bank = PawnNameDatabaseShuffled.BankOf(PawnNameCategory.HumanStandard);
                return bank == null ? null : NameBankNamesField.GetValue(bank) as List<string>[,];
            }
            catch (Exception ex)
            {
                Log.Error("[QingNameZH] 读取 NameBank.names 失败：" + ex.Message);
                return null;
            }
        }

        private static void CaptureSnapshot(List<string>[,] names)
        {
            int genders = names.GetLength(0);
            int slots = names.GetLength(1);
            List<string>[,] snapshot = new List<string>[genders, slots];
            int total = 0;
            for (int g = 0; g < genders; g++)
            {
                for (int s = 0; s < slots; s++)
                {
                    List<string> src = names[g, s];
                    snapshot[g, s] = src == null ? null : new List<string>(src);
                    total += src == null ? 0 : src.Count;
                }
            }

            if (total == 0)
            {
                // 名字库还是空的：说明补丁点在填充之前被触发了（原版顺序变化、或被别的 Mod 提前调用）。
                // 此时绝不能把空快照标记为「已捕获」，否则 AddNames 前缀会以为自己了解原文，
                // 之后所有追加都会按空快照当作「动态新增」而放弃翻译。
                Log.Warning("[QingNameZH] 捕获随机名快照时名字库为空，稍后重试。");
                return;
            }

            nameBankSnapshot = snapshot;
            nameBankSnapshotCaptured = true;
        }

        private static void RestoreNameBank(List<string>[,] names)
        {
            if (nameBankSnapshot == null)
            {
                return;
            }

            int genders = Math.Min(names.GetLength(0), nameBankSnapshot.GetLength(0));
            int slots = Math.Min(names.GetLength(1), nameBankSnapshot.GetLength(1));
            for (int g = 0; g < genders; g++)
            {
                for (int s = 0; s < slots; s++)
                {
                    List<string> target = names[g, s];
                    List<string> source = nameBankSnapshot[g, s];
                    if (target == null || source == null)
                    {
                        continue;
                    }

                    // 快照之后被其他 Mod 追加进来的条目不在快照里。整表覆盖会把它们抹掉，
                    // 所以先把「快照长度之外」的尾巴摘出来，覆盖完再原样放回。
                    List<string> extra = DetachExtra(target, source.Count);
                    target.Clear();
                    target.AddRange(source);
                    if (extra != null)
                    {
                        target.AddRange(extra);
                    }
                }
            }
        }

        private static void ApplyFromSnapshot(List<string>[,] names)
        {
            if (nameBankSnapshot == null || dictionary == null)
            {
                return;
            }

            int genders = Math.Min(names.GetLength(0), nameBankSnapshot.GetLength(0));
            int slots = Math.Min(names.GetLength(1), nameBankSnapshot.GetLength(1));
            for (int g = 0; g < genders; g++)
            {
                for (int s = 0; s < slots; s++)
                {
                    List<string> target = names[g, s];
                    List<string> source = nameBankSnapshot[g, s];
                    if (target == null || source == null)
                    {
                        continue;
                    }

                    List<string> extra = DetachExtra(target, source.Count);
                    target.Clear();
                    for (int i = 0; i < source.Count; i++)
                    {
                        string raw = source[i];
                        string translated = dictionary.Translate(raw);
                        if (string.Equals(translated, raw, StringComparison.Ordinal))
                        {
                            // 未命中：记账，方便诊断日志列出还缺哪些名字
                            if (NeedsTranslation(raw))
                            {
                                NoteMissingNameBankHit();
                                NoteMissing(raw);
                            }

                            target.Add(raw);
                        }
                        else
                        {
                            target.Add(translated);
                        }
                    }

                    if (extra != null)
                    {
                        // 追加项在 AddNames 前缀里已经翻过一遍，Translate 对译文是幂等的
                        // （译文不会命中字典，原样返回），这里再走一次是安全的。
                        for (int i = 0; i < extra.Count; i++)
                        {
                            target.Add(dictionary.Translate(extra[i]));
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 取出列表里超出 keepCount 的尾部元素（即快照之后动态追加的名字）。
        /// 返回 null 表示没有超出部分，调用方不必额外处理。
        /// </summary>
        private static List<string> DetachExtra(List<string> list, int keepCount)
        {
            if (list == null || list.Count <= keepCount)
            {
                return null;
            }

            int extraCount = list.Count - keepCount;
            List<string> extra = new List<string>(extraCount);
            for (int i = keepCount; i < list.Count; i++)
            {
                extra.Add(list[i]);
            }

            return extra;
        }

        // ============================================================
        // 固定传记名（SolidBio）
        // ============================================================

        /// <summary>由 SolidBioDatabase.LoadAllBios 的 postfix 调用。</summary>
        public static void ApplySolid()
        {
            if (dictionary == null || settings == null || !settings.translateSolidBios || !IsActive())
            {
                return;
            }

            try
            {
                // 1) 世界小人的固定姓名库
                List<PawnBio> allBios = SolidBioDatabase.allBios;
                if (allBios != null)
                {
                    for (int i = 0; i < allBios.Count; i++)
                    {
                        PawnBio bio = allBios[i];
                        if (bio == null || bio.name == null)
                        {
                            continue;
                        }
                        bio.name = TranslateTriple(bio.name);
                    }
                }

                // 2) 玩家内容（无背景故事）的姓名表
                Dictionary<GenderPossibility, List<NameTriple>> solidNames = GetSolidNames();
                if (solidNames != null)
                {
                    foreach (KeyValuePair<GenderPossibility, List<NameTriple>> pair in solidNames)
                    {
                        List<NameTriple> list = pair.Value;
                        if (list == null)
                        {
                            continue;
                        }
                        for (int i = 0; i < list.Count; i++)
                        {
                            list[i] = TranslateTriple(list[i]);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("[QingNameZH] 应用固定传记名翻译失败：" + ex);
            }
        }

        /// <summary>恢复固定传记名的原文引用。</summary>
        public static void RestoreSolid()
        {
            if (TranslatedToOriginal.Count == 0)
            {
                return;
            }

            try
            {
                List<PawnBio> allBios = SolidBioDatabase.allBios;
                if (allBios != null)
                {
                    for (int i = 0; i < allBios.Count; i++)
                    {
                        PawnBio bio = allBios[i];
                        if (bio?.name != null && TranslatedToOriginal.TryGetValue(bio.name, out NameTriple original))
                        {
                            bio.name = original;
                        }
                    }
                }

                Dictionary<GenderPossibility, List<NameTriple>> solidNames = GetSolidNames();
                if (solidNames != null)
                {
                    foreach (KeyValuePair<GenderPossibility, List<NameTriple>> pair in solidNames)
                    {
                        List<NameTriple> list = pair.Value;
                        if (list == null)
                        {
                            continue;
                        }
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] != null && TranslatedToOriginal.TryGetValue(list[i], out NameTriple original))
                            {
                                list[i] = original;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 保留映射：半路失败时映射还在，玩家再点一次「恢复原文」还能接着恢复，
                // 一旦清掉映射，没换回去的那部分就永远找不回原实例了。
                Log.Error("[QingNameZH] 恢复固定传记名原文失败（映射已保留，可重试）：" + ex);
                return;
            }

            OriginalToTranslated.Clear();
            TranslatedToOriginal.Clear();
        }

        private static Dictionary<GenderPossibility, List<NameTriple>> GetSolidNames()
        {
            if (SolidNamesField == null)
            {
                return null;
            }

            try
            {
                return SolidNamesField.GetValue(null) as Dictionary<GenderPossibility, List<NameTriple>>;
            }
            catch (Exception ex)
            {
                Log.Error("[QingNameZH] 读取 PawnNameDatabaseSolid.solidNames 失败：" + ex.Message);
                return null;
            }
        }

        private static NameTriple TranslateTriple(NameTriple triple)
        {
            if (triple == null)
            {
                return null;
            }

            // 已经是译文实例，直接返回，避免二次翻译
            if (TranslatedToOriginal.ContainsKey(triple))
            {
                return triple;
            }

            string first = dictionary.Translate(triple.First);
            string nick = dictionary.Translate(triple.Nick);
            string last = dictionary.Translate(triple.Last);

            // 记账：哪一段没被翻译（用于诊断日志）
            NoteIfMissing(triple.First, first);
            NoteIfMissing(triple.Nick, nick);
            NoteIfMissing(triple.Last, last);

            // 一个词都没命中就不重建，保持原引用，减少无谓分配
            if (string.Equals(first, triple.First, StringComparison.Ordinal)
                && string.Equals(nick, triple.Nick, StringComparison.Ordinal)
                && string.Equals(last, triple.Last, StringComparison.Ordinal))
            {
                return triple;
            }

            NameTriple translated = new NameTriple(first, nick, last);
            OriginalToTranslated[triple] = translated;
            TranslatedToOriginal[translated] = triple;
            return translated;
        }

        // ============================================================
        // 统一重放
        // ============================================================

        /// <summary>设置变更后调用：先恢复原文，再按当前设置重新应用。幂等。</summary>
        public static void Reapply()
        {
            ReapplyNameBank();
            RestoreSolid();
            ApplySolid();
        }

        public static int TranslatedSolidCount => OriginalToTranslated.Count;

        // ============================================================
        // 生成时的最后一道字典翻译
        // ============================================================

        /// <summary>
        /// 小人名字生成完成后的最后一道翻译：字典命中的英文名换成译文，未命中保持原文。
        /// 由 PawnBioAndNameGenerator.GeneratePawnName 与 GiveAppropriateBioAndNameTo 的 postfix 调用。
        ///
        /// 为什么还要这一层：名称包只覆盖能枚举的池子，其他 Mod 往名字池里塞的名字
        /// 事先无法枚举，会出现「大部分中文、个别还是英文」。这一层只查字典，不造音译——
        /// 译名表里没有的名字就该留在英文，凭空拼一个读音近似的名字反而误导玩家。
        /// </summary>
        public static void TranslateGeneratedName(ref Name name, Pawn pawn)
        {
            // 这一层挂在别人也会 patch 的方法上（CharacterEditor 等），任何异常都不能外泄：
            // 生成小人失败的连锁反应比"名字没译成中文"严重得多。
            try
            {
                TranslateGeneratedNameInternal(ref name, pawn);
            }
            catch (Exception ex)
            {
                Log.Error("[QingNameZH] 翻译生成名失败（已忽略，名字保持原文）：" + ex);
            }
        }

        private static void TranslateGeneratedNameInternal(ref Name name, Pawn pawn)
        {
            if (name == null || settings == null || !IsActive())
            {
                return;
            }

            if (pawn == null || pawn.RaceProps == null || pawn.RaceProps.intelligence != Intelligence.Humanlike)
            {
                return;
            }

            if (!(name is NameTriple triple))
            {
                return;
            }

            string first = TranslateOrKeep(triple.First, out bool firstChanged);
            string nick = TranslateOrKeep(triple.Nick, out bool nickChanged);
            string last = TranslateOrKeep(triple.Last, out bool lastChanged);

            if (!firstChanged && !nickChanged && !lastChanged)
            {
                return;
            }

            name = new NameTriple(
                string.IsNullOrEmpty(first) ? triple.First : first,
                nick ?? string.Empty,
                string.IsNullOrEmpty(last) ? triple.Last : last);
        }

        /// <summary>
        /// 只查字典：命中返回译文，未命中原样返回，changed 表示是否真的换过。
        /// 不做音译兜底 —— 译名表里没有的名字就该保持原文，
        /// 凭空造一个读音相近的中文名属于超出设计的行为（玩家会以为"没开也在翻译"）。
        /// </summary>
        private static string TranslateOrKeep(string raw, out bool changed)
        {
            changed = false;
            if (string.IsNullOrEmpty(raw))
            {
                return raw;
            }

            string translated = dictionary?.Translate(raw) ?? raw;
            if (string.Equals(translated, raw, StringComparison.Ordinal))
            {
                return raw;
            }

            changed = true;
            return translated;
        }

        // ============================================================
        // 排障诊断：把「字典里没有的英文名」打到日志
        // ============================================================

        /// <summary>样本最多收集这么多条，避免内存与日志被刷爆。</summary>
        private const int MissingSampleLimit = 5000;

        /// <summary>本次运行中字典未命中的英文原文（去重）。</summary>
        private static readonly HashSet<string> MissingSamples = new HashSet<string>(StringComparer.Ordinal);

        private static int missingNameBankHits;
        private static int missingSolidHits;

        /// <summary>随机名诊断只打一次（语言切换会重跑加载流程）。</summary>
        private static bool nameBankDiagnosticsLogged;

        /// <summary>
        /// 判断一段文本是否「需要翻译但看起来还没被翻译」：
        /// 含有拉丁字母、且一个汉字都没有。中文译文不会被计入。
        /// </summary>
        private static bool NeedsTranslation(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            bool hasLatin = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '\u4e00' && c <= '\u9fff')
                {
                    return false;
                }

                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
                {
                    hasLatin = true;
                }
            }

            return hasLatin;
        }

        private static void NoteMissing(string raw)
        {
            if (string.IsNullOrEmpty(raw) || MissingSamples.Count >= MissingSampleLimit)
            {
                return;
            }

            MissingSamples.Add(raw);
        }

        /// <summary>
        /// 由 Patch_SolidBioDatabase_LoadAllBios 的 Postfix（经 LogAllDiagnostics）调用：
        /// 用「原文快照」统计随机名池的覆盖率，未命中的按原样输出到日志。
        /// </summary>
        public static void LogNameBankDiagnostics()
        {
            if (settings == null || !settings.logMissingNames)
            {
                return;
            }

            if (nameBankDiagnosticsLogged)
            {
                return;
            }

            nameBankDiagnosticsLogged = true;

            try
            {
                int total = 0;
                int missing = 0;

                if (nameBankSnapshot != null)
                {
                    for (int g = 0; g < nameBankSnapshot.GetLength(0); g++)
                    {
                        for (int s = 0; s < nameBankSnapshot.GetLength(1); s++)
                        {
                            List<string> list = nameBankSnapshot[g, s];
                            if (list == null)
                            {
                                continue;
                            }

                            for (int i = 0; i < list.Count; i++)
                            {
                                total++;
                                string raw = list[i];
                                if (!NeedsTranslation(raw))
                                {
                                    continue;
                                }

                                string translated = dictionary?.Translate(raw) ?? raw;
                                if (!string.Equals(translated, raw, StringComparison.Ordinal))
                                {
                                    continue;
                                }

                                missing++;
                                NoteMissing(raw);
                            }
                        }
                    }
                }

                Log.Message("[QingNameZH] 随机名诊断：池内 " + total + " 条，未翻译 "
                    + missing + " 条（命中文译库 " + (total - missing) + " 条）。");
            }
            catch (Exception ex)
            {
                Log.Error("[QingNameZH] 随机名诊断失败：" + ex);
            }
        }

        /// <summary>
        /// 由 SolidBioDatabase.LoadAllBios postfix 调用（此时两个名字池都已就绪）：
        /// 先输出随机名覆盖率，再把未翻译的名字分批打到日志并写成文件。
        /// </summary>
        public static void LogAllDiagnostics()
        {
            if (settings == null || !settings.logMissingNames)
            {
                return;
            }

            LogNameBankDiagnostics();

            if (MissingSamples.Count > 0)
            {
                List<string> samples = new List<string>(MissingSamples);
                samples.Sort(StringComparer.Ordinal);

                // 分批打印，单行太长会被日志截断也难读
                const int perLine = 40;
                for (int start = 0; start < samples.Count; start += perLine)
                {
                    int count = Math.Min(perLine, samples.Count - start);
                    Log.Message("[QingNameZH] 未翻译名（" + (start + 1) + "-" + (start + count)
                        + "/" + samples.Count + "）：" + string.Join(", ", samples.GetRange(start, count)));
                }

                try
                {
                    string path = GenFilePaths.ConfigFolderPath + "/QingNameZH-untranslated.txt";
                    System.IO.File.WriteAllLines(path, samples, new System.Text.UTF8Encoding(false));
                    Log.Message("[QingNameZH] 未翻译名清单已写入：" + path);
                }
                catch (Exception ex)
                {
                    Log.Warning("[QingNameZH] 写未翻译名清单失败：" + ex.Message);
                }
            }

            Log.Message("[QingNameZH] 名字池诊断：随机名未命中 " + missingNameBankHits
                + " 次，固定传记名未命中 " + missingSolidHits + " 处。");
        }

        /// <summary>供 ApplyFromSnapshot 内部记账用。</summary>
        private static void NoteMissingNameBankHit()
        {
            missingNameBankHits++;
        }

        /// <summary>供 TranslateTriple 内部记账用。</summary>
        private static void NoteMissingSolidHit()
        {
            missingSolidHits++;
        }

        /// <summary>译后与原文相同、且仍像英文时记一笔。</summary>
        private static void NoteIfMissing(string raw, string translated)
        {
            if (!NeedsTranslation(raw))
            {
                return;
            }

            if (!string.Equals(translated, raw, StringComparison.Ordinal))
            {
                return;
            }

            NoteMissingSolidHit();
            NoteMissing(raw);
        }
    }
}
