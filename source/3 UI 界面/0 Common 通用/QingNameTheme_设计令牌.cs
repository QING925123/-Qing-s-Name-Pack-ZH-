using System;
using UnityEngine;
using Verse;

namespace QingNameZH.UI
{
    /// <summary>
    /// 设计令牌：颜色、间距、尺寸的唯一来源。
    ///
    /// 纪律：业务代码里禁止出现 new Color(...) 这样的魔法色值，
    /// 一律从这里取。色板与「青的更多特性」设置界面同源，
    /// 保证两个 Mod 的设置页并排打开时观感一致——玩家会同时看这两个界面。
    ///
    /// 命名空间刻意用 QingNameZH.UI 而不是 QING_Traits：
    /// 两个 Mod 可能同时加载，类型名撞车会让编译期与运行期都很难查。
    /// </summary>
    internal static class QingNameTheme
    {
        // ========== 面（底板 / 卡片） ==========

        /// <summary>最外层底板：比原版窗口背景更深，让描边与角标跳出来。</summary>
        public static readonly Color PanelBg = new Color(0.075f, 0.085f, 0.105f, 0.94f);

        /// <summary>次级面：按钮默认底、标签栏底衬。</summary>
        public static readonly Color PanelBgAlt = new Color(0.11f, 0.125f, 0.15f, 0.88f);

        /// <summary>卡片底：比底板略深，形成"卡片浮在底板上"的层次。</summary>
        public static readonly Color CardBg = new Color(0.055f, 0.065f, 0.082f, 0.9f);

        /// <summary>行悬停底色：极淡的白，靠 alpha 而非提亮色相。</summary>
        public static readonly Color RowHoverBg = new Color(1f, 1f, 1f, 0.055f);

        // ========== 线 ==========

        /// <summary>静止描边：低饱和的青，存在感弱但不脏。</summary>
        public static readonly Color BorderDim = new Color(0.25f, 0.55f, 0.65f, 0.32f);

        /// <summary>激活描边：悬停 / 选中 / 主按钮。</summary>
        public static readonly Color BorderActive = new Color(0.35f, 0.78f, 0.95f, 0.85f);

        /// <summary>面板顶部 1px 受光线，纯线性提亮会让面板显脏，所以用很低的 alpha。</summary>
        public static readonly Color PanelTopHighlight = new Color(0.55f, 0.85f, 1f, 0.10f);

        // ========== 强调色 ==========

        public static readonly Color AccentCyan = new Color(0.40f, 0.80f, 1f, 1f);
        public static readonly Color AccentCyanDim = new Color(0.40f, 0.80f, 1f, 0.45f);
        public static readonly Color AccentAmber = new Color(0.70f, 0.55f, 0.30f, 1f);

        // ========== 文字 ==========

        public static readonly Color TextMain = new Color(0.88f, 0.92f, 0.96f, 1f);
        public static readonly Color TextDim = new Color(0.62f, 0.66f, 0.72f, 1f);
        public static readonly Color TextMuted = new Color(0.48f, 0.52f, 0.58f, 1f);

        // ========== 状态 ==========

        /// <summary>危险 / 还原：偏冷的红，避免和原版红色警告混在一起。</summary>
        public static readonly Color Danger = new Color(0.95f, 0.42f, 0.38f, 1f);

        /// <summary>警告：冲突数、编码异常行。</summary>
        public static readonly Color Warning = new Color(0.98f, 0.76f, 0.28f, 1f);

        /// <summary>成功：正常态、已生效。</summary>
        public static readonly Color Success = new Color(0.55f, 0.88f, 0.55f, 1f);

        // ========== 间距（全是 4 的倍数，保证像素对齐） ==========

        public const float GapXS = 2f;
        public const float GapS = 4f;
        public const float GapM = 8f;
        public const float GapL = 12f;
        public const float GapXL = 20f;

        /// <summary>两个大分区之间的距离，比 GapXL 更大，用留白切分内容。</summary>
        public const float SectionGap = 22f;

        // ========== 尺寸 ==========

