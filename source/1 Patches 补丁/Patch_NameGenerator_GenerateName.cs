using System;
using System.Collections.Generic;
using HarmonyLib;
using QingNameZH.Framework;
using RimWorld;
using Verse;

namespace QingNameZH.Patches
{
    /// <summary>
    /// 地名与组织名的中文生成。
    ///
    /// 1.7 里派系、定居点、地标、地图点、商船的命名最终都走
    /// <c>NameGenerator.GenerateName(RulePackDef, IEnumerable&lt;string&gt;, bool, string)</c>
    /// 这个重载（带 extantNames 的重载），所以只 patch 它一处就能覆盖全部地名入口，
    /// 又不会碰到任务名、存档名这些同样调用 GenerateName 但走别的重载的场合。
    ///
    /// 生成器内部按 rootPack.defName 白名单分类（NamerSettlement / NamerFaction /
    /// NamerTrader / NamerLandmark / Namer_Map），其余一律不动。
    /// 未启用任何地名生成包时没有任何副作用。
    /// </summary>
    // 完全限定 RimWorld.NameGenerator：本 Mod 自己也有一个同名的 NameGenerator（角色名生成器）
    [HarmonyPatch(typeof(RimWorld.NameGenerator), nameof(RimWorld.NameGenerator.GenerateName), new Type[]
    {
        typeof(RulePackDef),
        typeof(IEnumerable<string>),
        typeof(bool),
        typeof(string)
    })]
    internal static class Patch_NameGenerator_GenerateName
    {
        private static void Postfix(RulePackDef rootPack, IEnumerable<string> extantNames, ref string __result)
        {
            NameTranslationApplier.TryReplacePlaceName(rootPack, extantNames, ref __result);
        }
    }
}
