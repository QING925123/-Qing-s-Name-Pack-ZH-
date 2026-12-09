using System.Collections.Generic;
using HarmonyLib;
using QingNameZH.Framework;
using RimWorld;

namespace QingNameZH.Patches
{
    /// <summary>
    /// 后续追加名字的即时翻译。
    ///
    /// NameBank.AddNames 是名字进入随机名池的唯一入口（1.7 全程序集只有
    /// AddNamesFromFile 调用它）。启动之后的追加（其他 mod 动态加名、运行时补名）
    /// 会走到这里，在入池前把原文映射成译文。
    ///
    /// 注意：cctor 阶段本补丁也会被调用，但那时快照还没捕获，
    /// NameTranslationApplier.TranslateAddedNames 会主动跳过，避免快照被译文污染；
    /// 那一批名字由 Patch_SolidBioDatabase_LoadAllBios 的 Postfix 统一处理
    /// （它主动触发 BankOf 让 cctor 跑完，再整体翻译，不依赖给 .cctor 打补丁）。
    /// </summary>
    [HarmonyPatch(typeof(NameBank), nameof(NameBank.AddNames))]
    internal static class Patch_NameBank_AddNames
    {
        private static void Prefix(ref IEnumerable<string> namesToAdd)
        {
            NameTranslationApplier.TranslateAddedNames(ref namesToAdd);
        }
    }
}