        public const float RowH = 34f;
        public const float LabelH = 22f;
        public const float SliderH = 26f;
        public const float TitleH = 26f;
        public const float PanelPadX = 12f;
        public const float PanelPadY = 10f;

        /// <summary>四角 L 形角标的臂长。</summary>
        public const float CornerLen = 10f;

        /// <summary>分区标题左侧竖色条宽度。</summary>
        public const float AccentBarW = 3f;
    }

    /// <summary>
    /// GUI 状态作用域：把 GUI.color / Text.Font / Text.Anchor 的「改—还原」收进 using。
    ///
    /// 为什么不用 try/finally：RimWorld 的 IMGUI 代码里提前 return 非常多，
    /// 手写 try/finally 又丑又容易漏；using + readonly struct 零 GC，且提前 return 也会 Dispose。
    /// </summary>
    internal readonly struct QingNameScope : IDisposable
    {
        private readonly Color previousColor;
        private readonly GameFont previousFont;
        private readonly TextAnchor previousAnchor;
        private readonly bool hasColor;
        private readonly bool hasFont;
        private readonly bool hasAnchor;

        private QingNameScope(Color? color, GameFont? font, TextAnchor? anchor)
        {
            previousColor = GUI.color;
            previousFont = Text.Font;
            previousAnchor = Text.Anchor;

            hasColor = color.HasValue;
            hasFont = font.HasValue;
            hasAnchor = anchor.HasValue;

            if (hasColor)
            {
                GUI.color = color.Value;
            }

            if (hasFont)
            {
                Text.Font = font.Value;
            }

            if (hasAnchor)
            {
                Text.Anchor = anchor.Value;
            }
        }

        internal static QingNameScope Create(Color? color, GameFont? font, TextAnchor? anchor)
        {
            return new QingNameScope(color, font, anchor);
        }

        /// <summary>只还原本次真正改动过的项，避免把别的代码刚设的状态冲掉。</summary>
        public void Dispose()
        {
            if (hasColor)
            {
                GUI.color = previousColor;
            }

            if (hasFont)
            {
                Text.Font = previousFont;
            }

            if (hasAnchor)
            {
                Text.Anchor = previousAnchor;
            }
        }
    }

    /// <summary>
    /// 绘制工具：面板、分区标题、行悬停、渐隐线、标签、徽章。
    /// 全部是「无状态」方法，唯一例外是行悬停的返回值（是否悬停）供调用方继续判断点击。
    /// </summary>
    internal static class QingNameUI
    {
        // ========== 状态作用域 ==========

        public static QingNameScope WithColor(Color color)
        {
            return QingNameScope.Create(color, null, null);
        }

        public static QingNameScope WithFont(GameFont font)
        {
            return QingNameScope.Create(null, font, null);
        }

        public static QingNameScope WithAnchor(TextAnchor anchor)
        {
            return QingNameScope.Create(null, null, anchor);
        }

        public static QingNameScope With(Color color, GameFont font)
        {
            return QingNameScope.Create(color, font, null);
        }

        public static QingNameScope With(Color color, GameFont font, TextAnchor anchor)
        {
            return QingNameScope.Create(color, font, anchor);
        }

        /// <summary>只换 alpha，保留 RGB。</summary>
        public static Color Alpha(Color color, float alpha)
        {
            return new Color(color.r, color.g, color.b, alpha);
        }

        // ========== 面板与卡片 ==========

        /// <summary>默认样式的面板：深底 + 1px 描边 + 顶部受光 + 四角 L 标。</summary>
        public static void Panel(Rect rect, bool corners = true, bool active = false)
        {
            Panel(rect, QingNameTheme.PanelBg, active ? QingNameTheme.BorderActive : QingNameTheme.BorderDim, corners);
        }

