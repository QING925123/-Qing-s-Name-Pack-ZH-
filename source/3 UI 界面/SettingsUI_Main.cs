using System;
using System.Collections.Generic;
using System.Text;
using QingNameZH.Bootstrap;
using QingNameZH.Framework;
using RimWorld;
using UnityEngine;
using Verse;

namespace QingNameZH.UI
{
    /// <summary>
    /// 设置页主绘制入口（由 QingNameZH_Mod.DoSettingsWindowContents 调用）。
    ///
    /// 信息架构（三页签）：
    ///   0 全局配置     —— 翻译开关、应用与还原、诊断。与具体包无关的都在这里。
    ///   1 姓名包       —— 内置基础包 → 分界 → 补充包（含生成器「东方风格：华夏」）。
    ///   2 地名与组织名包 —— 同上结构，只是数据源换成 category=places 的包。
    ///
    /// 布局方法论：两遍布局。
    ///   第 1 遍 draw=false：只累加高度，算出身内容总高；
    ///   第 2 遍 draw=true ：用同一份代码绘制。
    /// 这样滚动条高度永远和内容一致，不会出现"滚到底还有空白 / 内容被裁掉"。
    ///
    /// 为什么包列表不再套内层滚动视图：
    ///   外层已经是 QingNameScroll，内层再套一个 Widgets.BeginScrollView 时，
    ///   QingNameScroll 会先把滚轮事件 Use() 掉，内层永远收不到 —— 表现为"列表滚不动"。
    ///   现在改成整页单滚动条、列表全部展开，包再多也只是页面变长，行为可预期。
    ///
    /// 性能纪律：本文件每帧都在跑，禁止 new List / LINQ / 每帧字符串拼接。
    /// 需要格式化的文字用脏标记 + key 比较缓存，数据或切页变化时才重建。
    /// </summary>
    internal static class SettingsUI_Main
    {
        // ========== 页签 ==========

        private const int PageGlobal = 0;
        private const int PageNames = 1;
        private const int PagePlaces = 2;
        private const int TabCount = 3;

        // ========== 尺寸 ==========

        private const float SectionTitleH = QingNameTheme.TitleH;
        private const float HeaderH = 40f;
        private const float TabsH = 30f;

        /// <summary>普通包行高。</summary>
        private const float PackRowH = 38f;

        /// <summary>生成器包在启用时多出来的高度，用来放行内概率滑块。</summary>
        private const float GeneratorExtraH = 30f;

        /// <summary>补充包分组合计行的高度（不显示时为 0，卡片不留空）。</summary>
        private const float ShareRowH = 18f;

        private const float ButtonH = 30f;
        private const float HeaderRowH = 22f;

        /// <summary>行尾徽章宽度（内置 / 补充包）。</summary>
        private const float BadgeW = 62f;

        /// <summary>行尾条目数区域宽度。</summary>
        private const float CountW = 78f;

        /// <summary>生成器行内滑块左侧的「生成概率」标签宽度。</summary>
        private const float ChanceLabelW = 66f;

        /// <summary>概率百分比数值宽度。</summary>
        private const float ChanceValueW = 46f;

        /// <summary>全局「昵称出现率」标签宽度（比包行内的长，中文四个字起步）。</summary>
        private const float NickLabelW = 120f;

        // ========== 动画 / 滚动 id 段 ==========
        // 2100 段：设置页滑块；5001：设置页滚动区；9000 段：包行脉冲

        private const int ScrollIdBody = 5001;
        private const int DragIdChance = 2101;

        /// <summary>全局昵称出现率滑块。刻意避开包行滑块的 2101 + 包 id 哈希段。</summary>
        private const int DragIdNickChance = 4001;
        private const int PulseIdList = 9001;

        /// <summary>垂直滚动条宽度，滚动区内容宽度要扣掉它，否则最右侧会被滚动条盖住。</summary>
        private const float ScrollbarWidth = 18f;

        // ========== 状态 ==========

        private static Vector2 scrollPosition;
        private static int currentPage;
        private static bool labelsDirty = true;

        /// <summary>1.7 里语言元数据是 LoadedLanguage（1.6 的 LanguageDef 已被取代）。</summary>
        private static LoadedLanguage cachedLanguage;

        /// <summary>页面顶部「发现 N 个包，已启用 M 个」的缓存键，用于判断是否需要重拼。</summary>
        private static int headerCachePage = -1;
        private static int headerCacheTotal = -1;
        private static int headerCacheEnabled = -1;

        private static string labelTabGlobal;
        private static string labelTabNames;
        private static string labelTabPlaces;
        private static string labelSectionScope;
        private static string labelSectionGenerate;
        private static string labelSectionAdvanced;
        private static string labelGroupBuiltIn;
        private static string labelGroupSupplement;
        private static string labelMarkBuiltIn;
        private static string labelMarkSupplement;
        private static string labelGenShare;
        private static string labelStyleChance;
        private static string labelPlaceChance;

        /// <summary>合计行用；每帧复用同一个实例，避免 OnGUI 重绘时反复分配。</summary>
        private static readonly StringBuilder shareSb = new StringBuilder(96);
        private static string labelNickChance;
        private static string labelEnable;
        private static string labelScopeShuffled;
        private static string labelScopeSolid;
        private static string labelOnlyChinese;
        private static string labelLogMissing;
        private static string labelSelectAll;
        private static string labelSelectNone;
        private static string labelNoPacks;
        private static string labelRescan;
        private static string labelRestartHint;
        private static string labelExportLog;

        private static string textPacksHeader;

        // ========== 对外入口 ==========

