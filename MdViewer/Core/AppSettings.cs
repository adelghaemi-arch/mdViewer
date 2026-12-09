using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace MdViewer.Core
{
    public sealed class AppSettings
    {
        public string FontFamily { get; set; }
        public int FontSizePx { get; set; }
        public bool IsRtl { get; set; }
        public bool UsePersianDigits { get; set; }
        public bool IsDarkTheme { get; set; }
        public bool ShowSidebar { get; set; }
        public List<string> RecentFiles { get; set; }

        public AppSettings()
        {
            FontFamily = "Vazirmatn FD";
            FontSizePx = 16;
            IsRtl = true;
            UsePersianDigits = true;
            IsDarkTheme = false;
            // The template already ships with its own richt-hand sidebar (TOC + search + highlights),
            // so the outer WPF panel starts collapsed by default to avoid a double-TOC experience.
            ShowSidebar = false;
            RecentFiles = new List<string>();
        }

        private static string GetSettingsFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string dir = Path.Combine(appData, "MdViewer");
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.json");
        }

        public static AppSettings Load()
        {
            try
            {
                string path = GetSettingsFilePath();
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    var serializer = new JavaScriptSerializer();
                    var loaded = serializer.Deserialize<AppSettings>(json);
                    if (loaded != null)
                    {
                        if (string.IsNullOrWhiteSpace(loaded.FontFamily))
                            loaded.FontFamily = "Vazirmatn FD";
                        if (loaded.FontSizePx < 11 || loaded.FontSizePx > 36)
                            loaded.FontSizePx = 16;
                        if (loaded.RecentFiles == null)
                            loaded.RecentFiles = new List<string>();
                        return loaded;
                    }
                }
            }
            catch
            {
                // Return defaults on corrupt settings
            }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                string path = GetSettingsFilePath();
                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(this);
                File.WriteAllText(path, json, Encoding.UTF8);
            }
            catch
            {
                // Ignore write permission issues
            }
        }

        public void AddRecentFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return;

            string full = Path.GetFullPath(filePath);
            RecentFiles.RemoveAll(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase));
            RecentFiles.Insert(0, full);
            if (RecentFiles.Count > 12)
                RecentFiles.RemoveRange(12, RecentFiles.Count - 12);
        }
    }
}
