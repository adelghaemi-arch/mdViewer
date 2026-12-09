using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace MdViewer.Core
{
    public sealed class ViewerRenderOptions
    {
        public string FontFamily { get; set; }
        public int FontSizePx { get; set; }
        public bool IsRtl { get; set; }
        public bool UsePersianDigits { get; set; }
        public bool IsDarkTheme { get; set; }
        public string BaseDirectory { get; set; }
        public string FontsDirectory { get; set; }
        public string CurrentFilePath { get; set; }

        public ViewerRenderOptions()
        {
            FontFamily = "Vazirmatn FD";
            FontSizePx = 16;
            IsRtl = true;
            UsePersianDigits = true;
            IsDarkTheme = false;
        }
    }

    /// <summary>
    /// Renders live Markdown documents directly through MdViewer/template.html so the live
    /// desktop viewer matches the offline single-file HTML template pixel-for-pixel, while
    /// adding full compatibility for WPF WebBrowser (IE11/Trident) AND dynamic live updates
    /// for Font Family, Font Size, RTL/LTR Direction, Persian Digits, Dark/Light Theme,
    /// and seamless .md link navigation.
    /// </summary>
    public static class HtmlDocumentBuilder
    {
        private static readonly object FontCacheLock = new object();
        private static string _cachedFontsDir;
        private static string _cachedFontFaceCss;

        private static readonly Regex HeadingTagRegex = new Regex(
            @"<h([1-6])\s+id=""([^""]+)""[^>]*>([\s\S]*?)<a\s+class=""md-heading-anchor""[\s\S]*?</a>\s*</h\1>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex EditableBlockTagRegex = new Regex(
            @"<(p|li|blockquote)(\b[^>]*)>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex HtmlImgSrcRegex = new Regex(
            @"(<img\s+[^>]*?\bsrc="")([^""]+)("")",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string BuildFontStackCss(string chosenFont, bool usePersianDigits)
        {
            if (string.IsNullOrWhiteSpace(chosenFont) ||
                chosenFont.Equals("Vazirmatn FD", StringComparison.OrdinalIgnoreCase) ||
                chosenFont.Equals("Vazirmatn (اعداد فارسی)", StringComparison.OrdinalIgnoreCase) ||
                chosenFont.Equals("Vazirmatn (پیش‌فرض - اعداد فارسی)", StringComparison.OrdinalIgnoreCase))
            {
                return usePersianDigits
                    ? "'Vazirmatn FD', 'Vazirmatn', Tahoma, 'Segoe UI', sans-serif"
                    : "'Vazirmatn', 'Vazirmatn FD', Tahoma, 'Segoe UI', sans-serif";
            }

            if (chosenFont.Equals("Vazirmatn", StringComparison.OrdinalIgnoreCase) ||
                chosenFont.Equals("Vazirmatn (استاندارد)", StringComparison.OrdinalIgnoreCase))
            {
                return usePersianDigits
                    ? "'Vazirmatn FD', 'Vazirmatn', Tahoma, 'Segoe UI', sans-serif"
                    : "'Vazirmatn', Tahoma, 'Segoe UI', sans-serif";
            }

            string clean = chosenFont.Replace("'", "").Replace("\"", "").Trim();
            if (usePersianDigits)
            {
                return "'" + clean + "', 'Vazirmatn FD', 'Vazirmatn', Tahoma, sans-serif";
            }
            return "'" + clean + "', 'Vazirmatn', Tahoma, sans-serif";
        }

        public static string BuildDynamicTypographyCss(string fontStackCss, int fontSizePx, bool isRtl)
        {
            int px = Math.Max(11, Math.Min(38, fontSizePx));
            string invPx = px.ToString(CultureInfo.InvariantCulture) + "px";
            string dir = isRtl ? "rtl" : "ltr";
            string align = isRtl ? "right" : "left";
            string oppAlign = isRtl ? "left" : "right";

            var sb = new StringBuilder(2400);

            sb.Append("html, body { direction: ").Append(dir)
              .Append(" !important; font-family: ").Append(fontStackCss)
              .Append(" !important; font-size: ").Append(invPx).AppendLine(" !important; }");

            sb.Append("body, main, section.doc, aside.sidebar, header.top, footer, button, input, select, textarea, ")
              .Append("section.doc p, section.doc li, section.doc blockquote, section.doc td, section.doc th, ")
              .Append("section.doc dd, section.doc dt, .md-alert, .md-fm-chip, ol.toc a { ")
              .Append("font-family: ").Append(fontStackCss).AppendLine(" !important; }");

            sb.Append("section.doc { font-size: ").Append(invPx).AppendLine(" !important; line-height: 1.95 !important; }");
            sb.Append("section.doc p, section.doc li, section.doc blockquote, .md-alert-body { font-size: 1em !important; }");
            sb.Append("h1.doc-title { font-size: 1.38em !important; line-height: 1.45 !important; }");
            sb.Append("section.doc h1 { font-size: 1.35em !important; line-height: 1.45 !important; }");
            sb.Append("section.doc h2 { font-size: 1.18em !important; line-height: 1.5 !important; }");
            sb.Append("section.doc h3 { font-size: 1.05em !important; line-height: 1.55 !important; }");
            sb.Append("section.doc h4, section.doc h5, section.doc h6 { font-size: 0.98em !important; }");
            sb.Append("section.doc table { font-size: 0.92em !important; }");
            // Code must never depend on per-glyph fallback into an embedded web font
            // (Trident paints nothing for glyphs missing from the primary family when they
            // have to be supplied by an @font-face resource). Tahoma covers both Latin and
            // Persian/Arabic and ships with every Windows installation, so keep the entire
            // stack local-only; embedded Vazirmatn stays last as a pure bonus.
            sb.Append("section.doc pre { font-size: 0.86em !important; font-family: Consolas, 'Courier New', Tahoma, monospace !important; direction: ltr !important; text-align: left !important; }");
            sb.Append("section.doc pre code, section.doc code.md-inline-code, section.doc code { font-family: Consolas, 'Cascadia Mono', 'Courier New', Tahoma, ").Append(fontStackCss).AppendLine(" !important; }");
            // Nuclear pin: inline-code text must ALWAYS paint. template.html next to the exe is
            // user-editable; a user rule that paints code with the same color as its pill would
            // otherwise win by source order. This block is the LAST <style> in the document and
            // uses high-specificity + !important to defeat any such override.
            sb.AppendLine("section.doc code, section.doc td code, section.doc th code, section.doc blockquote code, section.doc code.md-inline-code { color: #be123c !important; background: #f1f4f9 !important; }");
            sb.AppendLine("[data-theme=\"dark\"] section.doc code, [data-theme=\"dark\"] section.doc td code, [data-theme=\"dark\"] section.doc th code, [data-theme=\"dark\"] section.doc blockquote code, [data-theme=\"dark\"] section.doc code.md-inline-code { color: #fda4af !important; background: #1b2635 !important; }");

            // Direction-aware alignment for tables, lists, blockquotes, alerts, and sidebar border
            sb.Append("th, td { text-align: ").Append(align).AppendLine("; }");
            sb.Append("th.align-start, td.align-start { text-align: ").Append(align).AppendLine(" !important; }");
            sb.Append("th.align-end, td.align-end { text-align: ").Append(oppAlign).AppendLine(" !important; }");

            if (isRtl)
            {
                sb.AppendLine("ul, ol { padding-right: 24px; padding-left: 0; }");
                sb.AppendLine("blockquote { border-right: 4px solid #2563eb; border-left: none; border-radius: 10px 0 0 10px; }");
                sb.AppendLine("aside.sidebar { border-left: 1px solid #e3e8f0; border-right: none; }");
                sb.AppendLine("[data-theme=\"dark\"] aside.sidebar { border-left-color: #243247; }");
            }
            else
            {
                sb.AppendLine("section.doc p, section.doc li, section.doc blockquote { text-align: left; }");
                sb.AppendLine("ul, ol { padding-left: 24px; padding-right: 0; }");
                sb.AppendLine("blockquote { border-left: 4px solid #2563eb; border-right: none; border-radius: 0 10px 10px 0; }");
                sb.AppendLine("aside.sidebar { border-right: 1px solid #e3e8f0; border-left: none; }");
                sb.AppendLine("[data-theme=\"dark\"] aside.sidebar { border-right-color: #243247; }");
            }

            return sb.ToString();
        }

        public static string BuildFullDocument(MarkdownRenderResult parsed, ViewerRenderOptions options)
        {
            if (options == null)
                options = new ViewerRenderOptions();

            string templatePath = OfflineBundleExporter.ResolveDefaultTemplatePath();
            string templateHtml = null;
            if (!string.IsNullOrEmpty(templatePath) && File.Exists(templatePath))
            {
                try
                {
                    templateHtml = File.ReadAllText(templatePath, Encoding.UTF8);
                }
                catch
                {
                    templateHtml = null;
                }
            }

            if (string.IsNullOrWhiteSpace(templateHtml))
            {
                templateHtml = GetFallbackMinimalTemplate();
            }

            string docTitle = (parsed != null && !string.IsNullOrWhiteSpace(parsed.DocumentTitle))
                ? parsed.DocumentTitle.Trim()
                : (!string.IsNullOrWhiteSpace(options.CurrentFilePath)
                    ? Path.GetFileNameWithoutExtension(options.CurrentFilePath)
                    : "نمایشگر مارک‌داون");

            if (options.UsePersianDigits)
            {
                docTitle = PersianDigitsHelper.ToPersianDigitsPlain(docTitle);
            }

            string bodyHtml = (parsed != null && parsed.Html != null) ? parsed.Html : string.Empty;
            bodyHtml = StripRedundantLeadingH1(bodyHtml, parsed != null ? parsed.Headings : null);
            bodyHtml = AdaptBodyHtmlForLiveTemplate(bodyHtml, options.BaseDirectory);

            if (options.UsePersianDigits)
            {
                bodyHtml = PersianDigitsHelper.ConvertHtmlTextDigitsToPersian(bodyHtml);
            }

            string tocHtml = BuildLiveTemplateTocHtml(
                parsed != null ? parsed.Headings : null,
                docTitle,
                options.UsePersianDigits,
                options.CurrentFilePath);
            string badgeText = options.UsePersianDigits ? "۰۱" : "01";

            var sectionSb = new StringBuilder(bodyHtml.Length + 512);
            sectionSb.Append("<section class=\"doc\" id=\"doc-01\" data-title=\"")
                     .Append(HttpUtility.HtmlEncode(docTitle))
                     .AppendLine("\">");
            sectionSb.Append("<div class=\"doc-head\"><span class=\"badge\">")
                     .Append(badgeText)
                     .Append("</span><h1 class=\"doc-title\">")
                     .Append(HttpUtility.HtmlEncode(docTitle))
                     .AppendLine("</h1></div>");
            sectionSb.AppendLine(bodyHtml);
            sectionSb.AppendLine("</section>");

            string docNsSource = !string.IsNullOrWhiteSpace(options.CurrentFilePath)
                ? Path.GetFullPath(options.CurrentFilePath).ToLowerInvariant()
                : docTitle;
            string docNs = ComputeShortHash(docNsSource);

            // 1. Replace template placeholders
            string html = templateHtml
                .Replace("@@TITLE@@", HttpUtility.HtmlEncode(docTitle))
                .Replace("@@TOC1@@", tocHtml)
                .Replace("@@TOC2@@", tocHtml)
                .Replace("@@SECTIONS@@", sectionSb.ToString())
                .Replace("@@DOC_NS@@", docNs);

            // 2. Customize subtitle for live viewer mode (while keeping template.html's exact header!)
            html = html.Replace(
                "نسخه آفلاین تک‌فایلی • دابل‌کلیک روی هر بند = ویرایش و ذخیره خودکار",
                "نمایش زنده با قالب یکپارچه • دابل‌کلیک روی هر بند = ویرایش و یادداشت‌گذاری");

            // 3. Configure <html lang=... dir=... data-theme=...>
            string dir = options.IsRtl ? "rtl" : "ltr";
            string lang = options.IsRtl ? "fa" : "en";
            string theme = options.IsDarkTheme ? "dark" : "light";
            html = Regex.Replace(
                html,
                @"<html\b[^>]*>",
                "<html lang=\"" + lang + "\" dir=\"" + dir + "\" data-theme=\"" + theme + "\">",
                RegexOptions.IgnoreCase);

            // 4. Inject X-UA-Compatible + optional <base> + IE11/Trident polyfills right after <head>
            string baseTag = string.Empty;
            if (!string.IsNullOrWhiteSpace(options.BaseDirectory) && Directory.Exists(options.BaseDirectory))
            {
                string folder = options.BaseDirectory;
                if (!folder.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    folder += Path.DirectorySeparatorChar;
                baseTag = "<base href=\"" + HttpUtility.HtmlEncode(new Uri(folder).AbsoluteUri) + "\" />\n";
            }

            string headInjection =
                "<head>\n<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\" />\n" +
                baseTag +
                "<script>\n" + GetIe11DomPolyfillsScript() + "\n</script>";

            int headIdx = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
            if (headIdx >= 0)
            {
                html = html.Substring(0, headIdx) + headInjection + html.Substring(headIdx + 6);
            }

            // 5. Strip woff2-only @font-face rules in template.html (IE11 ignores woff2 and wastes parsing)
            //    and replace with Base64 TrueType (.ttf) @font-face for both 'Vazirmatn FD' and 'Vazirmatn',
            //    PLUS IE11 concrete theme/layout CSS (resolving CSS variables) and dynamic font/size stylesheet!
            html = Regex.Replace(html, @"@font-face\s*\{[^}]*format\('woff2'\)[^}]*\}", string.Empty);

            string embeddedTtfCss = GetOrBuildEmbeddedTtfFontFaceCss(options.FontsDirectory);
            string fontStackCss = BuildFontStackCss(options.FontFamily, options.UsePersianDigits);
            string dynamicTypoCss = BuildDynamicTypographyCss(fontStackCss, options.FontSizePx, options.IsRtl);
            string ie11ConcreteCss = GetIe11ConcreteTemplateAndExtensionsCss();

            int styleCloseIdx = html.IndexOf("</style>", StringComparison.OrdinalIgnoreCase);
            if (styleCloseIdx >= 0)
            {
                string extraStyles =
                    "\n/* Embedded TrueType Vazirmatn FD & Vazirmatn for IE11/WPF WebBrowser */\n" +
                    embeddedTtfCss + "\n" +
                    ie11ConcreteCss + "\n" +
                    "</style>\n" +
                    "<style id=\"mdv-dynamic-style\">\n" +
                    dynamicTypoCss + "\n" +
                    "</style>";

                html = html.Substring(0, styleCloseIdx) + extraStyles + html.Substring(styleCloseIdx + 8);
            }

            // 5. Replace<script> tag replacement: we replace template.html's script with a dedicated
            //    100% ES5 + IE11-safe live-viewer runtime implementing EVERY template.html feature
            //    (search, drawer, TOC scrollspy, progress, inline edit, 5-color highlights, bold/underline,
            //    undo Ctrl+Z, comments, bookmarks, read-to, copy-link) PLUS WPF host bridge!
            int lastScriptOpen = html.LastIndexOf("<script>", StringComparison.OrdinalIgnoreCase);
            int lastScriptClose = html.LastIndexOf("</script>", StringComparison.OrdinalIgnoreCase);
            if (lastScriptOpen >= 0 && lastScriptClose > lastScriptOpen)
            {
                // theme is a plain "dark"/"light" token — safe to embed directly with quotes
                string themeJs = (theme == "dark") ? "\"dark\"" : "\"light\"";
                string initialThemeSyncJs = "try{localStorage.setItem('theme'," + themeJs + ");}catch(e){}\n";
                string es5RuntimeJs = GetEs5TemplateAndBridgeRuntimeScript(docNs);

                html = html.Substring(0, lastScriptOpen)
                     + "<script>\n"
                     + initialThemeSyncJs
                     + es5RuntimeJs
                     + "\n</script>"
                     + html.Substring(lastScriptClose + 9);
            }

            return html;
        }

        private static string BuildLiveTemplateTocHtml(List<HeadingItem> headings, string docTitle, bool usePersianDigits, string currentFilePath)
        {
            var sb = new StringBuilder();
            string firstBadge = usePersianDigits ? "۰۱" : "01";

            // Always include top document entry pointing to #doc-01
            sb.Append("<li><a href=\"#doc-01\" data-sec=\"doc-01\" class=\"active\"><span class=\"toc-num\">")
              .Append(firstBadge)
              .Append("</span><span>")
              .Append(HttpUtility.HtmlEncode(docTitle))
              .AppendLine("</span></a></li>");

            if (headings != null && headings.Count > 0)
            {
                int secCounter = 0;
                for (int i = 0; i < headings.Count; i++)
                {
                    HeadingItem h = headings[i];
                    // Skip the redundant leading H1 since #doc-01 already represents it
                    if (i == 0 && h.Level == 1)
                        continue;

                    if (h.Level > 3)
                        continue;

                    secCounter++;
                    string numStr = secCounter.ToString(CultureInfo.InvariantCulture);
                    if (usePersianDigits)
                        numStr = PersianDigitsHelper.ToPersianDigitsPlain(numStr);

                    string hText = usePersianDigits
                        ? PersianDigitsHelper.ToPersianDigitsPlain(h.Text)
                        : h.Text;

                    string indentStyle = h.Level == 3 ? " style=\"padding-right:22px;font-size:.81rem;\"" : string.Empty;
                    string badgeLabel = h.Level == 3 ? "•" : numStr;

                    sb.Append("<li><a href=\"#")
                      .Append(HttpUtility.HtmlEncode(h.Id))
                      .Append("\" data-sec=\"doc-01\"")
                      .Append(indentStyle)
                      .Append("><span class=\"toc-num\">")
                      .Append(HttpUtility.HtmlEncode(badgeLabel))
                      .Append("</span><span>")
                      .Append(HttpUtility.HtmlEncode(hText))
                      .AppendLine("</span></a></li>");
                }
            }

            // List sibling Markdown files next to the current document as a navigation group,
            // matching how folders become linked mini-sites in the offline bundle exporter.
            try
            {
                if (!string.IsNullOrWhiteSpace(currentFilePath) && File.Exists(currentFilePath))
                {
                    string dir = Path.GetDirectoryName(currentFilePath);
                    string currentFull = Path.GetFullPath(currentFilePath);
                    string[] mdFiles = Directory.GetFiles(dir, "*.md");
                    if (mdFiles.Length > 1)
                    {
                        var sorted = new List<string>(mdFiles);
                        sorted.Sort(delegate (string a, string b)
                        {
                            return String.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCultureIgnoreCase);
                        });

                        sb.AppendLine("<li class=\"toc-group\"><span class=\"toc-group-label\">📁 " +
                                      HttpUtility.HtmlEncode(usePersianDigits ? "فایل‌های همین پوشه" : "Files in this folder") +
                                      "</span></li>");

                        for (int i = 0; i < sorted.Count; i++)
                        {
                            string candidate = sorted[i];
                            bool isCurrent = string.Equals(Path.GetFullPath(candidate), currentFull, StringComparison.OrdinalIgnoreCase);
                            string fileName = Path.GetFileName(candidate);
                            string display = Path.GetFileNameWithoutExtension(candidate);
                            if (usePersianDigits)
                                display = PersianDigitsHelper.ToPersianDigitsPlain(display);

                            if (isCurrent)
                            {
                                sb.Append("<li><a href=\"#doc-01\" data-sec=\"doc-01\" aria-current=\"page\" class=\"active\"><span class=\"toc-num\">●</span><span>")
                                  .Append(HttpUtility.HtmlEncode(display))
                                  .AppendLine("</span></a></li>");
                            }
                            else
                            {
                                // Absolute file URI so the link works even if the base tag is dropped/ignored
                                // (percent-encoding is handled by the Uri itself, unlike hand-rolled EscapeDataString).
                                sb.Append("<li><a href=\"")
                                  .Append(HttpUtility.HtmlEncode(new Uri(Path.GetFullPath(candidate)).AbsoluteUri))
                                  .Append("\"><span class=\"toc-num\">↗</span><span>")
                                  .Append(HttpUtility.HtmlEncode(display))
                                  .AppendLine("</span></a></li>");
                            }
                        }
                    }
                }
            }
            catch
            {
                // Folder listing is a convenience — never fail rendering because of it
            }

            return sb.ToString();
        }

        private static string StripRedundantLeadingH1(string html, List<HeadingItem> headings)
        {
            if (string.IsNullOrEmpty(html) || headings == null || headings.Count == 0 || headings[0].Level != 1)
                return html;

            return Regex.Replace(
                html,
                @"^\s*(?:<div class=""md-frontmatter"">[\s\S]*?</div>\s*)?<h1\b[^>]*>[\s\S]*?</h1>\s*",
                m =>
                {
                    int fmEnd = m.Value.IndexOf("</div>", StringComparison.OrdinalIgnoreCase);
                    if (fmEnd >= 0 && m.Value.TrimStart().StartsWith("<div class=\"md-frontmatter\"", StringComparison.OrdinalIgnoreCase))
                    {
                        return m.Value.Substring(0, fmEnd + 6) + "\n";
                    }
                    return string.Empty;
                });
        }

        private static string AdaptBodyHtmlForLiveTemplate(string html, string baseDir)
        {
            if (string.IsNullOrEmpty(html))
                return string.Empty;

            // 1. Use template.html's .table-wrap class
            string result = html.Replace("class=\"md-table-wrapper\"", "class=\"table-wrap\"");

            // 2. Clean heading anchor tags and mark h2/h3 as class="anchorable" (preserving original slug IDs!)
            result = HeadingTagRegex.Replace(result, m =>
            {
                string level = m.Groups[1].Value;
                string id = m.Groups[2].Value;
                string innerHtml = m.Groups[3].Value;
                string cls = (level == "2" || level == "3") ? " class=\"anchorable\"" : string.Empty;
                return "<h" + level + cls + " id=\"" + id + "\">" + innerHtml + "</h" + level + ">";
            });

            // 3. Inline local relative images as data URIs when small/available so images render even from temp cache
            if (!string.IsNullOrWhiteSpace(baseDir) && Directory.Exists(baseDir))
            {
                result = HtmlImgSrcRegex.Replace(result, m =>
                {
                    string srcVal = HttpUtility.HtmlDecode(m.Groups[2].Value);
                    string dataUri = TryConvertLocalImageToDataUri(baseDir, srcVal);
                    if (!string.IsNullOrEmpty(dataUri))
                    {
                        return m.Groups[1].Value + dataUri + m.Groups[3].Value;
                    }
                    return m.Value;
                });
            }

            // 4. Add sequential data-eid attributes so template.html's double-click edit, highlighter, comments & bookmarks work
            int eidCounter = 0;
            result = EditableBlockTagRegex.Replace(result, m =>
            {
                string tag = m.Groups[1].Value;
                string attrs = m.Groups[2].Value;
                if (attrs.IndexOf("data-eid=", StringComparison.OrdinalIgnoreCase) >= 0)
                    return m.Value;
                eidCounter++;
                return "<" + tag + attrs + " data-eid=\"doc-01-e" + eidCounter.ToString(CultureInfo.InvariantCulture) + "\">";
            });

            return result;
        }

        private static string TryConvertLocalImageToDataUri(string baseDir, string src)
        {
            if (string.IsNullOrWhiteSpace(src) ||
                src.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                src.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                src.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            try
            {
                string localPath;
                if (src.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                {
                    localPath = new Uri(src).LocalPath;
                }
                else
                {
                    string unescaped = Uri.UnescapeDataString(src.Split('?')[0].Split('#')[0])
                        .Replace('/', Path.DirectorySeparatorChar);
                    localPath = Path.IsPathRooted(unescaped)
                        ? Path.GetFullPath(unescaped)
                        : Path.GetFullPath(Path.Combine(baseDir, unescaped));
                }

                if (!File.Exists(localPath))
                    return null;

                string ext = Path.GetExtension(localPath).ToLowerInvariant();
                string mime;
                switch (ext)
                {
                    case ".png": mime = "image/png"; break;
                    case ".jpg":
                    case ".jpeg": mime = "image/jpeg"; break;
                    case ".gif": mime = "image/gif"; break;
                    case ".svg": mime = "image/svg+xml"; break;
                    case ".bmp": mime = "image/bmp"; break;
                    case ".ico": mime = "image/x-icon"; break;
                    default: return null;
                }

                byte[] bytes = File.ReadAllBytes(localPath);
                return "data:" + mime + ";base64," + Convert.ToBase64String(bytes);
            }
            catch
            {
                return null;
            }
        }

        private static string GetOrBuildEmbeddedTtfFontFaceCss(string fontsDir)
        {
            lock (FontCacheLock)
            {
                string cacheKey = fontsDir ?? string.Empty;
                if (_cachedFontFaceCss != null &&
                    string.Equals(_cachedFontsDir, cacheKey, StringComparison.OrdinalIgnoreCase))
                {
                    return _cachedFontFaceCss;
                }

                var sb = new StringBuilder(650000);
                AppendBase64TtfFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-Regular.ttf", 400);
                AppendBase64TtfFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-Medium.ttf", 500);
                AppendBase64TtfFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-SemiBold.ttf", 600);
                AppendBase64TtfFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-Bold.ttf", 700);
                AppendBase64TtfFontFace(sb, fontsDir, "Vazirmatn", "Vazirmatn-Regular.ttf", 400);
                AppendBase64TtfFontFace(sb, fontsDir, "Vazirmatn", "Vazirmatn-Bold.ttf", 700);

                _cachedFontsDir = cacheKey;
                _cachedFontFaceCss = sb.ToString();
                return _cachedFontFaceCss;
            }
        }

        private static void AppendBase64TtfFontFace(StringBuilder sb, string fontsDir, string familyName, string fileName, int weight)
        {
            byte[] bytes = null;

            if (!string.IsNullOrWhiteSpace(fontsDir))
            {
                string fullPath = Path.Combine(fontsDir, fileName);
                if (File.Exists(fullPath))
                {
                    try
                    {
                        bytes = File.ReadAllBytes(fullPath);
                    }
                    catch
                    {
                        bytes = null;
                    }
                }
            }

            if (bytes == null || bytes.Length == 0)
            {
                bytes = TryReadWpfResourceFontBytes(fileName);
            }

            if (bytes == null || bytes.Length == 0)
                return;

            try
            {
                string b64 = Convert.ToBase64String(bytes);
                sb.Append("@font-face{font-family:'")
                  .Append(familyName)
                  .Append("';font-style:normal;font-weight:")
                  .Append(weight.ToString(CultureInfo.InvariantCulture))
                  .Append(";src:url(data:application/x-font-ttf;base64,")
                  .Append(b64)
                  .AppendLine(") format('truetype');}");
            }
            catch
            {
                // Ignore unreadable font file
            }
        }

        private static byte[] TryReadWpfResourceFontBytes(string fileName)
        {
            try
            {
                Uri packUri = new Uri("pack://application:,,,/MdViewer;component/Assets/Fonts/" + fileName, UriKind.Absolute);
                var streamInfo = System.Windows.Application.GetResourceStream(packUri);
                if (streamInfo != null && streamInfo.Stream != null)
                {
                    using (var ms = new MemoryStream())
                    {
                        streamInfo.Stream.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                // Pack URI helper may not be initialized in pure non-WPF contexts
            }
            return null;
        }

        /// <summary>
        /// Provides concrete hex/px fallbacks for every CSS Custom Property in template.html
        /// (because WPF's IE11/Trident WebBrowser ignores CSS var(--...)) plus styling for
        /// MarkdownParser extensions (GitHub alerts, code copy header, task lists, frontmatter, syntax colors).
        /// </summary>
        private static string GetIe11ConcreteTemplateAndExtensionsCss()
        {
            return @"
/* === IE11 / WPF WebBrowser Concrete Fallbacks for template.html Light & Dark Themes === */
html, body {
  overflow-x: hidden;
  -ms-overflow-style: scrollbar;
}
body {
  padding-top: 58px;
  background: #eef1f7;
  color: #1c2430;
}
[data-theme=""dark""] body,
html[data-theme=""dark""] {
  background: #0d1420;
  color: #e6ebf2;
}
header.top {
  height: 58px;
  background: #0f3d68;
  background: linear-gradient(120deg, #0f3d68, #155a9c);
  color: #ffffff;
}
[data-theme=""dark""] header.top {
  background: #102a47;
  background: linear-gradient(120deg, #102a47, #1b4978);
}
.wrap {
  display: flex;
  max-width: 1240px;
  margin: 0 auto;
  align-items: flex-start;
}
aside.sidebar {
  width: 280px;
  flex: 0 0 280px;
  background: #ffffff;
  border-left: 1px solid #e3e8f0;
  min-height: calc(100vh - 58px);
}
@media (max-width: 960px) {
  aside.sidebar { display: none; }
  main { padding: 14px 12px 70px; }
  section.doc { padding: 18px 16px; }
}
[data-theme=""dark""] aside.sidebar {
  background: #151f2e;
  border-color: #243247;
}
aside.sidebar h2,
#noResult,
footer,
details.hl-list summary,
#hlbar .lbl,
#selbar .lbl,
#hlListMain .meta,
.toc-group-label {
  color: #5c6675;
}
[data-theme=""dark""] aside.sidebar h2,
[data-theme=""dark""] #noResult,
[data-theme=""dark""] footer,
[data-theme=""dark""] details.hl-list summary,
[data-theme=""dark""] #hlbar .lbl,
[data-theme=""dark""] #selbar .lbl,
[data-theme=""dark""] #hlListMain .meta,
[data-theme=""dark""] .toc-group-label {
  color: #93a0b4;
}
.search {
  background: #eef1f7;
  color: #1c2430;
  border: 1px solid #e3e8f0;
}
[data-theme=""dark""] .search {
  background: #0d1420;
  color: #e6ebf2;
  border-color: #243247;
}
ol.toc a {
  color: #1c2430;
}
[data-theme=""dark""] ol.toc a {
  color: #e6ebf2;
}
ol.toc a:hover {
  background: #e3ecfd;
}
[data-theme=""dark""] ol.toc a:hover {
  background: #1d2c47;
}
ol.toc a.active {
  background: #2563eb;
  color: #ffffff;
}
[data-theme=""dark""] ol.toc a.active {
  background: #3b82f6;
  color: #ffffff;
}
.toc-num {
  background: #e3ecfd;
  color: #0f3d68;
}
[data-theme=""dark""] .toc-num {
  background: #1d2c47;
  color: #7fb2e8;
}
main {
  flex: 1 1 auto;
  min-width: 0;
  max-width: 880px;
  margin: 0 auto;
  padding: 24px 20px 80px;
}
section.doc {
  background: #ffffff;
  border: 1px solid #e3e8f0;
  border-radius: 16px;
  box-shadow: 0 6px 24px rgba(15, 61, 104, 0.08);
  padding: 28px 30px;
  margin: 0 0 26px;
}
[data-theme=""dark""] section.doc {
  background: #151f2e;
  border-color: #243247;
  box-shadow: 0 6px 24px rgba(0, 0, 0, 0.45);
}
.doc-head {
  border-bottom: 3px solid #2563eb;
}
[data-theme=""dark""] .doc-head {
  border-bottom-color: #6ea8fe;
}
.badge {
  background: #2563eb;
  background: linear-gradient(135deg, #2563eb, #22d3ee);
  color: #ffffff;
}
h1.doc-title,
section.doc h1,
section.doc h2,
strong {
  color: #0f3d68;
}
[data-theme=""dark""] h1.doc-title,
[data-theme=""dark""] section.doc h1,
[data-theme=""dark""] section.doc h2 {
  color: #7fb2e8;
}
[data-theme=""dark""] strong {
  color: #93c5fd;
}
section.doc h3,
section.doc h4 {
  color: #334155;
}
[data-theme=""dark""] section.doc h3,
[data-theme=""dark""] section.doc h4 {
  color: #cbd5e1;
}
a {
  color: #2563eb;
}
[data-theme=""dark""] a {
  color: #6ea8fe;
}
.table-wrap {
  border: 1px solid #e3e8f0;
  border-radius: 12px;
  overflow-x: auto;
  margin: 16px 0;
}
[data-theme=""dark""] .table-wrap {
  border-color: #243247;
}
table {
  width: 100%;
  border-collapse: collapse;
}
th, td {
  padding: 10px 12px;
  border-bottom: 1px solid #e3e8f0;
}
[data-theme=""dark""] th,
[data-theme=""dark""] td {
  border-bottom-color: #243247;
}
th {
  background: #e3ecfd;
  color: #0f3d68;
  font-weight: 700;
}
[data-theme=""dark""] th {
  background: #1d2c47;
  color: #7fb2e8;
}
tr:nth-child(even) td {
  background: #f8fafd;
}
[data-theme=""dark""] tr:nth-child(even) td {
  background: #192538;
}
blockquote {
  background: #f0f6ff;
  color: #1c2430;
  border-right: 4px solid #2563eb;
  margin: 14px 0;
  padding: 10px 16px;
}
[data-theme=""dark""] blockquote {
  background: #182642;
  color: #e6ebf2;
  border-color: #6ea8fe;
}
code {
  background: #f1f4f9;
  color: #be123c !important;
  padding: 2px 7px;
  border-radius: 6px;
}
[data-theme=""dark""] code {
  background: #1b2635;
  color: #fda4af !important;
}
pre {
  background: #f1f4f9;
  color: #1e293b;
  border: 1px solid #e3e8f0;
  border-radius: 10px;
}
[data-theme=""dark""] pre {
  background: #0f172a;
  color: #e2e8f0;
  border-color: #243247;
}
pre code {
  background: transparent !important;
  color: inherit !important;
  padding: 0 !important;
}
hr {
  border: none;
  border-top: 1px solid #e3e8f0;
}
[data-theme=""dark""] hr {
  border-top-color: #243247;
}
[data-eid]:hover {
  background: #eef4ff;
  outline: 1px dashed #2563eb;
}
[data-theme=""dark""] [data-eid]:hover {
  background: #1a2942;
  outline: 1px dashed #6ea8fe;
}
[data-eid].editing {
  outline: 2px solid #2563eb;
  background: #f0f6ff;
}
[data-theme=""dark""] [data-eid].editing {
  outline: 2px solid #6ea8fe;
  background: #182642;
}
[data-eid].selected {
  box-shadow: inset 3px 0 0 #2563eb;
}
#toast {
  background: #0f3d68;
  color: #ffffff;
}
mark.hl {
  background: #fef08a;
  color: #1c2430;
}
#hlbar, #selbar, #cmtPanel {
  background: #ffffff;
  border: 1px solid #e3e8f0;
  box-shadow: 0 6px 24px rgba(15, 61, 104, 0.16);
}
[data-theme=""dark""] #hlbar,
[data-theme=""dark""] #selbar,
[data-theme=""dark""] #cmtPanel {
  background: #151f2e;
  border-color: #243247;
  box-shadow: 0 6px 24px rgba(0, 0, 0, 0.55);
}
#selbar button, #hlbar .fmt, #cmtPanel .x {
  background: #e3ecfd;
  color: #0f3d68;
}
[data-theme=""dark""] #selbar button,
[data-theme=""dark""] #hlbar .fmt,
[data-theme=""dark""] #cmtPanel .x {
  background: #1d2c47;
  color: #7fb2e8;
}
#cmtPanel .add, #toTop {
  background: #2563eb;
  color: #ffffff;
}
#drawer {
  top: 0; right: 0; bottom: 0; left: 0;
}
#drawer .panel {
  background: #ffffff;
  width: 300px;
}
[data-theme=""dark""] #drawer .panel {
  background: #151f2e;
}

/* === Rich Markdown Elements inside template.html (Code Header, GitHub Alerts, Tasks, Frontmatter, kbd) === */
.md-code-container {
  margin: 14px 0;
  border: 1px solid #e3e8f0;
  border-radius: 10px;
  overflow: hidden;
  background: #f1f4f9;
  direction: ltr;
  text-align: left;
}
[data-theme=""dark""] .md-code-container {
  border-color: #243247;
  background: #0f172a;
}
.md-code-toolbar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 6px 12px;
  background: #e3e8f0;
  border-bottom: 1px solid #cbd5e1;
  font-size: 12px;
}
[data-theme=""dark""] .md-code-toolbar {
  background: #1e293b;
  border-bottom-color: #243247;
}
.md-code-lang {
  font-weight: 700;
  color: #475569;
  font-family: Consolas, monospace;
}
[data-theme=""dark""] .md-code-lang {
  color: #94a3b8;
}
.md-copy-btn {
  background: #ffffff;
  color: #0f3d68;
  border: 1px solid #cbd5e1;
  border-radius: 6px;
  padding: 2px 10px;
  cursor: pointer;
  font-size: 11.5px;
}
[data-theme=""dark""] .md-copy-btn {
  background: #0f172a;
  color: #7fb2e8;
  border-color: #334155;
}
.md-code-container pre {
  margin: 0 !important;
  border: none !important;
  border-radius: 0 !important;
}
.hl-kw  { color: #0284c7; font-weight: 600; }
.hl-str { color: #15803d; }
.hl-cmt { color: #64748b; font-style: italic; }
.hl-num { color: #b45309; }
[data-theme=""dark""] .hl-kw  { color: #38bdf8; }
[data-theme=""dark""] .hl-str { color: #4ade80; }
[data-theme=""dark""] .hl-cmt { color: #94a3b8; }
[data-theme=""dark""] .hl-num { color: #fbbf24; }

.md-alert {
  margin: 14px 0;
  padding: 12px 16px;
  border-radius: 10px;
  border-right: 4px solid #2563eb;
  background: #f0f6ff;
}
html[dir=""ltr""] .md-alert {
  border-right: none;
  border-left: 4px solid #2563eb;
}
.md-alert-title { font-weight: 700; margin-bottom: 4px; }
.md-alert-body p:last-child { margin-bottom: 0; }
.md-alert-note      { border-color: #0284c7; background: rgba(2, 132, 199, 0.09); }
.md-alert-tip       { border-color: #059669; background: rgba(5, 150, 105, 0.09); }
.md-alert-important { border-color: #7c3aed; background: rgba(124, 58, 237, 0.09); }
.md-alert-warning   { border-color: #d97706; background: rgba(217, 119, 6, 0.11); }
.md-alert-caution   { border-color: #dc2626; background: rgba(220, 38, 38, 0.10); }

ul.md-task-list { list-style: none; padding-right: 6px; padding-left: 6px; }
.md-task-label { display: inline-flex; align-items: baseline; }
.md-task-label input[type='checkbox'] { margin: 0 6px; }
.md-task-item.is-checked span { color: #64748b; text-decoration: line-through; }

.md-frontmatter {
  display: flex;
  flex-wrap: wrap;
  margin-bottom: 16px;
  padding-bottom: 12px;
  border-bottom: 1px dashed #cbd5e1;
}
[data-theme=""dark""] .md-frontmatter { border-bottom-color: #334155; }
.md-fm-chip {
  font-size: 0.82em;
  background: #eef1f7;
  color: #334155;
  padding: 3px 10px;
  border-radius: 999px;
  margin: 3px 4px;
}
[data-theme=""dark""] .md-fm-chip {
  background: #1e293b;
  color: #cbd5e1;
}
/* === IE11-specific compatibility (no flex gap / inset / min() support) === */
header.top .actions > .icon-btn { margin-left: 8px; }
header.top .actions > .icon-btn:last-child { margin-left: 0; }
header.top .menu-btn { margin-right: 8px; }
header.top .titles { flex: 1 1 auto; }
header.top { justify-content: space-between; }
ol.toc a > * { margin-left: 8px; }
ol.toc a > *:last-child { margin-left: 0; }
.doc-head > * { margin-left: 12px; }
.doc-head > *:last-child { margin-left: 0; }
h2 > * { margin-left: 6px; }
h2 > *:last-child { margin-left: 0; }
#drawer { top: 0; right: 0; bottom: 0; left: 0; }
#drawer .panel { width: 320px; max-width: 85vw; }
aside.sidebar { position: static; }
.md-task-label input[type='checkbox'] { margin: 0 6px; vertical-align: middle; }
kbd {
  display: inline-block;
  padding: 1px 6px;
  font-size: 0.82em;
  font-family: Consolas, monospace;
  background: #f8fafc;
  color: #1e293b;
  border: 1px solid #cbd5e1;
  border-bottom-width: 2px;
  border-radius: 5px;
}
[data-theme=""dark""] kbd {
  background: #1e293b;
  color: #e2e8f0;
  border-color: #475569;
}
del { color: #64748b; }
";
        }

        /// <summary>
        /// Full 100% ES5 + IE11-safe runtime implementing all interactive features of template.html
        /// (theme toggle synced with WPF host, drawer, TOC + content live search, reading progress bar,
        /// TOC scrollspy, back-to-top, paragraph click selection bar, double-click inline editing with
        /// localStorage auto-save, 5-color highlighter + bold/underline + delete + hlList1/hlList2 jump,
        /// undo Ctrl+Z, comments, bookmarks, read-to marker, heading copy-link) PLUS WPF host bridge
        /// (copyCodeBlock, scrollToAnchor, applyViewerStyle, and .md link click delegation).
        /// </summary>
        private static string GetEs5TemplateAndBridgeRuntimeScript(string docNs)
        {
            string safeNs = (docNs ?? "mdv").Replace("'", "").Replace("\\", "");
            return @"
var DOC_NS = '" + safeNs + @"';
var LS = 'md2html:' + DOC_NS + ':';
var _memStore = {};
function lsGet(k) {
  try { if (window.localStorage) return window.localStorage.getItem(k); } catch (e) {}
  return Object.prototype.hasOwnProperty.call(_memStore, k) ? _memStore[k] : null;
}
function lsSet(k, v) {
  try { if (window.localStorage) { window.localStorage.setItem(k, String(v)); return; } } catch (e) {}
  _memStore[k] = String(v);
}
function lsRemove(k) {
  try { if (window.localStorage) { window.localStorage.removeItem(k); return; } } catch (e) {}
  delete _memStore[k];
}
function lsClearPrefix(prefix) {
  try {
    if (window.localStorage) {
      var keys = [];
      for (var i = 0; i < window.localStorage.length; i++) {
        var k = window.localStorage.key(i);
        if (k && k.indexOf(prefix) === 0) keys.push(k);
      }
      for (var j = 0; j < keys.length; j++) window.localStorage.removeItem(keys[j]);
    }
  } catch (e) {}
  for (var mk in _memStore) {
    if (Object.prototype.hasOwnProperty.call(_memStore, mk) && mk.indexOf(prefix) === 0) {
      delete _memStore[mk];
    }
  }
}

var $ = function(s) { return document.querySelector(s); };
var $$ = function(s) { return Array.prototype.slice.call(document.querySelectorAll(s)); };

function getPageScrollTop() {
  return window.pageYOffset || document.documentElement.scrollTop || document.body.scrollTop || 0;
}

// Theme toggle (synced with WPF toolbar)
var savedTheme = lsGet('theme');
if (savedTheme) document.documentElement.setAttribute('data-theme', savedTheme);
var themeBtn = $('#themeBtn');
if (themeBtn) {
  themeBtn.onclick = function() {
    var cur = document.documentElement.getAttribute('data-theme');
    var next = (cur === 'dark') ? 'light' : 'dark';
    document.documentElement.setAttribute('data-theme', next);
    lsSet('theme', next);
    try {
      if (window.external && typeof window.external.NotifyThemeChanged === 'function') {
        window.external.NotifyThemeChanged(next === 'dark');
      }
    } catch (e) {}
  };
}

// Mobile/responsive drawer
var drawer = $('#drawer');
if (drawer) {
  var menuBtn = $('#menuBtn');
  var drawerClose = $('#drawerClose');
  if (menuBtn) menuBtn.onclick = function() { drawer.classList.add('open'); };
  if (drawerClose) drawerClose.onclick = function() { drawer.classList.remove('open'); };
  drawer.onclick = function(e) { if ((e.target || e.srcElement) === drawer) drawer.classList.remove('open'); };
  $$('#drawer a').forEach(function(a) { a.onclick = function() { drawer.classList.remove('open'); }; });
}

// Live search filter across TOC and document content
$$('.search').forEach(function(inp) {
  inp.addEventListener('input', function(e) {
    var target = e.target || e.srcElement;
    var q = (target.value || '').replace(/^\s+|\s+$/g, '');
    var n = 0;
    $$('ol.toc').forEach(function(toc) {
      var items = Array.prototype.slice.call(toc.children);
      items.forEach(function(li) {
        if (li.classList.contains('toc-group')) { li.style.display = ''; return; }
        var txt = li.textContent || li.innerText || '';
        var hit = !q || txt.indexOf(q) !== -1;
        li.style.display = hit ? '' : 'none';
        if (hit) n++;
      });
      items.forEach(function(li, idx) {
        if (!li.classList.contains('toc-group')) return;
        var has = false;
        for (var j = idx + 1; j < items.length; j++) {
          if (items[j].classList.contains('toc-group')) break;
          if (items[j].style.display !== 'none') { has = true; break; }
        }
        li.style.display = (!q || has) ? '' : 'none';
      });
    });
    var noRes = $('#noResult');
    if (noRes) noRes.style.display = (q && !n) ? 'block' : 'none';
    $$('main section.doc').forEach(function(sec) {
      var dt = sec.getAttribute('data-title') || '';
      var st = sec.textContent || sec.innerText || '';
      sec.style.display = (!q || dt.indexOf(q) !== -1 || st.indexOf(q) !== -1) ? '' : 'none';
    });
    $$('.search').forEach(function(o) { if (o !== target) o.value = q; });
  }, false);
});

// Reading progress + TOC scrollspy + back to top
var tocLinks = $$('ol.toc a');
function onScroll() {
  var st = getPageScrollTop();
  var sh = Math.max(document.documentElement.scrollHeight, document.body ? document.body.scrollHeight : 0);
  var ch = document.documentElement.clientHeight || window.innerHeight || 1;
  var p = st / ((sh - ch) || 1);
  if (p < 0) p = 0; if (p > 1) p = 1;
  var prog = $('#progress');
  if (prog) prog.style.width = (p * 100) + '%';
  var toTopBtn = $('#toTop');
  if (toTopBtn) {
    if (st > 400) toTopBtn.classList.add('show');
    else toTopBtn.classList.remove('show');
  }
  // Highlight active heading in TOC
  var activeHref = '#doc-01';
  for (var i = 0; i < tocLinks.length; i++) {
    var href = tocLinks[i].getAttribute('href');
    if (href && href.charAt(0) === '#') {
      var targetEl = document.getElementById(href.substring(1));
      if (targetEl && targetEl.getBoundingClientRect().top <= 130) {
        activeHref = href;
      }
    }
  }
  for (var k = 0; k < tocLinks.length; k++) {
    if (tocLinks[k].getAttribute('href') === activeHref) tocLinks[k].classList.add('active');
    else tocLinks[k].classList.remove('active');
  }
}
window.addEventListener('scroll', onScroll, false);
onScroll();

var toTopEl = $('#toTop');
if (toTopEl) {
  toTopEl.onclick = function() { window.scrollTo(0, 0); };
}

// Toast notifications
var toast = $('#toast'), toastT = null;
function showToast(msg) {
  if (!toast) return;
  toast.textContent = msg;
  toast.classList.add('show');
  if (toastT) clearTimeout(toastT);
  toastT = setTimeout(function() { toast.classList.remove('show'); }, 1600);
}

// Paragraph selection bar & double-click inline editing
var selEl = null;
var selbar = document.getElementById('selbar');
function hideSelbar() { if (selbar) selbar.classList.remove('show'); selEl = null; }
function showSelbar(elm) {
  if (!selbar || !elm) return;
  selEl = elm;
  var r = elm.getBoundingClientRect();
  var vw = window.innerWidth || document.documentElement.clientWidth || 800;
  var bh = Math.max(document.body.scrollHeight, document.documentElement.scrollHeight);
  selbar.style.left = Math.max(8, Math.min(r.left, vw - 340)) + 'px';
  selbar.style.top = Math.min(r.bottom + getPageScrollTop() + 6, bh - 70) + 'px';
  selbar.style.position = 'absolute';
  selbar.classList.add('show');
}
function clearSel(except) {
  $$('[data-eid].selected').forEach(function(o) {
    if (o !== except) {
      o.classList.remove('selected');
      lsSet(LS + 'sel:' + o.getAttribute('data-eid'), '0');
    }
  });
  if (!except) hideSelbar();
}
function selectOnly(elm) {
  clearSel(elm);
  var eid = elm.getAttribute('data-eid');
  if (!elm.classList.contains('selected')) {
    elm.classList.add('selected');
    lsSet(LS + 'sel:' + eid, '1');
  }
  showSelbar(elm);
}

$$('[data-eid]').forEach(function(el) {
  var eid = el.getAttribute('data-eid');
  var key = LS + eid;
  var saved = lsGet(key);
  if (saved !== null) { el.innerHTML = saved; el.classList.add('edited'); }
  if (lsGet(LS + 'sel:' + eid) === '1') { el.classList.add('selected'); }
  try {
    var cmts = JSON.parse(lsGet(LS + 'cmts:' + eid) || '[]');
    if (cmts.length) { el.classList.add('has-cmt'); el.setAttribute('data-cmt-n', String(cmts.length)); }
  } catch (e) {}
  if (lsGet(LS + 'bmk:' + eid) === '1') { el.classList.add('has-bmk'); }

  el.addEventListener('click', function(ev) {
    var tgt = ev.target || ev.srcElement;
    if (tgt && tgt.closest && tgt.closest('a,button,input')) return;
    if (el.classList.contains('editing')) return;
    clearTimeout(el._selT);
    el._selT = setTimeout(function() {
      if (el.classList.contains('selected')) {
        el.classList.remove('selected');
        lsSet(LS + 'sel:' + eid, '0');
      } else {
        selectOnly(el);
      }
    }, 260);
  }, false);

  el.addEventListener('dblclick', function() {
    clearTimeout(el._selT);
    selectOnly(el);
    if (el.classList.contains('editing')) return;
    el.setAttribute('data-orig', el.innerHTML);
    el.contentEditable = 'true';
    el.classList.add('editing');
    el.focus();
  }, false);

  el.addEventListener('blur', function() {
    if (!el.classList.contains('editing')) return;
    el.contentEditable = 'false';
    el.classList.remove('editing');
    lsSet(key, el.innerHTML);
    el.classList.add('edited');
    showToast('✓ ذخیره شد');
  }, false);

  el.addEventListener('keydown', function(e) {
    var k = e.key || '';
    if (k === 'Escape' || e.keyCode === 27) {
      el.innerHTML = el.getAttribute('data-orig') || el.innerHTML;
      el.blur();
    }
    if ((k === 'Enter' || e.keyCode === 13) && !e.shiftKey && /^(P|LI|BLOCKQUOTE)$/.test(el.tagName)) {
      if (e.preventDefault) e.preventDefault();
      el.blur();
    }
  }, false);
});

var resetBtn = $('#resetBtn');
if (resetBtn) {
  resetBtn.onclick = function() {
    if (confirm('همه ویرایش‌های ذخیره‌شده بازنشانی شوند؟')) {
      lsClearPrefix(LS);
      location.reload();
    }
  };
}

document.addEventListener('click', function(e) {
  var t = e.target || e.srcElement;
  if (!t || !t.closest) return;
  if (!t.closest('[data-eid]') && !t.closest('header,nav,aside,#drawer,#hlbar,#selbar,#cmtPanel,#toTop,#toast,button,a')) {
    clearSel(null);
  }
}, true);

// 5-color Highlights + Bold/Underline + Undo
var hlbar = $('#hlbar'), hlDel = $('#hlDel');
function hostOf(node) {
  var el = (node && node.nodeType === 3) ? node.parentNode : node;
  return (el && el.closest) ? el.closest('[data-eid]') : null;
}
var savedRange = null, hlTarget = null;
var hlCtr = parseInt(lsGet(LS + 'hlctr') || '0', 10) || 0;

function undoStack() {
  try { return JSON.parse(lsGet(LS + 'undo') || '[]'); } catch (e) { return []; }
}
function pushUndo(eid, prevHTML) {
  var st = undoStack();
  st.push({ e: eid, h: prevHTML });
  while (st.length > 200) st.shift();
  lsSet(LS + 'undo', JSON.stringify(st));
}
function saveHost(el) {
  var eid = el.getAttribute('data-eid');
  pushUndo(eid, lsGet(LS + eid));
  lsSet(LS + eid, el.innerHTML);
}
function hideHlbar() { if (hlbar) hlbar.classList.remove('show'); hlTarget = null; }
function showHlbar(x, y) {
  if (!hlbar) return;
  var vw = window.innerWidth || document.documentElement.clientWidth || 800;
  hlbar.style.left = Math.max(8, Math.min(x, vw - 320)) + 'px';
  hlbar.style.top = (y + 10) + 'px';
  hlbar.classList.add('show');
}
function applyHighlight(color) {
  var range = null;
  var sel = window.getSelection ? window.getSelection() : null;
  if (savedRange) { try { range = savedRange.cloneRange(); } catch (e) { range = null; } }
  if (!range && sel && !sel.isCollapsed && sel.rangeCount) {
    try { range = sel.getRangeAt(0).cloneRange(); } catch (e2) {}
  }
  if (!range) return;
  var host = hostOf(range.commonAncestorContainer);
  if (!host) { showToast('هایلایت فقط داخل بندها'); return; }
  hlCtr++; lsSet(LS + 'hlctr', String(hlCtr));
  var mark = document.createElement('mark');
  mark.className = 'hl';
  mark.setAttribute('data-hl', 'hl' + hlCtr);
  mark.style.backgroundColor = color;
  try { range.surroundContents(mark); }
  catch (e3) { var frag = range.extractContents(); mark.appendChild(frag); range.insertNode(mark); }
  saveHost(host); savedRange = null;
  try { if (sel) sel.removeAllRanges(); } catch (e4) {}
  hideHlbar(); refreshHlList();
  showToast('✓ هایلایت ذخیره شد');
}

if (hlbar) {
  hlbar.addEventListener('mousedown', function(e) { if (e.preventDefault) e.preventDefault(); }, false);
  Array.prototype.slice.call(hlbar.querySelectorAll('.sw')).forEach(function(b) {
    b.onclick = function() {
      var c = b.getAttribute('data-c') || '#fef08a';
      if (hlTarget) {
        var h = hlTarget.closest('[data-eid]');
        if (h) {
          var eid = h.getAttribute('data-eid');
          pushUndo(eid, lsGet(LS + eid));
          hlTarget.style.backgroundColor = c;
          saveHost(h);
        }
      } else {
        applyHighlight(c);
      }
      hideHlbar(); refreshHlList(); showToast('✓ ذخیره شد');
    };
  });
}

function toggleFormat(tag) {
  var range = null;
  var sel = window.getSelection ? window.getSelection() : null;
  if (savedRange) { try { range = savedRange.cloneRange(); } catch (e) {} }
  if (!range && sel && !sel.isCollapsed && sel.rangeCount) {
    try { range = sel.getRangeAt(0).cloneRange(); } catch (e2) {}
  }
  if (!range) return;
  var host = hostOf(range.commonAncestorContainer);
  if (!host) { showToast('انتخاب فقط داخل بندها'); return; }
  var sc = range.startContainer, ec = range.endContainer;
  var sEl = sc.nodeType === 3 ? sc.parentNode : sc;
  var eEl = ec.nodeType === 3 ? ec.parentNode : ec;
  var sWrap = (sEl && sEl.closest) ? sEl.closest(tag) : null;
  var eWrap = (eEl && eEl.closest) ? eEl.closest(tag) : null;
  var existing = (sWrap && sWrap === eWrap && host.contains(sWrap) && sWrap !== host) ? sWrap : null;
  if (existing) {
    var parent = existing.parentNode;
    while (existing.firstChild) parent.insertBefore(existing.firstChild, existing);
    existing.remove();
  } else {
    var t = document.createElement(tag);
    try { range.surroundContents(t); }
    catch (e3) { var frag = range.extractContents(); t.appendChild(frag); range.insertNode(t); }
  }
  saveHost(host); savedRange = null; hideHlbar();
  try { if (sel) sel.removeAllRanges(); } catch (e4) {}
  showToast(tag === 'b' ? 'B بولد اعمال شد' : 'U زیرخط اعمال شد');
}

var btnB = $('#btnB'), btnU = $('#btnU');
if (btnB) btnB.onclick = function() { toggleFormat('b'); };
if (btnU) btnU.onclick = function() { toggleFormat('u'); };
if (hlDel) {
  hlDel.onclick = function() {
    if (!hlTarget) return;
    var host = hlTarget.closest('[data-eid]');
    if (!host) return;
    var eid = host.getAttribute('data-eid');
    pushUndo(eid, lsGet(LS + eid));
    var t = document.createTextNode(hlTarget.textContent || hlTarget.innerText || '');
    hlTarget.replaceWith(t);
    saveHost(host); hideHlbar(); refreshHlList();
    showToast('🗑 هایلایت حذف شد');
  };
}

document.addEventListener('mouseup', function(e) {
  var tgt = e.target || e.srcElement;
  if (tgt && tgt.closest && tgt.closest('#hlbar')) return;
  setTimeout(function() {
    var sel = window.getSelection ? window.getSelection() : null;
    if (sel && !sel.isCollapsed && sel.rangeCount) {
      var host = hostOf(sel.getRangeAt(0).commonAncestorContainer);
      var txt = sel.toString().replace(/^\s+|\s+$/g, '');
      if (host && txt) {
        savedRange = sel.getRangeAt(0).cloneRange();
        var r = sel.getRangeAt(0).getBoundingClientRect();
        hlTarget = null;
        showHlbar(r.left, r.bottom);
      }
    }
  }, 15);
}, false);

document.addEventListener('click', function(e) {
  var tgt = e.target || e.srcElement;
  var m = (tgt && tgt.closest) ? tgt.closest('mark.hl') : null;
  if (m) {
    if (e.stopPropagation) e.stopPropagation();
    hlTarget = m;
    var r = m.getBoundingClientRect();
    showHlbar(r.left, r.bottom);
  } else if (!tgt || !tgt.closest || !tgt.closest('#hlbar')) {
    hideHlbar();
  }
}, false);

function refreshHlList() {
  var marks = $$('mark.hl');
  var main = document.getElementById('hlListMain'), empty = document.getElementById('hlEmpty');
  if (main && empty) {
    empty.style.display = marks.length ? 'none' : 'block';
    main.innerHTML = '';
    marks.forEach(function(m) {
      var li = document.createElement('li');
      var dot = document.createElement('span');
      dot.className = 'dot';
      dot.style.background = m.style.backgroundColor || '#fef08a';
      var tx = document.createElement('span');
      tx.textContent = (m.textContent || m.innerText || '').slice(0, 80);
      li.appendChild(dot); li.appendChild(tx);
      li.onclick = function() { m.scrollIntoView(true); window.scrollBy(0, -70); };
      main.appendChild(li);
    });
  }
  var pairs = [['hlList1', 'hlCount1'], ['hlList2', 'hlCount2']];
  for (var p = 0; p < pairs.length; p++) {
    var u = document.getElementById(pairs[p][0]);
    var c = document.getElementById(pairs[p][1]);
    if (!u || !c) continue;
    c.textContent = String(marks.length);
    u.innerHTML = '';
    marks.forEach(function(m) {
      var li = document.createElement('li');
      var bg = m.style.backgroundColor || '#fef08a';
      li.innerHTML = '<span class=""dot"" style=""background:' + bg + '""></span><span></span>';
      li.lastChild.textContent = (m.textContent || m.innerText || '').slice(0, 48);
      li.onclick = function() { m.scrollIntoView(true); window.scrollBy(0, -70); };
      u.appendChild(li);
    });
  }
}

function doUndo() {
  var st = undoStack();
  if (!st.length) { showToast('چیزی برای واگرد نیست'); return; }
  var it = st.pop();
  lsSet(LS + 'undo', JSON.stringify(st));
  var el = document.querySelector('[data-eid=""' + it.e + '""]');
  if (el) {
    if (it.h === null) lsRemove(LS + it.e);
    else { el.innerHTML = it.h; lsSet(LS + it.e, it.h); }
    refreshHlList();
    showToast('↩ واگرد شد');
  }
}
var undoBtn = $('#undoBtn');
if (undoBtn) undoBtn.onclick = doUndo;
document.addEventListener('keydown', function(e) {
  var k = (e.key || '').toLowerCase();
  if ((e.ctrlKey || e.metaKey) && (k === 'z' || e.keyCode === 90)) {
    if (e.preventDefault) e.preventDefault();
    doUndo();
  }
}, false);
refreshHlList();

// Comments, Bookmarks & Read-to marker
var cmtPanel = document.getElementById('cmtPanel');
var cmtList = document.getElementById('cmtList');
var cmtText = document.getElementById('cmtText');
function cmtsOf(eid) {
  try { return JSON.parse(lsGet(LS + 'cmts:' + eid) || '[]'); } catch (e) { return []; }
}
function saveCmts(eid, arr) { lsSet(LS + 'cmts:' + eid, JSON.stringify(arr)); }
function refreshCmtBadge(el) {
  var eid = el.getAttribute('data-eid');
  var n = cmtsOf(eid).length;
  if (n > 0) { el.classList.add('has-cmt'); el.setAttribute('data-cmt-n', String(n)); }
  else { el.classList.remove('has-cmt'); el.removeAttribute('data-cmt-n'); }
}
function renderCmtList() {
  if (!selEl || !cmtList) return;
  var eid = selEl.getAttribute('data-eid');
  var arr = cmtsOf(eid);
  cmtList.innerHTML = '';
  arr.forEach(function(c, i) {
    var li = document.createElement('li');
    var sp = document.createElement('span'); sp.textContent = c.t;
    var del = document.createElement('button'); del.textContent = '🗑';
    del.onclick = function() {
      var a = cmtsOf(eid); a.splice(i, 1); saveCmts(eid, a);
      renderCmtList(); refreshCmtBadge(selEl);
    };
    li.appendChild(sp); li.appendChild(del); cmtList.appendChild(li);
  });
}
function openCmtPanel() {
  if (!selEl || !cmtPanel) return;
  var r = selEl.getBoundingClientRect();
  var vw = window.innerWidth || document.documentElement.clientWidth || 800;
  cmtPanel.style.left = Math.max(8, Math.min(r.left, vw - 350)) + 'px';
  cmtPanel.style.top = (r.bottom + getPageScrollTop() + 6) + 'px';
  cmtPanel.style.position = 'absolute';
  cmtPanel.classList.add('show');
  renderCmtList();
  if (cmtText) { cmtText.value = ''; cmtText.focus(); }
}
var sbComment = document.getElementById('sbComment');
if (sbComment) sbComment.onclick = function() {
  if (cmtPanel && cmtPanel.classList.contains('show')) cmtPanel.classList.remove('show');
  else openCmtPanel();
};
var cmtClose = document.getElementById('cmtClose');
if (cmtClose) cmtClose.onclick = function() { if (cmtPanel) cmtPanel.classList.remove('show'); };
var cmtAdd = document.getElementById('cmtAdd');
if (cmtAdd) cmtAdd.onclick = function() {
  if (!cmtText || !selEl) return;
  var t = cmtText.value.replace(/^\s+|\s+$/g, '');
  if (!t) return;
  var eid = selEl.getAttribute('data-eid');
  var arr = cmtsOf(eid); arr.push({ t: t, ts: (new Date()).getTime() }); saveCmts(eid, arr);
  renderCmtList(); refreshCmtBadge(selEl); cmtText.value = '';
};
function refreshBmkRead() {
  var main = document.getElementById('bmkListMain');
  var info = document.getElementById('readMarkInfo');
  var bm = $$('[data-eid].has-bmk');
  if (main) {
    main.innerHTML = '';
    bm.forEach(function(el) {
      var li = document.createElement('li');
      var dot = document.createElement('span');
      dot.className = 'dot';
      dot.style.background = '#155a9c';
      var tx = document.createElement('span');
      tx.textContent = (el.textContent || '').slice(0, 80);
      li.appendChild(dot); li.appendChild(tx);
      li.onclick = function() {
        if (el.scrollIntoView) el.scrollIntoView(true);
        try { window.scrollBy(0, -68); } catch (e) {}
      };
      main.appendChild(li);
    });
  }
  if (info) {
    var readTo = lsGet(LS + 'read');
    if (readTo) {
      var t = document.querySelector('[data-eid=""' + readTo + '""]');
      var lbl = t ? (t.textContent || '').slice(0, 60) : '';
      info.textContent = '✅ تا اینجا خوانده شد: ' + lbl;
    } else {
      info.textContent = 'هنوز نشان «تا اینجا خوانده شد» ندارید.';
    }
  }
}
var sbBmk = document.getElementById('sbBmk');
if (sbBmk) sbBmk.onclick = function() {
  if (!selEl) return;
  var eid = selEl.getAttribute('data-eid');
  var k = LS + 'bmk:' + eid;
  var on = lsGet(k) !== '1';
  lsSet(k, on ? '1' : '0');
  if (on) selEl.classList.add('has-bmk'); else selEl.classList.remove('has-bmk');
  refreshBmkRead();
};
var sbRead = document.getElementById('sbRead');
if (sbRead) sbRead.onclick = function() {
  if (!selEl) return;
  $$('[data-eid].read-to').forEach(function(o) { o.classList.remove('read-to'); });
  var eid = selEl.getAttribute('data-eid');
  lsSet(LS + 'read', eid);
  selEl.classList.add('read-to');
  refreshBmkRead();
};
var sbClose = document.getElementById('sbClose');
if (sbClose) sbClose.onclick = function() {
  if (selEl) {
    selEl.classList.remove('selected');
    lsSet(LS + 'sel:' + selEl.getAttribute('data-eid'), '0');
  }
  hideSelbar();
};
var _readTo = lsGet(LS + 'read');
if (_readTo) {
  var _rEl = document.querySelector('[data-eid=""' + _readTo + '""]');
  if (_rEl) _rEl.classList.add('read-to');
}
refreshBmkRead();

// Copy heading anchor links
$$('h2.anchorable,h3.anchorable').forEach(function(h) {
  var b = document.createElement('button');
  b.className = 'copy-link';
  b.textContent = '🔗';
  b.title = 'کپی لینک بخش';
  b.onclick = function() {
    var u = '#' + h.id;
    try {
      if (window.external && typeof window.external.CopyText === 'function') window.external.CopyText(u);
    } catch (e) {}
    b.textContent = '✓';
    setTimeout(function() { b.textContent = '🔗'; }, 1200);
  };
  h.appendChild(b);
});

// === WPF Host Bridge: Live Typography/Theme Updates, Code Copy, Anchor Scroll & .md Link Navigation ===
window.copyCodeBlock = function(btn) {
  try {
    var container = btn.parentNode.parentNode;
    var pre = container.getElementsByTagName('pre')[0];
    var text = pre ? (pre.innerText || pre.textContent) : '';
    if (window.external && typeof window.external.CopyText === 'function') {
      window.external.CopyText(text);
    } else if (window.clipboardData && window.clipboardData.setData) {
      window.clipboardData.setData('Text', text);
    }
    var orig = btn.innerText;
    btn.innerText = 'کپی شد ✓';
    setTimeout(function() { btn.innerText = orig; }, 1600);
  } catch (e) {}
};

window.scrollToAnchor = function(anchorId) {
  if (!anchorId) return;
  var decoded = anchorId;
  try { decoded = decodeURIComponent(anchorId); } catch (e) {}
  var el = document.getElementById(decoded)
        || document.getElementById(anchorId)
        || document.getElementById('doc-01-' + decoded);
  if (el && el.scrollIntoView) {
    el.scrollIntoView(true);
    window.scrollBy(0, -68);
  }
};

window.applyViewerStyle = function(dynamicCss, dir, theme) {
  try {
    var htmlEl = document.documentElement;
    if (dir) {
      htmlEl.setAttribute('dir', dir);
      htmlEl.setAttribute('lang', dir === 'rtl' ? 'fa' : 'en');
    }
    if (theme) {
      htmlEl.setAttribute('data-theme', theme);
      lsSet('theme', theme);
    }
    var styleEl = document.getElementById('mdv-dynamic-style');
    if (!styleEl) {
      styleEl = document.createElement('style');
      styleEl.id = 'mdv-dynamic-style';
      document.getElementsByTagName('head')[0].appendChild(styleEl);
    }
    if (styleEl.styleSheet) {
      styleEl.styleSheet.cssText = dynamicCss;
    } else {
      styleEl.textContent = dynamicCss;
    }
    return true;
  } catch (e) {
    return false;
  }
};

// Intercept clicks on links: smooth in-page #anchor scroll OR forward .md / external links to WPF host
document.addEventListener('click', function(ev) {
  var target = ev.target || ev.srcElement;
  while (target && target !== document && (!target.tagName || target.tagName.toUpperCase() !== 'A')) {
    target = target.parentNode;
  }
  if (!target || !target.tagName || target.tagName.toUpperCase() !== 'A') return;

  var rawHref = target.getAttribute('href');
  if (!rawHref) return;

  if (rawHref.charAt(0) === '#') {
    window.scrollToAnchor(rawHref.substring(1));
    if (ev.preventDefault) ev.preventDefault();
    ev.returnValue = false;
    return;
  }

  if (window.external && typeof window.external.HandleLinkClick === 'function') {
    var handled = window.external.HandleLinkClick(rawHref);
    if (handled) {
      if (ev.preventDefault) ev.preventDefault();
      ev.returnValue = false;
    }
  }
}, false);
";
        }

        private static string GetIe11DomPolyfillsScript()
        {
            return @"
(function(){
  if (!String.prototype.includes) {
    String.prototype.includes = function(search, start) {
      if (typeof start !== 'number') start = 0;
      return start + search.length <= this.length && this.indexOf(search, start) !== -1;
    };
  }
  if (!String.prototype.startsWith) {
    String.prototype.startsWith = function(search, pos) {
      pos = !pos || pos < 0 ? 0 : +pos;
      return this.substring(pos, pos + search.length) === search;
    };
  }
  if (window.NodeList && !NodeList.prototype.forEach) {
    NodeList.prototype.forEach = Array.prototype.forEach;
  }
  if (window.Element) {
    if (!Element.prototype.matches) {
      Element.prototype.matches = Element.prototype.msMatchesSelector || Element.prototype.webkitMatchesSelector;
    }
    if (!Element.prototype.closest) {
      Element.prototype.closest = function(s) {
        var el = this;
        do {
          if (el.nodeType === 1 && el.matches(s)) return el;
          el = el.parentElement || el.parentNode;
        } while (el !== null && el.nodeType === 1);
        return null;
      };
    }
    if (!Element.prototype.remove) {
      Element.prototype.remove = function() {
        if (this.parentNode) this.parentNode.removeChild(this);
      };
    }
    if (!Element.prototype.replaceWith) {
      Element.prototype.replaceWith = function(node) {
        if (this.parentNode) this.parentNode.replaceChild(node, this);
      };
    }
  }
})();";
        }

        private static string ComputeShortHash(string input)
        {
            using (var sha1 = SHA1.Create())
            {
                byte[] bytes = sha1.ComputeHash(Encoding.UTF8.GetBytes(input ?? "mdv"));
                var sb = new StringBuilder(10);
                for (int i = 0; i < 5; i++)
                {
                    sb.Append(bytes[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static string GetFallbackMinimalTemplate()
        {
            return @"<!-- saved from url=(0014)about:internet -->
<!DOCTYPE html>
<html lang=""fa"" dir=""rtl"">
<head>
<meta charset=""utf-8"">
<title>@@TITLE@@</title>
<style>
body{margin:0;padding-top:58px;}
</style>
</head>
<body>
<header class=""top""><div class=""titles""><h1>@@TITLE@@</h1><p>نمایش زنده</p></div><div class=""actions""><button class=""icon-btn"" id=""themeBtn"">🌙</button></div></header>
<div class=""wrap""><aside class=""sidebar""><h2>فهرست مستندات</h2><ol class=""toc"">@@TOC1@@</ol></aside><main>@@SECTIONS@@</main></div>
<script>var DOC_NS='@@DOC_NS@@';</script>
</body>
</html>";
        }
    }
}