        /// <summary>数据层发生变化时调用：让顶部计数与包行脉冲刷新一次。</summary>
        public static void InvalidateStats()
        {
            headerCachePage = -1;
            headerCacheTotal = -1;
            headerCacheEnabled = -1;
            QingNameAnim.MarkPulse(PulseIdList);
        }

        public static void Draw(Rect inRect)
        {
            NameTranslationSettings s = QingNameZH_Mod.Settings;
            if (s == null || inRect.width < 200f || inRect.height < 150f)
            {
                return;
            }

            if (labelsDirty || cachedLanguage != LanguageDatabase.activeLanguage)
            {
                RefreshLabels();
            }

            Rect content = inRect.ContractedBy(QingNameTheme.GapM, QingNameTheme.GapM);
            float width = content.width;

            // ---- 顶部说明行 ----
            // Dialog_ModSettings 已经在窗口顶部画了 Mod 名（SettingsCategory），
            // 这里再画一次就是双标题，所以这一行只放说明文字。
            QingNameUI.Note(
                new Rect(content.x, content.y, width, 34f),
                "QING_NameZH_Intro".Translate().ToString());

            // ---- 标签栏 ----
            Rect tabsRect = new Rect(content.x, content.y + HeaderH, width, TabsH);
            int clicked = DrawTabs(tabsRect, currentPage);
            if (clicked != currentPage)
            {
                currentPage = clicked;
                InvalidateStats();
                scrollPosition = Vector2.zero;
                QingNameScroll.Reset(ScrollIdBody);
                QingNameAnim.ResetAll();
                QingNameControls.ResetDrag();
            }

            // ---- 底部固定提示 + 滚动区 ----
            string restartHint = labelRestartHint;
            float hintH = QingNameUI.NoteHeight(restartHint, width);
            float bodyTop = tabsRect.yMax + QingNameTheme.GapM;
            float bodyH = content.yMax - bodyTop - hintH - QingNameTheme.GapS;

            if (bodyH < 80f)
            {
                return;
            }

            Rect bodyOuter = new Rect(content.x, bodyTop, width, bodyH);
            Rect measureArea = new Rect(0f, 0f, width - ScrollbarWidth, 0f);
            float contentHeight = Body(measureArea, false);

            Rect viewRect = new Rect(0f, 0f, width - ScrollbarWidth, Mathf.Max(contentHeight, bodyH));
            QingNameScroll.Begin(bodyOuter, ref scrollPosition, viewRect, ScrollIdBody);
            Body(new Rect(0f, 0f, width - ScrollbarWidth, contentHeight), true);
            QingNameScroll.End();

            // 底部提示
            QingNameUI.Note(new Rect(content.x, content.yMax - hintH, width, hintH), restartHint);

            // 扫描线：只在面板内部上方划过，不影响文字可读性
            QingNameAnim.ScanLine(new Rect(content.x, bodyTop, width, bodyH), QingNameTheme.AccentCyan, 6f, 2f, 0.07f);
        }

        // ========== 主体分派（两遍布局的核心） ==========

        /// <summary>
        /// 绘制 / 测量页面主体。draw=false 时只返回高度，绝不产生任何绘制与交互。
        /// 返回值是内容总高（相对 area 顶部）。
        /// </summary>
        private static float Body(Rect area, bool draw)
        {
            if (currentPage == PageGlobal)
            {
                return GlobalBody(area, draw);
            }

            return PacksBody(area, draw, currentPage == PagePlaces);
        }

        // ========== 页面一：全局配置 ==========

