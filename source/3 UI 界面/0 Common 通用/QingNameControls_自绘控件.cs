using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace QingNameZH.UI
{
    /// <summary>
    /// 自绘控件：胶囊开关、细轨道滑块、描边按钮。
    ///
    /// 为什么不用原版 Widgets.CheckboxLabeled / ButtonText：
    /// 原版控件的视觉语言是「米色纸片」，与本 Mod 的深色控制台面板放一起会立刻穿帮。
    /// 这里全部用 DrawBoxSolid + DrawBox 画，零贴图依赖（本 Mod 没有 Textures 目录）。
    ///
    /// 拖拽状态用显式 id 记录，不用鼠标坐标做哈希：
    /// 滚动视图里坐标每帧都在变，用坐标当 key 会导致拖拽中途丢失状态。
    /// </summary>
    internal static class QingNameControls
    {
        public const float ToggleW = 44f;
        public const float ToggleH = 18f;

        private const float ToggleThumbPad = 2f;
        private const float SliderRailH = 4f;
        private const float SliderThumbW = 8f;
        private const float SliderThumbH = 16f;

        /// <summary>0 表示没有滑块在拖拽。</summary>
        private static int draggingSliderId;

        /// <summary>
        /// 整行可点的胶囊开关。
        /// 返回切换后的值（调用方通常直接 ref 回去）。
        /// </summary>
        public static bool Toggle(Rect row, string label, ref bool value, string tipKey = null)
        {
            QingNameUI.RowHover(row);

            Rect labelRect = new Rect(
                row.x + QingNameTheme.GapS,
                row.y,
                row.width - ToggleW - QingNameTheme.GapL,
                row.height);

            QingNameUI.Label(labelRect, label, value ? QingNameTheme.TextMain : QingNameTheme.TextDim);

            Rect track = new Rect(
                row.xMax - ToggleW - QingNameTheme.GapS,
                row.y + (row.height - ToggleH) * 0.5f,
                ToggleW,
                ToggleH);

            // 用标签哈希当动画 id：开关一多就不用维护一张 id 表。
            // 同一帧内不同开关的标签必然不同，哈希冲突的后果只是动画串一帧，可接受。
            int animId = label != null ? label.GetHashCode() : 0;
            DrawToggle(track, QingNameAnim.ToggleProgress(animId, value));

            if (Widgets.ButtonInvisible(row, false))
            {
                value = !value;
                Verse.Sound.SoundStarter.PlayOneShotOnCamera(
                    value ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff, null);
            }

            if (!tipKey.NullOrEmpty())
            {
                TooltipHandler.TipRegion(row, tipKey.Translate());
            }

            return value;
        }

        /// <summary>无标签版开关：只画胶囊，命中区就是传入的矩形。</summary>
        public static bool ToggleSwitch(Rect rect, ref bool value, int animId = 0, string tipKey = null)
        {
            Rect track = new Rect(
                rect.center.x - ToggleW * 0.5f,
                rect.center.y - ToggleH * 0.5f,
                ToggleW,
                ToggleH);

            DrawToggle(track, QingNameAnim.ToggleProgress(animId, value));

            if (Widgets.ButtonInvisible(rect, false))
            {
                value = !value;
                Verse.Sound.SoundStarter.PlayOneShotOnCamera(
                    value ? SoundDefOf.Checkbox_TurnedOn : SoundDefOf.Checkbox_TurnedOff, null);
            }

            if (!tipKey.NullOrEmpty())
            {
                TooltipHandler.TipRegion(rect, tipKey.Translate());
            }

            return value;
        }

        /// <summary>
        /// 细轨道滑块。点击轨道即跳转（原版 HorizontalSlider 也是这样），
        /// 按住拖动持续更新，松手结束。
        /// </summary>
        public static float Slider(Rect rect, float value, float min, float max, int dragId, Color accent, string tipKey = null)
        {
            if (max <= min)
            {
                return min;
            }

            // 轨道两端各留半个拇指宽，这样 min/max 时刻拇指不会越出控件边界。
            Rect rail = new Rect(
                rect.x + SliderThumbW * 0.5f + 1f,
                rect.y,
                rect.width - SliderThumbW - 2f,
                rect.height);

            if (Event.current != null)
            {
                if (Event.current.type == EventType.MouseUp && draggingSliderId == dragId)
                {
                    draggingSliderId = 0;
                }
                else if (draggingSliderId == dragId
                    && Event.current.type == EventType.MouseDrag
                    && UnityGUIBugsFixer.MouseDrag())
                {
                    value = ValueFromMouseX(Event.current.mousePosition.x, rail, min, max);
                    Event.current.Use();
                }
                else if (draggingSliderId == 0 && Widgets.ButtonInvisible(rail, false))
                {
                    draggingSliderId = dragId;
                    Verse.Sound.SoundStarter.PlayOneShotOnCamera(SoundDefOf.DragSlider, null);
                    value = ValueFromMouseX(Event.current.mousePosition.x, rail, min, max);
                    Event.current.Use();
                }
            }

            // ---- 绘制 ----
            float t = Mathf.Clamp01((value - min) / (max - min));
            float railY = rect.center.y - SliderRailH * 0.5f;

            Widgets.DrawBoxSolid(
                new Rect(rail.x, railY, rail.width, SliderRailH),
                QingNameUI.Alpha(QingNameTheme.TextMuted, 0.22f));

            if (t > 0f)
            {
                Widgets.DrawBoxSolid(
                    new Rect(rail.x, railY, rail.width * t, SliderRailH),
                    accent);
            }

            // 10 等分刻度：给"这里是连续可调"的暗示，也让轨道不显得空。
            bool over = Mouse.IsOver(rect);
            using (QingNameUI.WithColor(QingNameUI.Alpha(QingNameTheme.TextDim, over ? 0.3f : 0.15f)))
            {
                for (int i = 0; i <= 10; i++)
                {
                    float tickX = rail.x + rail.width * (i / 10f);
                    Widgets.DrawBoxSolid(new Rect(tickX, railY - 1f, 1f, 6f), QingNameUI.Alpha(QingNameTheme.TextDim, over ? 0.3f : 0.15f));
                }
            }

            // 拇指：8×16 竖条 + 中间 2px 缝，比圆点更"仪器"。
            float thumbX = rail.x + rail.width * t - SliderThumbW * 0.5f;
            Rect thumb = new Rect(thumbX, rect.center.y - SliderThumbH * 0.5f, SliderThumbW, SliderThumbH);
            Widgets.DrawBoxSolid(thumb, over || draggingSliderId == dragId ? QingNameTheme.TextMain : QingNameTheme.TextDim);
            Widgets.DrawBoxSolid(
                new Rect(thumb.center.x - 1f, thumb.y + 3f, 2f, thumb.height - 6f),
                QingNameUI.Alpha(QingNameTheme.PanelBg, 0.9f));

            if (!tipKey.NullOrEmpty())
            {
                TooltipHandler.TipRegion(rect, tipKey.Translate());
            }

            return Mathf.Clamp(value, min, max);
        }

        /// <summary>描边按钮：primary 用于主要动作，toggled 用于常驻选中态。</summary>
        public static bool Button(Rect rect, string label, bool primary = false, bool toggled = false, string tipKey = null)
        {
            bool over = Mouse.IsOver(rect);
            bool down = over && Input.GetMouseButton(0);

            Color bg = toggled
                ? Color.Lerp(QingNameTheme.CardBg, QingNameTheme.AccentCyan, 0.22f)
                : (primary ? QingNameTheme.PanelBgAlt : QingNameTheme.CardBg);

            if (over)
            {
                bg = Color.Lerp(bg, QingNameTheme.AccentCyan, down ? 0.22f : 0.12f);
            }

            Widgets.DrawBoxSolid(rect, bg);

            using (QingNameUI.WithColor(over || toggled ? QingNameTheme.BorderActive : QingNameTheme.BorderDim))
            {
                Widgets.DrawBox(rect, 1);
            }

            DrawCornerTicks(rect, QingNameTheme.AccentCyan, over || toggled ? 0.85f : 0.45f);

            QingNameUI.Label(
                rect,
                label,
                over || toggled ? QingNameTheme.TextMain : QingNameTheme.TextDim,
                GameFont.Small,
                TextAnchor.MiddleCenter);

            if (!tipKey.NullOrEmpty())
            {
                TooltipHandler.TipRegion(rect, tipKey.Translate());
            }

            return Widgets.ButtonInvisible(rect, false);
        }

        /// <summary>重置拖拽状态：切页 / 关窗时必须调用，否则会出现"幽灵拖拽"。</summary>
        public static void ResetDrag()
        {
            draggingSliderId = 0;
        }

        // ========== 内部实现 ==========

        private static void DrawToggle(Rect track, float progress)
        {
            Color trackColor = Color.Lerp(
                QingNameUI.Alpha(QingNameTheme.TextMuted, 0.26f),
                QingNameUI.Alpha(QingNameTheme.AccentCyan, 0.82f),
                progress);

            Widgets.DrawBoxSolid(track, trackColor);

            // 描边随进度从暗到亮：开着的开关有"发光"感，关着的不会抢注意力。
            using (QingNameUI.WithColor(Color.Lerp(QingNameTheme.BorderDim, QingNameTheme.BorderActive, progress)))
            {
                Widgets.DrawBox(track, 1);
            }

            float thumbSize = ToggleH - ToggleThumbPad * 2f;
            float travel = ToggleW - thumbSize - ToggleThumbPad * 2f;
            float thumbX = track.x + ToggleThumbPad + travel * progress;
            float thumbY = track.y + ToggleThumbPad;

            Color thumbColor = Color.Lerp(QingNameTheme.TextDim, QingNameTheme.TextMain, progress);
            Widgets.DrawBoxSolid(new Rect(thumbX, thumbY, thumbSize, thumbSize), thumbColor);

            // 拇指中间一道竖缝：纯色方块看着像色块，加缝才像"可拨动的帽子"。
            Widgets.DrawBoxSolid(
                new Rect(thumbX + thumbSize * 0.5f - 1f, thumbY + 3f, 2f, thumbSize - 6f),
                QingNameUI.Alpha(QingNameTheme.PanelBg, 0.9f));
        }

        private static float ValueFromMouseX(float mouseX, Rect rail, float min, float max)
        {
            float t = Mathf.Clamp01((mouseX - rail.x) / Mathf.Max(1f, rail.width));
            return min + (max - min) * t;
        }

        /// <summary>四角短刻线：5px 的 L 标，比整圈描边更"仪表盘"。</summary>
        private static void DrawCornerTicks(Rect rect, Color color, float alpha)
        {
            const float len = 5f;
            Color c = QingNameUI.Alpha(color, alpha);
            float x0 = rect.x;
            float y0 = rect.y;
            float x1 = rect.xMax - len;
            float y1 = rect.yMax - len;

            Widgets.DrawBoxSolid(new Rect(x0, y0, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(x0, y0, 1f, len), c);
            Widgets.DrawBoxSolid(new Rect(x1, y0, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(x1 + len - 1f, y0, 1f, len), c);
            Widgets.DrawBoxSolid(new Rect(x0, y1 + len - 1f, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(x0, y1, 1f, len), c);
            Widgets.DrawBoxSolid(new Rect(x1, y1 + len - 1f, len, 1f), c);
            Widgets.DrawBoxSolid(new Rect(x1 + len - 1f, y1, 1f, len), c);
        }
    }

    /// <summary>
    /// 动画层：插值、呼吸、扫描线、脉冲。
    ///
    /// 只做"锦上添花"：Enabled=false 时所有方法退化为直接返回目标值，
    /// 播放器卡顿或玩家嫌晃眼时一键关掉，不影响任何功能。
    /// 时间基准用 Time.realtimeSinceStartup：
    /// RealTime.UnpausedRealTime 受 timeScale 影响，游戏暂停时动画会僵住，观感很差。
    /// </summary>
    internal static class QingNameAnim
    {
        public static bool Enabled = true;

        private static readonly Dictionary<int, float> approachState = new Dictionary<int, float>(32);
        private static readonly Dictionary<int, float> pulseStart = new Dictionary<int, float>(16);

        private static float Now
        {
            get { return Time.realtimeSinceStartup; }
        }

        /// <summary>只在 Repaint 帧推进状态，避免同一次事件里被调用多次导致速度快慢不一。</summary>
        private static bool CanAdvance
        {
            get { return Event.current == null || Event.current.type == EventType.Repaint; }
        }

        /// <summary>指数收敛到目标值。首次出现的 id 直接落在目标值，避免开页时"从 0 长出来"。</summary>
        public static float Approach(int id, float target, float speed = 22f)
        {
            if (!Enabled)
            {
                return target;
            }

            float current;
            if (!approachState.TryGetValue(id, out current))
            {
                approachState[id] = target;
                return target;
            }

            if (!CanAdvance)
            {
                return current;
            }

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            current = Mathf.Lerp(current, target, 1f - Mathf.Exp(-speed * dt));
            if (Mathf.Abs(target - current) < 0.002f)
            {
                current = target;
            }

            approachState[id] = current;
            return current;
        }

        /// <summary>开关专用：0→1 的进度。</summary>
        public static float ToggleProgress(int id, bool value)
        {
            return Approach(id, value ? 1f : 0f, 26f);
        }

        /// <summary>呼吸 alpha：给"已生效"的状态灯用。</summary>
        public static float Breath(float period = 2.4f, float min = 0.35f, float max = 0.6f)
        {
            if (!Enabled)
            {
                return max;
            }

            float p = Mathf.Max(0.01f, period);
            float wave = (Mathf.Sin(Mathf.Repeat(Now, p) / p * Mathf.PI * 2f) + 1f) * 0.5f;
            return Mathf.Lerp(min, max, wave);
        }

        /// <summary>面板上的扫描线：一道 2px 细光从上往下走，头尾淡入淡出。</summary>
        public static void ScanLine(Rect area, Color color, float period = 3f, float thickness = 2f, float maxAlpha = 0.15f)
        {
            if (!Enabled || Event.current == null || Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (area.width <= 1f || area.height <= thickness)
            {
                return;
            }

            float p = Mathf.Repeat(Now, Mathf.Max(0.1f, period)) / Mathf.Max(0.1f, period);
            float y = Mathf.Lerp(area.y, area.yMax - thickness, p);
            float alpha = Mathf.Sin(p * Mathf.PI) * maxAlpha;
            if (alpha <= 0.001f)
            {
                return;
            }

            Widgets.DrawBoxSolid(new Rect(area.x, y, area.width, thickness), QingNameUI.Alpha(color, alpha));
        }

        /// <summary>标记一个脉冲起点（比如数据刚重算完，对应数字闪一下）。</summary>
        public static void MarkPulse(int id)
        {
            pulseStart[id] = Now;
        }

        /// <summary>脉冲剩余 alpha，过期自动清理，不会让表无限增长。</summary>
        public static float PulseAlpha(int id, float duration = 0.15f)
        {
            if (!Enabled)
            {
                return 0f;
            }

            float start;
            if (!pulseStart.TryGetValue(id, out start))
            {
                return 0f;
            }

            float elapsed = Now - start;
            if (elapsed >= duration || elapsed < 0f)
            {
                pulseStart.Remove(id);
                return 0f;
            }

            return 1f - elapsed / duration;
        }

        public static void ResetAll()
        {
            approachState.Clear();
            pulseStart.Clear();
        }
    }

    /// <summary>
    /// 平滑滚动视图。
    ///
    /// 原版 Widgets.BeginScrollView 的滚轮是"瞬移"的，一档跳一整行，长列表里很晕。
    /// 这里把滚轮位移记成目标值，每帧指数插值过去，得到"带阻尼"的手感。
    /// 玩家直接拖滚动条时不插值——那种操作就该跟手。
    /// </summary>
    internal static class QingNameScroll
    {
        public const float WheelStep = 24f;

        private const float SmoothSpeed = 20f;
        private const float SyncEpsilon = 0.01f;

        private static readonly Dictionary<int, float> targets = new Dictionary<int, float>(8);
        private static readonly Dictionary<int, float> lastPositions = new Dictionary<int, float>(8);

        public static bool Enabled = true;

        public static void Begin(Rect outRect, ref Vector2 pos, Rect viewRect, int id, bool smooth = true)
        {
            if (!Enabled)
            {
                Widgets.BeginScrollView(outRect, ref pos, viewRect);
                return;
            }

            float maxScroll = Mathf.Max(0f, viewRect.height - outRect.height);
            float target;

            if (!targets.TryGetValue(id, out target))
            {
                target = pos.y;
            }

            // pos 被外部改过（玩家拖了滚动条）→ 放弃插值，直接跟手。
            float last;
            if (lastPositions.TryGetValue(id, out last) && Mathf.Abs(pos.y - last) > SyncEpsilon)
            {
                target = pos.y;
            }

            lastPositions[id] = pos.y;

            if (Event.current != null && Event.current.type == EventType.ScrollWheel && Mouse.IsOver(outRect))
            {
                target += Event.current.delta.y * WheelStep;
                Event.current.Use();
            }

            target = Mathf.Clamp(target, 0f, maxScroll);

            if (smooth && Event.current != null && Event.current.type == EventType.Repaint)
            {
                float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
                pos.y = Mathf.Lerp(pos.y, target, 1f - Mathf.Exp(-SmoothSpeed * dt));
                if (Mathf.Abs(target - pos.y) < 0.5f)
                {
                    pos.y = target;
                }
            }
            else
            {
                pos.y = target;
            }

            targets[id] = target;
            Widgets.BeginScrollView(outRect, ref pos, viewRect);
            lastPositions[id] = pos.y;
        }

        public static void End()
        {
            Widgets.EndScrollView();
        }

        public static void Reset(int id)
        {
            targets.Remove(id);
            lastPositions.Remove(id);
        }

        public static void ClearAll()
        {
            targets.Clear();
            lastPositions.Clear();
        }
    }
}
