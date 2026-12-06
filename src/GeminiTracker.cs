using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace GeminiWallpaperCompanion
{
    internal sealed class GeminiTracker : IDisposable
    {
        private sealed class TrackedWindow
        {
            public IntPtr TargetHwnd;
            public bool OriginallyLayered;
            public byte AppliedAlpha;
            public BackingWallpaperForm BackingForm;
            public SmartOverlayForm OverlayForm;
            public NativeMethods.RECT LastRect;
            public bool LastMaximized;
            public bool NeedsHqSettle;
        }

        private readonly Dictionary<IntPtr, TrackedWindow> _tracked = new Dictionary<IntPtr, TrackedWindow>();
        private readonly HashSet<IntPtr> _manualTargets = new HashSet<IntPtr>();
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly System.Windows.Forms.Timer _regionProbeTimer;
        private readonly System.Windows.Forms.Timer _dragSyncTimer;
        private readonly System.Windows.Forms.Timer _hqSettleTimer;
        private readonly System.Windows.Forms.Timer _resizeCatchupTimer;
        private readonly System.Windows.Forms.Timer _postMoveZOrderTimer;
        private readonly Control _marshalControl;

        private IntPtr _hookSystem = IntPtr.Zero;
        private IntPtr _hookObject = IntPtr.Zero;
        private NativeMethods.WinEventDelegate _winEventDelegate;

        private AppConfig _config;
        private Bitmap _sourceBitmap;
        private string _loadedImagePath = null;
        private int _renderVersion = 1;
        private int _syncQueued = 0;
        private bool _disposed = false;
        private int _lastReportedCount = -1;
        private bool _forceSmartRedraw = true;
        private bool _isMovingOrSizing = false;
        private int _lastResizeRenderTick = 0;

        public event EventHandler StatusChanged;

        public int ConnectedWindowCount
        {
            get { return _tracked.Count; }
        }

        public GeminiTracker(AppConfig initialConfig)
        {
            _config = initialConfig != null ? initialConfig.Clone() : new AppConfig();
            _config.Validate();

            _marshalControl = new Control();
            IntPtr unusedHandle = _marshalControl.Handle;

            _winEventDelegate = new NativeMethods.WinEventDelegate(OnWinEvent);
            _hookSystem = NativeMethods.SetWinEventHook(
                NativeMethods.EVENT_SYSTEM_FOREGROUND,
                NativeMethods.EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero,
                _winEventDelegate,
                0,
                0,
                NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);

            _hookObject = NativeMethods.SetWinEventHook(
                NativeMethods.EVENT_OBJECT_DESTROY,
                NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,
                IntPtr.Zero,
                _winEventDelegate,
                0,
                0,
                NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 400;
            _pollTimer.Tick += OnPollTimerTick;
            _pollTimer.Start();

            _regionProbeTimer = new System.Windows.Forms.Timer();
            _regionProbeTimer.Interval = 250;
            _regionProbeTimer.Tick += OnRegionProbeTimerTick;
            UpdateRegionProbeTimerState();

            _dragSyncTimer = new System.Windows.Forms.Timer();
            _dragSyncTimer.Interval = 8;
            _dragSyncTimer.Tick += OnDragSyncTimerTick;

            _hqSettleTimer = new System.Windows.Forms.Timer();
            _hqSettleTimer.Interval = 160;
            _hqSettleTimer.Tick += OnHqSettleTimerTick;

            _resizeCatchupTimer = new System.Windows.Forms.Timer();
            _resizeCatchupTimer.Interval = 16;
            _resizeCatchupTimer.Tick += OnResizeCatchupTimerTick;

            _postMoveZOrderTimer = new System.Windows.Forms.Timer();
            _postMoveZOrderTimer.Interval = 45;
            _postMoveZOrderTimer.Tick += OnPostMoveZOrderTimerTick;
        }

        private bool IsSmartKeyMode
        {
            get { return string.Equals(_config.RenderMode, "SmartKey", StringComparison.OrdinalIgnoreCase); }
        }

        public void UpdateConfig(AppConfig newConfig)
        {
            if (_disposed || newConfig == null)
            {
                return;
            }

            string prevMode = _config.RenderMode;
            string prevImagePath = _config.ImagePath ?? string.Empty;
            _config = newConfig.Clone();
            _config.Validate();

            bool modeChanged = !string.Equals(prevMode, _config.RenderMode, StringComparison.OrdinalIgnoreCase);
            bool imageChanged = !string.Equals(prevImagePath, _config.ImagePath ?? string.Empty, StringComparison.Ordinal);

            if (modeChanged)
            {
                RestoreAll();
            }

            if (imageChanged)
            {
                ReleaseSourceBitmap();
            }

            _renderVersion++;
            _forceSmartRedraw = true;
            UpdateRegionProbeTimerState();
            SyncAll();

            if (imageChanged || !_config.Enabled)
            {
                NativeMethods.TrimProcessMemory();
            }
        }

        public void AttachSpecificWindow(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero)
            {
                _manualTargets.Add(hwnd);
            }
        }

        public void ClearManualTargets()
        {
            _manualTargets.Clear();
        }

        public SmartOverlayForm GetSmartOverlayForTest(IntPtr targetHwnd)
        {
            TrackedWindow tw;
            if (_tracked.TryGetValue(targetHwnd, out tw))
            {
                return tw.OverlayForm;
            }
            return null;
        }

        public void SyncTrackedWindowPositionForTest(IntPtr targetHwnd)
        {
            TrackedWindow tw;
            if (_tracked.TryGetValue(targetHwnd, out tw))
            {
                SyncTrackedWindowGeometryFast(tw);
            }
        }

        private void UpdateRegionProbeTimerState()
        {
            if (_disposed || _regionProbeTimer == null)
            {
                return;
            }
            bool shouldRun = _config.Enabled && IsSmartKeyMode && _tracked.Count > 0;
            if (shouldRun && !_regionProbeTimer.Enabled)
            {
                _regionProbeTimer.Start();
            }
            else if (!shouldRun && _regionProbeTimer.Enabled)
            {
                _regionProbeTimer.Stop();
            }
        }

        private static int GetMaxWallpaperDimension()
        {
            int maxDim = 1920;
            try
            {
                Screen[] screens = Screen.AllScreens;
                for (int i = 0; i < screens.Length; i++)
                {
                    int w = screens[i].Bounds.Width;
                    int h = screens[i].Bounds.Height;
                    if (w > maxDim) maxDim = w;
                    if (h > maxDim) maxDim = h;
                }
            }
            catch
            {
            }
            if (maxDim < 1920) maxDim = 1920;
            if (maxDim > 2560) maxDim = 2560;
            return maxDim;
        }

        private void ReleaseSourceBitmap()
        {
            Bitmap old = _sourceBitmap;
            _sourceBitmap = null;
            _loadedImagePath = null;
            if (old != null)
            {
                old.Dispose();
            }
        }

        private void EnsureSourceBitmapLoaded()
        {
            string targetPath = _config.ImagePath ?? string.Empty;
            if (string.Equals(_loadedImagePath, targetPath, StringComparison.Ordinal) &&
                (_sourceBitmap != null || string.IsNullOrEmpty(targetPath)))
            {
                return;
            }

            Bitmap next = null;
            if (!string.IsNullOrEmpty(targetPath))
            {
                next = ImageProcessor.LoadStaticImage(targetPath, GetMaxWallpaperDimension());
            }

            Bitmap old = _sourceBitmap;
            _sourceBitmap = next;
            _loadedImagePath = targetPath;
            if (old != null)
            {
                old.Dispose();
            }
        }

        private void OnPollTimerTick(object sender, EventArgs e)
        {
            if (!_isMovingOrSizing)
            {
                SyncAll();
            }
        }

        private void OnRegionProbeTimerTick(object sender, EventArgs e)
        {
            if (_disposed || _isMovingOrSizing || !_config.Enabled || !IsSmartKeyMode || _tracked.Count == 0)
            {
                return;
            }

            foreach (KeyValuePair<IntPtr, TrackedWindow> kv in _tracked)
            {
                TrackedWindow tw = kv.Value;
                if (tw.OverlayForm == null || !NativeMethods.IsWindow(tw.TargetHwnd) || NativeMethods.IsIconic(tw.TargetHwnd))
                {
                    continue;
                }

                NativeMethods.RECT dwmRect;
                if (!NativeMethods.TryGetVisibleWindowRect(tw.TargetHwnd, out dwmRect))
                {
                    continue;
                }

                if (tw.OverlayForm.ProbeRegionsFromDesktop(tw.TargetHwnd, dwmRect))
                {
                    bool isZoomed = NativeMethods.IsZoomed(tw.TargetHwnd);
                    int exStyle = NativeMethods.GetWindowLongPtr(tw.TargetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                    bool isTopMost = (exStyle & NativeMethods.WS_EX_TOPMOST) != 0;

                    EnsureSourceBitmapLoaded();
                    tw.OverlayForm.RenderAndUpload(
                        tw.TargetHwnd,
                        dwmRect,
                        _sourceBitmap,
                        _config.FitMode,
                        _config.DimPercent,
                        _config.BlurRadius,
                        _renderVersion,
                        _config.WallpaperStrengthPercent,
                        _config.ContrastGuardPercent,
                        _config.SidebarOpacityPercent,
                        _config.InputBoxOpacityPercent,
                        false);

                    tw.OverlayForm.SyncPositionAndZOrder(tw.TargetHwnd, dwmRect, isZoomed, isTopMost);
                }
            }
        }

        private void OnDragSyncTimerTick(object sender, EventArgs e)
        {
            if (_disposed || !_isMovingOrSizing || !_config.Enabled || _tracked.Count == 0)
            {
                _dragSyncTimer.Stop();
                return;
            }
            foreach (KeyValuePair<IntPtr, TrackedWindow> kv in _tracked)
            {
                SyncTrackedWindowGeometryFast(kv.Value);
            }
        }

        private void OnHqSettleTimerTick(object sender, EventArgs e)
        {
            _hqSettleTimer.Stop();
            if (_disposed || !_config.Enabled || _tracked.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<IntPtr, TrackedWindow> kv in _tracked)
            {
                if (kv.Value.NeedsHqSettle)
                {
                    SyncTrackedWindowFull(kv.Value, true);
                    ProbeAndApplyRegions(kv.Value);
                }
            }
        }

        private void OnResizeCatchupTimerTick(object sender, EventArgs e)
        {
            _resizeCatchupTimer.Stop();
            if (_disposed || !_config.Enabled || _tracked.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<IntPtr, TrackedWindow> kv in _tracked)
            {
                SyncTrackedWindowGeometryFast(kv.Value);
            }
        }

        private void OnPostMoveZOrderTimerTick(object sender, EventArgs e)
        {
            _postMoveZOrderTimer.Stop();
            if (_disposed || !_config.Enabled || _tracked.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<IntPtr, TrackedWindow> kv in _tracked)
            {
                SyncZOrderOnly(kv.Value);
            }
        }

        private void ProbeAndApplyRegions(TrackedWindow tw)
        {
            if (tw == null || !IsSmartKeyMode || tw.OverlayForm == null)
            {
                return;
            }
            NativeMethods.RECT dwmRect;
            if (!NativeMethods.TryGetVisibleWindowRect(tw.TargetHwnd, out dwmRect))
            {
                return;
            }
            if (tw.OverlayForm.ProbeRegionsFromDesktop(tw.TargetHwnd, dwmRect))
            {
                bool isZoomed = NativeMethods.IsZoomed(tw.TargetHwnd);
                int exStyle = NativeMethods.GetWindowLongPtr(tw.TargetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                bool isTopMost = (exStyle & NativeMethods.WS_EX_TOPMOST) != 0;

                EnsureSourceBitmapLoaded();
                tw.OverlayForm.RenderAndUpload(
                    tw.TargetHwnd,
                    dwmRect,
                    _sourceBitmap,
                    _config.FitMode,
                    _config.DimPercent,
                    _config.BlurRadius,
                    _renderVersion,
                    _config.WallpaperStrengthPercent,
                    _config.ContrastGuardPercent,
                    _config.SidebarOpacityPercent,
                    _config.InputBoxOpacityPercent,
                    false);

                tw.OverlayForm.SyncPositionAndZOrder(tw.TargetHwnd, dwmRect, isZoomed, isTopMost);
            }
        }

        private void RestartHqSettleTimer()
        {
            if (_disposed || _hqSettleTimer == null)
            {
                return;
            }
            _hqSettleTimer.Stop();
            _hqSettleTimer.Start();
        }

        private void OnWinEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_disposed || !_config.Enabled)
            {
                return;
            }
            if (idObject != NativeMethods.OBJID_WINDOW && eventType != NativeMethods.EVENT_SYSTEM_FOREGROUND)
            {
                return;
            }

            TrackedWindow tw;
            bool isTracked = _tracked.TryGetValue(hwnd, out tw);

            if (isTracked)
            {
                if (eventType == NativeMethods.EVENT_SYSTEM_MOVESIZESTART ||
                    eventType == NativeMethods.EVENT_SYSTEM_CAPTURESTART)
                {
                    _isMovingOrSizing = true;
                    SyncZOrderOnly(tw);
                    if (!_dragSyncTimer.Enabled)
                    {
                        _dragSyncTimer.Start();
                    }
                    return;
                }
                if (eventType == NativeMethods.EVENT_SYSTEM_MOVESIZEEND ||
                    eventType == NativeMethods.EVENT_SYSTEM_CAPTUREEND)
                {
                    _isMovingOrSizing = false;
                    _dragSyncTimer.Stop();
                    _resizeCatchupTimer.Stop();
                    SyncZOrderOnly(tw);
                    _postMoveZOrderTimer.Stop();
                    _postMoveZOrderTimer.Start();
                    if (tw.NeedsHqSettle)
                    {
                        _hqSettleTimer.Stop();
                        SyncTrackedWindowFull(tw, true);
                        ProbeAndApplyRegions(tw);
                    }
                    return;
                }
                if (eventType == NativeMethods.EVENT_OBJECT_LOCATIONCHANGE)
                {
                    SyncTrackedWindowGeometryFast(tw);
                    return;
                }
                if (eventType == NativeMethods.EVENT_OBJECT_HIDE ||
                    eventType == NativeMethods.EVENT_OBJECT_DESTROY ||
                    eventType == NativeMethods.EVENT_SYSTEM_MINIMIZESTART)
                {
                    _tracked.Remove(hwnd);
                    RestoreWindow(tw);
                    UpdateRegionProbeTimerState();
                    NotifyStatusIfChanged();
                    return;
                }
                if (eventType == NativeMethods.EVENT_SYSTEM_FOREGROUND ||
                    eventType == NativeMethods.EVENT_OBJECT_SHOW ||
                    eventType == NativeMethods.EVENT_OBJECT_REORDER ||
                    eventType == NativeMethods.EVENT_SYSTEM_MINIMIZEEND)
                {
                    SyncZOrderOnly(tw);
                    return;
                }
            }

            if (eventType == NativeMethods.EVENT_SYSTEM_FOREGROUND ||
                eventType == NativeMethods.EVENT_OBJECT_SHOW ||
                eventType == NativeMethods.EVENT_OBJECT_REORDER ||
                eventType == NativeMethods.EVENT_SYSTEM_MINIMIZEEND)
            {
                if (_tracked.Count > 0)
                {
                    foreach (KeyValuePair<IntPtr, TrackedWindow> kv in _tracked)
                    {
                        SyncZOrderOnly(kv.Value);
                    }
                }
                if (eventType != NativeMethods.EVENT_OBJECT_REORDER)
                {
                    QueueSync();
                }
            }
        }

        private void SyncZOrderOnly(TrackedWindow tw)
        {
            if (tw == null || !NativeMethods.IsWindow(tw.TargetHwnd) || NativeMethods.IsIconic(tw.TargetHwnd))
            {
                return;
            }

            NativeMethods.RECT dwmRect;
            if (!NativeMethods.TryGetVisibleWindowRect(tw.TargetHwnd, out dwmRect))
            {
                return;
            }

            bool isZoomed = NativeMethods.IsZoomed(tw.TargetHwnd);
            int exStyle = NativeMethods.GetWindowLongPtr(tw.TargetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
            bool isTopMost = (exStyle & NativeMethods.WS_EX_TOPMOST) != 0;

            if (IsSmartKeyMode && tw.OverlayForm != null)
            {
                tw.OverlayForm.SyncPositionAndZOrder(tw.TargetHwnd, dwmRect, isZoomed, isTopMost);
            }
            else if (!IsSmartKeyMode && tw.BackingForm != null)
            {
                tw.BackingForm.SyncPositionAndZOrder(
                    tw.TargetHwnd,
                    dwmRect,
                    isZoomed,
                    isTopMost,
                    _sourceBitmap,
                    _config.FitMode,
                    _config.DimPercent,
                    _config.BlurRadius,
                    _renderVersion);
            }
        }

        private void SyncTrackedWindowGeometryFast(TrackedWindow tw)
        {
            if (tw == null || !NativeMethods.IsWindow(tw.TargetHwnd) || NativeMethods.IsIconic(tw.TargetHwnd))
            {
                return;
            }

            NativeMethods.RECT dwmRect;
            if (!NativeMethods.TryGetVisibleWindowRect(tw.TargetHwnd, out dwmRect))
            {
                return;
            }

            bool sameSize = dwmRect.Width == tw.LastRect.Width && dwmRect.Height == tw.LastRect.Height;
            if (sameSize)
            {
                bool movedFast = false;
                if (IsSmartKeyMode && tw.OverlayForm != null)
                {
                    movedFast = tw.OverlayForm.MovePositionFast(tw.TargetHwnd, dwmRect);
                }
                else if (!IsSmartKeyMode && tw.BackingForm != null)
                {
                    movedFast = tw.BackingForm.MovePositionFast(tw.TargetHwnd, dwmRect);
                }

                if (movedFast)
                {
                    tw.LastRect = dwmRect;
                    return;
                }
            }

            // Size changed: fast-stretch resize (~1.5ms, 0 allocations) + 160ms post-resize HQ settle
            int now = Environment.TickCount;
            if (unchecked(now - _lastResizeRenderTick) < 12)
            {
                if (dwmRect.Left != tw.LastRect.Left || dwmRect.Top != tw.LastRect.Top)
                {
                    if (IsSmartKeyMode && tw.OverlayForm != null && tw.OverlayForm.IsHandleCreated)
                    {
                        bool zOk;
                        IntPtr insertAfter = NativeMethods.ResolveOverlayInsertAfter(tw.TargetHwnd, tw.OverlayForm.Handle, out zOk);
                        uint flags = NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER;
                        if (zOk) flags |= NativeMethods.SWP_NOZORDER;
                        NativeMethods.SetWindowPos(tw.OverlayForm.Handle, insertAfter, dwmRect.Left, dwmRect.Top, 0, 0, flags);
                    }
                }
                _resizeCatchupTimer.Stop();
                _resizeCatchupTimer.Start();
                return;
            }
            _lastResizeRenderTick = now;
            _resizeCatchupTimer.Stop();

            bool fastOk = false;
            if (IsSmartKeyMode && tw.OverlayForm != null)
            {
                fastOk = tw.OverlayForm.RenderFastResize(
                    tw.TargetHwnd,
                    dwmRect,
                    _config.WallpaperStrengthPercent,
                    _config.ContrastGuardPercent,
                    _config.SidebarOpacityPercent,
                    _config.InputBoxOpacityPercent);
            }
            else if (!IsSmartKeyMode && tw.BackingForm != null)
            {
                fastOk = tw.BackingForm.ResizeFast(tw.TargetHwnd, dwmRect);
            }

            if (fastOk)
            {
                tw.LastRect = dwmRect;
                tw.NeedsHqSettle = true;
                RestartHqSettleTimer();
                return;
            }

            SyncTrackedWindowFull(tw, false);
        }

        private void SyncTrackedWindowFull(TrackedWindow tw, bool forceRedraw)
        {
            if (tw == null || !NativeMethods.IsWindow(tw.TargetHwnd) || NativeMethods.IsIconic(tw.TargetHwnd))
            {
                return;
            }

            NativeMethods.RECT dwmRect;
            if (!NativeMethods.TryGetVisibleWindowRect(tw.TargetHwnd, out dwmRect))
            {
                return;
            }

            bool isZoomed = NativeMethods.IsZoomed(tw.TargetHwnd);
            int exStyle = NativeMethods.GetWindowLongPtr(tw.TargetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
            bool isTopMost = (exStyle & NativeMethods.WS_EX_TOPMOST) != 0;

            tw.LastRect = dwmRect;
            tw.LastMaximized = isZoomed;
            tw.NeedsHqSettle = false;

            EnsureSourceBitmapLoaded();

            if (IsSmartKeyMode)
            {
                if (tw.OverlayForm == null)
                {
                    tw.OverlayForm = new SmartOverlayForm();
                }

                tw.OverlayForm.RenderAndUpload(
                    tw.TargetHwnd,
                    dwmRect,
                    _sourceBitmap,
                    _config.FitMode,
                    _config.DimPercent,
                    _config.BlurRadius,
                    _renderVersion,
                    _config.WallpaperStrengthPercent,
                    _config.ContrastGuardPercent,
                    _config.SidebarOpacityPercent,
                    _config.InputBoxOpacityPercent,
                    forceRedraw);

                tw.OverlayForm.SyncPositionAndZOrder(tw.TargetHwnd, dwmRect, isZoomed, isTopMost);
            }
            else
            {
                if (tw.BackingForm == null)
                {
                    tw.BackingForm = new BackingWallpaperForm();
                }

                ApplyOpacity(tw, _config.OpacityPercent);

                tw.BackingForm.SyncPositionAndZOrder(
                    tw.TargetHwnd,
                    dwmRect,
                    isZoomed,
                    isTopMost,
                    _sourceBitmap,
                    _config.FitMode,
                    _config.DimPercent,
                    _config.BlurRadius,
                    _renderVersion);
            }
        }

        private void QueueSync()
        {
            if (_disposed || _marshalControl.IsDisposed || !_marshalControl.IsHandleCreated)
            {
                return;
            }
            if (Interlocked.Exchange(ref _syncQueued, 1) != 0)
            {
                return;
            }
            try
            {
                _marshalControl.BeginInvoke(new MethodInvoker(RunQueuedSync));
            }
            catch
            {
                Interlocked.Exchange(ref _syncQueued, 0);
            }
        }

        private void RunQueuedSync()
        {
            Interlocked.Exchange(ref _syncQueued, 0);
            if (!_disposed && !_isMovingOrSizing)
            {
                SyncAll();
            }
        }

        public void SyncAll()
        {
            if (_disposed)
            {
                return;
            }

            if (!_config.Enabled)
            {
                if (_tracked.Count > 0)
                {
                    RestoreAll();
                }
                else if (_sourceBitmap != null)
                {
                    ReleaseSourceBitmap();
                    NativeMethods.TrimProcessMemory();
                }
                UpdateRegionProbeTimerState();
                NotifyStatusIfChanged();
                return;
            }

            bool smartMode = IsSmartKeyMode;
            List<IntPtr> activeTargets = FindGeminiWindows();
            HashSet<IntPtr> activeSet = new HashSet<IntPtr>(activeTargets);

            List<IntPtr> toRemove = new List<IntPtr>();
            foreach (KeyValuePair<IntPtr, TrackedWindow> kv in _tracked)
            {
                if (!activeSet.Contains(kv.Key))
                {
                    toRemove.Add(kv.Key);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                IntPtr hwnd = toRemove[i];
                TrackedWindow tw = _tracked[hwnd];
                _tracked.Remove(hwnd);
                RestoreWindow(tw);
            }

            for (int i = 0; i < activeTargets.Count; i++)
            {
                IntPtr hwnd = activeTargets[i];
                TrackedWindow tw;
                if (!_tracked.TryGetValue(hwnd, out tw))
                {
                    tw = CreateTrackedWindow(hwnd, smartMode);
                    _tracked[hwnd] = tw;
                }

                SyncTrackedWindowFull(tw, _forceSmartRedraw);
            }

            if (activeTargets.Count == 0 && _sourceBitmap != null)
            {
                ReleaseSourceBitmap();
                NativeMethods.TrimProcessMemory();
            }

            _forceSmartRedraw = false;
            UpdateRegionProbeTimerState();
            NotifyStatusIfChanged();
        }

        private List<IntPtr> FindGeminiWindows()
        {
            List<IntPtr> result = new List<IntPtr>();
            HashSet<IntPtr> seen = new HashSet<IntPtr>();

            foreach (IntPtr manualHwnd in _manualTargets)
            {
                if (IsEligibleWindow(manualHwnd, true) && !seen.Contains(manualHwnd))
                {
                    seen.Add(manualHwnd);
                    result.Add(manualHwnd);
                }
            }

            HashSet<uint> geminiPids = new HashSet<uint>();
            try
            {
                Process[] procs = Process.GetProcessesByName("Gemini");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        geminiPids.Add((uint)procs[i].Id);
                    }
                    finally
                    {
                        procs[i].Dispose();
                    }
                }
            }
            catch
            {
            }

            if (geminiPids.Count > 0)
            {
                NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                    if (geminiPids.Contains(pid) && IsEligibleWindow(hwnd, false) && !seen.Contains(hwnd))
                    {
                        seen.Add(hwnd);
                        result.Add(hwnd);
                    }
                    return true;
                }, IntPtr.Zero);
            }

            return result;
        }

        public static bool IsEligibleWindowForTest(IntPtr hwnd, bool skipClassCheck)
        {
            return IsEligibleWindow(hwnd, skipClassCheck);
        }

        private static bool IsEligibleWindow(IntPtr hwnd, bool skipClassCheck)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            {
                return false;
            }
            if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd))
            {
                return false;
            }
            if (NativeMethods.IsWindowCloaked(hwnd))
            {
                return false;
            }

            if (!skipClassCheck)
            {
                string cls = NativeMethods.GetWindowClassName(hwnd);
                if (!cls.StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal))
                {
                    return false;
                }
                if (NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER) != IntPtr.Zero)
                {
                    return false;
                }
                int exStyle = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0)
                {
                    return false;
                }
                int style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt32();
                if ((style & (NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME | NativeMethods.WS_MINIMIZEBOX)) == 0)
                {
                    return false;
                }
            }

            NativeMethods.RECT rect;
            if (!NativeMethods.TryGetVisibleWindowRect(hwnd, out rect))
            {
                return false;
            }
            return rect.Width >= 300 && rect.Height >= 200;
        }

        private static TrackedWindow CreateTrackedWindow(IntPtr hwnd, bool smartMode)
        {
            int ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
            TrackedWindow tw = new TrackedWindow();
            tw.TargetHwnd = hwnd;
            tw.OriginallyLayered = (ex & NativeMethods.WS_EX_LAYERED) != 0;
            tw.AppliedAlpha = 255;
            if (smartMode)
            {
                tw.OverlayForm = new SmartOverlayForm();
            }
            else
            {
                tw.BackingForm = new BackingWallpaperForm();
            }
            return tw;
        }

        private static void ApplyOpacity(TrackedWindow tw, int opacityPercent)
        {
            if (tw == null || tw.TargetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(tw.TargetHwnd))
            {
                return;
            }

            if (opacityPercent < 55) opacityPercent = 55;
            if (opacityPercent > 100) opacityPercent = 100;
            byte targetAlpha = (byte)Math.Round(opacityPercent * 255.0 / 100.0);

            int ex = NativeMethods.GetWindowLongPtr(tw.TargetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
            if ((ex & NativeMethods.WS_EX_LAYERED) == 0)
            {
                NativeMethods.SetWindowLongPtr(
                    tw.TargetHwnd,
                    NativeMethods.GWL_EXSTYLE,
                    new IntPtr(ex | NativeMethods.WS_EX_LAYERED));
                tw.AppliedAlpha = 0;
            }

            if (tw.AppliedAlpha != targetAlpha)
            {
                NativeMethods.SetLayeredWindowAttributes(tw.TargetHwnd, 0, targetAlpha, NativeMethods.LWA_ALPHA);
                tw.AppliedAlpha = targetAlpha;
            }
        }

        private static void RestoreWindow(TrackedWindow tw)
        {
            if (tw == null)
            {
                return;
            }

            try
            {
                if (tw.TargetHwnd != IntPtr.Zero && NativeMethods.IsWindow(tw.TargetHwnd))
                {
                    int ex = NativeMethods.GetWindowLongPtr(tw.TargetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                    if ((ex & NativeMethods.WS_EX_LAYERED) != 0)
                    {
                        NativeMethods.SetLayeredWindowAttributes(tw.TargetHwnd, 0, 255, NativeMethods.LWA_ALPHA);
                        if (!tw.OriginallyLayered)
                        {
                            NativeMethods.SetWindowLongPtr(
                                tw.TargetHwnd,
                                NativeMethods.GWL_EXSTYLE,
                                new IntPtr(ex & ~NativeMethods.WS_EX_LAYERED));
                        }
                    }
                }
            }
            catch
            {
            }

            if (tw.BackingForm != null)
            {
                try
                {
                    tw.BackingForm.HideSafely();
                    tw.BackingForm.Dispose();
                }
                catch
                {
                }
                tw.BackingForm = null;
            }

            if (tw.OverlayForm != null)
            {
                try
                {
                    tw.OverlayForm.HideSafely();
                    tw.OverlayForm.Dispose();
                }
                catch
                {
                }
                tw.OverlayForm = null;
            }
        }

        public void RestoreAll()
        {
            List<TrackedWindow> snapshot = new List<TrackedWindow>(_tracked.Values);
            _tracked.Clear();
            for (int i = 0; i < snapshot.Count; i++)
            {
                RestoreWindow(snapshot[i]);
            }
            ReleaseSourceBitmap();
            UpdateRegionProbeTimerState();
            NotifyStatusIfChanged();
            NativeMethods.TrimProcessMemory();
        }

        private void NotifyStatusIfChanged()
        {
            int count = _tracked.Count;
            if (count != _lastReportedCount)
            {
                _lastReportedCount = count;
                EventHandler handler = StatusChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            try
            {
                _pollTimer.Stop();
                _pollTimer.Dispose();
            }
            catch
            {
            }

            try
            {
                _regionProbeTimer.Stop();
                _regionProbeTimer.Dispose();
            }
            catch
            {
            }

            try
            {
                _dragSyncTimer.Stop();
                _dragSyncTimer.Dispose();
            }
            catch
            {
            }

            try
            {
                _hqSettleTimer.Stop();
                _hqSettleTimer.Dispose();
            }
            catch
            {
            }

            try
            {
                _resizeCatchupTimer.Stop();
                _resizeCatchupTimer.Dispose();
            }
            catch
            {
            }

            try
            {
                _postMoveZOrderTimer.Stop();
                _postMoveZOrderTimer.Dispose();
            }
            catch
            {
            }

            if (_hookSystem != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_hookSystem);
                _hookSystem = IntPtr.Zero;
            }
            if (_hookObject != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_hookObject);
                _hookObject = IntPtr.Zero;
            }

            RestoreAll();

            if (_sourceBitmap != null)
            {
                _sourceBitmap.Dispose();
                _sourceBitmap = null;
            }

            if (!_marshalControl.IsDisposed)
            {
                _marshalControl.Dispose();
            }
        }
    }
}