        private static float GlobalBody(Rect area, bool draw)
        {
            NameTranslationSettings s = QingNameZH_Mod.Settings;
            float width = area.width;
            float y = 0f;

            // ---------------- 1. 翻译 ----------------
            // 一张卡装四行：第一行是总闸，之后三行是细分。
            // 合成一张卡是有意的：它们属于同一个概念（翻不翻、翻哪些），
            // 分成两张卡会让人以为"总闸只管第一张卡"。
            if (draw)
            {
                QingNameUI.SectionHeader(new Rect(area.x, area.y + y, width, SectionTitleH), labelSectionScope);
            }

            y += SectionTitleH + QingNameTheme.GapS;

            float mainCardH = QingNameUI.CardHeight(4, QingNameTheme.RowH, QingNameTheme.GapS);
            Rect mainCard = new Rect(area.x, area.y + y, width, mainCardH);

            if (draw)
            {
                QingNameUI.Card(mainCard, out Rect inner);

                float rowH = QingNameTheme.RowH;
                float step = rowH + QingNameTheme.GapS;

                QingNameControls.Toggle(
                    new Rect(inner.x, inner.y, inner.width, rowH),
                    labelEnable,
                    ref s.enableTranslation,
                    "QING_NameZH_UI_EnableAllTip");

                // 总闸与细分之间画一条淡线：上半是"要不要翻"，下半是"翻哪些"
                QingNameUI.Divider(inner.x, inner.y + rowH + QingNameTheme.GapS * 0.5f, inner.width);

                QingNameControls.Toggle(
                    new Rect(inner.x, inner.y + step, inner.width, rowH),
                    labelScopeShuffled,
                    ref s.translateShuffledNames,
                    "QING_NameZH_ScopeShuffledTip");

                QingNameControls.Toggle(
                    new Rect(inner.x, inner.y + step * 2f, inner.width, rowH),
                    labelScopeSolid,
                    ref s.translateSolidBios,
                    "QING_NameZH_ScopeSolidTip");

                QingNameControls.Toggle(
                    new Rect(inner.x, inner.y + step * 3f, inner.width, rowH),
                    labelOnlyChinese,
                    ref s.onlyInChinese,
                    "QING_NameZH_OnlyChineseTip");
            }

            y += mainCardH + QingNameTheme.SectionGap;

            // ---------------- 2. 中文名生成 ----------------
            // 生成器自己的开关留在包列表里（每个包一行），这里只放「生成的形态」这种全局参数：
            // 昵称出现率。原版大多数小人只有名和姓，所以默认 10%，不是人人带绰号。
            if (draw)
            {
                QingNameUI.SectionHeader(new Rect(area.x, area.y + y, width, SectionTitleH), labelSectionGenerate);
            }

            y += SectionTitleH + QingNameTheme.GapS;

            float nickCardH = QingNameUI.CardHeight(1, QingNameTheme.RowH, QingNameTheme.GapS);
            Rect nickCard = new Rect(area.x, area.y + y, width, nickCardH);

            if (draw)
            {
                QingNameUI.Card(nickCard, out Rect inner);
                DrawNickChance(new Rect(inner.x, inner.y, inner.width, QingNameTheme.RowH), s);
            }

            y += nickCardH + QingNameTheme.SectionGap;

            // ---------------- 3. 诊断 ----------------
            if (draw)
            {
                QingNameUI.SectionHeader(new Rect(area.x, area.y + y, width, SectionTitleH), labelSectionAdvanced);
            }

            y += SectionTitleH + QingNameTheme.GapS;

            float diagCardH = QingNameTheme.PanelPadY * 2f + QingNameTheme.RowH + QingNameTheme.GapS + 26f;
            Rect diagCard = new Rect(area.x, area.y + y, width, diagCardH);

            if (draw)
            {
                QingNameUI.Card(diagCard, out Rect inner);

                // 记录缺失名是排障开关，不是翻译行为，所以留在诊断区而不是细分区
                QingNameControls.Toggle(
                    new Rect(inner.x, inner.y, inner.width, QingNameTheme.RowH),
                    labelLogMissing,
                    ref s.logMissingNames,
                    "QING_NameZH_LogMissingTip");

                // 重扫还留着：勾包本身就即时生效，但玩家在游戏运行中往 NamePacks 里塞新包时，
                // 只有重扫能发现它（否则得重启游戏）。它属于运维动作，所以放诊断区、不做主按钮。
                Rect rescanRect = new Rect(
                    inner.x,
                    inner.y + QingNameTheme.RowH + QingNameTheme.GapS,
                    110f,
                    26f);
                if (QingNameControls.Button(rescanRect, labelRescan, false, false, "QING_NameZH_RescanTip"))
                {
                    QingNameZH_Mod.RescanPacks();
                    NameTranslationApplier.Reapply();
                    scrollPosition = Vector2.zero;
                    InvalidateStats();
                }

                Rect exportRect = new Rect(
                    rescanRect.xMax + QingNameTheme.GapM,
                    rescanRect.y,
                    140f,
                    26f);
                if (QingNameControls.Button(exportRect, labelExportLog, false, false, "QING_NameZH_ExportLogTip"))
                {
                    NameTranslationApplier.LogAllDiagnostics();
                }

                Rect noteRect = new Rect(
                    exportRect.xMax + QingNameTheme.GapM,
                    rescanRect.y,
                    inner.xMax - exportRect.xMax - QingNameTheme.GapM,
                    26f);
                QingNameUI.Label(noteRect, "QING_NameZH_UI_ExportLogHint".Translate().ToString(), QingNameTheme.TextMuted, GameFont.Tiny);
            }

            y += diagCardH;

            return y;
        }

        // ========== 页面二 / 三：包列表 ==========

        /// <summary>
        /// 包页结构：顶部计数行 → 内置基础包 →（分界）→ 补充包。
        /// onlyBuiltIn 两个分组用同一套绘制代码，只是数据源筛选与主色不同。
        /// </summary>
        private static float PacksBody(Rect area, bool draw, bool places)
        {
            NameTranslationSettings s = QingNameZH_Mod.Settings;
            float width = area.width;
            float y = 0f;

            // 细分开关不在这里 —— 它们已上移到全局配置页，和「启用所有名称翻译」同一张卡。
            // 包页只负责"哪些包参与"，不负责"翻译哪些名字"。
            // （基础包若将来有自己的专属细分，才以子开关形式挂在「内置基础包」小标题下。）

            RefreshPacksHeader(places);

            int total = CountPacks(places, false) + CountPacks(places, true);

            // ---------------- 顶部计数行 + 全选 / 全不选 ----------------
            if (draw)
            {
                QingNameUI.Label(
                    new Rect(area.x, area.y + y, width - 140f, HeaderRowH),
                    textPacksHeader,
                    QingNameTheme.TextDim,
                    GameFont.Small,
                    TextAnchor.MiddleLeft);

                if (total > 0)
                {
                    Rect allRect = new Rect(area.xMax - 136f, area.y + y, 64f, HeaderRowH);
                    Rect noneRect = new Rect(area.xMax - 66f, area.y + y, 66f, HeaderRowH);

                    if (QingNameControls.Button(allRect, labelSelectAll))
                    {
                        SetAllPacks(places, true);
                    }

                    if (QingNameControls.Button(noneRect, labelSelectNone))
                    {
                        SetAllPacks(places, false);
                    }
                }
            }

            y += HeaderRowH + QingNameTheme.GapM;

            // 一个包都没有：两组都空时只提示一次。
            // 否则会出现「内置区没有名称包」+「补充区没有名称包」连着刷两遍的蠢画面。
            if (total == 0)
            {
                float emptyH = QingNameTheme.PanelPadY * 2f + 24f;
                if (draw)
                {
                    QingNameUI.Card(new Rect(area.x, area.y + y, width, emptyH), out Rect inner);
                    QingNameUI.Label(
                        new Rect(inner.x, inner.y, inner.width, 24f),
                        labelNoPacks,
                        QingNameTheme.TextMuted,
                        GameFont.Tiny);
                }

                return y + emptyH;
            }

            // ---------------- 内置基础包 ----------------
            y += DrawPackGroup(area, y, width, draw, s, places, true);

            // ---------------- 分界线 ----------------
            // 两段之间的强调：留白 + 一条中性渐隐线。
            // 内置段用琥珀、补充段用青色，颜色本身已经把两段分开，
            // 这里再用中性色描一道，避免"青接青、琥珀接琥珀"的视觉疲劳。
            y += QingNameTheme.GapL;
            if (draw)
            {
                QingNameUI.FadeLine(area.x, area.y + y, width, QingNameUI.Alpha(QingNameTheme.TextMuted, 0.45f));
            }

            y += 1f + QingNameTheme.GapL;

            // ---------------- 补充包 ----------------
            y += DrawPackGroup(area, y, width, draw, s, places, false);

            return y;
        }

