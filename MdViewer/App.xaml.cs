using System;
using System.IO;
using System.Windows;
using MdViewer.Core;

namespace MdViewer
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            string[] args = e.Args ?? new string[0];

            // Headless CLI export mode:
            // MdViewer.exe docs\README.md --export [--discover all|same_dir|single] [-o out.html] [-t custom_template.html]
            if (IsCliExportInvocation(args))
            {
                int code = RunCliExport(args);
                Shutdown(code);
                return;
            }

            // Ensure embedded WebBrowser uses IE11/Edge rendering engine BEFORE any WebBrowser control is instantiated
            BrowserEmulationHelper.EnsureModernBrowserEmulation();

            base.OnStartup(e);

            string initialFile = null;
            if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]) && !args[0].StartsWith("-"))
            {
                string candidate = args[0].Trim('"');
                if (File.Exists(candidate))
                {
                    initialFile = Path.GetFullPath(candidate);
                }
            }

            var mainWindow = new MainWindow(initialFile);
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        private static bool IsCliExportInvocation(string[] args)
        {
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--export", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--discover", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "-o", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--output", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static int RunCliExport(string[] args)
        {
            string inputMd = null;
            string outputHtml = null;
            string customTemplate = null;
            MarkdownDiscoverMode mode = MarkdownDiscoverMode.All;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--export", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (string.Equals(a, "--discover", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    mode = ParseDiscoverMode(args[++i]);
                }
                else if ((string.Equals(a, "-o", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(a, "--output", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
                {
                    outputHtml = args[++i];
                }
                else if ((string.Equals(a, "-t", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(a, "--template", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
                {
                    customTemplate = args[++i];
                }
                else if (!a.StartsWith("-") && inputMd == null)
                {
                    inputMd = a.Trim('"');
                }
            }

            if (string.IsNullOrWhiteSpace(inputMd) || !File.Exists(inputMd))
            {
                return 1;
            }

            try
            {
                var settings = AppSettings.Load();
                var exporter = new OfflineBundleExporter();
                exporter.BuildOfflineHtml(
                    entryMarkdownPath: inputMd,
                    discoverMode: mode,
                    usePersianDigits: settings.UsePersianDigits,
                    customTemplatePath: customTemplate,
                    explicitOutputPath: outputHtml);
                return 0;
            }
            catch
            {
                return 2;
            }
        }

        private static MarkdownDiscoverMode ParseDiscoverMode(string val)
        {
            if (string.IsNullOrWhiteSpace(val))
                return MarkdownDiscoverMode.All;

            switch (val.Trim().ToLowerInvariant())
            {
                case "single":
                    return MarkdownDiscoverMode.Single;
                case "same_dir":
                case "samedir":
                    return MarkdownDiscoverMode.SameDir;
                default:
                    return MarkdownDiscoverMode.All;
            }
        }
    }
}