        /// <summary>自定义配色的面板。</summary>
        public static void Panel(Rect rect, Color bg, Color border, bool corners = true)
        {
            if (rect.width <= 1f || rect.height <= 1f)
            {
                return;
            }

            Widgets.DrawBoxSolid(rect, bg);

            // 顶部叠一条极淡的青色，模拟玻璃受光；纯线性提亮会让整块面板发灰。
            float sheenH = Mathf.Min(rect.height * 0.34f, 60f);
            Widgets.DrawBoxSolid(
                new Rect(rect.x, rect.y, rect.width, sheenH),
                new Color(0.55f, 0.85f, 1f, 0.035f));

            using (WithColor(border))
            {
                Widgets.DrawBox(rect, 1);
            }

            // 顶部 1px 高光：比整圈描边亮一档，视觉上"光从上方来"。
            Widgets.DrawBoxSolid(
                new Rect(rect.x + 1f, rect.y + 1f, rect.width - 2f, 1f),
                QingNameTheme.PanelTopHighlight);

            if (corners)
            {
                DrawCorners(rect, Alpha(QingNameTheme.AccentCyan, 0.55f), QingNameTheme.CornerLen);
            }
        }

        /// <summary>卡片：面板 + 内边距，同时输出可用内区。</summary>
        public static void Card(Rect rect, out Rect inner, bool corners = true, bool active = false)
        {
            Panel(rect, corners, active);
            inner = rect.ContractedBy(QingNameTheme.PanelPadX, QingNameTheme.PanelPadY);
        }

        /// <summary>卡片总高：上下内边距 + 若干行 + 行间距。两遍布局靠它算高度。</summary>
        public static float CardHeight(int rowCount, float rowH, float gap = QingNameTheme.GapS)
        {
            if (rowCount <= 0)
            {
                return QingNameTheme.PanelPadY * 2f;
            }

            return QingNameTheme.PanelPadY * 2f + rowCount * rowH + (rowCount - 1) * gap;
        }

        // ========== 文字层级 ==========

        /// <summary>
        /// 分区标题：左竖色条 + Medium 青字 + 右侧渐隐底线。
        /// accent 可覆盖主色 —— 「内置基础包」用琥珀、「第三方补充包」用青色，
        /// 玩家扫一眼颜色就知道哪一段是官方基线、哪一段是自己加的东西。
        /// </summary>
        public static void SectionHeader(Rect rect, string label, Color? accent = null)
        {
            if (label.NullOrEmpty())
            {
                return;
            }

            Color main = accent ?? QingNameTheme.AccentCyan;

            Widgets.DrawBoxSolid(
                new Rect(rect.x, rect.y + 3f, QingNameTheme.AccentBarW, rect.height - 6f),
                main);

            Rect textRect = new Rect(
                rect.x + QingNameTheme.AccentBarW + QingNameTheme.GapM,
                rect.y,
                rect.width - QingNameTheme.AccentBarW - QingNameTheme.GapM,
                rect.height - 3f);

            using (With(main, GameFont.Medium, TextAnchor.MiddleLeft))
            {
                Widgets.Label(textRect, label);
            }

            FadeLine(rect.x, rect.yMax - 3f, rect.width, Alpha(main, 0.5f));
        }

        /// <summary>二级标题：小一号、暗一档，不画竖条。</summary>
        public static void SubHeader(Rect rect, string label)
        {
            if (label.NullOrEmpty())
            {
                return;
            }

            Label(rect, label, QingNameTheme.TextDim, GameFont.Small, TextAnchor.MiddleLeft);
        }

        /// <summary>渐隐横线：分三段降 alpha，避免 1px 实线在深底上显得生硬。</summary>
        public static void FadeLine(float x, float y, float width, Color color)
        {
            if (width <= 1f)
            {
                return;
            }

            float a = width * 0.5f;
            float b = width * 0.3f;
            float c = width - a - b;

            Widgets.DrawBoxSolid(new Rect(x, y, a, 1f), color);
            Widgets.DrawBoxSolid(new Rect(x + a, y, b, 1f), Alpha(color, color.a * 0.45f));

            if (c > 0f)
            {
                Widgets.DrawBoxSolid(new Rect(x + a + b, y, c, 1f), Alpha(color, color.a * 0.18f));
            }
        }