        /// <summary>
        /// 绘制一个包分组（内置 / 补充），返回它从传入 y 起消耗的总高度。
        /// draw=false 时只累加高度。
        /// </summary>
        private static float DrawPackGroup(
            Rect area,
            float yTop,
            float width,
            bool draw,
            NameTranslationSettings s,
            bool places,
            bool builtIn)
        {
            Color accent = builtIn ? QingNameTheme.AccentAmber : QingNameTheme.AccentCyan;
            string title = builtIn ? labelGroupBuiltIn : labelGroupSupplement;
            float y = 0f;

            if (draw)
            {
                QingNameUI.SectionHeader(new Rect(area.x, area.y + yTop, width, SectionTitleH), title, accent);
            }

            y += SectionTitleH + QingNameTheme.GapS;

            int count = CountPacks(places, builtIn);
            // 合计行只对「同一个抽签池」有意义：角色名页看生成器包，地名页看地名生成包；
            // 翻译风格包是逐词查表、不进抽签池，所以不参与合计。
            bool share = HasShareRow(s, places, builtIn);
            float shareH = share ? ShareRowH : 0f;
            float contentH = ListContentHeight(s, places, builtIn);
            float listH = count == 0 ? 24f : contentH;
            float cardH = QingNameTheme.PanelPadY * 2f + shareH + listH;
            Rect card = new Rect(area.x, area.y + yTop + y, width, cardH);

            if (draw)
            {
                // 内置段在卡片外侧加一圈极淡的琥珀光，扫视时先看到"这一段是官方基线"
                if (builtIn)
                {
                    Widgets.DrawBoxSolid(card.ExpandedBy(2f), QingNameUI.Alpha(QingNameTheme.AccentAmber, 0.05f));
                }

                QingNameUI.Card(card, out Rect inner);

                if (count == 0)
                {
                    QingNameUI.Label(
                        new Rect(inner.x, inner.y, inner.width, 24f),
                        labelNoPacks,
                        QingNameTheme.TextMuted,
                        GameFont.Tiny);
                }
                else
                {
                    float rowY = 0f;
                    // 合计行压在列表上方：先让玩家看到「这组一共多少」，
                    // 再往下逐包调整，超过 100 时这里会写明「必定命中 + 实际分配」。
                    if (share)
                    {
                        DrawShareRow(new Rect(inner.x, inner.y, inner.width, ShareRowH), s, places);
                        rowY += ShareRowH;
                    }

                    List<NamePack> all = QingNameZH_Mod.Packs;
                    for (int i = 0; i < all.Count; i++)
                    {
                        NamePack pack = all[i];
                        if (IsPlacesPack(pack) != places || IsBasePack(pack) != builtIn)
                        {
                            continue;
                        }

                        float rowH = PackRowHeight(s, pack);
                        Rect row = new Rect(inner.x, inner.y + rowY, inner.width, rowH - 2f);
                        DrawPackRow(row, s, pack);
                        rowY += rowH;
                    }
                }
            }

            y += cardH;
            return y;
        }

        // ========== 包行 ==========

        /// <summary>
        /// 补充包启用时多占一倍高度用于行内滑块。
        /// 两类补充包都有滑块，但含义不同：
        ///   生成器包 / 地名生成包 → 「生成占比」，各包比例之和就是总命中率，命中后按比例选包；
        ///   翻译风格包 → 「风格占比」，查表时逐词使用。
        /// 内置基础包没有滑块——它本身就是兜底，不存在"占比"这回事。
        /// </summary>
        private static float PackRowHeight(NameTranslationSettings s, NamePack pack)
        {
            if (!s.IsPackEnabled(pack.Id) || IsBasePack(pack))
            {
                return PackRowH;
            }

            return PackRowH + GeneratorExtraH;
        }

        private static float ListContentHeight(NameTranslationSettings s, bool places, bool builtIn)
        {
            List<NamePack> all = QingNameZH_Mod.Packs;
            float h = 0f;

            for (int i = 0; i < all.Count; i++)
            {
                NamePack pack = all[i];
                if (IsPlacesPack(pack) != places || IsBasePack(pack) != builtIn)
                {
                    continue;
                }

                h += PackRowHeight(s, pack);
            }

            return h;
        }

