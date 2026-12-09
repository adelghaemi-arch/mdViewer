using System;
using System.IO;
using Microsoft.Win32;

namespace MdViewer.Core
{
    /// <summary>
    /// Registers the current executable under HKCU ...\Internet Explorer\Main\FeatureControl
    /// so the WPF WebBrowser control runs in Edge / IE11 Standards Mode (11001) with GPU
    /// rendering and local font (@font-face) support enabled — without requiring Admin rights.
    /// </summary>
    public static class BrowserEmulationHelper
    {
        public static void EnsureModernBrowserEmulation()
        {
            try
            {
                string exePath = System.Reflection.Assembly.GetEntryAssembly() != null
                    ? System.Reflection.Assembly.GetEntryAssembly().Location
                    : AppDomain.CurrentDomain.FriendlyName;

                string exeName = Path.GetFileName(exePath);
                if (string.IsNullOrWhiteSpace(exeName))
                    return;

                SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION", exeName, 11001);
                SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_GPU_RENDERING", exeName, 1);
                SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_NINPUT_LEGACYMODE", exeName, 0);

                // Allow active content (our own generated scripts/fonts) when rendering
                // local preview HTML files, instead of Trident's yellow LMZ information bar.
                SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_LOCALMACHINE_LOCKDOWN", exeName, 2);
                SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_LOCALMACHINE_LOCKDOWN_UI", exeName, 2);

                // Also register .vshost.exe when debugging inside Visual Studio
                if (!exeName.EndsWith(".vshost.exe", StringComparison.OrdinalIgnoreCase))
                {
                    string vshostName = Path.GetFileNameWithoutExtension(exeName) + ".vshost.exe";
                    SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION", vshostName, 11001);
                    SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_LOCALMACHINE_LOCKDOWN", vshostName, 2);
                    SetFeatureDword(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_LOCALMACHINE_LOCKDOWN_UI", vshostName, 2);
                }
            }
            catch
            {
                // Non-fatal if registry access is restricted
            }
        }

        private static void SetFeatureDword(string subKeyPath, string valueName, int data)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(subKeyPath))
            {
                if (key != null)
                {
                    object existing = key.GetValue(valueName);
                    if (existing == null || !(existing is int) || (int)existing != data)
                    {
                        key.SetValue(valueName, data, RegistryValueKind.DWord);
                    }
                }
            }
        }
    }
}
