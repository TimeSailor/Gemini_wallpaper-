using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GeminiWallpaperCompanion
{
    public sealed class AppConfig
    {
        public bool Enabled { get; set; }
        public string ImagePath { get; set; }
        public string RenderMode { get; set; }
        public int OpacityPercent { get; set; }
        public int WallpaperStrengthPercent { get; set; }
        public int ContrastGuardPercent { get; set; }
        public int KeyThreshold { get; set; }
        public int SidebarOpacityPercent { get; set; }
        public int InputBoxOpacityPercent { get; set; }
        public int DimPercent { get; set; }
        public int BlurRadius { get; set; }
        public string FitMode { get; set; }
        public bool HotkeyEnabled { get; set; }
        public List<string> RecentImages { get; set; }

        public AppConfig()
        {
            Enabled = true;
            ImagePath = string.Empty;
            RenderMode = "SmartKey";
            OpacityPercent = 88;
            WallpaperStrengthPercent = 92;
            ContrastGuardPercent = 22;
            KeyThreshold = 26;
            SidebarOpacityPercent = 85;
            InputBoxOpacityPercent = 85;
            DimPercent = 20;
            BlurRadius = 0;
            FitMode = "Cover";
            HotkeyEnabled = true;
            RecentImages = new List<string>();
        }

        public AppConfig Clone()
        {
            AppConfig copy = new AppConfig();
            copy.Enabled = Enabled;
            copy.ImagePath = ImagePath ?? string.Empty;
            copy.RenderMode = RenderMode ?? "SmartKey";
            copy.OpacityPercent = OpacityPercent;
            copy.WallpaperStrengthPercent = WallpaperStrengthPercent;
            copy.ContrastGuardPercent = ContrastGuardPercent;
            copy.KeyThreshold = KeyThreshold;
            copy.SidebarOpacityPercent = SidebarOpacityPercent;
            copy.InputBoxOpacityPercent = InputBoxOpacityPercent;
            copy.DimPercent = DimPercent;
            copy.BlurRadius = BlurRadius;
            copy.FitMode = FitMode ?? "Cover";
            copy.HotkeyEnabled = HotkeyEnabled;
            copy.RecentImages = RecentImages != null ? new List<string>(RecentImages) : new List<string>();
            return copy;
        }

        public void Validate()
        {
            if (RenderMode != "SmartKey" && RenderMode != "Translucent")
            {
                RenderMode = "SmartKey";
            }

            if (OpacityPercent < 55) OpacityPercent = 55;
            if (OpacityPercent > 100) OpacityPercent = 100;

            if (WallpaperStrengthPercent < 20) WallpaperStrengthPercent = 20;
            if (WallpaperStrengthPercent > 100) WallpaperStrengthPercent = 100;

            if (ContrastGuardPercent < 0) ContrastGuardPercent = 0;
            if (ContrastGuardPercent > 50) ContrastGuardPercent = 50;

            if (KeyThreshold < 18) KeyThreshold = 18;
            if (KeyThreshold > 40) KeyThreshold = 40;

            if (SidebarOpacityPercent < 0) SidebarOpacityPercent = 0;
            if (SidebarOpacityPercent > 100) SidebarOpacityPercent = 100;

            if (InputBoxOpacityPercent < 0) InputBoxOpacityPercent = 0;
            if (InputBoxOpacityPercent > 100) InputBoxOpacityPercent = 100;

            if (DimPercent < 0) DimPercent = 0;
            if (DimPercent > 75) DimPercent = 75;

            if (BlurRadius < 0) BlurRadius = 0;
            if (BlurRadius > 24) BlurRadius = 24;

            if (FitMode != "Cover" && FitMode != "Contain" && FitMode != "Stretch" && FitMode != "Center")
            {
                FitMode = "Cover";
            }

            if (ImagePath == null)
            {
                ImagePath = string.Empty;
            }

            if (RecentImages == null)
            {
                RecentImages = new List<string>();
            }
            else
            {
                List<string> cleaned = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < RecentImages.Count; i++)
                {
                    string item = RecentImages[i];
                    if (!string.IsNullOrEmpty(item) && File.Exists(item) && !seen.Contains(item))
                    {
                        seen.Add(item);
                        cleaned.Add(item);
                        if (cleaned.Count >= 6)
                        {
                            break;
                        }
                    }
                }
                RecentImages = cleaned;
            }
        }

        public void AddRecentImage(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }
            if (RecentImages == null)
            {
                RecentImages = new List<string>();
            }
            for (int i = RecentImages.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RecentImages[i], path, StringComparison.OrdinalIgnoreCase))
                {
                    RecentImages.RemoveAt(i);
                }
            }
            RecentImages.Insert(0, path);
            if (RecentImages.Count > 6)
            {
                RecentImages.RemoveRange(6, RecentImages.Count - 6);
            }
        }

        public bool RemoveRecentImage(string path)
        {
            if (string.IsNullOrEmpty(path) || RecentImages == null || RecentImages.Count == 0)
            {
                return false;
            }
            bool removed = false;
            for (int i = RecentImages.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RecentImages[i], path, StringComparison.OrdinalIgnoreCase))
                {
                    RecentImages.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        public bool ClearRecentImages()
        {
            if (RecentImages == null || RecentImages.Count == 0)
            {
                return false;
            }
            RecentImages.Clear();
            return true;
        }

        public static string GetBaseDirectory()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrEmpty(exeDir))
            {
                exeDir = Application.StartupPath;
            }
            exeDir = exeDir.TrimEnd('\\', '/');
            string folderName = Path.GetFileName(exeDir);
            if (string.Equals(folderName, "dist", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(exeDir);
                if (!string.IsNullOrEmpty(parent))
                {
                    return parent;
                }
            }
            return exeDir;
        }

        public static string GetDefaultWallpaperPath()
        {
            return Path.Combine(GetBaseDirectory(), "wallpapers", "default-aurora.png");
        }

        public static List<string> GetBuiltInWallpaperPaths()
        {
            List<string> result = new List<string>();
            string dir = Path.Combine(GetBaseDirectory(), "wallpapers");
            string[] names = new string[] { "default-aurora.png", "test01.png", "test02.png" };
            for (int i = 0; i < names.Length; i++)
            {
                string full = Path.Combine(dir, names[i]);
                if (File.Exists(full))
                {
                    result.Add(full);
                }
            }
            return result;
        }

        public static string GetDefaultConfigPath()
        {
            string portablePath = Path.Combine(GetBaseDirectory(), "config.json");
            if (CanWriteToDirectory(Path.GetDirectoryName(portablePath)))
            {
                return portablePath;
            }
            string localDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GeminiWallpaperCompanion");
            return Path.Combine(localDir, "config.json");
        }

        private static bool CanWriteToDirectory(string dir)
        {
            if (string.IsNullOrEmpty(dir))
            {
                return false;
            }
            try
            {
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string probe = Path.Combine(dir, ".write_probe_" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(probe, "1");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static AppConfig Load(string path)
        {
            AppConfig cfg = new AppConfig();
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppConfig loaded = ser.Deserialize<AppConfig>(json);
                    if (loaded != null)
                    {
                        cfg = loaded;
                    }
                }
            }
            catch
            {
            }

            cfg.Validate();

            if (string.IsNullOrEmpty(cfg.ImagePath))
            {
                List<string> builtIns = GetBuiltInWallpaperPaths();
                if (builtIns.Count > 0)
                {
                    cfg.ImagePath = builtIns[0];
                    for (int i = builtIns.Count - 1; i >= 0; i--)
                    {
                        cfg.AddRecentImage(builtIns[i]);
                    }
                }
            }

            return cfg;
        }

        public void Save(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            Validate();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            JavaScriptSerializer ser = new JavaScriptSerializer();
            string json = ser.Serialize(this);
            string tempPath = path + ".tmp." + Guid.NewGuid().ToString("N");
            File.WriteAllText(tempPath, json, System.Text.Encoding.UTF8);
            File.Copy(tempPath, path, true);
            try
            {
                File.Delete(tempPath);
            }
            catch
            {
            }
        }
    }

    internal static class AutoStartHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "GeminiWallpaperCompanion";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    object val = key.GetValue(ValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null)
                    {
                        return;
                    }
                    if (enabled)
                    {
                        string cmd = "\"" + Application.ExecutablePath + "\" --silent";
                        key.SetValue(ValueName, cmd, RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(ValueName) != null)
                        {
                            key.DeleteValue(ValueName, false);
                        }
                    }
                }
            }
            catch
            {
            }
        }
    }
}
