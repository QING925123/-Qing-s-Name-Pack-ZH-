using System.Collections.Generic;
using HarmonyLib;
using QingNameZH.Framework;
using QingNameZH.UI;
using Verse;

namespace QingNameZH.Bootstrap
{
    /// <summary>
    /// Mod 入口。构造期做四件事：
    ///  1. 读设置；
    ///  2. 扫描所有 mod 的 NamePacks（此时 LoadedModManager.LoadModContent 已完成，
    ///     RunningModsListForReading 已包含全部 mod，见 Verse.LoadedModManager.LoadAllActiveMods）；
    ///  3. 建「原文 → 译文」字典并交给 Applier；
    ///  4. PatchAll —— 必须显式传程序集，Harmony 3.0 rc.7 起无参重载已过时。
    /// </summary>
    public sealed class QingNameZH_Mod : Mod
    {
        public static QingNameZH_Mod Instance { get; private set; }
        public static NameTranslationSettings Settings { get; private set; }
        internal static NameTranslationDictionary Dictionary { get; private set; } = NameTranslationDictionary.Empty();
        internal static List<NamePack> Packs { get; private set; } = new List<NamePack>();

        public QingNameZH_Mod(ModContentPack content) : base(content)
        {
            Instance = this;
            Settings = GetSettings<NameTranslationSettings>();
            Packs = NamePackLoader.ScanAll();
            Settings.ApplyPackDefaults(Packs);
            RebuildDictionary();
            new Harmony("Qing.NameZH").PatchAll(typeof(QingNameZH_Mod).Assembly);

            // 启动摘要：排查「名字没变中文」时先看这一行。
            // 生成器词表单独报一条，否则做生成包的作者在日志里看不到任何自己的痕迹
            // （Dictionary 只统计翻译包，生成包不进译名表）。
            Log.Message("[QingNameZH] 已加载 " + Dictionary.PackCount + " 个名称包，" +
                        Dictionary.EntryCount + " 条译文，" + Dictionary.ConflictCount + " 处键冲突。" +
                        "生成器 " + NameTranslationApplier.GeneratorPackCount + " 包 / " +
                        NameTranslationApplier.GeneratorWordCount + " 条词，" +
                        "地名生成池 " + NameTranslationApplier.PlaceGeneratorPackCount + " 组。");
        }

        /// <summary>重新扫描名称包（设置界面「重新扫描」按钮调用）。</summary>
        public static void RescanPacks()
        {
            Packs = NamePackLoader.ScanAll();
            Settings.ApplyPackDefaults(Packs);
            RebuildDictionary();
        }

        /// <summary>
        /// 按当前设置重建启用包集合与字典。
        /// 顺便重算 basePackActive：它是整个翻译链路的唯一总闸，
        /// 由「有没有一个启用的内置基础包」决定，而不是由玩家的某个开关决定。
        /// </summary>
        public static void RebuildDictionary()
        {
            List<NamePack> enabled = new List<NamePack>();
            bool basePackActive = false;

            foreach (NamePack pack in Packs)
            {
                if (!Settings.IsPackEnabled(pack.Id))
                {
                    continue;
                }

                enabled.Add(pack);

                // 生成器包与地名生成包都不算基础包：它们只产名字，不提供任何译名，
                // 没有它们照样能翻译；只有基础译名表才是"有东西可翻"的前提。
                if (pack.IsBuiltIn && pack.Kind == PackKind.Translator)
                {
                    basePackActive = true;
                }
            }

            Settings.basePackActive = basePackActive;

            Dictionary = NameTranslationDictionary.Build(enabled, Settings);
            NameTranslationApplier.Initialize(Settings, Dictionary);
            NameTranslationApplier.UpdateGenerator(enabled);
            NameTranslationApplier.UpdatePlaceGenerator(enabled);
        }

        public override string SettingsCategory()
        {
            return "QING_NameZH_SettingsCategory".Translate();
        }

        public override void DoSettingsWindowContents(UnityEngine.Rect inRect)
        {
            SettingsUI_Main.Draw(inRect);
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            RebuildDictionary();
            NameTranslationApplier.Reapply();
        }
    }
}
