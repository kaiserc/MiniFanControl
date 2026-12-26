using System;
using System.Drawing;

namespace MiniFanControl
{
    public struct TileSlotLayout
    {
        public bool Visible;
        public Rectangle LogicalBounds;

        public static TileSlotLayout Shown(int x, int y, int w, int h)
        {
            TileSlotLayout s = new TileSlotLayout();
            s.Visible = true;
            s.LogicalBounds = new Rectangle(x, y, w, h);
            return s;
        }

        public static TileSlotLayout Hidden()
        {
            return new TileSlotLayout();
        }
    }

    public sealed class DashboardTileGridLayout
    {
        public TileSlotLayout Cpu;
        public TileSlotLayout Gpu;
        public TileSlotLayout Ram;
        public TileSlotLayout Nvme;
        public TileSlotLayout Power;
        public TileSlotLayout Chassis;
        public TileSlotLayout Fps;
        public TileSlotLayout Fan1;
        public TileSlotLayout Fan2;
        public TileSlotLayout[] ExtraFans = new TileSlotLayout[4];
        public int StatusCardHeightLogical;
        public int SummaryRowYLogical;
    }

    public sealed class DashboardVerticalLayout
    {
        public int Bottom;
        public int StatusBarY;
        public int BottomButtonsY;
        public int OptHeaderY;
        public int OptCardY;
        public int ModeHeaderTop;
        public int ModeCardTop;
        public int ModeCardHeight;
        public int FanHeaderY;
        public int FanCardY;
        public int FanCardHeight;
        public bool EffectiveManualVisible;
        public int CanvasHeight;
        public int CurveHeight;
        public int HintY;
    }

    /// <summary>
    /// Pure, HWND-free responsive layout geometry calculator for MainForm's 1..6 fan telemetry grid
    /// (Basic Mode & Advanced Mode) and dynamic vertical card sizing.
    /// </summary>
    public static class DashboardLayoutCalculator
    {
        public const int BoxW = 257;
        public const int BoxH = 108;
        public const int BoxGapX = 6;
        public const int Row1Y = 7;
        public const int Row2Y = 119;
        public const int Row3Y = 232;
        public const int Row4Y = 345;
        public const int W3 = 344;
        public const int G3 = 7;
        public const int W2 = 519;
        public const int G2 = 8;

        public static int ComputeStatusExtraTileShift(bool basicDashboardMode, bool hasDualFans, int visibleExtraFanCount)
        {
            if (basicDashboardMode)
                return (hasDualFans && visibleExtraFanCount >= 2) ? 110 : 0;
            if (!hasDualFans)
                return 0;
            return visibleExtraFanCount >= 4 ? 227 : 114;
        }

        public static DashboardTileGridLayout ComputeTileGridLayout(bool basicDashboardMode, bool hasDualFans, int visibleExtraFanCount)
        {
            int extraCount = Math.Max(0, Math.Min(4, visibleExtraFanCount));
            DashboardTileGridLayout g = new DashboardTileGridLayout();

            if (basicDashboardMode)
            {
                g.Gpu = TileSlotLayout.Hidden();
                g.Ram = TileSlotLayout.Hidden();
                g.Nvme = TileSlotLayout.Hidden();
                g.Power = TileSlotLayout.Hidden();
                g.Chassis = TileSlotLayout.Hidden();
                g.Fps = TileSlotLayout.Hidden();

                int basicExtraCount = hasDualFans ? extraCount : 0;
                if (hasDualFans && basicExtraCount >= 1)
                {
                    // 3 fans (4 tiles): single crisp 4-column row (CPU + Fan 1 + Fan 2 + Fan 3)
                    // 4-6 fans (5-7 tiles): 2 clean rows (Row 1: CPU + Fans 1..3; Row 2: Fans 4..6)
                    g.Cpu = TileSlotLayout.Shown(12, Row1Y, BoxW, BoxH);
                    g.Fan1 = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 1, Row1Y, BoxW, BoxH);
                    g.Fan2 = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 2, Row1Y, BoxW, BoxH);

                    for (int e = 0; e < 4; e++)
                    {
                        if (e < basicExtraCount)
                        {
                            int exX = (e == 0) ? (12 + (BoxW + BoxGapX) * 3) : (12 + (BoxW + BoxGapX) * (e - 1));
                            int exY = (e == 0) ? Row1Y : Row2Y;
                            g.ExtraFans[e] = TileSlotLayout.Shown(exX, exY, BoxW, BoxH);
                        }
                        else
                        {
                            g.ExtraFans[e] = TileSlotLayout.Hidden();
                        }
                    }

                    if (basicExtraCount >= 2)
                    {
                        g.StatusCardHeightLogical = 254;
                        g.SummaryRowYLogical = 231;
                    }
                    else
                    {
                        g.StatusCardHeightLogical = 144;
                        g.SummaryRowYLogical = 121;
                    }
                }
                else
                {
                    if (hasDualFans)
                    {
                        g.Cpu = TileSlotLayout.Shown(12, Row1Y, W3, BoxH);
                        g.Fan1 = TileSlotLayout.Shown(12 + W3 + G3, Row1Y, W3, BoxH);
                        g.Fan2 = TileSlotLayout.Shown(12 + (W3 + G3) * 2, Row1Y, W3, BoxH);
                    }
                    else
                    {
                        g.Cpu = TileSlotLayout.Shown(12, Row1Y, W2, BoxH);
                        g.Fan1 = TileSlotLayout.Shown(12 + W2 + G2, Row1Y, W2, BoxH);
                        g.Fan2 = TileSlotLayout.Hidden();
                    }

                    for (int e = 0; e < 4; e++) g.ExtraFans[e] = TileSlotLayout.Hidden();
                    g.StatusCardHeightLogical = 144;
                    g.SummaryRowYLogical = 121;
                }
                return g;
            }

