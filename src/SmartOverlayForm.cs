using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GeminiWallpaperCompanion
{
    internal sealed class DibSurface : IDisposable
    {
        public IntPtr Hdc { get; private set; }
        public IntPtr HBitmap { get; private set; }
        public IntPtr OldObj { get; private set; }
        public IntPtr BitsPtr { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        public bool EnsureSize(int width, int height)
        {
            if (width < 1) width = 1;
            if (height < 1) height = 1;

            if (Hdc != IntPtr.Zero && HBitmap != IntPtr.Zero && Width == width && Height == height)
            {
                return true;
            }

            ReleaseSurface();

            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                Hdc = NativeMethods.CreateCompatibleDC(screenDc);
                if (Hdc == IntPtr.Zero)
                {
                    return false;
                }

                NativeMethods.BITMAPINFO bmi = new NativeMethods.BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = width;
                bmi.bmiHeader.biHeight = -height; // Top-down DIB
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = NativeMethods.BI_RGB;

                IntPtr bits;
                HBitmap = NativeMethods.CreateDIBSection(Hdc, ref bmi, NativeMethods.DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
                if (HBitmap == IntPtr.Zero || bits == IntPtr.Zero)
                {
                    ReleaseSurface();
                    return false;
                }

                BitsPtr = bits;
                OldObj = NativeMethods.SelectObject(Hdc, HBitmap);
                Width = width;
                Height = height;
                return true;
            }
            finally
            {
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void ReleaseSurface()
        {
            if (Hdc != IntPtr.Zero && OldObj != IntPtr.Zero)
            {
                NativeMethods.SelectObject(Hdc, OldObj);
                OldObj = IntPtr.Zero;
            }
            if (HBitmap != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(HBitmap);
                HBitmap = IntPtr.Zero;
            }
            if (Hdc != IntPtr.Zero)
            {
                NativeMethods.DeleteDC(Hdc);
                Hdc = IntPtr.Zero;
            }
            BitsPtr = IntPtr.Zero;
            Width = 0;
            Height = 0;
        }

        public void Dispose()
        {
            ReleaseSurface();
        }
    }

    internal sealed class SmartOverlayForm : Form
    {
        private readonly DibSurface _overlayDib = new DibSurface();
        private readonly DibSurface _probeDib = new DibSurface();

        private byte[] _wallpaperBgr;
        private int _wallpaperWidth;
        private int _wallpaperHeight;
        private int _wallpaperVersion = -1;

        private int _detectedSidebarX = 0;
        private Rectangle _detectedInputRect = Rectangle.Empty;
        private int _pendingSidebarX = -1;
        private int _pendingSidebarCount = 0;
        private Rectangle _pendingInputRect = Rectangle.Empty;
        private int _pendingInputCount = 0;

        private int _lastRenderVersion = -1;
        private int _lastStrength = -1;
        private int _lastContrastGuard = -1;
        private int _lastSidebarOpacity = -1;
        private int _lastInputBoxOpacity = -1;
        private int _lastSidebarX = -1;
        private Rectangle _lastInputRect = Rectangle.Empty;
        private int _lastDwmW = -1;
        private int _lastDwmH = -1;
        private bool? _lastMaximized;

        public int RenderCount { get; private set; }
        public int FastResizeCount { get; private set; }

        public SmartOverlayForm()
        {
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1, 1);
            Location = new Point(-32000, -32000);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED |
                              NativeMethods.WS_EX_TOOLWINDOW |
                              NativeMethods.WS_EX_NOACTIVATE |
                              NativeMethods.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(NativeMethods.MA_NOACTIVATE);
                return;
            }
            if (m.Msg == NativeMethods.WM_NCHITTEST)
            {
                m.Result = new IntPtr(NativeMethods.HTTRANSPARENT);
                return;
            }
            base.WndProc(ref m);
        }

        public void SetDetectedRegionsForTest(int sidebarX, Rectangle inputRect)
        {
            _detectedSidebarX = sidebarX;
            _detectedInputRect = inputRect;
        }

        public static unsafe void DetectRegionsFromBgraBufferForTest(byte[] bgra, int width, int height, out int sidebarX, out Rectangle inputRect)
        {
            sidebarX = 0;
            inputRect = Rectangle.Empty;
            if (bgra == null || bgra.Length < width * height * 4)
            {
                return;
            }
            fixed (byte* ptr = bgra)
            {
                DetectRegionsFromBuffer(ptr, null, width, height, out sidebarX, out inputRect);
            }
        }

        private static unsafe void RecoverGeminiPixel(byte* screenBase, byte* overlayBase, int idx, out int r, out int g, out int b)
        {
            if (overlayBase == null)
            {
                b = screenBase[idx];
                g = screenBase[idx + 1];
                r = screenBase[idx + 2];
                return;
            }
            int ob = overlayBase[idx];
            int og = overlayBase[idx + 1];
            int or_ = overlayBase[idx + 2];
            int oa = overlayBase[idx + 3];
            int denom = 255 - oa;
            if (denom < 1) denom = 1;

            b = ((screenBase[idx] - ob) * 255) / denom;
            g = ((screenBase[idx + 1] - og) * 255) / denom;
            r = ((screenBase[idx + 2] - or_) * 255) / denom;
            if (r < 0) r = 0; else if (r > 255) r = 255;
            if (g < 0) g = 0; else if (g > 255) g = 255;
            if (b < 0) b = 0; else if (b > 255) b = 255;
        }

        private static unsafe bool IsInputBoxPixel(byte* screenBase, byte* overlayBase, int idx)
        {
            int r, g, b;
            RecoverGeminiPixel(screenBase, overlayBase, idx, out r, out g, out b);
            return r >= 25 && r <= 39 &&
                   g >= 25 && g <= 39 &&
                   b >= 25 && b <= 39 &&
                   Math.Abs(r - b) <= 5 &&
                   Math.Abs(g - r) <= 5;
        }

        private static unsafe int ScanInputBoxEdge(
            byte* screenBase,
            byte* overlayBase,
            int rowOffset,
            int startX,
            int limitX,
            int step)
        {
            int edgeX = startX;
            bool inGap = false;
            int gap = 0;
            int runAfterGap = 0;

            for (int x = startX; step < 0 ? x >= limitX : x < limitX; x += step)
            {
                if (IsInputBoxPixel(screenBase, overlayBase, rowOffset + x * 4))
                {
                    if (!inGap)
                    {
                        edgeX = x;
                    }
                    else
                    {
                        runAfterGap++;
                        if (runAfterGap >= 6)
                        {
                            edgeX = x;
                            inGap = false;
                            gap = 0;
                            runAfterGap = 0;
                        }
                    }
                }
                else
                {
                    if (!inGap)
                    {
                        inGap = true;
                        gap = 1;
                        runAfterGap = 0;
                    }
                    else
                    {
                        gap += runAfterGap + 1;
                        runAfterGap = 0;
                    }
                    if (gap > 48)
                    {
                        break;
                    }
                }
            }

            return edgeX;
        }

        private static unsafe bool IsSideOccluded(
            byte* screenBase,
            byte* overlayBase,
            int stride,
            int width,
            int edgeX,
            int step,
            int yMin,
            int yMax)
        {
            if (screenBase == null || width <= 0 || yMax < yMin)
            {
                return false;
            }

            int[] offsets = new int[] { 3, 6, 9, 12, 15 };
            int ySpan = yMax - yMin;
            int occludedCount = 0;

            for (int r = 0; r < 5; r++)
            {
                int py = ySpan > 0 ? yMin + (ySpan * r) / 4 : yMin;
                int rowOff = py * stride;
                for (int c = 0; c < offsets.Length; c++)
                {
                    int px = edgeX + step * offsets[c];
                    if (px < 0) px = 0;
                    if (px >= width) px = width - 1;

                    int idx = rowOff + px * 4;
                    int cr, cg, b;
                    RecoverGeminiPixel(screenBase, overlayBase, idx, out cr, out cg, out b);

                    if (cr > 26 || cg > 26 || b > 26 || Math.Abs(cr - b) > 6 || Math.Abs(cg - cr) > 6)
                    {
                        occludedCount++;
                    }
                }
            }

            return occludedCount >= 12;
        }

        private static unsafe void DetectRegionsFromBuffer(
            byte* screenBase,
            byte* overlayBase,
            int width,
            int height,
            out int sidebarX,
            out Rectangle inputRect)
        {
            sidebarX = 0;
            inputRect = Rectangle.Empty;
            if (screenBase == null || width < 120 || height < 120)
            {
                return;
            }

            // 1. Detect left sidebar boundary (#1F1F1F ~ 25..38)
            int maxScanX = width / 2;
            if (maxScanX > 520) maxScanX = 520;
            int yStart = (height * 10) / 100;
            int yEnd = (height * 92) / 100;
            int ySpan = yEnd - yStart;
            if (ySpan >= 24)
            {
                int[] sampleYs = new int[24];
                for (int i = 0; i < 24; i++)
                {
                    sampleYs[i] = yStart + (ySpan * i) / 23;
                }

                int stride = width * 4;
                bool foundLeft = false;
                int lastSidebarX = 0;
                int gap = 0;

                for (int x = 4; x < maxScanX; x++)
                {
                    int hits = 0;
                    int pxOff = x * 4;
                    for (int i = 0; i < 24; i++)
                    {
                        int idx = sampleYs[i] * stride + pxOff;
                        int r, g, b;
                        RecoverGeminiPixel(screenBase, overlayBase, idx, out r, out g, out b);

                        if (r >= 25 && r <= 38 &&
                            g >= 25 && g <= 38 &&
                            b >= 25 && b <= 38 &&
                            Math.Abs(r - b) <= 4 &&
                            Math.Abs(g - r) <= 4)
                        {
                            hits++;
                        }
                    }

                    if (hits >= 11)
                    {
                        if (!foundLeft)
                        {
                            if (x <= 36)
                            {
                                foundLeft = true;
                                lastSidebarX = x;
                                gap = 0;
                            }
                            else
                            {
                                break;
                            }
                        }
                        else
                        {
                            lastSidebarX = x;
                            gap = 0;
                        }
                    }
                    else
                    {
                        if (!foundLeft)
                        {
                            if (x >= 36) break;
                        }
                        else
                        {
                            gap++;
                            if (gap > 16) break;
                        }
                    }
                }

                if (foundLeft && lastSidebarX >= 40)
                {
                    sidebarX = lastSidebarX + 1;
                }
            }

            // 2. Detect rounded input box (#1E1F21 ~ 25..39) centered in workspace (x >= sidebarX)
            int workW = width - sidebarX;
            if (workW >= 240)
            {
                int cx = sidebarX + workW / 2;
                int stride = width * 4;
                int scanTop = (height * 28) / 100;
                int scanBot = (height * 97) / 100;

                int bestTop = -1;
                int bestBot = -1;

                int curTop = -1;
                int curBot = -1;
                int gapY = 0;

                int probeHalfSpan = Math.Min(220, (workW * 30) / 100);
                int[] vProbeXs = new int[9];
                for (int k = 0; k < 9; k++)
                {
                    int px = (cx - probeHalfSpan) + (probeHalfSpan * 2 * k) / 8;
                    if (px < sidebarX + 12) px = sidebarX + 12;
                    if (px > width - 12) px = width - 12;
                    vProbeXs[k] = px;
                }

                for (int y = scanTop; y < scanBot; y++)
                {
                    int hits = 0;
                    int rowOff = y * stride;
                    for (int k = 0; k < 9; k++)
                    {
                        int px = vProbeXs[k];
                        if (px < sidebarX || px >= width) continue;
                        if (IsInputBoxPixel(screenBase, overlayBase, rowOff + px * 4))
                        {
                            hits++;
                        }
                    }

                    if (hits >= 3)
                    {
                        if (curTop < 0) curTop = y;
                        curBot = y;
                        gapY = 0;
                    }
                    else if (curTop >= 0)
                    {
                        gapY++;
                        if (gapY > 6)
                        {
                            int len = curBot - curTop + 1;
                            if (len >= 55 && len <= 280)
                            {
                                bestTop = curTop;
                                bestBot = curBot;
                            }
                            curTop = -1;
                            curBot = -1;
                            gapY = 0;
                        }
                    }
                }

                if (curTop >= 0)
                {
                    int len = curBot - curTop + 1;
                    if (len >= 55 && len <= 280)
                    {
                        bestTop = curTop;
                        bestBot = curBot;
                    }
                }

                if (bestTop >= 0)
                {
                    int boxH = bestBot - bestTop + 1;
                    int cornerInset = Math.Max(4, Math.Min((boxH * 22) / 100, (boxH - 1) / 2));
                    int yMin = bestTop + cornerInset;
                    int yMax = bestBot - cornerInset;
                    int ySpanH = yMax - yMin;

                    int[] rowLefts = new int[7];
                    int[] rowRights = new int[7];
                    for (int rIdx = 0; rIdx < 7; rIdx++)
                    {
                        int py = ySpanH > 0 ? yMin + (ySpanH * rIdx) / 6 : yMin;
                        int rowOff = py * stride;
                        rowLefts[rIdx] = ScanInputBoxEdge(screenBase, overlayBase, rowOff, cx, sidebarX + 8, -1);
                        rowRights[rIdx] = ScanInputBoxEdge(screenBase, overlayBase, rowOff, cx, width - 8, 1);
                    }

                    Array.Sort(rowLefts);
                    Array.Sort(rowRights);
                    int boxLeft = rowLefts[3];
                    int boxRight = rowRights[3];

                    // Horizontal symmetry guard around workspace center cx only when the shorter side is actually occluded
                    int leftHalf = cx - boxLeft;
                    int rightHalf = boxRight - cx;
                    if (Math.Abs(leftHalf - rightHalf) > 24)
                    {
                        if (rightHalf < leftHalf && IsSideOccluded(screenBase, overlayBase, stride, width, boxRight, 1, yMin, yMax))
                        {
                            boxRight = cx + leftHalf;
                            if (boxRight > width - 12) boxRight = width - 12;
                        }
                        else if (leftHalf < rightHalf && IsSideOccluded(screenBase, overlayBase, stride, width, boxLeft, -1, yMin, yMax))
                        {
                            boxLeft = cx - rightHalf;
                            if (boxLeft < sidebarX + 12) boxLeft = sidebarX + 12;
                        }
                    }

                    int boxW = boxRight - boxLeft + 1;
                    if (boxW >= 220)
                    {
                        inputRect = new Rectangle(boxLeft, bestTop, boxW, bestBot - bestTop + 1);
                    }
                }
            }
        }

        public unsafe bool ProbeRegionsFromDesktop(IntPtr targetHwnd, NativeMethods.RECT dwmRect)
        {
            if (targetHwnd == IntPtr.Zero || NativeMethods.GetForegroundWindow() != targetHwnd)
            {
                _probeDib.Dispose();
                return false;
            }
            int w = dwmRect.Width;
            int h = dwmRect.Height;
            if (w < 120 || h < 120 || _overlayDib.BitsPtr == IntPtr.Zero || _overlayDib.Width != w || _overlayDib.Height != h)
            {
                return false;
            }
            if (!_probeDib.EnsureSize(w, h))
            {
                return false;
            }

            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                return false;
            }
            bool copied;
            try
            {
                copied = NativeMethods.BitBlt(_probeDib.Hdc, 0, 0, w, h, screenDc, dwmRect.Left, dwmRect.Top, NativeMethods.SRCCOPY);
            }
            finally
            {
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }

            if (!copied || _probeDib.BitsPtr == IntPtr.Zero)
            {
                return false;
            }

            int nextSide;
            Rectangle nextInput;
            DetectRegionsFromBuffer(
                (byte*)_probeDib.BitsPtr.ToPointer(),
                (byte*)_overlayDib.BitsPtr.ToPointer(),
                w,
                h,
                out nextSide,
                out nextInput);

            // Anti-shrink hysteresis: only keep horizontal span if within valid workspace bounds and nextInput edge is actually occluded
            if (!_detectedInputRect.IsEmpty && !nextInput.IsEmpty)
            {
                bool sameBand = Math.Abs(nextInput.Top - _detectedInputRect.Top) <= 40 ||
                                Math.Abs(nextInput.Bottom - _detectedInputRect.Bottom) <= 40;
                if (sameBand &&
                    nextInput.Width < (_detectedInputRect.Width * 80) / 100 &&
                    _detectedInputRect.X >= nextSide &&
                    _detectedInputRect.Right <= w)
                {
                    int inset = Math.Max(4, Math.Min((nextInput.Height * 22) / 100, (nextInput.Height - 1) / 2));
                    int yMin = nextInput.Top + inset;
                    int yMax = nextInput.Bottom - 1 - inset;
                    byte* probePtr = (byte*)_probeDib.BitsPtr.ToPointer();
                    byte* ovlPtr = (byte*)_overlayDib.BitsPtr.ToPointer();
                    int probeStride = w * 4;
                    if (IsSideOccluded(probePtr, ovlPtr, probeStride, w, nextInput.Left, -1, yMin, yMax) ||
                        IsSideOccluded(probePtr, ovlPtr, probeStride, w, nextInput.Right - 1, 1, yMin, yMax))
                    {
                        nextInput = new Rectangle(_detectedInputRect.X, nextInput.Top, _detectedInputRect.Width, nextInput.Height);
                    }
                }
            }

            bool sideChanged = Math.Abs(nextSide - _detectedSidebarX) >= 4;
            int acceptedSide = _detectedSidebarX;
            if (!sideChanged)
            {
                _pendingSidebarCount = 0;
            }
            else if (_detectedSidebarX == 0)
            {
                _pendingSidebarCount = 0;
                acceptedSide = nextSide;
            }
            else
            {
                int requiredSide = (nextSide == 0) ? 3 : 2;
                if (_pendingSidebarCount > 0 && Math.Abs(nextSide - _pendingSidebarX) <= 12)
                {
                    _pendingSidebarCount++;
                }
                else
                {
                    _pendingSidebarX = nextSide;
                    _pendingSidebarCount = 1;
                }
                if (_pendingSidebarCount >= requiredSide)
                {
                    acceptedSide = nextSide;
                    _pendingSidebarCount = 0;
                }
            }

            bool inputChanged = IsRectSignificantlyDifferent(nextInput, _detectedInputRect);
            Rectangle acceptedInput = _detectedInputRect;
            if (!inputChanged)
            {
                _pendingInputCount = 0;
            }
            else if (_detectedInputRect.IsEmpty ||
                     (!nextInput.IsEmpty &&
                      Math.Abs(nextInput.X - _detectedInputRect.X) <= 24 &&
                      Math.Abs(nextInput.Width - _detectedInputRect.Width) <= 24))
            {
                _pendingInputCount = 0;
                acceptedInput = nextInput;
            }
            else
            {
                int requiredInput = nextInput.IsEmpty ? 3 : 2;
                bool matchesPending = _pendingInputCount > 0 &&
                    ((nextInput.IsEmpty && _pendingInputRect.IsEmpty) ||
                     (!nextInput.IsEmpty && !_pendingInputRect.IsEmpty &&
                      Math.Abs(nextInput.X - _pendingInputRect.X) <= 12 &&
                      Math.Abs(nextInput.Y - _pendingInputRect.Y) <= 12 &&
                      Math.Abs(nextInput.Width - _pendingInputRect.Width) <= 12 &&
                      Math.Abs(nextInput.Height - _pendingInputRect.Height) <= 12));
                if (matchesPending)
                {
                    _pendingInputCount++;
                }
                else
                {
                    _pendingInputRect = nextInput;
                    _pendingInputCount = 1;
                }
                if (_pendingInputCount >= requiredInput)
                {
                    acceptedInput = nextInput;
                    _pendingInputCount = 0;
                }
            }

            bool commitSide = Math.Abs(acceptedSide - _detectedSidebarX) >= 4;
            bool commitInput = IsRectSignificantlyDifferent(acceptedInput, _detectedInputRect);

            if (commitSide || commitInput)
            {
                _detectedSidebarX = acceptedSide;
                _detectedInputRect = acceptedInput;
                return true;
            }
            return false;
        }

        private static bool IsRectSignificantlyDifferent(Rectangle a, Rectangle b)
        {
            if (a.IsEmpty && b.IsEmpty) return false;
            if (a.IsEmpty != b.IsEmpty) return true;
            return Math.Abs(a.X - b.X) >= 4 ||
                   Math.Abs(a.Y - b.Y) >= 4 ||
                   Math.Abs(a.Width - b.Width) >= 4 ||
                   Math.Abs(a.Height - b.Height) >= 4;
        }

        private unsafe void EnsureWallpaperBytes(Bitmap sourceBitmap, string fitMode, int dimPercent, int blurRadius, int renderVersion, int width, int height)
        {
            if (_wallpaperBgr != null &&
                _wallpaperVersion == renderVersion &&
                _wallpaperWidth == width &&
                _wallpaperHeight == height)
            {
                return;
            }

            using (Bitmap rendered = ImageProcessor.RenderWallpaper(sourceBitmap, width, height, fitMode, dimPercent, blurRadius))
            {
                int bgrStride = width * 3;
                byte[] bytes = new byte[bgrStride * height];
                BitmapData data = rendered.LockBits(
                    new Rectangle(0, 0, width, height),
                    ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppPArgb);
                try
                {
                    byte* scan0 = (byte*)data.Scan0.ToPointer();
                    int srcStride = data.Stride;
                    fixed (byte* dstBase = bytes)
                    {
                        for (int y = 0; y < height; y++)
                        {
                            byte* srcRow = scan0 + (long)y * srcStride;
                            byte* dstRow = dstBase + (long)y * bgrStride;
                            for (int x = 0; x < width; x++)
                            {
                                int sOff = x * 4;
                                int dOff = x * 3;
                                dstRow[dOff] = srcRow[sOff];
                                dstRow[dOff + 1] = srcRow[sOff + 1];
                                dstRow[dOff + 2] = srcRow[sOff + 2];
                            }
                        }
                    }
                }
                finally
                {
                    rendered.UnlockBits(data);
                }

                _wallpaperBgr = bytes;
                _wallpaperWidth = width;
                _wallpaperHeight = height;
                _wallpaperVersion = renderVersion;
            }
        }

        public void SyncPositionAndZOrder(IntPtr targetHwnd, NativeMethods.RECT dwmRect, bool isMaximized, bool isTopMost)
        {
            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                return;
            }

            int w = dwmRect.Width;
            int h = dwmRect.Height;
            if (w <= 0 || h <= 0)
            {
                return;
            }

            IntPtr handle = Handle;

            if (!_lastMaximized.HasValue || _lastMaximized.Value != isMaximized)
            {
                NativeMethods.SetWindowCornerRounded(handle, !isMaximized);
                _lastMaximized = isMaximized;
            }

            int overlayEx = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt32();
            bool overlayTopMost = (overlayEx & NativeMethods.WS_EX_TOPMOST) != 0;
            if (overlayTopMost != isTopMost)
            {
                NativeMethods.SetWindowPos(
                    handle,
                    isTopMost ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
            }

            bool alreadyInPlace;
            IntPtr insertAfter = NativeMethods.ResolveOverlayInsertAfter(targetHwnd, handle, out alreadyInPlace);
            bool notVisible = !NativeMethods.IsWindowVisible(handle);

            if (!alreadyInPlace || notVisible)
            {
                if (!notVisible && _lastDwmW == w && _lastDwmH == h)
                {
                    NativeMethods.SetWindowPos(
                        handle,
                        insertAfter,
                        0,
                        0,
                        0,
                        0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
                }
                else
                {
                    NativeMethods.SetWindowPos(
                        handle,
                        insertAfter,
                        dwmRect.Left,
                        dwmRect.Top,
                        w,
                        h,
                        NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_SHOWWINDOW);
                }
            }
        }

        public bool MovePositionFast(IntPtr targetHwnd, NativeMethods.RECT dwmRect)
        {
            if (IsDisposed || !IsHandleCreated || targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                return false;
            }
            if (dwmRect.Width != _lastDwmW || dwmRect.Height != _lastDwmH)
            {
                return false;
            }

            IntPtr handle = Handle;
            bool zOk;
            IntPtr insertAfter = NativeMethods.ResolveOverlayInsertAfter(targetHwnd, handle, out zOk);
            uint flags = NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER;
            if (zOk)
            {
                flags |= NativeMethods.SWP_NOZORDER;
            }

            NativeMethods.SetWindowPos(handle, insertAfter, dwmRect.Left, dwmRect.Top, 0, 0, flags);
            return true;
        }

        public unsafe bool RenderAndUpload(
            IntPtr targetHwnd,
            NativeMethods.RECT dwmRect,
            Bitmap sourceBitmap,
            string fitMode,
            int dimPercent,
            int blurRadius,
            int renderVersion,
            int strengthPercent,
            int contrastGuardPercent,
            int sidebarOpacityPercent,
            int inputBoxOpacityPercent,
            bool forceRedraw)
        {
            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                return false;
            }

            int dwmW = dwmRect.Width;
            int dwmH = dwmRect.Height;
            if (dwmW <= 0 || dwmH <= 0)
            {
                return false;
            }

            if (!forceRedraw &&
                renderVersion == _lastRenderVersion &&
                strengthPercent == _lastStrength &&
                contrastGuardPercent == _lastContrastGuard &&
                sidebarOpacityPercent == _lastSidebarOpacity &&
                inputBoxOpacityPercent == _lastInputBoxOpacity &&
                _detectedSidebarX == _lastSidebarX &&
                _detectedInputRect == _lastInputRect &&
                dwmW == _lastDwmW &&
                dwmH == _lastDwmH)
            {
                return false;
            }

            if (!_overlayDib.EnsureSize(dwmW, dwmH))
            {
                return false;
            }

            EnsureWallpaperBytes(sourceBitmap, fitMode, dimPercent, blurRadius, renderVersion, dwmW, dwmH);

            if (strengthPercent < 20) strengthPercent = 20;
            if (strengthPercent > 100) strengthPercent = 100;
            if (contrastGuardPercent < 0) contrastGuardPercent = 0;
            if (contrastGuardPercent > 50) contrastGuardPercent = 50;
            if (sidebarOpacityPercent < 0) sidebarOpacityPercent = 0;
            if (sidebarOpacityPercent > 100) sidebarOpacityPercent = 100;
            if (inputBoxOpacityPercent < 0) inputBoxOpacityPercent = 0;
            if (inputBoxOpacityPercent > 100) inputBoxOpacityPercent = 100;

            int maxChannel = 255 - (contrastGuardPercent * 2);
            if (maxChannel < 120) maxChannel = 120;
            int knee = maxChannel < 130 ? maxChannel : 130;

            double baseScale = (strengthPercent / 100.0) * (1.0 - contrastGuardPercent * 0.008);
            double sidebarScale = baseScale * (100 - sidebarOpacityPercent) / 100.0;
            double inputScale = baseScale * (100 - inputBoxOpacityPercent) / 100.0;

            if (_lastDwmW > 0 && _lastDwmH > 0 && (_lastDwmW != dwmW || _lastDwmH != dwmH))
            {
                _pendingSidebarCount = 0;
                _pendingInputCount = 0;
            }
            int sidebarX = _detectedSidebarX;
            Rectangle inputRect = _detectedInputRect;
            if (!inputRect.IsEmpty && _lastDwmW > 0 && _lastDwmH > 0 && (_lastDwmW != dwmW || _lastDwmH != dwmH))
            {
                int oldCenterX = sidebarX + (_lastDwmW - sidebarX) / 2;
                int newCenterX = sidebarX + (dwmW - sidebarX) / 2;
                int newX = inputRect.X + (newCenterX - oldCenterX);
                int newY = (inputRect.Y * dwmH) / _lastDwmH;
                if (newX < sidebarX) newX = sidebarX;
                inputRect = new Rectangle(newX, newY, inputRect.Width, inputRect.Height);
                _detectedInputRect = inputRect;
            }
            bool hasInput = !inputRect.IsEmpty && inputRect.Width > 10 && inputRect.Height > 10;

            float dpiScale = UiTheme.GetControlScale(this);
            float cornerR = hasInput ? Math.Min(24f * dpiScale, inputRect.Height / 2f) : 0f;
            float halfW = hasInput ? inputRect.Width / 2f : 0f;
            float halfH = hasInput ? inputRect.Height / 2f : 0f;
            float centerX = hasInput ? inputRect.Left + halfW : 0f;
            float centerY = hasInput ? inputRect.Top + halfH : 0f;
            float innerHalfW = Math.Max(0f, halfW - cornerR);
            float innerHalfH = Math.Max(0f, halfH - cornerR);

            byte* ovlBase = (byte*)_overlayDib.BitsPtr.ToPointer();
            int ovlStride = dwmW * 4;
            int walStride = dwmW * 3;

            fixed (byte* wallBase = _wallpaperBgr)
            {
                byte* wallPtr = wallBase;
                Parallel.For(0, dwmH, delegate(int y)
                {
                    byte* ovlRow = ovlBase + y * ovlStride;
                    byte* walRow = wallPtr + y * walStride;
                    bool inInputY = hasInput && y >= inputRect.Top - 2 && y < inputRect.Bottom + 2;

                    for (int x = 0; x < dwmW; x++)
                    {
                        double scale;
                        if (x < sidebarX)
                        {
                            scale = sidebarScale;
                        }
                        else if (inInputY && x >= inputRect.Left - 2 && x < inputRect.Right + 2)
                        {
                            float dx = Math.Abs(x + 0.5f - centerX) - innerHalfW;
                            float dy = Math.Abs(y + 0.5f - centerY) - innerHalfH;
                            float outX = dx > 0f ? dx : 0f;
                            float outY = dy > 0f ? dy : 0f;
                            float maxD = dx > dy ? dx : dy;
                            float insideD = maxD < 0f ? maxD : 0f;
                            float sdf = (float)Math.Sqrt(outX * outX + outY * outY) + insideD - cornerR;

                            if (sdf <= -1.0f)
                            {
                                scale = inputScale;
                            }
                            else if (sdf >= 1.0f)
                            {
                                scale = baseScale;
                            }
                            else
                            {
                                double t = (sdf + 1.0) * 0.5;
                                scale = inputScale + (baseScale - inputScale) * t;
                            }
                        }
                        else
                        {
                            scale = baseScale;
                        }

                        int off = x * 4;
                        if (scale <= 0.001)
                        {
                            ovlRow[off] = 0;
                            ovlRow[off + 1] = 0;
                            ovlRow[off + 2] = 0;
                            ovlRow[off + 3] = 0;
                        }
                        else
                        {
                            int wOff = x * 3;
                            byte ob = ToneMapChannel(walRow[wOff], scale, knee, maxChannel);
                            byte og = ToneMapChannel(walRow[wOff + 1], scale, knee, maxChannel);
                            byte or_ = ToneMapChannel(walRow[wOff + 2], scale, knee, maxChannel);
                            byte oa = ob > og ? ob : og;
                            if (or_ > oa) oa = or_;
                            ovlRow[off] = ob;
                            ovlRow[off + 1] = og;
                            ovlRow[off + 2] = or_;
                            ovlRow[off + 3] = oa; // Spec-compliant premultiplied alpha (0 <= RGB <= A)
                        }
                    }
                });
            }

            IntPtr handle = Handle;
            NativeMethods.POINT ptDst = new NativeMethods.POINT(dwmRect.Left, dwmRect.Top);
            NativeMethods.SIZE sz = new NativeMethods.SIZE(dwmW, dwmH);
            NativeMethods.POINT ptSrc = new NativeMethods.POINT(0, 0);
            NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
            blend.BlendOp = NativeMethods.AC_SRC_OVER;
            blend.BlendFlags = 0;
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = NativeMethods.AC_SRC_ALPHA;

            NativeMethods.UpdateLayeredWindow(
                handle,
                IntPtr.Zero,
                ref ptDst,
                ref sz,
                _overlayDib.Hdc,
                ref ptSrc,
                0,
                ref blend,
                NativeMethods.ULW_ALPHA);

            _lastRenderVersion = renderVersion;
            _lastStrength = strengthPercent;
            _lastContrastGuard = contrastGuardPercent;
            _lastSidebarOpacity = sidebarOpacityPercent;
            _lastInputBoxOpacity = inputBoxOpacityPercent;
            _lastSidebarX = sidebarX;
            _lastInputRect = inputRect;
            _lastDwmW = dwmW;
            _lastDwmH = dwmH;
            RenderCount++;

            return true;
        }

        public unsafe bool RenderFastResize(
            IntPtr targetHwnd,
            NativeMethods.RECT dwmRect,
            int strengthPercent,
            int contrastGuardPercent,
            int sidebarOpacityPercent,
            int inputBoxOpacityPercent)
        {
            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                return false;
            }
            if (_wallpaperBgr == null || _wallpaperWidth <= 0 || _wallpaperHeight <= 0)
            {
                return false;
            }

            int dwmW = dwmRect.Width;
            int dwmH = dwmRect.Height;
            if (dwmW <= 0 || dwmH <= 0)
            {
                return false;
            }

            if (!_overlayDib.EnsureSize(dwmW, dwmH))
            {
                return false;
            }

            if (strengthPercent < 20) strengthPercent = 20;
            if (strengthPercent > 100) strengthPercent = 100;
            if (contrastGuardPercent < 0) contrastGuardPercent = 0;
            if (contrastGuardPercent > 50) contrastGuardPercent = 50;
            if (sidebarOpacityPercent < 0) sidebarOpacityPercent = 0;
            if (sidebarOpacityPercent > 100) sidebarOpacityPercent = 100;
            if (inputBoxOpacityPercent < 0) inputBoxOpacityPercent = 0;
            if (inputBoxOpacityPercent > 100) inputBoxOpacityPercent = 100;

            int maxChannel = 255 - (contrastGuardPercent * 2);
            if (maxChannel < 120) maxChannel = 120;
            int knee = maxChannel < 130 ? maxChannel : 130;

            double baseScale = (strengthPercent / 100.0) * (1.0 - contrastGuardPercent * 0.008);
            double sidebarScale = baseScale * (100 - sidebarOpacityPercent) / 100.0;
            double inputScale = baseScale * (100 - inputBoxOpacityPercent) / 100.0;

            int srcW = _wallpaperWidth;
            int srcH = _wallpaperHeight;
            int srcStride = srcW * 3;
            int ovlStride = dwmW * 4;

            if (_lastDwmW > 0 && _lastDwmH > 0 && (_lastDwmW != dwmW || _lastDwmH != dwmH))
            {
                _pendingSidebarCount = 0;
                _pendingInputCount = 0;
            }
            int sidebarX = _detectedSidebarX;
            Rectangle inputRect = _detectedInputRect;
            if (!inputRect.IsEmpty && _lastDwmW > 0 && _lastDwmH > 0 && (_lastDwmW != dwmW || _lastDwmH != dwmH))
            {
                int oldCenterX = sidebarX + (_lastDwmW - sidebarX) / 2;
                int newCenterX = sidebarX + (dwmW - sidebarX) / 2;
                int newX = inputRect.X + (newCenterX - oldCenterX);
                int newY = (inputRect.Y * dwmH) / _lastDwmH;
                if (newX < sidebarX) newX = sidebarX;
                inputRect = new Rectangle(newX, newY, inputRect.Width, inputRect.Height);
                _detectedInputRect = inputRect;
            }
            bool hasInput = !inputRect.IsEmpty && inputRect.Width > 10 && inputRect.Height > 10;

            byte* ovlBase = (byte*)_overlayDib.BitsPtr.ToPointer();

            fixed (byte* wallBase = _wallpaperBgr)
            {
                byte* wallPtr = wallBase;
                Parallel.For(0, dwmH, delegate(int y)
                {
                    int sy = (y * srcH) / dwmH;
                    if (sy >= srcH) sy = srcH - 1;
                    byte* walRow = wallPtr + sy * srcStride;
                    byte* ovlRow = ovlBase + y * ovlStride;
                    bool inInputY = hasInput && y >= inputRect.Top && y < inputRect.Bottom;

                    for (int x = 0; x < dwmW; x++)
                    {
                        double scale;
                        if (x < sidebarX)
                        {
                            scale = sidebarScale;
                        }
                        else if (inInputY && x >= inputRect.Left && x < inputRect.Right)
                        {
                            scale = inputScale;
                        }
                        else
                        {
                            scale = baseScale;
                        }

                        int off = x * 4;
                        if (scale <= 0.001)
                        {
                            ovlRow[off] = 0;
                            ovlRow[off + 1] = 0;
                            ovlRow[off + 2] = 0;
                            ovlRow[off + 3] = 0;
                        }
                        else
                        {
                            int sx = (x * srcW) / dwmW;
                            if (sx >= srcW) sx = srcW - 1;
                            int sOff = sx * 3;
                            byte ob = ToneMapChannel(walRow[sOff], scale, knee, maxChannel);
                            byte og = ToneMapChannel(walRow[sOff + 1], scale, knee, maxChannel);
                            byte or_ = ToneMapChannel(walRow[sOff + 2], scale, knee, maxChannel);
                            byte oa = ob > og ? ob : og;
                            if (or_ > oa) oa = or_;
                            ovlRow[off] = ob;
                            ovlRow[off + 1] = og;
                            ovlRow[off + 2] = or_;
                            ovlRow[off + 3] = oa;
                        }
                    }
                });
            }

            IntPtr handle = Handle;
            NativeMethods.POINT ptDst = new NativeMethods.POINT(dwmRect.Left, dwmRect.Top);
            NativeMethods.SIZE sz = new NativeMethods.SIZE(dwmW, dwmH);
            NativeMethods.POINT ptSrc = new NativeMethods.POINT(0, 0);
            NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION();
            blend.BlendOp = NativeMethods.AC_SRC_OVER;
            blend.BlendFlags = 0;
            blend.SourceConstantAlpha = 255;
            blend.AlphaFormat = NativeMethods.AC_SRC_ALPHA;

            NativeMethods.UpdateLayeredWindow(
                handle,
                IntPtr.Zero,
                ref ptDst,
                ref sz,
                _overlayDib.Hdc,
                ref ptSrc,
                0,
                ref blend,
                NativeMethods.ULW_ALPHA);

            _lastDwmW = dwmW;
            _lastDwmH = dwmH;
            FastResizeCount++;

            bool alreadyInPlace;
            NativeMethods.ResolveOverlayInsertAfter(targetHwnd, handle, out alreadyInPlace);
            if (!alreadyInPlace || !NativeMethods.IsWindowVisible(handle))
            {
                bool isZoomed = NativeMethods.IsZoomed(targetHwnd);
                int exStyle = NativeMethods.GetWindowLongPtr(targetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                bool isTopMost = (exStyle & NativeMethods.WS_EX_TOPMOST) != 0;
                SyncPositionAndZOrder(targetHwnd, dwmRect, isZoomed, isTopMost);
            }

            return true;
        }

        private static byte ToneMapChannel(byte c, double scale, int knee, int maxChannel)
        {
            int v = (int)Math.Round(c * scale);
            if (v <= 0) return 0;
            if (v > knee && maxChannel > knee && 255 > knee)
            {
                v = knee + ((v - knee) * (maxChannel - knee)) / (255 - knee);
            }
            if (v > maxChannel) v = maxChannel;
            if (v > 255) v = 255;
            return (byte)v;
        }

        public unsafe bool TryReadOverlayPixelAt(int x, int y, out byte r, out byte g, out byte b, out byte a)
        {
            r = g = b = a = 0;
            if (_overlayDib.BitsPtr == IntPtr.Zero || x < 0 || y < 0 || x >= _overlayDib.Width || y >= _overlayDib.Height)
            {
                return false;
            }
            byte* ptr = (byte*)_overlayDib.BitsPtr.ToPointer();
            int offset = (y * _overlayDib.Width + x) * 4;
            b = ptr[offset];
            g = ptr[offset + 1];
            r = ptr[offset + 2];
            a = ptr[offset + 3];
            return true;
        }

        public void HideSafely()
        {
            _probeDib.Dispose();
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            if (NativeMethods.IsWindowVisible(Handle))
            {
                NativeMethods.SetWindowPos(
                    Handle,
                    IntPtr.Zero,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_HIDEWINDOW);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _overlayDib.Dispose();
                _probeDib.Dispose();
                _wallpaperBgr = null;
            }
            base.Dispose(disposing);
        }
    }
}