        /// <summary>分隔线：比渐隐线更微弱，用于卡片内部切分。</summary>
        public static void Divider(float x, float y, float width)
        {
            if (width <= 1f)
            {
                return;
            }

            Widgets.DrawBoxSolid(new Rect(x, y, width, 1f), Alpha(QingNameTheme.AccentCyan, 0.14f));
        }

        // ========== 行 ==========

        /// <summary>
        /// 行悬停底色 + 左竖条。返回是否悬停，方便调用方继续画按钮/提示。
        /// 注意：只画视觉，不处理点击——点击交给 Widgets.ButtonInvisible，避免重复响应。
        /// </summary>
        public static bool RowHover(Rect rect, bool withBar = true)
        {
            bool over = Mouse.IsOver(rect);
            if (!over)
            {
                return false;
            }

            Widgets.DrawBoxSolid(rect, QingNameTheme.RowHoverBg);

            if (withBar)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rect.x, rect.y + 3f, 2f, rect.height - 6f),
                    QingNameTheme.AccentCyanDim);
            }

            return true;
        }

        // ========== 文本 ==========

        public static void Label(
            Rect rect,
            string text,
            Color color,
            GameFont font = GameFont.Small,
            TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            if (text.NullOrEmpty())
            {
                return;
            }

            using (With(color, font, anchor))
            {
                Widgets.Label(rect, text);
            }
        }

        /// <summary>说明性小字：Tiny + 静音色，用于字段下方的解释。</summary>
        public static void Note(Rect rect, string text)
        {
            if (text.NullOrEmpty())
            {
                return;
            }

            using (With(QingNameTheme.TextMuted, GameFont.Tiny, TextAnchor.UpperLeft))
            {
                Widgets.Label(rect, text);
            }
        }

        /// <summary>说明小字需要的高度（宽固定时）。给两遍布局用。</summary>
        public static float NoteHeight(string text, float width)
        {
            if (text.NullOrEmpty())
            {
                return 0f;
            }

            using (WithFont(GameFont.Tiny))
            {
                return Text.CalcHeight(text, width) + QingNameTheme.GapS;
            }
        }

        // ========== 徽章 ==========

        /// <summary>
        /// 小徽章：半透明同色底 + 半透明描边 + 居中小字。
        /// 用来标「内置 / Mod / 外部」这类来源，比纯文字更易扫读。
        /// </summary>
        public static void Badge(Rect rect, string text, Color color)
        {
            Widgets.DrawBoxSolid(rect, Alpha(color, 0.12f));

            using (WithColor(Alpha(color, 0.5f)))
            {
                Widgets.DrawBox(rect, 1);
            }

            Label(rect, text, color, GameFont.Tiny, TextAnchor.MiddleCenter);
        }

        // ========== 内部 ==========

        /// <summary>四角 L 形角标：8 条 1px 线，画 8 次纹理，一次设色。</summary>
        private static void DrawCorners(Rect rect, Color color, float len)
        {
            if (rect.width <= len * 2f || rect.height <= len * 2f)
            {
                return;
            }

            using (WithColor(color))
            {
                float x0 = rect.x;
                float y0 = rect.y;
                float x1 = rect.xMax - len;
                float y1 = rect.yMax - len;

                // 左上
                Widgets.DrawBoxSolid(new Rect(x0, y0, len, 1f), color);
                Widgets.DrawBoxSolid(new Rect(x0, y0, 1f, len), color);

                // 右上
                Widgets.DrawBoxSolid(new Rect(x1, y0, len, 1f), color);
                Widgets.DrawBoxSolid(new Rect(x1 + len - 1f, y0, 1f, len), color);

                // 左下
                Widgets.DrawBoxSolid(new Rect(x0, y1 + len - 1f, len, 1f), color);
                Widgets.DrawBoxSolid(new Rect(x0, y1, 1f, len), color);

                // 右下
                Widgets.DrawBoxSolid(new Rect(x1, y1 + len - 1f, len, 1f), color);
                Widgets.DrawBoxSolid(new Rect(x1 + len - 1f, y1, 1f, len), color);
            }
        }
    }
}
