using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;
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

                    // Move the off-screen window into a technically visible state so Trident paints
                    window.Left = -4000;
                    window.Top = -4000;
                    window.Visibility = Visibility.Visible;
                    browser.UpdateLayout();

                    string diag;
                    try
                    {
                        const string js =
                            "(function(){" +
                            "function cs(el){return el.currentStyle||window.getComputedStyle(el,null);}" +
                            "window.scrollTo(0,0);" +
                            "var out=[];" +
                            "out.push('viewport='+(window.innerWidth||document.documentElement.clientWidth)+'x'+(window.innerHeight||document.documentElement.clientHeight));" +
                            "var codes=document.getElementsByTagName('code');" +
                            "out.push('codeCount='+codes.length);" +
                            "for(var i=0;i<Math.min(codes.length,6);i++){" +
                            "var c=codes[i],s=cs(c),r=c.getBoundingClientRect();" +
                            "var t=(c.innerText||c.textContent||'').replace(/\\s+/g,' ');" +
                            "out.push('code['+i+'] rect='+Math.round(r.left)+','+Math.round(r.top)+','+Math.round(r.width)+','+Math.round(r.height)" +
                            "+' text=['+t+'] w='+Math.round(r.width)+' h='+Math.round(r.height)" +
                            "+' color='+s.color+' bg='+s.backgroundColor+' font='+s.fontFamily" +
                            "+' size='+s.fontSize+' weight='+s.fontWeight+' visibility='+s.visibility);" +
                            "}" +
                            "var bodyS=cs(document.body);" +
                            "out.push('body font='+bodyS.fontFamily+' size='+bodyS.fontSize+' weight='+bodyS.fontWeight);" +
                            "var marks=document.getElementsByTagName('mark');" +
                            "out.push('markCount='+marks.length);" +
                            "if(marks.length){var ms=cs(marks[0]);var mr=marks[0].getBoundingClientRect();" +
                            "out.push('mark0 rect='+Math.round(mr.left)+','+Math.round(mr.top)+','+Math.round(mr.width)+','+Math.round(mr.height)" +
                            "+' text=['+(marks[0].innerText||'').replace(/\\s+/g,' ')+'] color='+ms.color+' bg='+ms.backgroundColor);}" +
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
                        diag = (diag ?? "no-diagnostics") + "\n" + TryCountDarkPixels(browser, diag);
                    }
                    catch (Exception ex)
                    {
                        diag = (diag ?? "no-diagnostics") + "\npixel-probe-error=" + ex.Message;
                    }

                    try
                    {
                        var fams = System.Windows.Media.Fonts.SystemFontFamilies
                            .Select(f => f.Source)
                            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                            .ToList();
                        var sb2 = new StringBuilder(512);
                        sb2.AppendLine("--- wpf-fonts (" + fams.Count.ToString(CultureInfo.InvariantCulture) + ") ---");
                        foreach (var name in new[] { "Consolas", "Tahoma", "Courier New", "Cascadia Mono", "Vazirmatn", "Vazirmatn FD", "Segoe UI", "Times New Roman", "Arial", "Calibri" })
                        {
                            bool has = fams.Any(s => string.Equals(s, name, StringComparison.OrdinalIgnoreCase));
                            sb2.AppendLine("wpf-has-" + name.Replace(' ', '_') + "=" + (has ? "1" : "0"));
                        }
                        foreach (var name in new[] { "Consolas", "Tahoma", "Courier New", "Cascadia Mono", "Vazirmatn FD" })
                        {
                            try
                            {
                                var tf = new System.Windows.Media.Typeface(
                                    new System.Windows.Media.FontFamily(name),
                                    System.Windows.FontStyles.Normal,
                                    System.Windows.FontWeights.Normal,
                                    System.Windows.FontStretches.Normal);
                                var ft = new System.Windows.Media.FormattedText(
                                    "42ms کد",
                                    CultureInfo.InvariantCulture,
                                    System.Windows.FlowDirection.LeftToRight,
                                    tf, 16.0, System.Windows.Media.Brushes.Black);
                                sb2.AppendLine("wpf-measure-" + name.Replace(' ', '_') + "=" + ft.Width.ToString("0.0", CultureInfo.InvariantCulture));
                            }
                            catch (Exception ex)
                            {
                                sb2.AppendLine("wpf-measure-" + name.Replace(' ', '_') + "-error=" + ex.Message);
                            }
                        }
                        diag += "\n" + sb2.ToString();
                    }
                    catch (Exception ex)
                    {
                        diag += "\nwpf-fonts-error=" + ex.Message;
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

        // ================= IViewObject (IE11/Trident) pixel probe =================
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint obtUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out ProbeRect lpRect);

        private const uint WM_PRINT = 0x0317;
        private const int PRF_CLIENT = 0x4;
        private const int PRF_ERASEBKGND = 0x8;
        private const int PRF_CHILDREN = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
        }

        private static readonly Guid IidIViewObject = new Guid("0000030A-0000-0000-C000-000000000046");

        [ComImport]
        [Guid("0000030A-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITridentViewObject
        {
            [PreserveSig]
            int Draw(uint dwDrawAspect, int lindex, IntPtr pvAspect, IntPtr ptd, IntPtr hicTargetDev, IntPtr hdcDraw,
                     ref ProbeRect lprcBounds, IntPtr lprcWBounds, IntPtr pfnContinue, IntPtr dwContinue);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProbeRect
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        /// <summary>
        /// Renders the current WebBrowser content into an off-screen DIB via IViewObject::Draw,
        /// once per probed element (scrolling it into view first), and reports how many dark
        /// pixels land inside each element's rectangle. A count of zero means the text was
        /// laid out but not painted.
        /// </summary>
        private static string TryCountDarkPixels(System.Windows.Controls.WebBrowser browser, string diag)
        {
            if (browser == null || string.IsNullOrEmpty(diag))
                return "pixelProbe=skipped";

            var sb = new StringBuilder(512);
            sb.AppendLine("pixelProbe=start");

            // (label, tagName, index) triples to probe
            var targets = new List<Tuple<string, string, int>>();
            var codeMatches = System.Text.RegularExpressions.Regex.Matches(diag, @"code\[(\d+)\] rect=");
            foreach (System.Text.RegularExpressions.Match m in codeMatches)
            {
                targets.Add(Tuple.Create("code[" + m.Groups[1].Value + "]", "code", int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)));
            }
            if (diag.IndexOf("mark0 rect=", StringComparison.Ordinal) >= 0)
            {
                targets.Add(Tuple.Create("mark0", "mark", 0));
            }
            if (targets.Count == 0)
            {
                sb.AppendLine("pixelProbe=no-targets");
                return sb.ToString().TrimEnd('\n', '\r');
            }

            foreach (var target in targets)
            {
                try
                {
                    string js =
                        "(function(){var els=document.getElementsByTagName('" + target.Item2 + "');" +
                        "var el=els[" + target.Item3.ToString(CultureInfo.InvariantCulture) + "];" +
                        "if(!el)return 'missing';" +
                        "el.scrollIntoView(true);window.scrollBy(0,-2);" +
                        "var r=el.getBoundingClientRect();" +
                        "return (window.innerWidth||1024)+'x'+(window.innerHeight||768)+';'" +
                        "+Math.round(r.left)+','+Math.round(r.top)+','+Math.round(r.width)+','+Math.round(r.height);})()";
                    object res = browser.InvokeScript("eval", new object[] { js });
                    string val = Convert.ToString(res, CultureInfo.InvariantCulture);
                    if (string.IsNullOrEmpty(val) || val == "missing")
                    {
                        sb.AppendLine("darkPx " + target.Item1 + "=missing");
                        continue;
                    }
                    var parts = val.Split(';');
                    if (parts.Length != 2)
                    {
                        sb.AppendLine("darkPx " + target.Item1 + "=bad-probe(" + val + ")");
                        continue;
                    }
                    var vp = parts[0].Split('x');
                    int vpW, vpH;
                    if (!int.TryParse(vp[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out vpW) ||
                        !int.TryParse(vp[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out vpH) ||
                        vpW <= 0 || vpH <= 0 || vpW > 4096 || vpH > 4096)
                    {
                        sb.AppendLine("darkPx " + target.Item1 + "=bad-viewport(" + val + ")");
                        continue;
                    }
                    var rc = parts[1].Split(',');
                    if (rc.Length != 4)
                    {
                        sb.AppendLine("darkPx " + target.Item1 + "=bad-rect(" + val + ")");
                        continue;
                    }
                    int x = int.Parse(rc[0], CultureInfo.InvariantCulture);
                    int y = int.Parse(rc[1], CultureInfo.InvariantCulture);
                    int w = int.Parse(rc[2], CultureInfo.InvariantCulture);
                    int h = int.Parse(rc[3], CultureInfo.InvariantCulture);

                    string err;
                    byte[] pixels = RenderBrowserToPixels(browser, vpW, vpH, out err);
                    if (pixels == null)
                    {
                        sb.AppendLine("darkPx " + target.Item1 + "=render-failed(" + err + ")");
                        continue;
                    }
                    int dark = CountDarkPixels(pixels, vpW, vpH, x + 2, y + 2, w - 4, h - 4);
                    sb.AppendLine("darkPx " + target.Item1 + "=" + dark.ToString(CultureInfo.InvariantCulture) +
                                  " (rect " + x + "," + y + "," + w + "," + h + " vp " + vpW + "x" + vpH + ")");
                }
                catch (Exception ex)
                {
                    sb.AppendLine("darkPx " + target.Item1 + "=exception(" + ex.Message + ")");
                }
            }

            return sb.ToString().TrimEnd('\n', '\r');
        }

        private static byte[] RenderBrowserToPixels(System.Windows.Controls.WebBrowser browser, int width, int height, out string error)
        {
            error = null;
            IntPtr hwnd = IntPtr.Zero;
            try
            {
                var host = browser as System.Windows.Interop.HwndHost;
                if (host != null)
                    hwnd = host.Handle;
            }
            catch (Exception ex)
            {
                error = "gethwnd-exception(" + ex.Message + ")";
                return null;
            }

            if (hwnd == IntPtr.Zero)
            {
                error = "hwnd-zero";
                return null;
            }

            ProbeRect clientRect;
            GetClientRect(hwnd, out clientRect);
            int clientW = clientRect.right - clientRect.left;
            int clientH = clientRect.bottom - clientRect.top;
            if (clientW <= 0) clientW = width;
            if (clientH <= 0) clientH = height;
            clientW = Math.Min(clientW, width);
            clientH = Math.Min(clientH, height);

            IntPtr hdcMem = IntPtr.Zero;
            IntPtr hdibSection = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            try
            {
                hdcMem = CreateCompatibleDC(IntPtr.Zero);
                if (hdcMem == IntPtr.Zero)
                {
                    error = "create-compatible-dc-failed";
                    return null;
                }

                var bmi = new BITMAPINFO();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = clientW;
                bmi.bmiHeader.biHeight = -clientH; // top-down
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0; // BI_RGB
                bmi.bmiHeader.biSizeImage = (uint)(clientW * clientH * 4);

                IntPtr ppvBits;
                hdibSection = CreateDIBSection(hdcMem, ref bmi, 0 /* DIB_RGB_COLORS */, out ppvBits, IntPtr.Zero, 0);
                if (hdibSection == IntPtr.Zero || ppvBits == IntPtr.Zero)
                {
                    error = "create-dib-section-failed";
                    return null;
                }
                oldObj = SelectObject(hdcMem, hdibSection);

                // Ask the hosted Trident control to print itself into our memory DC.
                IntPtr result = SendMessage(hwnd, WM_PRINT, hdcMem, (IntPtr)(PRF_CLIENT | PRF_CHILDREN | PRF_ERASEBKGND));
                if (result == IntPtr.Zero)
                {
                    // Some Trident hosts respond better to WM_PRINTCLIENT.
                    result = SendMessage(hwnd, 0x0318 /* WM_PRINTCLIENT */, hdcMem, (IntPtr)(PRF_CLIENT | PRF_ERASEBKGND));
                }

                var pixels = new byte[clientW * clientH * 4];
                Marshal.Copy(ppvBits, pixels, 0, pixels.Length);
                return pixels;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && hdcMem != IntPtr.Zero) SelectObject(hdcMem, oldObj);
                if (hdibSection != IntPtr.Zero) DeleteObject(hdibSection);
                if (hdcMem != IntPtr.Zero) DeleteDC(hdcMem);
            }
        }

        private static int CountDarkPixels(byte[] pixels, int vpW, int vpH, int x, int y, int w, int h)
        {
            if (x < 0) { w += x; x = 0; }
            if (y < 0) { h += y; y = 0; }
            if (x + w > vpW) w = vpW - x;
            if (y + h > vpH) h = vpH - y;
            if (w <= 0 || h <= 0)
                return 0;

            int dark = 0;
            for (int yy = y; yy < y + h; yy++)
            {
                int row = yy * vpW * 4;
                for (int xx = x; xx < x + w; xx++)
                {
                    int i = row + xx * 4;
                    byte b = pixels[i];
                    byte g = pixels[i + 1];
                    byte r = pixels[i + 2];
                    int lum = (r * 299 + g * 587 + b * 114) / 1000;
                    if (lum < 120)
                        dark++;
                }
            }
            return dark;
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
