using HarmonyLib;
using QingNameZH.Framework;
using RimWorld;
using Verse;

namespace QingNameZH.Patches
{
    /// <summary>
    /// 名字生成阶段的收口处理：先试「生成包抽签」，未命中再做字典翻译。
    ///
    /// 为什么抽签点要从 GeneratePawnName_Shuffled 挪到 GeneratePawnName：
    /// 1.7 的 GenerateFullPawnName 会先看 creepjoiner / 异种 / PawnKind / 童年与成年经历 /
    /// 文化（Corunan、Sophian 等设了 pawnNameMaker 的文化）各自的 nameMaker，命中就直接
    /// 走 NameResolvedFrom（RulePack 取名），根本不进 _Shuffled。只在 _Shuffled 上挂补丁，
    /// 玩家把某个包拉到 100% 也换不全——那批角色仍然拿英文名。
    ///
    /// 这里的注入点是全路径收口：
    ///  - GeneratePawnName：随机小人、世界小人、GiveShuffledBioTo 最终都会经过它；
    ///  - GiveAppropriateBioAndNameTo：SolidBio（固定传记）小人自带名字、不走生成，
    ///    只在这里补一次字典翻译（固定传记角色的名字是预设的，不该被随机名顶掉）。
    /// 两处都幂等：已经是中文的名字会被原样放回。
    /// </summary>
    [HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.GeneratePawnName))]
    internal static class Patch_PawnBioAndNameGenerator_GeneratePawnName
    {
        private static void Postfix(ref Name __result, Pawn pawn, NameStyle style, string forcedLastName, bool forceNoNick)
        {
            if (__result == null)
            {
                return;
            }

            // 只有「完整姓名」才参与生成包抽签；Numeric（数字名）原样保留
            if (style == NameStyle.Full && NameTranslationApplier.TryGenerateChineseName(ref __result, pawn, forcedLastName, forceNoNick))
            {
                return;
            }

            NameTranslationApplier.TranslateGeneratedName(ref __result, pawn);
        }
    }

    /// <summary>SolidBio 小人自带名字，只做字典翻译，不参与生成包抽签。</summary>
    [HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.GiveAppropriateBioAndNameTo))]
    internal static class Patch_PawnBioAndNameGenerator_GiveBio
    {
        private static void Postfix(Pawn pawn)
        {
            if (pawn == null)
            {
                return;
            }

            Name name = pawn.Name;
            NameTranslationApplier.TranslateGeneratedName(ref name, pawn);

            if (!ReferenceEquals(name, pawn.Name))
            {
                pawn.Name = name;
            }
        }
    }
}
