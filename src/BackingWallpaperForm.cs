using System;
using System.Drawing;
using System.Windows.Forms;

namespace GeminiWallpaperCompanion
{
    internal sealed class BackingWallpaperForm : Form
    {
        private Bitmap _renderedBitmap;
        private int _renderedWidth;
        private int _renderedHeight;
        private int _renderedVersion = -1;
        private bool? _lastMaximized;

        public BackingWallpaperForm()
        {
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(13, 17, 26);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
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
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT;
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

        public void EnsureRendered(Bitmap sourceBitmap, string fitMode, int dimPercent, int blurRadius, int renderVersion, int targetWidth, int targetHeight)
        {
            if (targetWidth < 1) targetWidth = 1;
            if (targetHeight < 1) targetHeight = 1;

            if (_renderedBitmap != null &&
                _renderedVersion == renderVersion &&
                _renderedWidth == targetWidth &&
                _renderedHeight == targetHeight)
            {
                return;
            }

            Bitmap next = ImageProcessor.RenderWallpaper(sourceBitmap, targetWidth, targetHeight, fitMode, dimPercent, blurRadius);
            Bitmap old = _renderedBitmap;
            _renderedBitmap = next;
            _renderedWidth = targetWidth;
            _renderedHeight = targetHeight;
            _renderedVersion = renderVersion;

            if (old != null)
            {
                old.Dispose();
            }
            Invalidate();
        }

        public void SyncPositionAndZOrder(
            IntPtr targetHwnd,
            NativeMethods.RECT rect,
            bool isMaximized,
            bool isTopMost,
            Bitmap sourceBitmap,
            string fitMode,
            int dimPercent,
            int blurRadius,
            int renderVersion)
        {
            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                return;
            }

            int w = rect.Width;
            int h = rect.Height;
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

            EnsureRendered(sourceBitmap, fitMode, dimPercent, blurRadius, renderVersion, w, h);

            int backingEx = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE).ToInt32();
            bool backingTopMost = (backingEx & NativeMethods.WS_EX_TOPMOST) != 0;
            if (backingTopMost != isTopMost)
            {
                NativeMethods.SetWindowPos(
                    handle,
                    isTopMost ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
            }

            NativeMethods.RECT currentRect;
            bool hasCurrentRect = NativeMethods.GetWindowRect(handle, out currentRect);
            bool rectChanged = !hasCurrentRect || !currentRect.EqualsRect(rect);
            bool zOrderWrong = NativeMethods.GetWindow(targetHwnd, NativeMethods.GW_HWNDNEXT) != handle;
            bool notVisible = !NativeMethods.IsWindowVisible(handle);

            if (rectChanged || zOrderWrong || notVisible)
            {
                NativeMethods.SetWindowPos(
                    handle,
                    targetHwnd,
                    rect.Left,
                    rect.Top,
                    w,
                    h,
                    NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_SHOWWINDOW);
            }
        }

        public bool MovePositionFast(IntPtr targetHwnd, NativeMethods.RECT rect)
        {
            if (IsDisposed || !IsHandleCreated || targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                return false;
            }
            if (rect.Width != Width || rect.Height != Height)
            {
                return false;
            }

            IntPtr handle = Handle;
            bool zOk = NativeMethods.GetWindow(targetHwnd, NativeMethods.GW_HWNDNEXT) == handle;
            uint flags = NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER;
            if (zOk)
            {
                flags |= NativeMethods.SWP_NOZORDER;
            }
            NativeMethods.SetWindowPos(handle, targetHwnd, rect.Left, rect.Top, 0, 0, flags);
            return true;
        }

        public bool ResizeFast(IntPtr targetHwnd, NativeMethods.RECT rect)
        {
            if (IsDisposed || !IsHandleCreated || targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                return false;
            }
            int w = rect.Width;
            int h = rect.Height;
            if (w <= 0 || h <= 0)
            {
                return false;
            }

            IntPtr handle = Handle;
            bool zOk = NativeMethods.GetWindow(targetHwnd, NativeMethods.GW_HWNDNEXT) == handle;
            uint flags = NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_SHOWWINDOW;
            if (zOk)
            {
                flags |= NativeMethods.SWP_NOZORDER;
            }
            NativeMethods.SetWindowPos(handle, targetHwnd, rect.Left, rect.Top, w, h, flags);
            Invalidate();
            return true;
        }

        public void HideSafely()
        {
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

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Handled in OnPaint to eliminate flicker
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_renderedBitmap != null)
            {
                if (_renderedBitmap.Width == ClientSize.Width && _renderedBitmap.Height == ClientSize.Height)
                {
                    e.Graphics.DrawImageUnscaled(_renderedBitmap, 0, 0);
                }
                else if (ClientSize.Width > 0 && ClientSize.Height > 0)
                {
                    e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Low;
                    e.Graphics.DrawImage(_renderedBitmap, 0, 0, ClientSize.Width, ClientSize.Height);
                }
            }
            else
            {
                e.Graphics.Clear(BackColor);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_renderedBitmap != null)
                {
                    _renderedBitmap.Dispose();
                    _renderedBitmap = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