        private static void DrawPackRow(Rect row, NameTranslationSettings s, NamePack pack)
        {
            bool enabled = s.IsPackEnabled(pack.Id);
            bool basePack = IsBasePack(pack);
            bool generator = pack.Kind == PackKind.Generator;

            // 只有上半行（名称区）响应悬停与点击；下半行留给滑块，
            // 否则 ButtonInvisible 会把滑块的 MouseDown 一起吃掉，导致拖不动。
            Rect topRow = new Rect(row.x, row.y, row.width, PackRowH);
            bool over = QingNameUI.RowHover(topRow, false);

            // 左侧状态竖条：贯穿整行，让"这一整块都属于同一个包"一眼可见
            Widgets.DrawBoxSolid(
                new Rect(row.x, row.y + 6f, 2f, row.height - 12f),
                enabled ? QingNameTheme.AccentCyanDim : QingNameUI.Alpha(QingNameTheme.TextMuted, 0.2f));

            // 自绘复选框：16×16 描边方框 + 选中时内嵌实心块
            Rect checkRect = new Rect(
                row.x + QingNameTheme.GapM,
                row.y + (PackRowH - 16f) * 0.5f,
                16f,
                16f);

            using (QingNameUI.WithColor(enabled ? QingNameTheme.BorderActive : QingNameTheme.BorderDim))
            {
                Widgets.DrawBox(checkRect, 1);
            }

            if (enabled)
            {
                Widgets.DrawBoxSolid(checkRect.ContractedBy(4f), QingNameTheme.AccentCyan);
            }

            // 右侧两块固定宽度：徽章 + 条目数；名称吃剩余空间
            Rect badgeRect = new Rect(row.xMax - BadgeW - CountW - QingNameTheme.GapM, row.y + (PackRowH - 16f) * 0.5f, BadgeW, 16f);
            Rect countRect = new Rect(row.xMax - CountW, row.y, CountW, PackRowH);
            Rect nameRect = new Rect(
                checkRect.xMax + QingNameTheme.GapM,
                row.y,
                badgeRect.x - checkRect.xMax - QingNameTheme.GapM * 2f,
                PackRowH);

            QingNameUI.Label(
                nameRect,
                pack.DisplayName,
                enabled ? QingNameTheme.TextMain : QingNameTheme.TextMuted);

            // 徽章按"分区"着色：内置段琥珀、补充段青色，与分组标题同源。
            // 具体来源（内置 / 第三方 Mod / 外部文件夹）放到 tooltip 里，行内不堆字。
            QingNameUI.Badge(
                badgeRect,
                (basePack ? labelMarkBuiltIn : labelMarkSupplement),
                basePack ? QingNameTheme.AccentAmber : QingNameTheme.AccentCyan);

            QingNameUI.Label(
                countRect,
                "QING_NameZH_EntryCount".Translate(pack.EntryCount).ToString(),
                enabled ? QingNameTheme.TextDim : QingNameTheme.TextMuted,
                GameFont.Tiny,
                TextAnchor.MiddleRight);

            // 异常行：用状态点提示，明细进 tooltip，避免行内塞满文字
            if (pack.InvalidLineCount > 0)
            {
                Widgets.DrawBoxSolid(new Rect(row.xMax - 6f, topRow.center.y - 2f, 4f, 4f), QingNameTheme.Warning);
            }

            if (Widgets.ButtonInvisible(topRow, false))
            {
                TogglePackWithGuard(s, pack);
            }

            // 补充包启用后，在包名下方展开滑块 ——
            // 占比是"这个包"的属性，放在它自己的行里，玩家不用去别处找。
            if (enabled && !basePack)
            {
                Rect chanceRect = new Rect(
                    nameRect.x,
                    row.y + PackRowH - 4f,
                    row.xMax - nameRect.x,
                    GeneratorExtraH - 6f);
                DrawInlineChance(chanceRect, s, pack, generator);
            }

            // tooltip 只在悬停时构建，避免每帧为所有行拼字符串
            if (over)
            {
                TooltipHandler.TipRegion(topRow, BuildPackTooltip(pack));
            }
        }

        /// <summary>
        /// 全局配置页的「昵称出现率」滑块（settings.nickChance，0–100，默认 10）。
        /// 它只决定生成中文名时要不要再配昵称：0 = 只有名和姓（最接近原版），
        /// 100 = 每个中文名都带绰号。命中后由 NameGenerator 再决定用绰号池还是从名字派生。
        /// 值在生成时实时读取，拖完立刻对之后新生成的小人生效。
        /// </summary>
        private static void DrawNickChance(Rect row, NameTranslationSettings s)
        {
            Color accent = QingNameTheme.AccentAmber;

            Rect labelRect = new Rect(row.x, row.y, NickLabelW, row.height);
            QingNameUI.Label(labelRect, labelNickChance, QingNameTheme.TextMain, GameFont.Small, TextAnchor.MiddleLeft);

            Rect valueRect = new Rect(row.xMax - ChanceValueW, row.y, ChanceValueW, row.height);
            Rect sliderRect = new Rect(
                labelRect.xMax + QingNameTheme.GapM,
                row.y,
                valueRect.x - labelRect.xMax - QingNameTheme.GapM * 2f,
                row.height);

            int current = s.nickChance;
            float value = QingNameControls.Slider(
                sliderRect,
                current,
                0f,
                100f,
                DragIdNickChance,
                accent,
                "QING_NameZH_UI_NickChanceTip");

            int rounded = Mathf.Clamp(Mathf.RoundToInt(value), 0, 100);
            if (rounded != current)
            {
                s.nickChance = rounded;
            }

            QingNameUI.Label(
                valueRect,
                "QING_NameZH_ChanceValue".Translate(rounded).ToString(),
                accent,
                GameFont.Tiny,
                TextAnchor.MiddleRight);
        }

