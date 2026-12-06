using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GeminiWallpaperCompanion
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = @"Local\GeminiWallpaperCompanion_SingleInstance";

        [STAThread]
        public static int Main(string[] args)
        {
            NativeMethods.EnablePerMonitorDpiV2();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool runSelfTest = false;
            bool exitRunning = false;
            bool startSilent = false;
            bool launchGemini = false;
            string selfTestLogPath = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--self-test", StringComparison.OrdinalIgnoreCase))
                    {
                        runSelfTest = true;
                    }
                    else if (string.Equals(args[i], "--exit", StringComparison.OrdinalIgnoreCase))
                    {
                        exitRunning = true;
                    }
                    else if (string.Equals(args[i], "--silent", StringComparison.OrdinalIgnoreCase))
                    {
                        startSilent = true;
                    }
                    else if (string.Equals(args[i], "--launch-gemini", StringComparison.OrdinalIgnoreCase))
                    {
                        launchGemini = true;
                        startSilent = true;
                    }
                    else if (string.Equals(args[i], "--self-test-log", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        selfTestLogPath = args[i + 1];
                        i++;
                    }
                }
            }

            if (exitRunning)
            {
                uint exitMsg = NativeMethods.RegisterWindowMessage(TrayApplicationContext.ExitGracefullyMessageName);
                if (exitMsg != 0)
                {
                    NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, exitMsg, IntPtr.Zero, IntPtr.Zero);
                }
                return 0;
            }

            if (runSelfTest)
            {
                return RunSelfTest(selfTestLogPath);
            }

            if (launchGemini)
            {
                LaunchOfficialGeminiDesktop();
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (!startSilent)
                    {
                        uint msg = NativeMethods.RegisterWindowMessage(TrayApplicationContext.ShowSettingsMessageName);
                        if (msg != 0)
                        {
                            NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, msg, IntPtr.Zero, IntPtr.Zero);
                        }
                    }
                    return 0;
                }

                string defaultWallpaper = AppConfig.GetDefaultWallpaperPath();
                if (!File.Exists(defaultWallpaper))
                {
                    try
                    {
                        ImageProcessor.GenerateSampleAuroraImage(defaultWallpaper);
                    }
                    catch
                    {
                    }
                }

                string configPath = AppConfig.GetDefaultConfigPath();
                AppConfig config = AppConfig.Load(configPath);
                config.Save(configPath);

                using (TrayApplicationContext context = new TrayApplicationContext(config, configPath, startSilent))
                {
                    Application.Run(context);
                }

                return 0;
            }
        }

        private static void LaunchOfficialGeminiDesktop()
        {
            try
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string geminiExe = Path.Combine(localAppData, "Google", "Gemini", "Gemini.exe");
                if (File.Exists(geminiExe))
                {
                    ProcessStartInfo psi = new ProcessStartInfo(geminiExe);
                    psi.WorkingDirectory = Path.GetDirectoryName(geminiExe);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
            }
            catch
            {
            }
        }

        private static int RunSelfTest(string logPath)
        {
            List<string> lines = new List<string>();
            bool allPassed = true;

            string tempDir = Path.Combine(Path.GetTempPath(), "GeminiWallpaperSelfTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                // 1. Sample aurora PNG generation & WIC/GDI+ reload
                string samplePath = Path.Combine(tempDir, "aurora.png");
                ImageProcessor.GenerateSampleAuroraImage(samplePath);
                if (!File.Exists(samplePath))
                {
                    allPassed = false;
                    lines.Add("[FAIL] GenerateSampleAuroraImage did not create file.");
                }
                else
                {
                    using (Bitmap loaded = ImageProcessor.LoadStaticImage(samplePath))
                    {
                        if (loaded == null || loaded.Width != 1920 || loaded.Height != 1080)
                        {
                            allPassed = false;
                            lines.Add(string.Format("[FAIL] LoadStaticImage returned unexpected size: {0}",
                                loaded == null ? "null" : string.Format("{0}x{1}", loaded.Width, loaded.Height)));
                        }
                        else
                        {
                            using (Bitmap scaled = ImageProcessor.LoadStaticImage(samplePath, 640))
                            {
                                if (scaled != null && scaled.Width == 640 && scaled.Height == 360)
                                {
                                    NativeMethods.TrimProcessMemory();
                                    lines.Add("[PASS] Image generation, WIC/GDI+ decode (1920x1080), and direct downscale decode (640x360)");
                                }
                                else
                                {
                                    allPassed = false;
                                    lines.Add(string.Format("[FAIL] LoadStaticImage(samplePath, 640) returned unexpected size: {0}",
                                        scaled == null ? "null" : string.Format("{0}x{1}", scaled.Width, scaled.Height)));
                                }
                            }
                        }

                        // 2. RenderWallpaper across all 4 FitModes + dim + blur
                        string[] modes = new string[] { "Cover", "Contain", "Stretch", "Center" };
                        bool renderOk = true;
                        for (int i = 0; i < modes.Length; i++)
                        {
                            using (Bitmap rendered = ImageProcessor.RenderWallpaper(loaded, 640, 360, modes[i], 20, i == 0 ? 8 : 0))
                            {
                                if (rendered == null || rendered.Width != 640 || rendered.Height != 360)
                                {
                                    renderOk = false;
                                    lines.Add(string.Format("[FAIL] RenderWallpaper failed for mode {0}", modes[i]));
                                }
                            }
                        }
                        if (renderOk)
                        {
                            lines.Add("[PASS] RenderWallpaper across Cover, Contain, Stretch, Center with dim and blur");
                        }
                        else
                        {
                            allPassed = false;
                        }
                    }
                }

                // 3. AppConfig save/reload round-trip + backwards-compatibility check
                string cfgPath = Path.Combine(tempDir, "config.json");
                AppConfig cfg = new AppConfig();
                cfg.Enabled = true;
                cfg.ImagePath = samplePath;
                cfg.OpacityPercent = 88;
                cfg.WallpaperStrengthPercent = 92;
                cfg.ContrastGuardPercent = 28;
                cfg.SidebarOpacityPercent = 70;
                cfg.InputBoxOpacityPercent = 60;
                cfg.DimPercent = 25;
                cfg.BlurRadius = 6;
                cfg.FitMode = "Contain";
                cfg.HotkeyEnabled = false;
                cfg.AddRecentImage(samplePath);
                cfg.Save(cfgPath);

                AppConfig reloaded = AppConfig.Load(cfgPath);
                string legacyCfgPath = Path.Combine(tempDir, "legacy_config.json");
                File.WriteAllText(legacyCfgPath, "{\"Enabled\":true,\"OpacityPercent\":88}", Encoding.UTF8);
                AppConfig legacyLoaded = AppConfig.Load(legacyCfgPath);
                int builtInCount = AppConfig.GetBuiltInWallpaperPaths().Count;

                if (reloaded.Enabled == true &&
                    string.Equals(reloaded.ImagePath, samplePath, StringComparison.OrdinalIgnoreCase) &&
                    reloaded.OpacityPercent == 88 &&
                    reloaded.WallpaperStrengthPercent == 92 &&
                    reloaded.ContrastGuardPercent == 28 &&
                    reloaded.SidebarOpacityPercent == 70 &&
                    reloaded.InputBoxOpacityPercent == 60 &&
                    reloaded.DimPercent == 25 &&
                    reloaded.BlurRadius == 6 &&
                    reloaded.FitMode == "Contain" &&
                    reloaded.HotkeyEnabled == false &&
                    reloaded.RecentImages.Count == 1 &&
                    legacyLoaded.RecentImages.Count == builtInCount &&
                    legacyLoaded.ContrastGuardPercent == 22 &&
                    legacyLoaded.SidebarOpacityPercent == 85 &&
                    legacyLoaded.InputBoxOpacityPercent == 85)
                {
                    bool removedOk = reloaded.RemoveRecentImage(samplePath) && reloaded.RecentImages.Count == 0;
                    reloaded.AddRecentImage(samplePath);
                    bool clearedOk = reloaded.RecentImages.Count == 1 && reloaded.ClearRecentImages() && reloaded.RecentImages.Count == 0;
                    reloaded.Save(cfgPath);
                    AppConfig clearedReloaded = AppConfig.Load(cfgPath);
                    bool persistedClearOk = clearedReloaded.RecentImages.Count == 0;
                    reloaded.AddRecentImage(samplePath);
                    reloaded.Save(cfgPath);

                    if (removedOk && clearedOk && persistedClearOk)
                    {
                        lines.Add("[PASS] AppConfig save/reload round-trip, legacy defaults, and RecentImages remove/clear");
                    }
                    else
                    {
                        allPassed = false;
                        lines.Add(string.Format("[FAIL] AppConfig RecentImages remove/clear failed (removed={0}, cleared={1}, persisted={2})",
                            removedOk, clearedOk, persistedClearOk));
                    }
                }
                else
                {
                    allPassed = false;
                    lines.Add("[FAIL] AppConfig round-trip or legacy default mismatch");
                }

                // 4. Mock WinForms target window + GeminiTracker tracking, opacity, Z-order, move/resize, and restore
                using (Form mockTarget = new Form())
                {
                    mockTarget.Text = "MockGeminiTarget";
                    mockTarget.StartPosition = FormStartPosition.Manual;
                    mockTarget.Location = new Point(120, 100);
                    mockTarget.Size = new Size(520, 380);
                    mockTarget.ShowInTaskbar = false;
                    mockTarget.Show();
                    Application.DoEvents();

                    IntPtr targetHwnd = mockTarget.Handle;
                    int initialEx = NativeMethods.GetWindowLongPtr(targetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                    bool initiallyLayered = (initialEx & NativeMethods.WS_EX_LAYERED) != 0;

                    AppConfig trackCfg = new AppConfig();
                    trackCfg.Enabled = true;
                    trackCfg.RenderMode = "Translucent";
                    trackCfg.ImagePath = samplePath;
                    trackCfg.OpacityPercent = 88;
                    trackCfg.DimPercent = 20;
                    trackCfg.BlurRadius = 0;
                    trackCfg.FitMode = "Cover";

                    using (GeminiTracker tracker = new GeminiTracker(trackCfg))
                    {
                        tracker.AttachSpecificWindow(targetHwnd);
                        tracker.SyncAll();
                        Application.DoEvents();

                        // Check opacity & WS_EX_LAYERED
                        int trackedEx = NativeMethods.GetWindowLongPtr(targetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                        uint crKey;
                        byte alpha;
                        uint flags;
                        bool gotLayered = NativeMethods.GetLayeredWindowAttributes(targetHwnd, out crKey, out alpha, out flags);
                        byte expectedAlpha = (byte)Math.Round(88 * 255.0 / 100.0); // 224

                        if ((trackedEx & NativeMethods.WS_EX_LAYERED) != 0 && gotLayered && Math.Abs(alpha - expectedAlpha) <= 1)
                        {
                            lines.Add(string.Format("[PASS] Mock target opacity applied (alpha={0}, expected={1})", alpha, expectedAlpha));
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add(string.Format("[FAIL] Mock target opacity check failed (ex=0x{0:X}, gotLayered={1}, alpha={2})", trackedEx, gotLayered, alpha));
                        }

                        // Check Z-order GW_HWNDNEXT == backing window
                        IntPtr nextHwnd = NativeMethods.GetWindow(targetHwnd, NativeMethods.GW_HWNDNEXT);
                        int backingEx = nextHwnd != IntPtr.Zero
                            ? NativeMethods.GetWindowLongPtr(nextHwnd, NativeMethods.GWL_EXSTYLE).ToInt32()
                            : 0;
                        int requiredBackingMask = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT;

                        if (nextHwnd != IntPtr.Zero && (backingEx & requiredBackingMask) == requiredBackingMask)
                        {
                            lines.Add(string.Format("[PASS] Backing window Z-order (GW_HWNDNEXT) and ExStyles verified (0x{0:X})", backingEx));
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add(string.Format("[FAIL] Backing window Z-order/ExStyle check failed (nextHwnd=0x{0:X}, backingEx=0x{1:X})", nextHwnd.ToInt64(), backingEx));
                        }

                        // Check rect alignment
                        NativeMethods.RECT targetRect;
                        NativeMethods.RECT backingRect = new NativeMethods.RECT();
                        bool gotTargetRect = NativeMethods.TryGetVisibleWindowRect(targetHwnd, out targetRect);
                        bool gotBackingRect = nextHwnd != IntPtr.Zero && NativeMethods.GetWindowRect(nextHwnd, out backingRect);
                        if (gotTargetRect && gotBackingRect && targetRect.EqualsRect(backingRect))
                        {
                            lines.Add(string.Format("[PASS] Backing rect aligned with target visible rect ({0},{1},{2},{3})",
                                backingRect.Left, backingRect.Top, backingRect.Right, backingRect.Bottom));
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add("[FAIL] Backing rect alignment mismatch");
                        }

                        // Move/Resize target and verify sync
                        mockTarget.Location = new Point(180, 140);
                        mockTarget.Size = new Size(640, 420);
                        Application.DoEvents();
                        tracker.SyncAll();
                        Application.DoEvents();

                        NativeMethods.RECT movedTargetRect;
                        NativeMethods.RECT movedBackingRect = new NativeMethods.RECT();
                        bool gotMovedTarget = NativeMethods.TryGetVisibleWindowRect(targetHwnd, out movedTargetRect);
                        bool gotMovedBacking = nextHwnd != IntPtr.Zero && NativeMethods.GetWindowRect(nextHwnd, out movedBackingRect);
                        if (gotMovedTarget && gotMovedBacking && movedTargetRect.EqualsRect(movedBackingRect))
                        {
                            lines.Add(string.Format("[PASS] Move/Resize tracking verified ({0},{1},{2},{3})",
                                movedBackingRect.Left, movedBackingRect.Top, movedBackingRect.Right, movedBackingRect.Bottom));
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add("[FAIL] Move/Resize tracking mismatch");
                        }

                        // RestoreAll and verify original WS_EX_LAYERED state restored
                        tracker.ClearManualTargets();
                        tracker.RestoreAll();
                        Application.DoEvents();
                        int restoredEx = NativeMethods.GetWindowLongPtr(targetHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                        bool restoredLayered = (restoredEx & NativeMethods.WS_EX_LAYERED) != 0;
                        if (restoredLayered == initiallyLayered)
                        {
                            lines.Add("[PASS] RestoreAll restored target WS_EX_LAYERED to original state");
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add(string.Format("[FAIL] RestoreAll failed (initiallyLayered={0}, restoredLayered={1})", initiallyLayered, restoredLayered));
                        }
                    }
                }

                // 5. SmartKey mode test: region detection + Hardware Additive (A=0) + fast 0-render drag + restore
                int bufW = 560;
                int bufH = 360;
                byte[] synBgra = new byte[bufW * bufH * 4];
                for (int y = 0; y < bufH; y++)
                {
                    for (int x = 0; x < bufW; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        byte pr = 15;
                        byte pg = 15;
                        byte pb = 15;
                        if (x < 140)
                        {
                            pr = 31; pg = 31; pb = 31;
                        }
                        else if (x >= 180 && x < 500 && y >= 150 && y < 230)
                        {
                            pr = 30; pg = 31; pb = 33;
                        }
                        synBgra[idx] = pb;
                        synBgra[idx + 1] = pg;
                        synBgra[idx + 2] = pr;
                        synBgra[idx + 3] = 255;
                    }
                }
                int detSideX;
                Rectangle detInput;
                SmartOverlayForm.DetectRegionsFromBgraBufferForTest(synBgra, bufW, bufH, out detSideX, out detInput);
                if (detSideX >= 136 && detSideX <= 144 &&
                    !detInput.IsEmpty && detInput.X >= 172 && detInput.X <= 188 &&
                    detInput.Y >= 146 && detInput.Y <= 154 && detInput.Width >= 300 && detInput.Height >= 70)
                {
                    lines.Add(string.Format("[PASS] SmartKey region detection verified (sidebarX={0}, input={1})", detSideX, detInput));
                }
                else
                {
                    allPassed = false;
                    lines.Add(string.Format("[FAIL] SmartKey region detection mismatch (sidebarX={0}, input={1})", detSideX, detInput));
                }

                // Occluded input box regression test: right third blocked by pet + send button, left has typed white text
                byte[] occBgra = (byte[])synBgra.Clone();
                for (int y = 150; y < 230; y++)
                {
                    for (int x = 410; x < 500; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        occBgra[idx] = 90; occBgra[idx + 1] = 210; occBgra[idx + 2] = 250; occBgra[idx + 3] = 255;
                    }
                    for (int x = 470; x < 495; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        occBgra[idx] = 250; occBgra[idx + 1] = 140; occBgra[idx + 2] = 140; occBgra[idx + 3] = 255;
                    }
                }
                for (int y = 165; y < 185; y++)
                {
                    for (int x = 195; x < 240; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        occBgra[idx] = 235; occBgra[idx + 1] = 235; occBgra[idx + 2] = 235; occBgra[idx + 3] = 255;
                    }
                }
                int occSideX;
                Rectangle occInput;
                SmartOverlayForm.DetectRegionsFromBgraBufferForTest(occBgra, bufW, bufH, out occSideX, out occInput);
                if (occSideX >= 136 && occSideX <= 144 &&
                    !occInput.IsEmpty && occInput.X >= 172 && occInput.X <= 188 &&
                    occInput.Right >= 492 && occInput.Width >= 304 && occInput.Height >= 72)
                {
                    lines.Add(string.Format("[PASS] Occluded input box recovery verified (sidebarX={0}, input={1})", occSideX, occInput));
                }
                else
                {
                    allPassed = false;
                    lines.Add(string.Format("[FAIL] Occluded input box recovery failed (sidebarX={0}, input={1})", occSideX, occInput));
                }

                // Stray-artifact & Share-screen pill regression test: dotted lines, anti-aliased text, and stray vertical pixels must not bloat inputRect
                byte[] strayBgra = (byte[])synBgra.Clone();
                for (int y = 120; y <= 260; y++)
                {
                    for (int x = 158; x <= 159; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        strayBgra[idx] = 33; strayBgra[idx + 1] = 31; strayBgra[idx + 2] = 31; strayBgra[idx + 3] = 255;
                    }
                }
                for (int y = 160; y <= 220; y++)
                {
                    for (int x = 516; x <= 517; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        strayBgra[idx] = 33; strayBgra[idx + 1] = 31; strayBgra[idx + 2] = 30; strayBgra[idx + 3] = 255;
                    }
                }
                int[] strayYs = new int[] { 138, 139, 243, 244 };
                for (int i = 0; i < strayYs.Length; i++)
                {
                    int sy = strayYs[i];
                    for (int x = 260; x <= 261; x++)
                    {
                        int idx = (sy * bufW + x) * 4;
                        strayBgra[idx] = 33; strayBgra[idx + 1] = 31; strayBgra[idx + 2] = 30; strayBgra[idx + 3] = 255;
                    }
                    for (int x = 350; x <= 351; x++)
                    {
                        int idx = (sy * bufW + x) * 4;
                        strayBgra[idx] = 33; strayBgra[idx + 1] = 31; strayBgra[idx + 2] = 30; strayBgra[idx + 3] = 255;
                    }
                }
                for (int y = 200; y <= 222; y++)
                {
                    for (int x = 200; x <= 310; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        strayBgra[idx] = 65; strayBgra[idx + 1] = 60; strayBgra[idx + 2] = 60; strayBgra[idx + 3] = 255;
                    }
                }
                int straySideX;
                Rectangle strayInput;
                SmartOverlayForm.DetectRegionsFromBgraBufferForTest(strayBgra, bufW, bufH, out straySideX, out strayInput);
                if (straySideX >= 136 && straySideX <= 144 &&
                    !strayInput.IsEmpty &&
                    strayInput.X >= 177 && strayInput.X <= 183 &&
                    strayInput.Right >= 497 && strayInput.Right <= 503 &&
                    strayInput.Y >= 147 && strayInput.Y <= 153 &&
                    strayInput.Bottom >= 227 && strayInput.Bottom <= 233)
                {
                    lines.Add(string.Format("[PASS] Stray-artifact & pill input box bounds verified (sidebarX={0}, input={1})", straySideX, strayInput));
                }
                else
                {
                    allPassed = false;
                    lines.Add(string.Format("[FAIL] Stray-artifact & pill input box bounds bloated (sidebarX={0}, input={1})", straySideX, strayInput));
                }

                // Tall code block above input box regression test: must lock onto bottom-most input box
                int tallW = 560;
                int tallH = 420;
                byte[] tallBgra = new byte[tallW * tallH * 4];
                for (int y = 0; y < tallH; y++)
                {
                    for (int x = 0; x < tallW; x++)
                    {
                        int idx = (y * tallW + x) * 4;
                        byte pr = 15;
                        byte pg = 15;
                        byte pb = 15;
                        if (x < 140)
                        {
                            pr = 31; pg = 31; pb = 31;
                        }
                        else if (x >= 170 && x < 510 && y >= 120 && y <= 210)
                        {
                            pr = 30; pg = 31; pb = 33;
                        }
                        else if (x >= 180 && x < 500 && y >= 250 && y < 330)
                        {
                            pr = 30; pg = 31; pb = 33;
                        }
                        tallBgra[idx] = pb;
                        tallBgra[idx + 1] = pg;
                        tallBgra[idx + 2] = pr;
                        tallBgra[idx + 3] = 255;
                    }
                }
                int tallSideX;
                Rectangle tallInput;
                SmartOverlayForm.DetectRegionsFromBgraBufferForTest(tallBgra, tallW, tallH, out tallSideX, out tallInput);
                if (tallSideX >= 136 && tallSideX <= 144 &&
                    !tallInput.IsEmpty &&
                    tallInput.Y >= 247 && tallInput.Y <= 253 &&
                    tallInput.Bottom >= 327 && tallInput.Bottom <= 333)
                {
                    lines.Add(string.Format("[PASS] Bottom-most input box preferred over upper code block (sidebarX={0}, input={1})", tallSideX, tallInput));
                }
                else
                {
                    allPassed = false;
                    lines.Add(string.Format("[FAIL] Upper code block hijacked input box detection (sidebarX={0}, input={1})", tallSideX, tallInput));
                }

                // Off-center input box regression test: asymmetric layout over clean #131314 background must not bloat left edge
                int asymW = 600;
                int asymH = 360;
                byte[] asymBgra = new byte[asymW * asymH * 4];
                for (int y = 0; y < asymH; y++)
                {
                    for (int x = 0; x < asymW; x++)
                    {
                        int idx = (y * asymW + x) * 4;
                        byte pr = 15;
                        byte pg = 15;
                        byte pb = 15;
                        if (x < 48)
                        {
                            pr = 31; pg = 31; pb = 31;
                        }
                        else if (x >= 200 && x <= 540 && y >= 150 && y < 230)
                        {
                            pr = 30; pg = 31; pb = 33;
                        }
                        asymBgra[idx] = pb;
                        asymBgra[idx + 1] = pg;
                        asymBgra[idx + 2] = pr;
                        asymBgra[idx + 3] = 255;
                    }
                }
                int asymSideX;
                Rectangle asymInput;
                SmartOverlayForm.DetectRegionsFromBgraBufferForTest(asymBgra, asymW, asymH, out asymSideX, out asymInput);
                if (asymSideX >= 45 && asymSideX <= 51 &&
                    !asymInput.IsEmpty &&
                    asymInput.X >= 197 && asymInput.X <= 203 &&
                    asymInput.Right >= 537 && asymInput.Right <= 543 &&
                    asymInput.Width >= 335 && asymInput.Width <= 345)
                {
                    lines.Add(string.Format("[PASS] Off-center input box bounds verified without left bloat (sidebarX={0}, input={1})", asymSideX, asymInput));
                }
                else
                {
                    allPassed = false;
                    lines.Add(string.Format("[FAIL] Off-center input box bloated (sidebarX={0}, input={1})", asymSideX, asymInput));
                }

                // Sidebar hover/icon gap regression test: 12px bright strip inside sidebar must not collapse sidebarX
                byte[] sideGapBgra = (byte[])synBgra.Clone();
                for (int y = 0; y < bufH; y++)
                {
                    for (int x = 60; x < 72; x++)
                    {
                        int idx = (y * bufW + x) * 4;
                        sideGapBgra[idx] = 85; sideGapBgra[idx + 1] = 75; sideGapBgra[idx + 2] = 70; sideGapBgra[idx + 3] = 255;
                    }
                }
                int sideGapX;
                Rectangle sideGapInput;
                SmartOverlayForm.DetectRegionsFromBgraBufferForTest(sideGapBgra, bufW, bufH, out sideGapX, out sideGapInput);
                if (sideGapX >= 136 && sideGapX <= 144)
                {
                    lines.Add(string.Format("[PASS] Sidebar hover-gap resilience verified (sidebarX={0})", sideGapX));
                }
                else
                {
                    allPassed = false;
                    lines.Add(string.Format("[FAIL] Sidebar hover-gap collapsed sidebarX={0}", sideGapX));
                }

                // Owned borderless popup filter test: must be rejected to prevent duplicate additive overlay
                using (Form ownerWin = new Form())
                using (Form popupWin = new Form())
                {
                    ownerWin.ShowInTaskbar = false;
                    ownerWin.Size = new Size(400, 300);
                    ownerWin.Show();

                    popupWin.Owner = ownerWin;
                    popupWin.FormBorderStyle = FormBorderStyle.None;
                    popupWin.ShowInTaskbar = false;
                    popupWin.Size = new Size(320, 240);
                    popupWin.Show();
                    Application.DoEvents();

                    if (!GeminiTracker.IsEligibleWindowForTest(popupWin.Handle, false))
                    {
                        lines.Add("[PASS] Owned borderless popup rejected by IsEligibleWindow");
                    }
                    else
                    {
                        allPassed = false;
                        lines.Add("[FAIL] Owned borderless popup was accepted by IsEligibleWindow");
                    }
                }

                using (Form mockSmart = new Form())
                {
                    mockSmart.Text = "MockGeminiSmartKey";
                    mockSmart.FormBorderStyle = FormBorderStyle.None;
                    mockSmart.StartPosition = FormStartPosition.Manual;
                    mockSmart.Location = new Point(140, 120);
                    mockSmart.Size = new Size(560, 360);
                    mockSmart.ShowInTaskbar = false;
                    mockSmart.Show();
                    Application.DoEvents();

                    IntPtr smartHwnd = mockSmart.Handle;
                    AppConfig smartCfg = new AppConfig();
                    smartCfg.Enabled = true;
                    smartCfg.RenderMode = "SmartKey";
                    smartCfg.ImagePath = samplePath;
                    smartCfg.WallpaperStrengthPercent = 92;
                    smartCfg.ContrastGuardPercent = 22;
                    smartCfg.SidebarOpacityPercent = 100;
                    smartCfg.InputBoxOpacityPercent = 100;
                    smartCfg.DimPercent = 0;
                    smartCfg.BlurRadius = 0;
                    smartCfg.FitMode = "Cover";

                    using (GeminiTracker smartTracker = new GeminiTracker(smartCfg))
                    {
                        smartTracker.AttachSpecificWindow(smartHwnd);
                        smartTracker.SyncAll();
                        Application.DoEvents();

                        int smartTargetEx = NativeMethods.GetWindowLongPtr(smartHwnd, NativeMethods.GWL_EXSTYLE).ToInt32();
                        if ((smartTargetEx & NativeMethods.WS_EX_LAYERED) == 0)
                        {
                            lines.Add("[PASS] SmartKey target WS_EX_LAYERED untouched (100% opaque)");
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add(string.Format("[FAIL] SmartKey unexpectedly modified target WS_EX_LAYERED (0x{0:X})", smartTargetEx));
                        }

                        IntPtr overlayHwnd = NativeMethods.GetWindow(smartHwnd, NativeMethods.GW_HWNDPREV);
                        int overlayEx = overlayHwnd != IntPtr.Zero
                            ? NativeMethods.GetWindowLongPtr(overlayHwnd, NativeMethods.GWL_EXSTYLE).ToInt32()
                            : 0;
                        int requiredOverlayMask = NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT;

                        if (overlayHwnd != IntPtr.Zero && (overlayEx & requiredOverlayMask) == requiredOverlayMask)
                        {
                            lines.Add(string.Format("[PASS] SmartKey overlay Z-order (GW_HWNDPREV) and ExStyles verified (0x{0:X})", overlayEx));
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add(string.Format("[FAIL] SmartKey overlay Z-order/ExStyle failed (overlayHwnd=0x{0:X}, ex=0x{1:X})", overlayHwnd.ToInt64(), overlayEx));
                        }

                        NativeMethods.RECT smartDwmRect;
                        NativeMethods.RECT overlayRect = new NativeMethods.RECT();
                        bool gotSmartDwm = NativeMethods.TryGetVisibleWindowRect(smartHwnd, out smartDwmRect);
                        bool gotOverlayRect = overlayHwnd != IntPtr.Zero && NativeMethods.GetWindowRect(overlayHwnd, out overlayRect);
                        if (gotSmartDwm && gotOverlayRect && smartDwmRect.EqualsRect(overlayRect))
                        {
                            lines.Add(string.Format("[PASS] SmartKey overlay rect aligned with target DWM rect ({0},{1},{2},{3})",
                                overlayRect.Left, overlayRect.Top, overlayRect.Right, overlayRect.Bottom));
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add("[FAIL] SmartKey overlay rect alignment mismatch");
                        }

                        SmartOverlayForm overlay = smartTracker.GetSmartOverlayForTest(smartHwnd);
                        if (overlay != null)
                        {
                            overlay.SetDetectedRegionsForTest(140, new Rectangle(180, 150, 320, 80));
                            smartTracker.UpdateConfig(smartCfg);
                            Application.DoEvents();

                            byte rBg, gBg, bBg, aBg;
                            byte rSide, gSide, bSide, aSide;
                            byte rIn, gIn, bIn, aIn;
                            bool p1 = overlay.TryReadOverlayPixelAt(260, 80, out rBg, out gBg, out bBg, out aBg);
                            bool p2 = overlay.TryReadOverlayPixelAt(70, 200, out rSide, out gSide, out bSide, out aSide);
                            bool p3 = overlay.TryReadOverlayPixelAt(320, 190, out rIn, out gIn, out bIn, out aIn);

                            if (p1 && p2 && p3 &&
                                aBg == Math.Max(rBg, Math.Max(gBg, bBg)) && aBg > 0 &&
                                aSide == 0 && aIn == 0 &&
                                (rBg + gBg + bBg) > 20 &&
                                rSide == 0 && gSide == 0 && bSide == 0 &&
                                rIn == 0 && gIn == 0 && bIn == 0)
                            {
                                lines.Add(string.Format("[PASS] SmartKey premultiplied alpha (A=maxRGB, 100% solid side/input) verified (bgSum={0}, bgA={1})", rBg + gBg + bBg, aBg));
                            }
                            else
                            {
                                allPassed = false;
                                lines.Add(string.Format("[FAIL] SmartKey premultiplied alpha 100% check failed (bg=({0},{1},{2},{3}), side=({4},{5},{6},{7}), in=({8},{9},{10},{11}))",
                                    rBg, gBg, bBg, aBg, rSide, gSide, bSide, aSide, rIn, gIn, bIn, aIn));
                            }

                            smartCfg.SidebarOpacityPercent = 50;
                            smartCfg.InputBoxOpacityPercent = 50;
                            smartTracker.UpdateConfig(smartCfg);
                            Application.DoEvents();

                            overlay.TryReadOverlayPixelAt(70, 200, out rSide, out gSide, out bSide, out aSide);
                            overlay.TryReadOverlayPixelAt(320, 190, out rIn, out gIn, out bIn, out aIn);
                            if (aSide == Math.Max(rSide, Math.Max(gSide, bSide)) &&
                                aIn == Math.Max(rIn, Math.Max(gIn, bIn)) &&
                                (rSide + gSide + bSide) > 10 &&
                                (rIn + gIn + bIn) > 10)
                            {
                                lines.Add(string.Format("[PASS] SmartKey 50% side/input opacity premultiplied alpha verified (sideSum={0}, inSum={1})",
                                    rSide + gSide + bSide, rIn + gIn + bIn));
                            }
                            else
                            {
                                allPassed = false;
                                lines.Add(string.Format("[FAIL] SmartKey 50% side/input opacity check failed (sideSum={0}, inSum={1})",
                                    rSide + gSide + bSide, rIn + gIn + bIn));
                            }

                            int rendersBeforeDrag = overlay.RenderCount;
                            mockSmart.Location = new Point(220, 160);
                            Application.DoEvents();
                            smartTracker.SyncTrackedWindowPositionForTest(smartHwnd);

                            NativeMethods.RECT movedDwm;
                            NativeMethods.RECT movedOvl = new NativeMethods.RECT();
                            bool gotMovedDwm = NativeMethods.TryGetVisibleWindowRect(smartHwnd, out movedDwm);
                            bool gotMovedOvl = NativeMethods.GetWindowRect(overlayHwnd, out movedOvl);
                            if (gotMovedDwm && gotMovedOvl && movedDwm.EqualsRect(movedOvl) && overlay.RenderCount == rendersBeforeDrag)
                            {
                                lines.Add(string.Format("[PASS] Fast drag verified: 0 re-renders (RenderCount={0}), rect=({1},{2},{3},{4})",
                                    overlay.RenderCount, movedOvl.Left, movedOvl.Top, movedOvl.Right, movedOvl.Bottom));
                            }
                            else
                            {
                                allPassed = false;
                                lines.Add(string.Format("[FAIL] Fast drag failed (rectMatch={0}, before={1}, after={2})",
                                    gotMovedDwm && gotMovedOvl && movedDwm.EqualsRect(movedOvl), rendersBeforeDrag, overlay.RenderCount));
                            }

                            // Live resize test: verify 0 slow HQ renders, FastResizeCount increments, and newly expanded edge has zero black strip
                            mockSmart.Size = new Size(700, 440);
                            Application.DoEvents();
                            int hqBeforeResize = overlay.RenderCount;
                            int fastBeforeResize = overlay.FastResizeCount;
                            smartTracker.SyncTrackedWindowPositionForTest(smartHwnd);

                            NativeMethods.RECT resizedDwm;
                            NativeMethods.RECT resizedOvl = new NativeMethods.RECT();
                            bool gotResizedDwm = NativeMethods.TryGetVisibleWindowRect(smartHwnd, out resizedDwm);
                            bool gotResizedOvl = NativeMethods.GetWindowRect(overlayHwnd, out resizedOvl);
                            byte rEdge, gEdge, bEdge, aEdge;
                            bool gotEdgePx = overlay.TryReadOverlayPixelAt(650, 400, out rEdge, out gEdge, out bEdge, out aEdge);

                            if (gotResizedDwm && gotResizedOvl && resizedDwm.EqualsRect(resizedOvl) &&
                                overlay.FastResizeCount == fastBeforeResize + 1 &&
                                overlay.RenderCount == hqBeforeResize &&
                                gotEdgePx && aEdge == Math.Max(rEdge, Math.Max(gEdge, bEdge)) && aEdge > 0 && (rEdge + gEdge + bEdge) > 15)
                            {
                                lines.Add(string.Format("[PASS] Fast resize verified: 0 HQ re-renders (FastResizeCount={0}), edgeSum={1}, rect=({2},{3},{4},{5})",
                                    overlay.FastResizeCount, rEdge + gEdge + bEdge, resizedOvl.Left, resizedOvl.Top, resizedOvl.Right, resizedOvl.Bottom));
                            }
                            else
                            {
                                allPassed = false;
                                lines.Add(string.Format("[FAIL] Fast resize failed (rectMatch={0}, fast={1}->{2}, hq={3}->{4}, edgeSum={5}, a={6})",
                                    gotResizedDwm && gotResizedOvl && resizedDwm.EqualsRect(resizedOvl),
                                    fastBeforeResize, overlay.FastResizeCount, hqBeforeResize, overlay.RenderCount,
                                    rEdge + gEdge + bEdge, aEdge));
                            }
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add("[FAIL] SmartOverlayForm instance was null");
                        }

                        smartTracker.ClearManualTargets();
                        smartTracker.RestoreAll();
                        Application.DoEvents();
                        if (!NativeMethods.IsWindow(overlayHwnd) || !NativeMethods.IsWindowVisible(overlayHwnd))
                        {
                            lines.Add("[PASS] SmartKey RestoreAll cleaned up overlay and left target untouched");
                        }
                        else
                        {
                            allPassed = false;
                            lines.Add("[FAIL] SmartKey RestoreAll left overlay visible");
                        }
                    }
                }

                // 6. ResolveOverlayInsertAfter topmost-band guard + SettingsForm UI smoke test with RecentThumbStrip
                using (Form topPet = new Form())
                using (Form normTarget = new Form())
                using (Form dummyOverlay = new Form())
                {
                    topPet.TopMost = true;
                    topPet.ShowInTaskbar = false;
                    topPet.Size = new Size(100, 100);
                    topPet.Show();

                    normTarget.ShowInTaskbar = false;
                    normTarget.Size = new Size(320, 240);
                    normTarget.Show();

                    dummyOverlay.ShowInTaskbar = false;
                    dummyOverlay.Size = new Size(320, 240);
                    dummyOverlay.Show();

                    // Place normTarget at top of non-topmost band (directly beneath topPet)
                    NativeMethods.SetWindowPos(normTarget.Handle, NativeMethods.HWND_TOP, 0, 0, 0, 0,
                        NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                    Application.DoEvents();

                    bool alreadyInPlace;
                    IntPtr resolved = NativeMethods.ResolveOverlayInsertAfter(normTarget.Handle, dummyOverlay.Handle, out alreadyInPlace);
                    bool resolvedIsTopMost = resolved != NativeMethods.HWND_TOP &&
                        ((NativeMethods.GetWindowLongPtr(resolved, NativeMethods.GWL_EXSTYLE).ToInt32() & NativeMethods.WS_EX_TOPMOST) != 0);
                    if (!alreadyInPlace && !resolvedIsTopMost)
                    {
                        lines.Add(string.Format("[PASS] ResolveOverlayInsertAfter returned safe non-topmost insertAfter (0x{0:X})", resolved.ToInt64()));
                    }
                    else
                    {
                        allPassed = false;
                        lines.Add(string.Format("[FAIL] ResolveOverlayInsertAfter failed (alreadyInPlace={0}, resolved=0x{1:X}, topMost={2})",
                            alreadyInPlace, resolved.ToInt64(), resolvedIsTopMost));
                    }
                }

                using (SettingsForm sf = new SettingsForm(
                    reloaded,
                    cfgPath,
                    delegate { },
                    delegate { },
                    delegate { return 1; }))
                {
                    IntPtr sfHandle = sf.Handle;
                    sf.RefreshFromExternalChange();
                    sf.AllowClose();
                    if (sfHandle != IntPtr.Zero)
                    {
                        lines.Add("[PASS] SettingsForm Obsidian Studio UI + RecentThumbStrip handle and refresh verified");
                    }
                    else
                    {
                        allPassed = false;
                        lines.Add("[FAIL] SettingsForm handle creation failed");
                    }
                }
            }
            catch (Exception ex)
            {
                allPassed = false;
                lines.Add("[FAIL] Unhandled exception: " + ex.ToString());
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch
                {
                }
            }

            if (!string.IsNullOrEmpty(logPath))
            {
                try
                {
                    string dir = Path.GetDirectoryName(logPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    File.WriteAllLines(logPath, lines.ToArray(), Encoding.UTF8);
                }
                catch
                {
                }
            }

            return allPassed ? 0 : 1;
        }
    }
}
