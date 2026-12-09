using System;
using System.Collections.Generic;

namespace QingNameZH.Framework
{
    /// <summary>名称包的三种形态。</summary>
    internal enum PackKind
    {
        /// <summary>翻译包：CSV 里是「英文原文,中文译文」，把游戏已有的英文名映射成中文。</summary>
        Translator,

        /// <summary>生成器包：TXT 里是一批中文名字，生成角色时直接随机取用，不做映射。</summary>
        Generator,

        /// <summary>
        /// 地名生成器包：TXT 里是几组词根，生成派系名、定居点名、地标名、商船名时拼成中文。
        /// 与角色生成器包的关系：同一个思路，一个管人，一个管地方。
        /// </summary>
        PlaceGenerator
    }

    /// <summary>
    /// 一个已发现的名称包。
    /// 约定：任何 mod 的 <c>NamePacks/&lt;包文件夹&gt;/</c> 下放 pack.xml + *.csv 即构成一个名称包，
    /// 因此第三方 mod 也能投放名称包，不需要改本 mod 的代码。
    /// </summary>
    internal sealed class NamePack
    {
        /// <summary>全局唯一 id，格式 <c>&lt;packageId&gt;/&lt;文件夹名&gt;</c>。</summary>
        public string Id = string.Empty;

        /// <summary>显示名（pack.xml 的 displayName，缺省用文件夹名）。</summary>
        public string DisplayName = string.Empty;

        /// <summary>包作者，可为空。</summary>
        public string Author = string.Empty;

        /// <summary>包说明，可为空。</summary>
        public string Description = string.Empty;

        /// <summary>提供者 mod 的显示名，用于 UI 标注来源。</summary>
        public string SourceModName = string.Empty;

        /// <summary>提供者 mod 的 packageId。</summary>
        public string SourcePackageId = string.Empty;

        /// <summary>包目录的绝对路径。</summary>
        public string RootPath = string.Empty;

        /// <summary>包内所有 CSV 文件（绝对路径）。生成器包不用这个字段。</summary>
        public List<string> CsvFiles = new List<string>();

        /// <summary>包类型。翻译包读 CSV 做映射，生成器包读 TXT 做随机取名。</summary>
        public PackKind Kind = PackKind.Translator;

        /// <summary>设置界面归属页（<c>names</c> / <c>places</c>）。</summary>
        public string Category = "names";

        /// <summary>生成器包：男名 / 女名 / 姓氏 / 绰号词表。翻译包为 null。</summary>
        public List<string> MaleNames;
        public List<string> FemaleNames;
        public List<string> LastNames;
        public List<string> NickNames;

        /// <summary>
        /// 地名生成器包：四组「核心词 + 组合词」。
        /// 派系名用「核心 + 政体」（霓虹 + 财团 = 霓虹财团），
        /// 定居点 / 地标用「核心 + 后缀」（霓虹 + 港 = 霓虹港），商船直接用整名。
        /// 其他类型的包为 null。
        /// </summary>
        public List<string> PlaceSettlementCore;
        public List<string> PlaceSettlementSuffix;
        public List<string> PlaceFactionCore;
        public List<string> PlaceFactionForm;
        public List<string> PlaceLandmarkCore;
        public List<string> PlaceLandmarkSuffix;
        public List<string> PlaceShipNames;

        /// <summary>有效词条数（解析成功、去重前计数）。</summary>
        public int EntryCount;

        /// <summary>地名生成器包的词条总数（四组词表相加），其他包为 0。</summary>
        public int PlaceWordCount;

        /// <summary>格式/编码错行数，用于 UI 提示作者修包。</summary>
        public int InvalidLineCount;

        /// <summary>是否来自本 mod 自带的 NamePacks 目录。</summary>
        public bool IsBuiltIn;

        /// <summary>
        /// 是否属于「内置基础包」：本 Mod 自带、且是翻译包。
        /// 基础包是译名本体，永远兜底；生成器包与地名生成器包一律算「补充包」，
        /// 默认关闭，由玩家按需勾选。
        /// </summary>
        public bool IsBasePack
        {
            get { return IsBuiltIn && Kind == PackKind.Translator; }
        }

        /// <summary>来源标签（本地化 key）。</summary>
        public string SourceLabelKey
        {
            get
            {
                if (IsBuiltIn)
                {
                    return "QING_NameZH_SourceBuiltIn";
                }
                return string.IsNullOrEmpty(SourceModName) ? "QING_NameZH_SourceExternal" : "QING_NameZH_SourceMod";
            }
        }
    }
}
