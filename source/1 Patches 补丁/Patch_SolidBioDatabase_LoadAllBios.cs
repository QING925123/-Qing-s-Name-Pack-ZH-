using HarmonyLib;
using QingNameZH.Framework;
using RimWorld;

namespace QingNameZH.Patches
{
    /// <summary>
    /// 固定传记名（世界小人的姓名库）翻译。
    ///
    /// SolidBioDatabase.LoadAllBios 在原版里由 PlayDataLoader.DoPlayLoad 注册成
    /// LongEvent，执行时机早于 StaticConstructorOnStartupUtility.CallAll，
    /// 也早于 PawnNameDatabaseShuffled 的 cctor；它在加载完 CSV/XML 后会对
    /// allBios 与 solidNames 做填充。postfix 在这里把 NameTriple 整体替换成译文实例。
    ///
    /// 语言切换时 LanguageDatabase.SelectLanguage 会 ClearAllPlayData + LoadAllPlayData，
    /// LoadAllBios 会重新跑一遍，本 postfix 也随之重新应用，所以切语言后不会丢翻译。
    /// </summary>
    [HarmonyPatch(typeof(SolidBioDatabase), nameof(SolidBioDatabase.LoadAllBios))]
    internal static class Patch_SolidBioDatabase_LoadAllBios
    {
        /// <summary>诊断日志只打一次：切语言会重跑 LoadAllBios，不必重复刷屏。</summary>
        private static bool diagnosticsLogged;

        private static void Postfix()
        {
            NameTranslationApplier.ApplySolid();

            // 随机名池（NameBank）的初始化原来挂在 PawnNameDatabaseShuffled 的静态构造器上，
            // 但那依赖 Harmony 能给 .cctor 打补丁；实测在 1.7 + Harmony rc.7 下不可靠，
            // 这里改为主调 PawnNameDatabaseShuffled.BankOf —— 首次访问类型就会触发 cctor，
            // 拿到的一定是已经填满的 names 表。
            NameTranslationApplier.CaptureAndApplyNameBank();

            if (!diagnosticsLogged)
            {
                diagnosticsLogged = true;
                NameTranslationApplier.LogAllDiagnostics();
            }
        }
    }
}