            // Advanced Mode — Row 1 (Core Silicon & Memory/Storage): 4 equal tiles across x=12..1058
            g.Cpu = TileSlotLayout.Shown(12, Row1Y, BoxW, BoxH);
            g.Gpu = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 1, Row1Y, BoxW, BoxH);
            g.Ram = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 2, Row1Y, BoxW, BoxH);
            g.Nvme = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 3, Row1Y, BoxW, BoxH);

            if (!hasDualFans)
            {
                // 1-fan system: 2 full 4-column rows (Row 2: Power | Chassis | FPS | APU Fan)
                g.Power = TileSlotLayout.Shown(12, Row2Y, BoxW, BoxH);
                g.Chassis = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 1, Row2Y, BoxW, BoxH);
                g.Fps = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 2, Row2Y, BoxW, BoxH);
                g.Fan1 = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 3, Row2Y, BoxW, BoxH);
                g.Fan2 = TileSlotLayout.Hidden();
                for (int e = 0; e < 4; e++) g.ExtraFans[e] = TileSlotLayout.Hidden();
                g.StatusCardHeightLogical = 254;
                g.SummaryRowYLogical = 231;
                return g;
            }

            if (extraCount == 3)
            {
                // 5-fan system: 3 exact 4-column rows (12 tiles: Row 2 ends with CPU Fan, Row 3 has Sys Fan + Fans 3..5)
                g.Power = TileSlotLayout.Shown(12, Row2Y, BoxW, BoxH);
                g.Chassis = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 1, Row2Y, BoxW, BoxH);
                g.Fps = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 2, Row2Y, BoxW, BoxH);
                g.Fan1 = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 3, Row2Y, BoxW, BoxH);

                g.Fan2 = TileSlotLayout.Shown(12, Row3Y, BoxW, BoxH);
                for (int e = 0; e < 4; e++)
                {
                    g.ExtraFans[e] = (e < 3)
                        ? TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * (e + 1), Row3Y, BoxW, BoxH)
                        : TileSlotLayout.Hidden();
                }
                g.StatusCardHeightLogical = 368;
                g.SummaryRowYLogical = 345;
                return g;
            }

            // 2-fan, 3-fan, 4-fan, and 6-fan systems: Row 2 has 3 full-width tiles (Power | Chassis | FPS @ 344px)
            g.Power = TileSlotLayout.Shown(12, Row2Y, W3, BoxH);
            g.Chassis = TileSlotLayout.Shown(12 + (W3 + G3) * 1, Row2Y, W3, BoxH);
            g.Fps = TileSlotLayout.Shown(12 + (W3 + G3) * 2, Row2Y, W3, BoxH);

            if (extraCount == 0)
            {
                // 2 fans: Row 3 has 2 roomy tiles (519px each)
                g.Fan1 = TileSlotLayout.Shown(12, Row3Y, W2, BoxH);
                g.Fan2 = TileSlotLayout.Shown(12 + W2 + G2, Row3Y, W2, BoxH);
                for (int e = 0; e < 4; e++) g.ExtraFans[e] = TileSlotLayout.Hidden();
                g.StatusCardHeightLogical = 368;
                g.SummaryRowYLogical = 345;
            }
            else if (extraCount == 1)
            {
                // 3 fans: Row 3 has 3 equal tiles (344px each)
                g.Fan1 = TileSlotLayout.Shown(12, Row3Y, W3, BoxH);
                g.Fan2 = TileSlotLayout.Shown(12 + (W3 + G3) * 1, Row3Y, W3, BoxH);
                g.ExtraFans[0] = TileSlotLayout.Shown(12 + (W3 + G3) * 2, Row3Y, W3, BoxH);
                for (int e = 1; e < 4; e++) g.ExtraFans[e] = TileSlotLayout.Hidden();
                g.StatusCardHeightLogical = 368;
                g.SummaryRowYLogical = 345;
            }
            else if (extraCount == 2)
            {
                // 4 fans: Row 3 has 4 equal tiles (257px each)
                g.Fan1 = TileSlotLayout.Shown(12, Row3Y, BoxW, BoxH);
                g.Fan2 = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 1, Row3Y, BoxW, BoxH);
                g.ExtraFans[0] = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 2, Row3Y, BoxW, BoxH);
                g.ExtraFans[1] = TileSlotLayout.Shown(12 + (BoxW + BoxGapX) * 3, Row3Y, BoxW, BoxH);
                g.ExtraFans[2] = TileSlotLayout.Hidden();
                g.ExtraFans[3] = TileSlotLayout.Hidden();
                g.StatusCardHeightLogical = 368;
                g.SummaryRowYLogical = 345;
            }
            else
            {
                // 6 fans: Row 3 has 3 fans (Fan 1..3 @ 344px) and Row 4 has 3 fans (Fan 4..6 @ 344px)
                g.Fan1 = TileSlotLayout.Shown(12, Row3Y, W3, BoxH);
                g.Fan2 = TileSlotLayout.Shown(12 + (W3 + G3) * 1, Row3Y, W3, BoxH);
                g.ExtraFans[0] = TileSlotLayout.Shown(12 + (W3 + G3) * 2, Row3Y, W3, BoxH);
                for (int e = 1; e < 4; e++)
                {
                    g.ExtraFans[e] = TileSlotLayout.Shown(12 + (W3 + G3) * (e - 1), Row4Y, W3, BoxH);
                }
                g.StatusCardHeightLogical = 481;
                g.SummaryRowYLogical = 458;
            }

            return g;
        }

        public static DashboardVerticalLayout ComputeVerticalLayout(
            bool basicDashboardMode,
            bool hasDualFans,
            int visibleExtraFanCount,
            bool manualFanControlVisible,
            int rawClientH,
            Func<int, int> scalePx)
        {
            Func<int, int> s = scalePx ?? (v => v);
            int extraTileShift = ComputeStatusExtraTileShift(basicDashboardMode, hasDualFans, visibleExtraFanCount);
            int extraSliderRows = (!basicDashboardMode && visibleExtraFanCount > 0) ? ((visibleExtraFanCount + 1) / 2) : 0;
            int fanCardHLogical = 84 + extraSliderRows * 34;

            bool effectiveManualVisible = manualFanControlVisible && !basicDashboardMode;
            int modeHeaderTopLogical = (basicDashboardMode ? 260 : 370) + extraTileShift;
            int modeCardTopLogical = (basicDashboardMode ? 280 : 390) + extraTileShift;
            const int minCardHLogical = 242;
            int requiredBottomLogical = effectiveManualVisible
                ? (modeCardTopLogical + minCardHLogical + 6 + fanCardHLogical + 20 + 6 + 130)
                : (modeCardTopLogical + minCardHLogical + 6 + 130);
            int minBottomLogical = Math.Max(760 + extraTileShift + extraSliderRows * 34, requiredBottomLogical);
            int bottom = Math.Max(s(minBottomLogical), rawClientH);

            int optHeaderY = bottom - s(130);
            int optCardY = bottom - s(110);
            int middleBottom = optHeaderY - s(6);
            int modeHeaderTop = s(modeHeaderTopLogical);
            int modeCardTop = s(modeCardTopLogical);

            int fanHeaderY = middleBottom - s(fanCardHLogical + 20);
            int fanCardY = middleBottom - s(fanCardHLogical);
            int modeCardBottom = effectiveManualVisible ? (fanHeaderY - s(6)) : middleBottom;
            int cardHeight = Math.Max(s(minCardHLogical), modeCardBottom - modeCardTop);

            return new DashboardVerticalLayout
            {
                Bottom = bottom,
                StatusBarY = bottom - s(26),
                BottomButtonsY = bottom - s(29),
                OptHeaderY = optHeaderY,
                OptCardY = optCardY,
                ModeHeaderTop = modeHeaderTop,
                ModeCardTop = modeCardTop,
                ModeCardHeight = cardHeight,
                FanHeaderY = fanHeaderY,
                FanCardY = fanCardY,
                FanCardHeight = s(fanCardHLogical),
                EffectiveManualVisible = effectiveManualVisible,
                CanvasHeight = Math.Max(s(170), cardHeight - s(68)),
                CurveHeight = Math.Max(s(110), cardHeight - s(132)),
                HintY = cardHeight - s(22)
            };
        }
    }
}
