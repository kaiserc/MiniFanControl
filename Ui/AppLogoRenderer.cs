using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiniFanControl
{
    public static class AppLogoRenderer
    {
        public static Bitmap RenderConcept(int conceptId, int size)
        {
            return RenderConcept(conceptId, size, 0f, true);
        }

        public static Bitmap RenderConcept(int conceptId, int size, float fanAngleDeg)
        {
            return RenderConcept(conceptId, size, fanAngleDeg, true);
        }

        public static Bitmap RenderConceptWithoutImpeller(int conceptId, int size)
        {
            return RenderConcept(conceptId, size, 0f, false);
        }

        public static Bitmap RenderConcept(int conceptId, int size, float fanAngleDeg, bool drawImpeller)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                if (conceptId == 2)
                {
                    RenderConceptIsometric3D(g, size, fanAngleDeg, drawImpeller);
                }
                else if (conceptId == 3)
                {
                    RenderConceptGlassDeck3D(g, size, fanAngleDeg, drawImpeller);
                }
                else if (conceptId == 4)
                {
                    RenderConceptFrontBevel3D(g, size, 1, fanAngleDeg, drawImpeller);
                }
                else if (conceptId == 5)
                {
                    RenderConceptFrontBevel3D(g, size, 2, fanAngleDeg, drawImpeller);
                }
                else if (conceptId == 6)
                {
                    RenderConceptFrontBevel3D(g, size, 3, fanAngleDeg, drawImpeller);
                }
                else if (conceptId == 7)
                {
                    RenderConceptFrontBevel3D(g, size, 4, fanAngleDeg, drawImpeller);
                }
                else
                {
                    RenderConceptFrontBevel3D(g, size, 0, fanAngleDeg, drawImpeller);
                }
            }
            return bmp;
        }

        /// <summary>
        /// Fast overlay renderer that draws ONLY the rotating 6-blade fan impeller + hub
        /// on top of a cached static chassis bitmap (zero bitmap allocation per frame).
        /// </summary>
        public static void DrawLogoImpellerOverlay(Graphics g, float offsetX, float offsetY, float size, int conceptId, float fanAngleDeg)
        {
            if (g == null || size <= 4f) return;
            int themeMode = (conceptId == 4) ? 1 : ((conceptId == 5) ? 2 : ((conceptId == 6) ? 3 : ((conceptId == 7) ? 4 : 0)));
            bool isRadeon = (themeMode == 1);
            bool isAfterburner = (themeMode == 2);
            bool isXmas = (themeMode == 3);
            bool isStandby = (themeMode == 4);

            float s = size / 512f;
            float cx = offsetX + 256f * s;
            float cy = offsetY + 180f * s;
            float fanR = 85f * s;

            Color bladeC1 = isStandby ? Color.FromArgb(0xF4, 0xF4, 0xF5) : (isXmas ? Color.White : (isAfterburner ? Color.FromArgb(0xD1, 0xFA, 0xE5) : (isRadeon ? Color.FromArgb(0xFF, 0xE4, 0xE6) : Color.FromArgb(0xBA, 0xE6, 0xFD))));
            Color bladeC2 = isStandby ? Color.FromArgb(0x9C, 0xA3, 0xAF) : (isXmas ? Color.FromArgb(0xE2, 0xE8, 0xF0) : (isAfterburner ? Color.FromArgb(0x34, 0xD3, 0x99) : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0x38, 0xBD, 0xF8))));
            Color hubRingCol = isStandby ? Color.FromArgb(0xFF, 0x55, 0x22) : (isXmas ? Color.FromArgb(0xDC, 0x26, 0x26) : (isAfterburner ? Color.FromArgb(0x00, 0xE6, 0x76) : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0xE2, 0xE8, 0xF0))));

            SmoothingMode prevSmooth = g.SmoothingMode;
            PixelOffsetMode prevPixel = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            DrawImpellerBladesAndHub(g, cx, cy, fanR, 6, bladeC1, bladeC2, hubRingCol, fanAngleDeg);
            g.SmoothingMode = prevSmooth;
            g.PixelOffsetMode = prevPixel;
        }

        /// <summary>
        /// Concept 1 (Default — Variant A): Solid 3D Extruded Mini PC Chassis
        /// Continuous flush vertical side walls, anodized metallic corner sheen, rubber feet,
        /// front I/O panel, 3-zone thermal gauge arc, curved 6-blade fan, and full-crimson
        /// 5-point fan-curve MFC badge.
        /// themeMode: 0=Standard/Dark/Light, 1=Radeon, 2=Afterburner, 3=Xmas.
        /// </summary>
        private static void RenderConceptFrontBevel3D(Graphics g, int size, int themeMode, float fanAngleDeg, bool drawImpeller)
        {
            bool isRadeon = (themeMode == 1);
            bool isAfterburner = (themeMode == 2);
            bool isXmas = (themeMode == 3);
            bool isStandby = (themeMode == 4);

            float s = size / 512f;

            // 1. Subtle Desk Contact Shadow & Rubber Feet
            using (Brush shadowBrush = new SolidBrush(Color.FromArgb(isXmas ? 65 : 115, 0, 0, 0)))
            {
                g.FillEllipse(shadowBrush, 51f * s, 471f * s, 410f * s, 30f * s);
            }
            using (Brush footBrush = new SolidBrush(Color.FromArgb(0x02, 0x06, 0x17)))
            using (GraphicsPath leftFoot = CreateRoundedRect(86f * s, 472f * s, 52f * s, 14f * s, 5f * s))
            using (GraphicsPath rightFoot = CreateRoundedRect(374f * s, 472f * s, 52f * s, 14f * s, 5f * s))
            {
                g.FillPath(footBrush, leftFoot);
                g.FillPath(footBrush, rightFoot);
            }

            // 2. Single Solid 3D Mini PC Chassis Shell (continuous flush vertical side walls x=26..486)
            float bodyX = 26f * s;
            float bodyY = 18f * s;
            float bodyW = 460f * s;
            float bodyH = 460f * s;
            float cornerR = 84f * s;
            float lidH = 362f * s;

            Color wallEdge = isStandby ? Color.FromArgb(0x0A, 0x0A, 0x0C) : (isXmas ? Color.FromArgb(0xCB, 0xD5, 0xE1) : (isAfterburner ? Color.FromArgb(0x0E, 0x11, 0x16) : (isRadeon ? Color.FromArgb(0x14, 0x08, 0x0C) : Color.FromArgb(0x0F, 0x17, 0x2A))));
            Color wallSheen = isStandby ? Color.FromArgb(0x2A, 0x2A, 0x30) : (isXmas ? Color.FromArgb(0xFF, 0xFF, 0xFF) : (isAfterburner ? Color.FromArgb(0x2D, 0x35, 0x40) : (isRadeon ? Color.FromArgb(0x3B, 0x18, 0x22) : Color.FromArgb(0x33, 0x41, 0x55))));
            Color wallMid = isStandby ? Color.FromArgb(0x13, 0x13, 0x16) : (isXmas ? Color.FromArgb(0xE2, 0xE8, 0xF0) : (isAfterburner ? Color.FromArgb(0x16, 0x1A, 0x20) : (isRadeon ? Color.FromArgb(0x1E, 0x0E, 0x13) : Color.FromArgb(0x15, 0x1E, 0x30))));

            Color bezelTop = isStandby ? Color.FromArgb(0xFF, 0x55, 0x22) : (isXmas ? Color.FromArgb(0xEF, 0x44, 0x44) : (isAfterburner ? Color.FromArgb(0x00, 0xE6, 0x76) : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0x38, 0xBD, 0xF8))));
            Color bezelBot = isStandby ? Color.FromArgb(0xB8, 0x32, 0x10) : (isXmas ? Color.FromArgb(0x99, 0x1B, 0x1B) : (isAfterburner ? Color.FromArgb(0x00, 0x8C, 0x44) : (isRadeon ? Color.FromArgb(0xBE, 0x12, 0x3C) : Color.FromArgb(0x02, 0x84, 0xC7))));

            using (GraphicsPath bodyShell = CreateRoundedRect(bodyX, bodyY, bodyW, bodyH, cornerR))
            {
                GraphicsState clipState = g.Save();
                g.SetClip(bodyShell);

                // Continuous metallic horizontal sheen across flush walls
                using (LinearGradientBrush wallBrush = new LinearGradientBrush(
                    new PointF(bodyX, bodyY), new PointF(bodyX + bodyW, bodyY), wallEdge, wallEdge))
                {
                    ColorBlend cb = new ColorBlend();
                    cb.Positions = new float[] { 0.0f, 0.08f, 0.18f, 0.50f, 0.82f, 0.92f, 1.0f };
                    cb.Colors = new Color[] { wallEdge, wallSheen, wallMid, wallMid, wallMid, wallSheen, wallEdge };
                    wallBrush.InterpolationColors = cb;
                    g.FillRectangle(wallBrush, bodyX, bodyY, bodyW, bodyH);
                }

                // Vertical overhang shadow on recessed front I/O fascia
                using (LinearGradientBrush fasciaShadow = new LinearGradientBrush(
                    new PointF(0, 346f * s), new PointF(0, 478f * s),
                    Color.FromArgb(isXmas ? 90 : 185, 0x02, 0x06, 0x17),
                    Color.FromArgb(isXmas ? 55 : 140, 0x02, 0x06, 0x17)))
                {
                    ColorBlend sb = new ColorBlend();
                    sb.Positions = new float[] { 0.0f, 0.28f, 0.78f, 1.0f };
                    sb.Colors = new Color[]
                    {
                        Color.FromArgb(isXmas ? 80 : 185, 0x02, 0x06, 0x17),
                        Color.FromArgb(isXmas ? 15 : 38, 0x02, 0x06, 0x17),
                        Color.FromArgb(0, 0x02, 0x06, 0x17),
                        Color.FromArgb(isXmas ? 55 : 140, 0x02, 0x06, 0x17)
                    };
                    fasciaShadow.InterpolationColors = sb;
                    g.FillRectangle(fasciaShadow, bodyX, 346f * s, bodyW, 132f * s);
                }

                // Top Deck Lip Drop Shadow onto Front Fascia
                using (GraphicsPath lipShadow = CreateRoundedRect(bodyX, 24f * s, bodyW, 364f * s, cornerR))
                using (Brush lipShadowBrush = new SolidBrush(Color.FromArgb(165, 0x02, 0x06, 0x17)))
                {
                    g.FillPath(lipShadowBrush, lipShadow);
                }

                // Top Chassis Outer Bezel (EXACT flush bodyX, bodyW, cornerR)
                using (GraphicsPath topBezel = CreateRoundedRect(bodyX, bodyY, bodyW, lidH, cornerR))
                using (LinearGradientBrush bezelBrush = new LinearGradientBrush(
                    new PointF(bodyX, bodyY), new PointF(bodyX, bodyY + lidH), bezelTop, bezelBot))
                {
                    g.FillPath(bezelBrush, topBezel);
                }

                // Inner Dark Slate Frame
                using (GraphicsPath innerFrame = CreateRoundedRect(39f * s, 31f * s, 434f * s, 336f * s, 72f * s))
                using (Brush frameBrush = new SolidBrush(isXmas ? Color.FromArgb(0x1E, 0x29, 0x3B) : Color.FromArgb(0x1E, 0x29, 0x3B)))
                {
                    g.FillPath(frameBrush, innerFrame);
                }

                // Deep Navy Recessed Top Deck
                using (GraphicsPath innerDeck = CreateRoundedRect(51f * s, 43f * s, 410f * s, 312f * s, 62f * s))
                using (Brush deckBrush = new SolidBrush(Color.FromArgb(0x0B, 0x11, 0x20)))
                {
                    g.FillPath(deckBrush, innerDeck);
                }

                g.Restore(clipState);

                // Continuous Unified Outer Chassis Contour
                Color contourCol = isXmas ? Color.FromArgb(190, 0x18, 0x18, 0x1B) : Color.FromArgb(165, 0x64, 0x74, 0x8B);
                using (Pen contourPen = new Pen(contourCol, Math.Max(1.0f, 4f * s)))
                {
                    g.DrawPath(contourPen, bodyShell);
                }
            }

            // Crisp Top Bezel Edge Accent
            using (GraphicsPath topAccent = CreateRoundedRect(28f * s, 20f * s, 456f * s, 358f * s, 82f * s))
            using (Pen accentPen = new Pen(Color.FromArgb(140, bezelTop.R, bezelTop.G, bezelTop.B), Math.Max(0.8f, 2f * s)))
            {
                g.DrawPath(accentPen, topAccent);
            }

            // 3. Front I/O Panel on Extruded Front Face
            float ioY = 430f * s;
            float pwrX = 114f * s;
            Color pwrGlowCol = isStandby ? Color.FromArgb(125, 0xFF, 0x55, 0x22) : (isXmas ? Color.FromArgb(115, 0xDC, 0x26, 0x26) : (isAfterburner ? Color.FromArgb(100, 0x00, 0xE6, 0x76) : Color.FromArgb(115, 0x99, 0x1B, 0x1B)));
            Color pwrCoreCol = isStandby ? Color.FromArgb(0xFF, 0x55, 0x22) : (isXmas ? Color.FromArgb(0xDC, 0x26, 0x26) : (isAfterburner ? Color.FromArgb(0x00, 0xE6, 0x76) : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0xF9, 0x73, 0x16))));
            using (Brush pwrGlow = new SolidBrush(pwrGlowCol))
            using (Brush pwrWhite = new SolidBrush(Color.White))
            using (Brush pwrCore = new SolidBrush(pwrCoreCol))
            {
                float rGlow = 22f * s;
                float rWhite = 17.5f * s;
                float rCore = 13f * s;
                g.FillEllipse(pwrGlow, pwrX - rGlow, ioY - rGlow, rGlow * 2f, rGlow * 2f);
                g.FillEllipse(pwrWhite, pwrX - rWhite, ioY - rWhite, rWhite * 2f, rWhite * 2f);
                g.FillEllipse(pwrCore, pwrX - rCore, ioY - rCore, rCore * 2f, rCore * 2f);
            }

            if (size >= 32)
            {
                using (Brush portBg = new SolidBrush(Color.FromArgb(0x07, 0x0B, 0x14)))
                using (Brush usbBlue = new SolidBrush(Color.FromArgb(0x0E, 0xA5, 0xE9)))
                using (Brush usbCBar = new SolidBrush(Color.FromArgb(180, 0x38, 0xBD, 0xF8)))
                using (Pen portRim = new Pen(Color.FromArgb(0x64, 0x74, 0x8B), Math.Max(0.8f, 3.5f * s)))
                using (Pen ventRim = new Pen(Color.FromArgb(0x33, 0x41, 0x55), Math.Max(0.6f, 1.0f * s)))
                {
                    // Two USB-A ports
                    float[] usbXs = new float[] { 168f * s, 234f * s };
                    for (int u = 0; u < usbXs.Length; u++)
                    {
                        using (GraphicsPath usbBox = CreateRoundedRect(usbXs[u], 418f * s, 52f * s, 23f * s, 4f * s))
                        {
                            g.FillPath(portBg, usbBox);
                            g.FillRectangle(usbBlue, usbXs[u] + 8f * s, 426f * s, 36f * s, 7f * s);
                            g.DrawPath(portRim, usbBox);
                        }
                    }

                    // USB-C port
                    using (GraphicsPath typeC = CreateRoundedRect(304f * s, 419f * s, 40f * s, 21f * s, 10.5f * s))
                    {
                        g.FillPath(portBg, typeC);
                        g.FillRectangle(usbCBar, 313f * s, 427.5f * s, 22f * s, 4f * s);
                        g.DrawPath(portRim, typeC);
                    }

                    // 4 right-side intake vent slots
                    for (int v = 0; v < 4; v++)
                    {
                        float vx = (364f + v * 15f) * s;
                        using (GraphicsPath slot = CreateRoundedRect(vx, 417f * s, 6f * s, 25f * s, 3f * s))
                        {
                            g.FillPath(portBg, slot);
                            g.DrawPath(ventRim, slot);
                        }
                    }
                }
            }

            // 4. Segmented 3-Zone Thermal Gauge Arc & Tick Marks (Center 256, 180, r=126)
            float cx = 256f * s;
            float cy = 180f * s;
            DrawThermalGaugeArc(g, cx, cy, 126f * s, Math.Max(1.8f, 23f * s), size >= 48);

            // 5. Inner Fan Housing Ring (always part of static chassis) + Optional Rotating Impeller
            float fanR = 85f * s;
            using (Brush ringFill = new SolidBrush(Color.FromArgb(0x0B, 0x11, 0x20)))
            using (Pen ringPen = new Pen(Color.FromArgb(0x64, 0x74, 0x8B), Math.Max(1.2f, 9.5f * s)))
            {
                g.FillEllipse(ringFill, cx - fanR, cy - fanR, fanR * 2f, fanR * 2f);
                g.DrawEllipse(ringPen, cx - fanR, cy - fanR, fanR * 2f, fanR * 2f);
            }

            if (drawImpeller)
            {
                Color bladeC1 = isStandby ? Color.FromArgb(0xF4, 0xF4, 0xF5) : (isXmas ? Color.White : (isAfterburner ? Color.FromArgb(0xD1, 0xFA, 0xE5) : (isRadeon ? Color.FromArgb(0xFF, 0xE4, 0xE6) : Color.FromArgb(0xBA, 0xE6, 0xFD))));
                Color bladeC2 = isStandby ? Color.FromArgb(0x9C, 0xA3, 0xAF) : (isXmas ? Color.FromArgb(0xE2, 0xE8, 0xF0) : (isAfterburner ? Color.FromArgb(0x34, 0xD3, 0x99) : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0x38, 0xBD, 0xF8))));
                Color hubRingCol = isStandby ? Color.FromArgb(0xFF, 0x55, 0x22) : (isXmas ? Color.FromArgb(0xDC, 0x26, 0x26) : (isAfterburner ? Color.FromArgb(0x00, 0xE6, 0x76) : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0xE2, 0xE8, 0xF0))));
                DrawImpellerBladesAndHub(g, cx, cy, fanR, 6, bladeC1, bladeC2, hubRingCol, fanAngleDeg);
            }

            if (isXmas && size >= 48)
            {
                Win11VisualStyle.DrawSnowflake(g, size * 0.19f, size * 0.17f, size * 0.055f, Color.FromArgb(215, 255, 255, 255), Math.Max(1.0f, size * 0.011f));
                Win11VisualStyle.DrawSnowflake(g, size * 0.81f, size * 0.17f, size * 0.055f, Color.FromArgb(220, 0xEF, 0x44, 0x44), Math.Max(1.0f, size * 0.011f));
            }

            // 6. Full-Crimson 5-Point Fan-Curve MFC Badge (Variant A — sized for crisp legibility at 84px header & taskbar scale)
            DrawMfcCurveBadge(g, 84f * s, 263f * s, 344f * s, 92f * s, size);
        }

        /// <summary>
        /// Concept 2: 3D Isometric Cube Mini PC
        /// </summary>
        private static void RenderConceptIsometric3D(Graphics g, int size, float fanAngleDeg, bool drawImpeller)
        {
            float frontX = size * 0.06f;
            float frontY = size * 0.05f;
            float boxW = size * 0.80f;
            float boxH = size * 0.72f;
            float depthX = size * 0.08f;
            float depthY = size * 0.16f;
            float cornerR = size * 0.14f;

            using (GraphicsPath extruded = CreateRoundedRect(frontX + depthX, frontY + depthY, boxW, boxH, cornerR))
            using (LinearGradientBrush extGrad = new LinearGradientBrush(
                new PointF(frontX, frontY + depthY), new PointF(frontX + boxW + depthX, frontY + boxH + depthY),
                Color.FromArgb(0x0F, 0x17, 0x2A),
                Color.FromArgb(0x05, 0x08, 0x11)))
            {
                g.FillPath(extGrad, extruded);
                using (Pen extRim = new Pen(Color.FromArgb(0xEA, 0x58, 0x0C), Math.Max(1.2f, size * 0.022f)))
                {
                    g.DrawPath(extRim, extruded);
                }
            }

            if (size >= 48)
            {
                using (Pen louverPen = new Pen(Color.FromArgb(0x33, 0x41, 0x55), Math.Max(1f, size * 0.015f)))
                {
                    for (int i = 0; i < 6; i++)
                    {
                        float ly = size * (0.26f + i * 0.075f);
                        g.DrawLine(louverPen, frontX + boxW + size * 0.015f, ly, frontX + boxW + depthX - size * 0.015f, ly + size * 0.03f);
                    }
                }
            }

            using (GraphicsPath topDeck = CreateRoundedRect(frontX, frontY, boxW, boxH, cornerR))
            using (LinearGradientBrush deckGrad = new LinearGradientBrush(
                new PointF(frontX, frontY), new PointF(frontX + boxW, frontY + boxH),
                Color.FromArgb(0x1E, 0x29, 0x3B),
                Color.FromArgb(0x0B, 0x0F, 0x19)))
            {
                g.FillPath(deckGrad, topDeck);
                using (Pen deckRim = new Pen(Color.FromArgb(0x38, 0xBD, 0xF8), Math.Max(1.5f, size * 0.028f)))
                {
                    g.DrawPath(deckRim, topDeck);
                }
            }

            float cx = frontX + boxW * 0.50f;
            float cy = frontY + boxH * 0.43f;
            DrawThermalGaugeArc(g, cx, cy, size * 0.24f, Math.Max(2f, size * 0.046f), size >= 48);
            if (drawImpeller)
            {
                DrawImpellerBladesAndHub(g, cx, cy, size * 0.155f, 6,
                    Color.FromArgb(0xBA, 0xE6, 0xFD),
                    Color.FromArgb(0x38, 0xBD, 0xF8),
                    Color.FromArgb(0xE2, 0xE8, 0xF0),
                    fanAngleDeg);
            }

            DrawMfcCurveBadge(g, cx - size * 0.28f, frontY + boxH * 0.72f, size * 0.56f, size * 0.155f, size);
        }

        /// <summary>
        /// Concept 3: 3D Glass-Top Mini PC with Underglow Ring
        /// </summary>
        private static void RenderConceptGlassDeck3D(Graphics g, int size, float fanAngleDeg, bool drawImpeller)
        {
            float basePad = size * 0.05f;
            float baseW = size * 0.90f;
            float baseH = size * 0.90f;
            using (GraphicsPath basePlinth = CreateRoundedRect(basePad, basePad + size * 0.03f, baseW, baseH - size * 0.03f, size * 0.18f))
            using (LinearGradientBrush baseGrad = new LinearGradientBrush(
                new PointF(0, 0), new PointF(0, size),
                Color.FromArgb(0x33, 0x41, 0x55),
                Color.FromArgb(0x09, 0x0D, 0x16)))
            {
                g.FillPath(baseGrad, basePlinth);
                using (Pen glowRim = new Pen(Color.FromArgb(0xF9, 0x73, 0x16), Math.Max(1.5f, size * 0.025f)))
                {
                    g.DrawPath(glowRim, basePlinth);
                }
            }

            float lidPad = size * 0.10f;
            float lidW = size * 0.80f;
            float lidH = size * 0.74f;
            using (GraphicsPath glassLid = CreateRoundedRect(lidPad, size * 0.055f, lidW, lidH, size * 0.15f))
            using (LinearGradientBrush lidGrad = new LinearGradientBrush(
                new PointF(lidPad, size * 0.05f), new PointF(lidPad + lidW, size * 0.80f),
                Color.FromArgb(0x16, 0x20, 0x33),
                Color.FromArgb(0x0A, 0x0E, 0x17)))
            {
                g.FillPath(lidGrad, glassLid);
                using (Pen cyanRim = new Pen(Color.FromArgb(0x38, 0xBD, 0xF8), Math.Max(1.5f, size * 0.026f)))
                {
                    g.DrawPath(cyanRim, glassLid);
                }
            }

            float cx = size * 0.50f;
            float cy = size * 0.365f;
            DrawThermalGaugeArc(g, cx, cy, size * 0.245f, Math.Max(2f, size * 0.048f), size >= 48);
            if (drawImpeller)
            {
                DrawImpellerBladesAndHub(g, cx, cy, size * 0.155f, 6,
                    Color.FromArgb(0xBA, 0xE6, 0xFD),
                    Color.FromArgb(0x38, 0xBD, 0xF8),
                    Color.FromArgb(0xE2, 0xE8, 0xF0),
                    fanAngleDeg);
            }

            DrawMfcCurveBadge(g, size * 0.20f, size * 0.575f, size * 0.60f, size * 0.16f, size);
        }

        private static void DrawThermalGaugeArc(Graphics g, float cx, float cy, float arcR, float arcW, bool drawTicks)
        {
            RectangleF arcRect = new RectangleF(cx - arcR, cy - arcR, arcR * 2f, arcR * 2f);

            if (drawTicks)
            {
                using (Pen tickPen = new Pen(Color.FromArgb(0x64, 0x74, 0x8B), Math.Max(1.0f, arcW * 0.26f)))
                {
                    for (int deg = 135; deg <= 405; deg += 45)
                    {
                        double rad = deg * Math.PI / 180.0;
                        float r1 = arcR - arcW * 0.92f;
                        float r2 = arcR - arcW * 0.22f;
                        g.DrawLine(tickPen,
                            cx + (float)(Math.Cos(rad) * r1),
                            cy + (float)(Math.Sin(rad) * r1),
                            cx + (float)(Math.Cos(rad) * r2),
                            cy + (float)(Math.Sin(rad) * r2));
                    }
                }
            }

            using (Pen pCool = new Pen(Color.FromArgb(0x38, 0xBD, 0xF8), arcW))
            using (Pen pMid  = new Pen(Color.FromArgb(0x34, 0xD3, 0x99), arcW))
            using (Pen pHot  = new Pen(Color.FromArgb(0xF9, 0x73, 0x16), arcW))
            {
                pCool.StartCap = LineCap.Flat;
                pCool.EndCap = LineCap.Flat;
                pMid.StartCap = LineCap.Flat;
                pMid.EndCap = LineCap.Flat;
                pHot.StartCap = LineCap.Flat;
                pHot.EndCap = LineCap.Flat;

                g.DrawArc(pCool, arcRect, 135f, 90f);
                g.DrawArc(pMid,  arcRect, 225f, 90f);
                g.DrawArc(pHot,  arcRect, 315f, 90f);
            }

            // Rounded outer endpoints only (135 deg cyan, 45 deg orange)
            float capR = arcW * 0.5f;
            float dx = (float)(Math.Cos(135.0 * Math.PI / 180.0) * arcR);
            float dy = (float)(Math.Sin(135.0 * Math.PI / 180.0) * arcR);
            using (Brush coolCap = new SolidBrush(Color.FromArgb(0x38, 0xBD, 0xF8)))
            using (Brush hotCap = new SolidBrush(Color.FromArgb(0xF9, 0x73, 0x16)))
            {
                g.FillEllipse(coolCap, cx + dx - capR, cy + dy - capR, capR * 2f, capR * 2f);
                g.FillEllipse(hotCap, cx - dx - capR, cy + dy - capR, capR * 2f, capR * 2f);
            }
        }

        /// <summary>
        /// Draws the Variant A full-crimson MFC pill badge featuring a recessed smooth
        /// 5-point fan curve chart on the left and bold "MFC" typography on the right.
        /// </summary>
        private static void DrawMfcCurveBadge(Graphics g, float x, float y, float w, float h, int iconSize)
        {
            float r = Math.Max(2f, h * 0.31f);

            // Subtle drop shadow under pill
            using (GraphicsPath sh = CreateRoundedRect(x, y + h * 0.08f, w, h, r))
            using (Brush sb = new SolidBrush(Color.FromArgb(135, 0, 0, 0)))
            {
                g.FillPath(sb, sh);
            }

            using (GraphicsPath badge = CreateRoundedRect(x, y, w, h, r))
            using (LinearGradientBrush crimsonBg = new LinearGradientBrush(
                new PointF(x, y), new PointF(x + w, y + h),
                Color.FromArgb(0xF9, 0x48, 0x28),
                Color.FromArgb(0x99, 0x1B, 0x1B)))
            {
                ColorBlend cb = new ColorBlend();
                cb.Positions = new float[] { 0.0f, 0.48f, 1.0f };
                cb.Colors = new Color[]
                {
                    Color.FromArgb(0xF9, 0x48, 0x28),
                    Color.FromArgb(0xDC, 0x26, 0x26),
                    Color.FromArgb(0x99, 0x1B, 0x1B)
                };
                crimsonBg.InterpolationColors = cb;
                g.FillPath(crimsonBg, badge);

                // Subtle inner glass top highlight
                if (iconSize >= 32)
                {
                    using (GraphicsPath sheen = CreateRoundedRect(x + w * 0.02f, y + h * 0.06f, w * 0.96f, h * 0.36f, r * 0.7f))
                    using (Brush sheenBrush = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                    {
                        g.FillPath(sheenBrush, sheen);
                    }
                }

                // Recessed mini 5-point fan curve window on left
                float chartX = x + w * 0.042f;
                float chartY = y + h * 0.135f;
                float chartW = w * 0.355f;
                float chartH = h * 0.730f;
                float chartR = Math.Max(1.5f, h * 0.155f);

                using (GraphicsPath chartBox = CreateRoundedRect(chartX, chartY, chartW, chartH, chartR))
                using (Brush chartBg = new SolidBrush(Color.FromArgb(98, 0x45, 0x0A, 0x0A)))
                using (Pen chartRim = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(0.6f, iconSize * 0.003f)))
                {
                    g.FillPath(chartBg, chartBox);
                    if (iconSize >= 32)
                    {
                        g.DrawPath(chartRim, chartBox);
                    }
                }

                // Faint chart horizontal gridlines
                if (iconSize >= 48)
                {
                    using (Pen gridPen = new Pen(Color.FromArgb(36, 255, 255, 255), Math.Max(0.5f, iconSize * 0.002f)))
                    {
                        for (int gi = 1; gi <= 3; gi++)
                        {
                            float gy = chartY + chartH * (gi * 0.25f);
                            g.DrawLine(gridPen, chartX + chartW * 0.07f, gy, chartX + chartW * 0.93f, gy);
                        }
                    }
                }

                // 5-point smooth fan curve coordinates inside chartBox
                PointF[] curvePts = new PointF[]
                {
                    new PointF(chartX + chartW * 0.09f, chartY + chartH * 0.77f),
                    new PointF(chartX + chartW * 0.28f, chartY + chartH * 0.70f),
                    new PointF(chartX + chartW * 0.50f, chartY + chartH * 0.43f),
                    new PointF(chartX + chartW * 0.72f, chartY + chartH * 0.19f),
                    new PointF(chartX + chartW * 0.91f, chartY + chartH * 0.15f)
                };

                // Translucent white area fill under curve
                if (iconSize >= 32)
                {
                    using (GraphicsPath fillPath = new GraphicsPath())
                    {
                        fillPath.AddCurve(curvePts, 0.45f);
                        fillPath.AddLine(curvePts[4], new PointF(curvePts[4].X, chartY + chartH * 0.88f));
                        fillPath.AddLine(new PointF(curvePts[4].X, chartY + chartH * 0.88f), new PointF(curvePts[0].X, chartY + chartH * 0.88f));
                        fillPath.CloseFigure();
                        using (LinearGradientBrush areaBrush = new LinearGradientBrush(
                            new PointF(chartX, chartY), new PointF(chartX, chartY + chartH),
                            Color.FromArgb(82, 255, 255, 255),
                            Color.FromArgb(6, 255, 255, 255)))
                        {
                            g.FillPath(areaBrush, fillPath);
                        }
                    }
                }

                // Smooth white curve stroke
                using (Pen curvePen = new Pen(Color.White, Math.Max(1.0f, h * 0.052f)))
                {
                    curvePen.StartCap = LineCap.Round;
                    curvePen.EndCap = LineCap.Round;
                    curvePen.LineJoin = LineJoin.Round;
                    g.DrawCurve(curvePen, curvePts, 0.45f);
                }

                // 5 crisp white control point dots
                if (iconSize >= 32)
                {
                    float dotR = Math.Max(1.0f, h * 0.050f);
                    using (Brush dotBrush = new SolidBrush(Color.White))
                    using (Pen dotRim = new Pen(Color.FromArgb(0x99, 0x1B, 0x1B), Math.Max(0.6f, h * 0.018f)))
                    {
                        for (int pi = 0; pi < curvePts.Length; pi++)
                        {
                            g.FillEllipse(dotBrush, curvePts[pi].X - dotR, curvePts[pi].Y - dotR, dotR * 2f, dotR * 2f);
                            if (iconSize >= 64)
                            {
                                g.DrawEllipse(dotRim, curvePts[pi].X - dotR, curvePts[pi].Y - dotR, dotR * 2f, dotR * 2f);
                            }
                        }
                    }
                }

                // Bold "MFC" wordmark on right
                RectangleF textRect = new RectangleF(x + w * 0.405f, y - h * 0.02f, w * 0.565f, h * 1.06f);
                float fontPx = Math.Max(7.0f, h * 0.62f);
                using (Font mfcFont = new Font("Segoe UI", fontPx, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush textBrush = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    FormatFlags = StringFormatFlags.NoWrap
                })
                {
                    g.DrawString("MFC", mfcFont, textBrush, textRect, sf);
                }

                // Crisp light-silver pill border
                using (Pen borderPen = new Pen(Color.FromArgb(0xE2, 0xE8, 0xF0), Math.Max(1.0f, iconSize * 0.015f)))
                {
                    g.DrawPath(borderPen, badge);
                }
            }
        }

        private static void DrawImpellerBladesAndHub(Graphics g, float cx, float cy, float radius, int blades, Color c1, Color c2, Color hubRingCol, float startDeg)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(startDeg);

            float step = 360f / blades;
            float u = radius / 85f; // Matches 512px SVG fan unit space (radius = 85)

            for (int i = 0; i < blades; i++)
            {
                using (GraphicsPath blade = new GraphicsPath())
                {
                    blade.AddBezier(
                        new PointF(-8f * u, -17f * u),
                        new PointF(-19f * u, -44f * u),
                        new PointF(-4f * u, -71f * u),
                        new PointF(23f * u, -67f * u));
                    blade.AddBezier(
                        new PointF(23f * u, -67f * u),
                        new PointF(31f * u, -42f * u),
                        new PointF(17f * u, -19f * u),
                        new PointF(4f * u, -11f * u));
                    blade.CloseFigure();

                    using (LinearGradientBrush bb = new LinearGradientBrush(
                        new PointF(-20f * u, -70f * u), new PointF(30f * u, -10f * u), c1, c2))
                    {
                        g.FillPath(bb, blade);
                    }
                }
                g.RotateTransform(step);
            }
            g.Restore(st);

            float hubR = 23f * u;
            using (Brush hubBrush = new SolidBrush(Color.FromArgb(0x1E, 0x29, 0x3B)))
            using (Pen hubPen = new Pen(hubRingCol, Math.Max(1.2f, 7f * u)))
            {
                g.FillEllipse(hubBrush, cx - hubR, cy - hubR, hubR * 2f, hubR * 2f);
                g.DrawEllipse(hubPen, cx - hubR, cy - hubR, hubR * 2f, hubR * 2f);
            }
        }

        private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float d = r * 2f;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void WriteMultiResIco(string icoPath, int conceptId)
        {
            int[] sizes = new int[] { 256, 64, 48, 32, 16 };
            List<byte[]> pngPayloads = new List<byte[]>();

            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bmp = RenderConcept(conceptId, sizes[i]))
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngPayloads.Add(ms.ToArray());
                }
            }

            using (FileStream fs = new FileStream(icoPath, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0); // Reserved
                bw.Write((ushort)1); // Type 1 = ICO
                bw.Write((ushort)sizes.Length);

                int offset = 6 + (16 * sizes.Length);
                for (int i = 0; i < sizes.Length; i++)
                {
                    int sz = sizes[i];
                    byte[] data = pngPayloads[i];
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)data.Length);
                    bw.Write((uint)offset);
                    offset += data.Length;
                }

                for (int i = 0; i < pngPayloads.Count; i++)
                {
                    bw.Write(pngPayloads[i]);
                }
            }
        }

        public static void WriteConceptShowcasePng(string pngPath)
        {
            int w = 960;
            int h = 360;
            using (Bitmap sheet = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.FromArgb(0x0F, 0x17, 0x2A));

                string[] titles = new string[]
                {
                    "Option 1: Solid 3D Mini PC",
                    "Option 2: 3D Isometric Cube PC",
                    "Option 3: 3D Glass-Top Plinth PC"
                };
                string[] descs = new string[]
                {
                    "Flush 3D Chassis, Thermal Gauge, 6-Blade Fan & 5-Point Curve MFC Pill",
                    "3D Extruded Side Louvers, Thermal Gauge, Cyan Fan & MFC Curve Badge",
                    "3D Orange Underglow Plinth, Thermal Gauge, Cyan Fan & MFC Curve Badge"
                };

                using (Font fTitle = new Font("Segoe UI", 12.5f, FontStyle.Bold))
                using (Font fDesc  = new Font("Segoe UI", 9.25f, FontStyle.Regular))
                using (Brush bTitle = new SolidBrush(Color.White))
                using (Brush bDesc  = new SolidBrush(Color.FromArgb(0x94, 0xA3, 0xB8)))
                using (Brush bCard  = new SolidBrush(Color.FromArgb(0x1E, 0x29, 0x3B)))
                using (Pen pBorder  = new Pen(Color.FromArgb(0x33, 0x41, 0x55), 1.5f))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
                {
                    for (int i = 0; i < 3; i++)
                    {
                        int cardX = 24 + i * 310;
                        int cardY = 20;
                        int cardW = 292;
                        int cardH = 320;
                        using (GraphicsPath cp = CreateRoundedRect(cardX, cardY, cardW, cardH, 16f))
                        {
                            g.FillPath(bCard, cp);
                            g.DrawPath(pBorder, cp);
                        }

                        using (Bitmap iconBmp = RenderConcept(i + 1, 184))
                        {
                            g.DrawImage(iconBmp, cardX + (cardW - 184) / 2, cardY + 22, 184, 184);
                        }

                        g.DrawString(titles[i], fTitle, bTitle, new RectangleF(cardX + 8, cardY + 222, cardW - 16, 28), sf);
                        g.DrawString(descs[i], fDesc, bDesc, new RectangleF(cardX + 12, cardY + 254, cardW - 24, 48), sf);
                    }
                }

                sheet.Save(pngPath, ImageFormat.Png);
            }
        }
    }

}