        /// <summary>
        /// 这组补充包要不要显示「合计」行：只在同一抽签池里有启用且占比 &gt; 0 的包时显示。
        /// 角色名页看生成器包，地名页看地名生成包；翻译风格包逐词查表，不进池、不计入。
        /// </summary>
        private static bool HasShareRow(NameTranslationSettings s, bool places, bool builtIn)
        {
            if (builtIn)
            {
                return false;
            }

            List<NamePack> all = QingNameZH_Mod.Packs;
            for (int i = 0; i < all.Count; i++)
            {
                NamePack pack = all[i];
                if (IsPlacesPack(pack) != places || IsBasePack(pack) || !s.IsPackEnabled(pack.Id))
                {
                    continue;
                }

                if (pack.Kind == (places ? PackKind.PlaceGenerator : PackKind.Generator) &&
                    s.GetPackChance(pack.Id) > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 画合计行。占比是原始权重，不是概率：
        ///   • 之和 &lt;= 100 → 「合计 15%」，这就是总命中率；
        ///   • 之和 &gt; 100  → 「合计 110% → 必定命中，按占比分配：华夏 91% · 扶桑 9%」。
        /// 百分比按真实总和归一（与 NameGenerator 的摇签公式完全一致），玩家看到的就是实际结果。
        /// </summary>
        private static void DrawShareRow(Rect rect, NameTranslationSettings s, bool places)
        {
            List<NamePack> all = QingNameZH_Mod.Packs;
            int total = 0;
            for (int i = 0; i < all.Count; i++)
            {
                NamePack pack = all[i];
                if (IsPlacesPack(pack) != places || IsBasePack(pack) || !s.IsPackEnabled(pack.Id))
                {
                    continue;
                }

                if (pack.Kind == (places ? PackKind.PlaceGenerator : PackKind.Generator))
                {
                    total += Mathf.Max(0, s.GetPackChance(pack.Id));
                }
            }

            if (total <= 0)
            {
                return;
            }

            string text;
            if (total >= 100)
            {
                // 必定命中：把真实分配写出来，免得「110%」看起来像概率溢出
                shareSb.Clear();
                bool first = true;
                for (int i = 0; i < all.Count; i++)
                {
                    NamePack pack = all[i];
                    if (IsPlacesPack(pack) != places || IsBasePack(pack) || !s.IsPackEnabled(pack.Id))
                    {
                        continue;
                    }

                    int chance = Mathf.Max(0, s.GetPackChance(pack.Id));
                    if (chance <= 0 || pack.Kind != (places ? PackKind.PlaceGenerator : PackKind.Generator))
                    {
                        continue;
                    }

                    if (!first)
                    {
                        shareSb.Append(" · ");
                    }

                    first = false;
                    shareSb.Append(pack.DisplayName);
                    shareSb.Append(' ');
                    shareSb.Append(Mathf.RoundToInt(chance * 100f / total));
                    shareSb.Append('%');
                }

                text = "QING_NameZH_UI_ShareCapped".Translate(total, shareSb.ToString()).ToString();
            }
            else
            {
                text = "QING_NameZH_UI_ShareTotal".Translate(total).ToString();
            }

            QingNameUI.Label(rect, text, QingNameTheme.TextMuted, GameFont.Tiny);
        }

        /// <summary>
        /// 包行内的占比滑块，所有补充包共用同一套绘制：
        ///   • 生成器包 → settings.GetPackChance(包 id)：这个风格被抽中的占比；
        ///   • 地名生成包 → 同上，只是作用在地名上；
        ///   • 翻译风格包 → 同上，作用在查表译名上。
        /// 这三个值都是抽签 / 查表时实时读取的，拖完滑块立刻对之后新生成的内容生效，
        /// 不需要重建词池或字典。生成包与地名包的区别只在文案，不在绑定：
        /// 每个包独立占一个比例，所有包的比例之和就是「这次走风格包」的总概率。
        /// </summary>
        private static void DrawInlineChance(Rect rect, NameTranslationSettings s, NamePack pack, bool generator)
        {
            // 三类补充包共用同一行滑块，只有文案与 tooltip 不同：
            //   生成器包 → 「生成占比」，总和决定命中率，命中后按比例选包；
            //   地名生成包 → 「生成占比」，规则同上；
            //   翻译风格包 → 「风格占比」，逐词查表时用。
            bool place = pack.Kind == PackKind.PlaceGenerator;
            Color accent = generator ? QingNameTheme.AccentAmber : QingNameTheme.AccentCyan;
            string label = generator ? labelGenShare : (place ? labelPlaceChance : labelStyleChance);
            string tip = generator
                ? "QING_NameZH_UI_GenShareTip"
                : (place ? "QING_NameZH_UI_PlaceChanceTip" : "QING_NameZH_UI_StyleChanceTip");
            int current = s.GetPackChance(pack.Id);

            Rect labelRect = new Rect(rect.x, rect.y, ChanceLabelW, rect.height);
            QingNameUI.Label(labelRect, label, accent, GameFont.Tiny, TextAnchor.MiddleLeft);

            Rect valueRect = new Rect(rect.xMax - ChanceValueW, rect.y, ChanceValueW, rect.height);
            Rect sliderRect = new Rect(
                labelRect.xMax + QingNameTheme.GapS,
                rect.y,
                valueRect.x - labelRect.xMax - QingNameTheme.GapS * 2f,
                rect.height);

            float value = QingNameControls.Slider(
                sliderRect,
                current,
                0f,
                100f,
                DragIdFor(pack),
                accent,
                tip);

            int rounded = Mathf.Clamp(Mathf.RoundToInt(value), 0, 100);
            if (rounded != current)
            {
                s.SetPackChance(pack.Id, rounded);
            }

            // 这里的百分比每帧最多格式化两三次（包数量很少），没必要为它做缓存表；
            // 真正的热点是列表行与统计块，不在这一行文字上。
            QingNameUI.Label(
                valueRect,
                "QING_NameZH_ChanceValue".Translate(rounded).ToString(),
                accent,
                GameFont.Tiny,
                TextAnchor.MiddleRight);
        }

        /// <summary>
        /// 滑块的拖拽 id：按包 id 派生，同一包永远同一个 id，不同包不同。
        /// 现在每个补充包都有自己的占比，不能再共用一个固定 id——
        /// 否则拖一行会带歪另一行。
        /// </summary>
        private static int DragIdFor(NamePack pack)
        {
            return DragIdChance + (pack.Id.GetHashCode() & 1023);
        }

        private static string BuildPackTooltip(NamePack pack)
        {
            string tip = pack.DisplayName;

            if (!string.IsNullOrEmpty(pack.Author))
            {
                tip += "\n" + pack.Author;
            }

            // 行内只分「内置 / 补充包」两类，具体来源在这里说清楚
            tip += "\n" + pack.SourceLabelKey.Translate().ToString();

            if (!string.IsNullOrEmpty(pack.SourceModName))
            {
                tip += "\n" + pack.SourceModName;
            }

            if (!string.IsNullOrEmpty(pack.Description))
            {
                tip += "\n\n" + pack.Description;
            }

            tip += "\n\n" + pack.RootPath;

            // 翻译包才数 CSV；生成包与地名生成包读的是 TXT 词表，CSV 计数对它们没有意义
            if (pack.Kind == PackKind.Translator)
            {
                tip += "\nCSV: " + pack.CsvFiles.Count;
            }

            if (pack.Kind == PackKind.Generator)
            {
                tip += "\n" + "QING_NameZH_KindGenerator".Translate().ToString();
            }
            else if (pack.Kind == PackKind.PlaceGenerator)
            {
                tip += "\n" + "QING_NameZH_KindPlaceGenerator".Translate().ToString();
            }

            if (pack.InvalidLineCount > 0)
            {
                tip += "\n" + "QING_NameZH_InvalidLines".Translate(pack.InvalidLineCount).ToString();
            }

            return tip;
        }

        // ========== 标签栏 ==========

        private static int DrawTabs(Rect rect, int selected)
        {
            int clicked = selected;

            Widgets.DrawBoxSolid(rect, QingNameTheme.PanelBgAlt);
            QingNameUI.Divider(rect.x, rect.yMax - 1f, rect.width);

            float tabW = Mathf.Min(190f, (rect.width - QingNameTheme.GapXS * 2f) / TabCount);
            for (int i = 0; i < TabCount; i++)
            {
                Rect tab = new Rect(rect.x + i * (tabW + QingNameTheme.GapXS), rect.y, tabW, rect.height);
                bool isSelected = i == selected;
                bool over = Mouse.IsOver(tab);

                if (isSelected)
                {
                    Widgets.DrawBoxSolid(tab, QingNameUI.Alpha(QingNameTheme.AccentCyan, 0.16f));
                    Widgets.DrawBoxSolid(
                        new Rect(tab.x, tab.y, tab.width, 1f),
                        QingNameUI.Alpha(QingNameTheme.AccentCyan, 0.35f));
                    Widgets.DrawBoxSolid(
                        new Rect(tab.x, tab.yMax - 3f, tab.width, 3f),
                        QingNameUI.Alpha(QingNameTheme.AccentCyan, QingNameAnim.Breath(2.4f, 0.55f, 0.9f)));
                }
                else if (over)
                {
                    Widgets.DrawBoxSolid(tab, QingNameTheme.RowHoverBg);
                }

                QingNameUI.Label(
                    tab,
                    TabLabel(i),
                    isSelected ? QingNameTheme.AccentCyan : (over ? QingNameTheme.TextMain : QingNameTheme.TextDim),
                    GameFont.Small,
                    TextAnchor.MiddleCenter);

                if (Widgets.ButtonInvisible(tab, false) && !isSelected)
                {
                    Verse.Sound.SoundStarter.PlayOneShotOnCamera(SoundDefOf.RowTabSelect, null);
                    clicked = i;
                }
            }

            return clicked;
        }

        private static string TabLabel(int tab)
        {
            switch (tab)
            {
                case PageGlobal:
                    return labelTabGlobal;
                case PageNames:
                    return labelTabNames;
                default:
                    return labelTabPlaces;
            }
        }

        // ========== 数据辅助 ==========

        private static bool IsPlacesPack(NamePack pack)
        {
            return pack != null && string.Equals(pack.Category, "places", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 是否属于「内置基础包」区。
        /// 判定不看 IsBuiltIn 单独一项：生成器包（东方风格：华夏）与地名生成包虽然也随 Mod 分发，
        /// 但它们不翻译任何东西、只产名字，性质与"基础译名表"不同，玩家也应该能自由关掉，
        /// 所以它们归入补充包区。这样"内置区永远只有一张基础译名表"，规则简单到不用解释。
        /// </summary>
        private static bool IsBasePack(NamePack pack)
        {
            return pack != null && pack.IsBuiltIn && pack.Kind == PackKind.Translator;
        }

        private static int CountPacks(bool places, bool builtIn)
        {
            List<NamePack> all = QingNameZH_Mod.Packs;
            int count = 0;

            for (int i = 0; i < all.Count; i++)
            {
                NamePack pack = all[i];
                if (IsPlacesPack(pack) == places && IsBasePack(pack) == builtIn)
                {
                    count++;
                }
            }

            return count;
        }

        private static int CountEnabledPacks(bool places, bool builtIn)
        {
            NameTranslationSettings s = QingNameZH_Mod.Settings;
            List<NamePack> all = QingNameZH_Mod.Packs;
            int count = 0;

            for (int i = 0; i < all.Count; i++)
            {
                NamePack pack = all[i];
                if (IsPlacesPack(pack) == places && IsBasePack(pack) == builtIn && s.IsPackEnabled(pack.Id))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool HasEnabledBasePack(bool places)
        {
            return CountEnabledPacks(places, true) > 0;
        }

        /// <summary>单个包勾选/取消。取消内置基础包要先过一道确认关卡。</summary>
        private static void TogglePackWithGuard(NameTranslationSettings s, NamePack pack)
        {
            bool enabled = s.IsPackEnabled(pack.Id);

            if (enabled && IsBasePack(pack))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "QING_NameZH_UI_BasePackWarnBody".Translate(),
                    delegate { ApplyPackToggle(pack.Id, false); },
                    true,
                    "QING_NameZH_UI_BasePackWarnTitle".Translate().ToString()));
                return;
            }

            ApplyPackToggle(pack.Id, !enabled);
        }

        /// <summary>批量启用/禁用：按钮口径是"整个页面"，会一次性动到内置段与补充段。</summary>
        private static void SetAllPacks(bool places, bool enabled)
        {
            if (!enabled && HasEnabledBasePack(places))
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "QING_NameZH_UI_BasePackWarnBody".Translate(),
                    delegate { ApplyAllPacks(places, false); },
                    true,
                    "QING_NameZH_UI_BasePackWarnTitle".Translate().ToString()));
                return;
            }

            ApplyAllPacks(places, enabled);
        }

        /// <summary>真正落库的切换动作，只重建一次字典、只重应用一次。</summary>
        private static void ApplyPackToggle(string packId, bool enabled)
        {
            NameTranslationSettings s = QingNameZH_Mod.Settings;
            s.SetPackEnabled(packId, enabled);
            QingNameZH_Mod.RebuildDictionary();
            NameTranslationApplier.Reapply();
            InvalidateStats();
        }

        private static void ApplyAllPacks(bool places, bool enabled)
        {
            NameTranslationSettings s = QingNameZH_Mod.Settings;
            List<NamePack> all = QingNameZH_Mod.Packs;

            for (int i = 0; i < all.Count; i++)
            {
                NamePack pack = all[i];
                if (IsPlacesPack(pack) == places)
                {
                    s.SetPackEnabled(pack.Id, enabled);
                }
            }

            QingNameZH_Mod.RebuildDictionary();
            NameTranslationApplier.Reapply();
            InvalidateStats();
        }

        // ========== 文案缓存 ==========

        private static void RefreshPacksHeader(bool places)
        {
            int page = places ? 1 : 0;
            int total = CountPacks(places, false) + CountPacks(places, true);
            int enabled = CountEnabledPacks(places, false) + CountEnabledPacks(places, true);

            if (headerCachePage == page && headerCacheTotal == total && headerCacheEnabled == enabled)
            {
                return;
            }

            headerCachePage = page;
            headerCacheTotal = total;
            headerCacheEnabled = enabled;
            textPacksHeader = "QING_NameZH_PacksHeader".Translate(total, enabled).ToString();
        }

        private static void RefreshLabels()
        {
            cachedLanguage = LanguageDatabase.activeLanguage;
            labelsDirty = false;

            labelTabGlobal = "QING_NameZH_UI_TabGlobal".Translate().ToString();
            labelTabNames = "QING_NameZH_TabNames".Translate().ToString();
            labelTabPlaces = "QING_NameZH_TabPlaces".Translate().ToString();

            labelSectionScope = "QING_NameZH_UI_SectionScope".Translate().ToString();
            labelSectionGenerate = "QING_NameZH_UI_SectionGenerate".Translate().ToString();
            labelSectionAdvanced = "QING_NameZH_UI_SectionAdvanced".Translate().ToString();

            labelGroupBuiltIn = "QING_NameZH_UI_GroupBuiltIn".Translate().ToString();
            labelGroupSupplement = "QING_NameZH_UI_GroupSupplement".Translate().ToString();
            labelMarkBuiltIn = "QING_NameZH_UI_MarkBuiltIn".Translate().ToString();
            labelMarkSupplement = "QING_NameZH_UI_MarkSupplement".Translate().ToString();
            labelGenShare = "QING_NameZH_UI_GenShare".Translate().ToString();
            labelStyleChance = "QING_NameZH_UI_StyleChance".Translate().ToString();
            labelPlaceChance = "QING_NameZH_UI_PlaceChance".Translate().ToString();
            labelNickChance = "QING_NameZH_UI_NickChance".Translate().ToString();

            labelSelectAll = "QING_NameZH_SelectAll".Translate().ToString();
            labelSelectNone = "QING_NameZH_SelectNone".Translate().ToString();
            labelNoPacks = "QING_NameZH_NoPacks".Translate().ToString();
            labelRescan = "QING_NameZH_Rescan".Translate().ToString();
            labelRestartHint = "QING_NameZH_RestartHint".Translate().ToString();
            labelExportLog = "QING_NameZH_UI_ExportLog".Translate().ToString();

            labelEnable = "QING_NameZH_UI_EnableAll".Translate().ToString();
            labelScopeShuffled = "QING_NameZH_ScopeShuffled".Translate().ToString();
            labelScopeSolid = "QING_NameZH_ScopeSolid".Translate().ToString();
            labelOnlyChinese = "QING_NameZH_OnlyChinese".Translate().ToString();
            labelLogMissing = "QING_NameZH_LogMissing".Translate().ToString();

            // 语言切换后计数文案也要跟着换
            headerCachePage = -1;
            headerCacheTotal = -1;
            headerCacheEnabled = -1;
        }
    }
}
