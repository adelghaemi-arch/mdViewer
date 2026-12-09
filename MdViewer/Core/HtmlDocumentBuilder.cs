using System;
using System.IO;
using System.Text;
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

        public ViewerRenderOptions()
        {
            FontFamily = "Vazirmatn FD";
            FontSizePx = 16;
            IsRtl = true;
            UsePersianDigits = true;
            IsDarkTheme = false;
        }
    }

    public static class HtmlDocumentBuilder
    {
        public static string BuildFullDocument(MarkdownRenderResult parsed, ViewerRenderOptions options)
        {
            if (options == null)
                options = new ViewerRenderOptions();

            string bodyHtml = parsed != null ? parsed.Html : string.Empty;
            if (options.UsePersianDigits)
            {
                bodyHtml = PersianDigitsHelper.ConvertHtmlTextDigitsToPersian(bodyHtml);
            }

            string dir = options.IsRtl ? "rtl" : "ltr";
            string lang = options.IsRtl ? "fa" : "en";
            string themeAttr = options.IsDarkTheme ? "dark" : "light";
            string title = (parsed != null && !string.IsNullOrWhiteSpace(parsed.DocumentTitle))
                ? parsed.DocumentTitle
                : "نمایشگر مارک‌داون";

            string baseTag = string.Empty;
            if (!string.IsNullOrWhiteSpace(options.BaseDirectory) && Directory.Exists(options.BaseDirectory))
            {
                string folderPath = options.BaseDirectory;
                if (!folderPath.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    folderPath += Path.DirectorySeparatorChar;
                string baseUri = new Uri(folderPath).AbsoluteUri;
                baseTag = "<base href=\"" + HttpUtility.HtmlEncode(baseUri) + "\" />";
            }

            string fontFaceCss = BuildEmbeddedFontFaceCss(options.FontsDirectory);
            string selectedFontCss = BuildFontStackCss(options.FontFamily, options.UsePersianDigits);

            var sb = new StringBuilder(bodyHtml.Length + 12000);
            sb.AppendLine("<!DOCTYPE html>");
            sb.Append("<html lang=\"").Append(lang).Append("\" dir=\"").Append(dir).Append("\" data-theme=\"").Append(themeAttr).AppendLine("\">");
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"utf-8\" />");
            sb.AppendLine("<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\" />");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
            if (!string.IsNullOrEmpty(baseTag))
                sb.AppendLine(baseTag);
            sb.Append("<title>").Append(HttpUtility.HtmlEncode(title)).AppendLine("</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(fontFaceCss);
            sb.Append(":root { --md-font-family: ").Append(selectedFontCss)
              .Append("; --md-font-size: ").Append(options.FontSizePx).AppendLine("px; }");
            sb.AppendLine(GetStylesheet());
            sb.AppendLine("</style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<main class=\"md-page\">");
            sb.AppendLine("<article id=\"md-root\" class=\"markdown-body\">");
            sb.AppendLine(bodyHtml);
            sb.AppendLine("</article>");
            sb.AppendLine("</main>");
            sb.AppendLine("<script>");
            sb.AppendLine(GetClientScript());
            sb.AppendLine("</script>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");

            return sb.ToString();
        }

        private static string BuildFontStackCss(string chosenFont, bool usePersianDigits)
        {
            if (string.IsNullOrWhiteSpace(chosenFont) ||
                chosenFont.Equals("Vazirmatn FD", StringComparison.OrdinalIgnoreCase) ||
                chosenFont.Equals("Vazirmatn (اعداد فارسی)", StringComparison.OrdinalIgnoreCase))
            {
                return usePersianDigits
                    ? "'Vazirmatn FD', 'Vazirmatn', Tahoma, 'Segoe UI', sans-serif"
                    : "'Vazirmatn', 'Vazirmatn FD', Tahoma, 'Segoe UI', sans-serif";
            }

            if (chosenFont.Equals("Vazirmatn", StringComparison.OrdinalIgnoreCase))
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

        private static string BuildEmbeddedFontFaceCss(string fontsDir)
        {
            if (string.IsNullOrWhiteSpace(fontsDir) || !Directory.Exists(fontsDir))
                return string.Empty;

            var sb = new StringBuilder();
            AppendFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-Regular", 400);
            AppendFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-Medium", 500);
            AppendFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-SemiBold", 600);
            AppendFontFace(sb, fontsDir, "Vazirmatn FD", "Vazirmatn-FD-Bold", 700);
            AppendFontFace(sb, fontsDir, "Vazirmatn", "Vazirmatn-Regular", 400);
            AppendFontFace(sb, fontsDir, "Vazirmatn", "Vazirmatn-Bold", 700);
            return sb.ToString();
        }

        private static void AppendFontFace(StringBuilder sb, string fontsDir, string familyName, string baseFile, int weight)
        {
            string woff2Path = Path.Combine(fontsDir, baseFile + ".woff2");
            string ttfPath = Path.Combine(fontsDir, baseFile + ".ttf");

            if (!File.Exists(woff2Path) && !File.Exists(ttfPath))
                return;

            sb.AppendLine("@font-face {");
            sb.Append("  font-family: '").Append(familyName).AppendLine("';");
            sb.Append("  src: ");
            bool hasFirst = false;
            if (File.Exists(woff2Path))
            {
                sb.Append("url('").Append(new Uri(woff2Path).AbsoluteUri).Append("') format('woff2')");
                hasFirst = true;
            }
            if (File.Exists(ttfPath))
            {
                if (hasFirst) sb.Append(", ");
                sb.Append("url('").Append(new Uri(ttfPath).AbsoluteUri).Append("') format('truetype')");
            }
            sb.AppendLine(";");
            sb.Append("  font-weight: ").Append(weight).AppendLine(";");
            sb.AppendLine("  font-style: normal;");
            sb.AppendLine("}");
        }

        private static string GetStylesheet()
        {
            return @"
html, body {
  margin: 0;
  padding: 0;
  background-color: #f8fafc;
  color: #0f172a;
  font-family: var(--md-font-family);
  font-size: var(--md-font-size);
  line-height: 1.9;
  -webkit-font-smoothing: antialiased;
  text-rendering: optimizeLegibility;
}

html[data-theme='dark'], html[data-theme='dark'] body {
  background-color: #0b1120;
  color: #e2e8f0;
}

.md-page {
  max-width: 940px;
  margin: 28px auto 64px auto;
  padding: 40px 48px;
  background: #ffffff;
  border: 1px solid #e2e8f0;
  border-radius: 16px;
  box-shadow: 0 8px 30px rgba(15, 23, 42, 0.05);
}

html[data-theme='dark'] .md-page {
  background: #111827;
  border-color: #1f2937;
  box-shadow: 0 12px 34px rgba(0, 0, 0, 0.42);
}

@media (max-width: 768px) {
  .md-page {
    margin: 10px;
    padding: 22px 20px;
    border-radius: 12px;
  }
}

.markdown-body {
  word-wrap: break-word;
  overflow-wrap: break-word;
}

/* Headings */
.markdown-body h1,
.markdown-body h2,
.markdown-body h3,
.markdown-body h4,
.markdown-body h5,
.markdown-body h6 {
  margin-top: 1.65em;
  margin-bottom: 0.65em;
  font-weight: 700;
  line-height: 1.45;
  color: #0f172a;
  position: relative;
}

html[data-theme='dark'] .markdown-body h1,
html[data-theme='dark'] .markdown-body h2,
html[data-theme='dark'] .markdown-body h3,
html[data-theme='dark'] .markdown-body h4,
html[data-theme='dark'] .markdown-body h5,
html[data-theme='dark'] .markdown-body h6 {
  color: #f8fafc;
}

.markdown-body > h1:first-child,
.markdown-body > h2:first-child {
  margin-top: 0;
}

.markdown-body h1 {
  font-size: 1.95em;
  padding-bottom: 0.35em;
  border-bottom: 2px solid #e2e8f0;
}

.markdown-body h2 {
  font-size: 1.52em;
  padding-bottom: 0.28em;
  border-bottom: 1px solid #e2e8f0;
}

html[data-theme='dark'] .markdown-body h1,
html[data-theme='dark'] .markdown-body h2 {
  border-bottom-color: #1f2937;
}

.markdown-body h3 { font-size: 1.26em; }
.markdown-body h4 { font-size: 1.08em; }
.markdown-body h5 { font-size: 0.96em; color: #475569; }
.markdown-body h6 { font-size: 0.90em; color: #64748b; }

.md-heading-anchor {
  opacity: 0;
  margin: 0 8px;
  font-weight: 400;
  font-size: 0.8em;
  color: #0d9488;
  text-decoration: none;
  transition: opacity 0.15s ease;
}

.markdown-body h1:hover .md-heading-anchor,
.markdown-body h2:hover .md-heading-anchor,
.markdown-body h3:hover .md-heading-anchor,
.markdown-body h4:hover .md-heading-anchor {
  opacity: 0.85;
}

/* Paragraphs & Inline */
.markdown-body p {
  margin: 0 0 1.1em 0;
  text-align: justify;
}

.markdown-body a {
  color: #0284c7;
  text-decoration: none;
  border-bottom: 1px dashed rgba(2, 132, 199, 0.45);
  transition: color 0.15s ease, border-color 0.15s ease, background-color 0.15s ease;
}

.markdown-body a:hover {
  color: #0369a1;
  border-bottom-style: solid;
  border-bottom-color: #0369a1;
}

html[data-theme='dark'] .markdown-body a {
  color: #38bdf8;
  border-bottom-color: rgba(56, 189, 248, 0.45);
}

/* Linked Markdown Document Badge Styling */
.markdown-body a.md-link-doc {
  color: #0f766e;
  background: rgba(13, 148, 136, 0.10);
  padding: 1px 8px;
  border-radius: 6px;
  border-bottom: 1px solid rgba(13, 148, 136, 0.35);
  font-weight: 500;
}

.markdown-body a.md-link-doc:hover {
  background: rgba(13, 148, 136, 0.20);
  color: #115e59;
}

html[data-theme='dark'] .markdown-body a.md-link-doc {
  color: #2dd4bf;
  background: rgba(45, 212, 191, 0.13);
  border-bottom-color: rgba(45, 212, 191, 0.4);
}

.markdown-body mark {
  background-color: #fef08a;
  color: #1e293b;
  padding: 1px 5px;
  border-radius: 4px;
}

.markdown-body kbd {
  display: inline-block;
  padding: 2px 7px;
  font-family: Consolas, 'Cascadia Mono', monospace;
  font-size: 0.82em;
  line-height: 1.3;
  color: #1e293b;
  background-color: #f1f5f9;
  border: 1px solid #cbd5e1;
  border-bottom-width: 2px;
  border-radius: 5px;
  direction: ltr;
}

html[data-theme='dark'] .markdown-body kbd {
  background-color: #1e293b;
  color: #e2e8f0;
  border-color: #475569;
}

/* Tables (Beautiful GFM RTL & LTR support) */
.md-table-wrapper {
  width: 100%;
  overflow-x: auto;
  margin: 1.35em 0;
  border-radius: 12px;
  border: 1px solid #cbd5e1;
  box-shadow: 0 2px 10px rgba(15, 23, 42, 0.03);
}

html[data-theme='dark'] .md-table-wrapper {
  border-color: #334155;
}

.md-table {
  width: 100%;
  border-collapse: collapse;
  border-spacing: 0;
  font-size: 0.95em;
}

.md-table thead th {
  background: linear-gradient(180deg, #f1f5f9 0%, #e2e8f0 100%);
  color: #0f172a;
  font-weight: 700;
  padding: 12px 16px;
  border-bottom: 2px solid #cbd5e1;
  border-left: 1px solid #e2e8f0;
  text-align: inherit;
}

html[data-theme='dark'] .md-table thead th {
  background: linear-gradient(180deg, #1e293b 0%, #0f172a 100%);
  color: #f8fafc;
  border-bottom-color: #334155;
  border-left-color: #1e293b;
}

.md-table tbody td {
  padding: 11px 16px;
  border-top: 1px solid #e2e8f0;
  border-left: 1px solid #f1f5f9;
  vertical-align: middle;
}

html[data-theme='dark'] .md-table tbody td {
  border-top-color: #1e2937;
  border-left-color: #1e293b;
}

.md-table th:last-child,
.md-table td:last-child {
  border-left: none;
}

.md-table tbody tr:nth-child(even) {
  background-color: #f8fafc;
}

html[data-theme='dark'] .md-table tbody tr:nth-child(even) {
  background-color: rgba(30, 41, 59, 0.45);
}

.md-table tbody tr:hover {
  background-color: #ecfeff;
}

html[data-theme='dark'] .md-table tbody tr:hover {
  background-color: rgba(14, 116, 144, 0.22);
}

html[dir='rtl'] .align-start { text-align: right; }
html[dir='rtl'] .align-end   { text-align: left; }
html[dir='ltr'] .align-start { text-align: left; }
html[dir='ltr'] .align-end   { text-align: right; }

/* Inline Code & Fenced Code Blocks */
.md-inline-code {
  font-family: Consolas, 'Cascadia Code', 'Courier New', monospace;
  font-size: 0.88em;
  background: #f1f5f9;
  color: #be123c;
  padding: 2px 7px;
  border-radius: 6px;
  border: 1px solid #e2e8f0;
  unicode-bidi: embed;
}

html[data-theme='dark'] .md-inline-code {
  background: #1e293b;
  color: #fda4af;
  border-color: #334155;
}

.md-code-container {
  margin: 1.3em 0;
  border-radius: 12px;
  overflow: hidden;
  background: #0f172a;
  border: 1px solid #1e293b;
  direction: ltr;
  text-align: left;
  box-shadow: 0 4px 14px rgba(15, 23, 42, 0.12);
}

.md-code-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 7px 14px;
  background: #1e293b;
  border-bottom: 1px solid #334155;
  font-size: 12px;
  color: #94a3b8;
}

.md-code-lang {
  font-family: Consolas, monospace;
  font-weight: 700;
  letter-spacing: 0.6px;
  color: #38bdf8;
}

.md-copy-btn {
  font-family: var(--md-font-family);
  font-size: 12px;
  background: rgba(255, 255, 255, 0.08);
  color: #e2e8f0;
  border: 1px solid rgba(255, 255, 255, 0.15);
  border-radius: 6px;
  padding: 3px 10px;
  cursor: pointer;
}

.md-copy-btn:hover {
  background: rgba(56, 189, 248, 0.22);
  border-color: #38bdf8;
}

.md-code-container pre {
  margin: 0;
  padding: 16px 18px;
  overflow-x: auto;
  font-family: Consolas, 'Cascadia Code', 'Courier New', monospace;
  font-size: 0.90em;
  line-height: 1.65;
  color: #e2e8f0;
}

.hl-kw   { color: #c084fc; font-weight: 600; }
.hl-str  { color: #86efac; }
.hl-num  { color: #fbbf24; }
.hl-cmt  { color: #64748b; font-style: italic; }
.hl-attr { color: #38bdf8; }

/* Blockquotes & GitHub Alerts */
.markdown-body blockquote {
  margin: 1.25em 0;
  padding: 12px 20px;
  background: #f8fafc;
  border-radius: 10px;
  color: #334155;
  border-right: 4px solid #0d9488;
}

html[dir='ltr'] .markdown-body blockquote {
  border-right: none;
  border-left: 4px solid #0d9488;
}

html[data-theme='dark'] .markdown-body blockquote {
  background: #1e293b;
  color: #cbd5e1;
}

.markdown-body blockquote p:last-child {
  margin-bottom: 0;
}

.md-alert {
  margin: 1.25em 0;
  padding: 14px 18px;
  border-radius: 10px;
  border-right: 4px solid #0284c7;
  background: #f0f9ff;
}

html[dir='ltr'] .md-alert {
  border-right: none;
  border-left: 4px solid #0284c7;
}

.md-alert-title {
  font-weight: 700;
  margin-bottom: 6px;
}

.md-alert-body p:last-child { margin-bottom: 0; }

.md-alert-note      { border-color: #0284c7; background: rgba(2, 132, 199, 0.08); }
.md-alert-tip       { border-color: #059669; background: rgba(5, 150, 105, 0.08); }
.md-alert-important { border-color: #7c3aed; background: rgba(124, 58, 237, 0.08); }
.md-alert-warning   { border-color: #d97706; background: rgba(217, 119, 6, 0.10); }
.md-alert-caution   { border-color: #dc2626; background: rgba(220, 38, 38, 0.09); }

/* Lists & Task Lists */
.markdown-body ul,
.markdown-body ol {
  margin: 0.6em 0 1.2em 0;
  padding-right: 1.8em;
  padding-left: 0;
}

html[dir='ltr'] .markdown-body ul,
html[dir='ltr'] .markdown-body ol {
  padding-right: 0;
  padding-left: 1.8em;
}

.markdown-body li {
  margin: 0.32em 0;
}

.markdown-body ul.md-task-list {
  list-style: none;
  padding-right: 0.4em;
  padding-left: 0.4em;
}

.md-task-label {
  display: inline-flex;
  align-items: baseline;
  gap: 8px;
}

.md-task-item.is-checked span {
  color: #64748b;
  text-decoration: line-through;
}

/* Images & HR */
.markdown-body img.md-image,
.markdown-body img {
  max-width: 100%;
  height: auto;
  border-radius: 10px;
  display: block;
  margin: 1.2em auto;
  box-shadow: 0 4px 16px rgba(15, 23, 42, 0.08);
}

.markdown-body hr {
  border: 0;
  height: 2px;
  background: linear-gradient(90deg, transparent, #cbd5e1, transparent);
  margin: 2em 0;
}

html[data-theme='dark'] .markdown-body hr {
  background: linear-gradient(90deg, transparent, #334155, transparent);
}

/* Front-matter chips & Footnotes */
.md-frontmatter {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-bottom: 22px;
  padding-bottom: 14px;
  border-bottom: 1px dashed #cbd5e1;
}

.md-fm-chip {
  font-size: 0.84em;
  background: #f1f5f9;
  color: #334155;
  padding: 3px 10px;
  border-radius: 999px;
}

html[data-theme='dark'] .md-fm-chip {
  background: #1e293b;
  color: #cbd5e1;
}

.md-footnotes {
  margin-top: 2.5em;
  font-size: 0.9em;
  color: #475569;
}

html[data-theme='dark'] .md-footnotes {
  color: #94a3b8;
}

@media print {
  body, .md-page {
    background: #ffffff !important;
    color: #000000 !important;
    box-shadow: none !important;
    border: none !important;
    margin: 0 !important;
    padding: 0 !important;
    max-width: none !important;
  }
  .md-copy-btn { display: none !important; }
}
";
        }

        private static string GetClientScript()
        {
            return @"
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
  var el = document.getElementById(decoded) || document.getElementById(anchorId);
  if (el && el.scrollIntoView) {
    el.scrollIntoView(true);
  }
};

document.onclick = function(ev) {
  ev = ev || window.event;
  var target = ev.target || ev.srcElement;
  while (target && target.tagName !== 'A') {
    target = target.parentNode;
  }
  if (!target) return true;

  var rawHref = target.getAttribute('href');
  if (!rawHref) return true;

  // In-page anchor link (#section)
  if (rawHref.charAt(0) === '#') {
    window.scrollToAnchor(rawHref.substring(1));
    if (ev.preventDefault) ev.preventDefault();
    ev.returnValue = false;
    return false;
  }

  // Forward all link clicks to the WPF host so relative .md links open seamlessly inside the viewer
  if (window.external && typeof window.external.HandleLinkClick === 'function') {
    var handled = window.external.HandleLinkClick(rawHref);
    if (handled) {
      if (ev.preventDefault) ev.preventDefault();
      ev.returnValue = false;
      return false;
    }
  }
  return true;
};
";
        }
    }
}
