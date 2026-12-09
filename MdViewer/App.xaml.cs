using System;
using System.IO;
using System.Text;
using System.Windows;
using MdViewer.Core;

namespace MdViewer
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            string[] args = e.Args ?? new string[0];

            // Headless live-viewer sanity check:
            // MdViewer.exe docs\README.md --preview-check [-o out.html]
            if (IsCliPreviewCheckInvocation(args))
            {
                int code = RunCliPreviewCheck(args);
                Shutdown(code);
                return;
            }

            // Headless live-viewer DOM/paint probe executed inside the real WPF WebBrowser (IE11/Trident):
            // MdViewer.exe docs\README.md --live-dom-check -o diag.txt
            if (IsCliLiveDomCheckInvocation(args))
            {
                BrowserEmulationHelper.EnsureModernBrowserEmulation();
                RunCliLiveDomCheck(args);
                base.OnStartup(e);
                return;
            }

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

        private static bool IsCliLiveDomCheckInvocation(string[] args)
        {
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--live-dom-check", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Renders the live-viewer HTML inside the real WPF WebBrowser control (same engine the
        /// app uses interactively — IE11/Trident) and records per-element diagnostics (innerText,
        /// computed color/background/font-family/size/weight, bounding rect) for inline &lt;code&gt;
        /// elements, the body, and the first &lt;mark&gt; into a UTF-8 text file for CI inspection.
        /// </summary>
        private void RunCliLiveDomCheck(string[] args)
        {
            string inputMd = null;
            string outputTxt = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--live-dom-check", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if ((string.Equals(a, "-o", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(a, "--output", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
                {
                    outputTxt = args[++i];
                    continue;
                }
                if (!a.StartsWith("-", StringComparison.Ordinal) && inputMd == null)
                {
                    inputMd = a.Trim('"');
                }
            }

            string tempHtmlPath = null;
            try
            {
                if (string.IsNullOrWhiteSpace(inputMd) || !File.Exists(inputMd))
                {
                    File.WriteAllText(outputTxt ?? "livedom.txt", "error=input md missing", Encoding.UTF8);
                    Shutdown(1);
                    return;
                }

                string markdown = File.ReadAllText(Path.GetFullPath(inputMd), Encoding.UTF8);
                var parser = new MarkdownParser();
                MarkdownRenderResult parsed = parser.Parse(markdown);

                string baseDir = Path.GetDirectoryName(Path.GetFullPath(inputMd));
                var options = new ViewerRenderOptions
                {
                    FontFamily = "Vazirmatn FD",
                    FontSizePx = 18,
                    IsRtl = true,
                    UsePersianDigits = true,
                    IsDarkTheme = false, // probe the default light theme path too
                    BaseDirectory = baseDir,
                    FontsDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts"),
                    CurrentFilePath = Path.GetFullPath(inputMd)
                };

                string html = HtmlDocumentBuilder.BuildFullDocument(parsed, options);
                tempHtmlPath = Path.Combine(Path.GetTempPath(), "mdviewer_livedom_" + Guid.NewGuid().ToString("N") + ".html");
                File.WriteAllText(tempHtmlPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

                var browser = new System.Windows.Controls.WebBrowser();
                var window = new Window
                {
                    Content = browser,
                    Width = 1024,
                    Height = 768,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    Visibility = Visibility.Hidden
                };

                bool finished = false;

                browser.LoadCompleted += (sender, lcArgs) =>
                {
                    if (finished) return;
                    string diag;
                    try
                    {
                        const string js =
                            "(function(){" +
                            "function cs(el){return el.currentStyle||window.getComputedStyle(el,null);}" +
                            "var out=[];" +
                            "var codes=document.getElementsByTagName('code');" +
                            "out.push('codeCount='+codes.length);" +
                            "for(var i=0;i<Math.min(codes.length,6);i++){" +
                            "var c=codes[i],s=cs(c),r=c.getBoundingClientRect();" +
                            "var t=(c.innerText||c.textContent||'').replace(/\\s+/g,' ');" +
                            "out.push('code['+i+'] text=['+t+'] w='+Math.round(r.width)+' h='+Math.round(r.height)" +
                            "+' color='+s.color+' bg='+s.backgroundColor+' font='+s.fontFamily" +
                            "+' size='+s.fontSize+' weight='+s.fontWeight+' visibility='+s.visibility);" +
                            "}" +
                            "var bodyS=cs(document.body);" +
                            "out.push('body font='+bodyS.fontFamily+' size='+bodyS.fontSize+' weight='+bodyS.fontWeight);" +
                            "var marks=document.getElementsByTagName('mark');" +
                            "out.push('markCount='+marks.length);" +
                            "if(marks.length){var ms=cs(marks[0]);" +
                            "out.push('mark0 text=['+(marks[0].innerText||'').replace(/\\s+/g,' ')+'] color='+ms.color+' bg='+ms.backgroundColor);}" +
                            "return out.join('\\n');" +
                            "})()";
                        diag = browser.InvokeScript("eval", new object[] { js }) as string;
                        if (diag == null)
                        {
                            diag = "invokeScript returned null";
                        }
                    }
                    catch (Exception ex)
                    {
                        diag = "script-error=" + ex.Message;
                    }

                    try
                    {
                        File.WriteAllText(outputTxt ?? "livedom.txt", diag ?? "no-diagnostics", Encoding.UTF8);
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText("livedom-error.txt", ex.ToString(), Encoding.UTF8);
                    }

                    finished = true;
                    try { if (tempHtmlPath != null && File.Exists(tempHtmlPath)) File.Delete(tempHtmlPath); } catch { }
                    Shutdown(0);
                };

                var timer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(45)
                };
                timer.Tick += (s, t) =>
                {
                    timer.Stop();
                    if (!finished)
                    {
                        try { File.WriteAllText(outputTxt ?? "livedom.txt", "error=timeout waiting for LoadCompleted", Encoding.UTF8); } catch { }
                        Shutdown(7);
                    }
                };
                timer.Start();

                window.Show();
                browser.Navigate(new Uri(tempHtmlPath));
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(outputTxt ?? "livedom.txt", "exception=" + ex, Encoding.UTF8);
                }
                catch { }
                Shutdown(2);
            }
        }

        private static bool IsCliPreviewCheckInvocation(string[] args)
        {
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--preview-check", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Builds the exact live-viewer HTML that the WPF WebBrowser renders (via template.html,
        /// embedded fonts, IE11 concrete CSS, dynamic typography and the ES5 runtime bridge) and
        /// validates that all placeholders were substituted and the bridge is present.
        /// Returns 0 on success; otherwise a non-zero exit code for CI smoke tests.
        /// </summary>
        private static int RunCliPreviewCheck(string[] args)
        {
            string inputMd = null;
            string outputHtml = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--preview-check", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if ((string.Equals(a, "-o", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(a, "--output", StringComparison.OrdinalIgnoreCase)) && i + 1 < args.Length)
                {
                    outputHtml = args[++i];
                    continue;
                }
                if (!a.StartsWith("-", StringComparison.Ordinal) && inputMd == null)
                {
                    inputMd = a.Trim('"');
                }
            }

            if (string.IsNullOrWhiteSpace(inputMd) || !File.Exists(inputMd))
                return 1;

            try
            {
                string markdown;
                using (var fs = new FileStream(inputMd, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    markdown = reader.ReadToEnd();
                }

                var parser = new MarkdownParser();
                MarkdownRenderResult parsed = parser.Parse(markdown);

                string baseDir = Path.GetDirectoryName(Path.GetFullPath(inputMd));
                var options = new ViewerRenderOptions
                {
                    FontFamily = "Vazirmatn FD",
                    FontSizePx = 18,
                    IsRtl = true,
                    UsePersianDigits = true,
                    IsDarkTheme = true, // exercise the dark theme injection path too
                    BaseDirectory = baseDir,
                    FontsDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts"),
                    CurrentFilePath = Path.GetFullPath(inputMd)
                };

                string html = HtmlDocumentBuilder.BuildFullDocument(parsed, options);
                if (string.IsNullOrWhiteSpace(html))
                    return 3;
                if (html.IndexOf("@@TITLE@@", StringComparison.Ordinal) >= 0 ||
                    html.IndexOf("@@TOC1@@", StringComparison.Ordinal) >= 0 ||
                    html.IndexOf("@@TOC2@@", StringComparison.Ordinal) >= 0 ||
                    html.IndexOf("@@SECTIONS@@", StringComparison.Ordinal) >= 0 ||
                    html.IndexOf("@@DOC_NS@@", StringComparison.Ordinal) >= 0)
                    return 3;
                if (html.IndexOf("id=\"mdv-dynamic-style\"", StringComparison.OrdinalIgnoreCase) < 0)
                    return 4;
                if (html.IndexOf("applyViewerStyle", StringComparison.Ordinal) < 0)
                    return 5;
                if (html.IndexOf("<section class=\"doc\" id=\"doc-01\"", StringComparison.OrdinalIgnoreCase) < 0)
                    return 6;

                if (!string.IsNullOrWhiteSpace(outputHtml))
                {
                    File.WriteAllText(outputHtml, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                }

                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 2;
            }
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
