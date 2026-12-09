using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace MdViewer.Core
{
    public enum MarkdownDiscoverMode
    {
        /// <summary>
        /// فقط همان فایل ایندکس (تک‌فایل بدون دنبال کردن لینک‌های دیگر)
        /// </summary>
        Single,

        /// <summary>
        /// همه لینک‌ها در ایندکس و فایل‌های بعدی به صورت بازگشتی (پیش‌فرض)
        /// </summary>
        All,

        /// <summary>
        /// مثل All جلو می‌رود، ولی فقط فایل‌های واقع در همان پوشهٔ فایل ایندکس
        /// </summary>
        SameDir
    }

    public sealed class OfflineHtmlBuildResult
    {
        public string OutputHtmlPath { get; set; }
        public string TemplateUsedPath { get; set; }
        public int IncludedFilesCount { get; set; }
        public List<string> IncludedFiles { get; set; }
        public bool MermaidInlined { get; set; }

        public OfflineHtmlBuildResult()
        {
            IncludedFiles = new List<string>();
        }
    }

    /// <summary>
    /// Builds a single-file, 100% offline, mobile-friendly interactive HTML bundle
    /// from an entry Markdown file (index) and its linked Markdown documents,
    /// injecting into template.html placeholders:
    /// @@TITLE@@, @@TOC1@@, @@TOC2@@, @@SECTIONS@@, @@DOC_NS@@
    /// and optionally inlining mermaid.min.js and local images as base64 data URIs.
    /// </summary>
    public sealed class OfflineBundleExporter
    {
        private static readonly Regex MarkdownInlineLinkRegex = new Regex(
            @"(?<!!)\[[^\]]+\]\(\s*<?([^)\s>]+)>?(?:\s+[""'(][^""')]*[""')])?\s*\)",
            RegexOptions.Compiled);

        private static readonly Regex MarkdownRefDefRegex = new Regex(
            @"^\s{0,3}\[[^\]]+\]:\s*<?([^\s>]+)>?",
            RegexOptions.Compiled | RegexOptions.Multiline);

        private static readonly Regex HtmlHrefRegex = new Regex(
            @"<a\s+[^>]*?\bhref=""([^""]+)""[^>]*>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex HtmlImgSrcRegex = new Regex(
            @"(<img\s+[^>]*?\bsrc="")([^""]+)("")",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex HeadingTagRegex = new Regex(
            @"<h([1-6])\s+id=""([^""]+)""[^>]*>([\s\S]*?)<a\s+class=""md-heading-anchor""[\s\S]*?</a>\s*</h\1>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex EditableBlockTagRegex = new Regex(
            @"<(p|li|blockquote)(\b[^>]*)>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static string GetDefaultOutputHtmlPath(string entryMarkdownPath)
        {
            string fullMd = Path.GetFullPath(entryMarkdownPath);
            string dir = Path.GetDirectoryName(fullMd) ?? string.Empty;
            string baseName = Path.GetFileNameWithoutExtension(fullMd);
            return Path.Combine(dir, baseName + ".html");
        }

        public static string ResolveDefaultTemplatePath()
        {
            string appBase = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(appBase, "template.html"),
                Path.Combine(appBase, "dist", "template.html"),
                Path.GetFullPath(Path.Combine(appBase, "..", "..", "template.html")),
                Path.GetFullPath(Path.Combine(appBase, "..", "..", "..", "MdViewer", "template.html"))
            };

            return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
        }

        public static string ResolveOptionalMermaidJsPath(string templatePath)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(templatePath))
            {
                string tplDir = Path.GetDirectoryName(Path.GetFullPath(templatePath));
                if (!string.IsNullOrEmpty(tplDir))
                {
                    candidates.Add(Path.Combine(tplDir, "mermaid.min.js"));
                    candidates.Add(Path.Combine(tplDir, "dist", "mermaid.min.js"));
                }
            }

            string appBase = AppDomain.CurrentDomain.BaseDirectory;
            candidates.Add(Path.Combine(appBase, "mermaid.min.js"));
            candidates.Add(Path.Combine(appBase, "dist", "mermaid.min.js"));

            return candidates.FirstOrDefault(File.Exists);
        }

        public OfflineHtmlBuildResult BuildOfflineHtml(
            string entryMarkdownPath,
            MarkdownDiscoverMode discoverMode,
            bool usePersianDigits,
            string customTemplatePath = null,
            string explicitOutputPath = null)
        {
            if (string.IsNullOrWhiteSpace(entryMarkdownPath))
                throw new ArgumentException("مسیر فایل مارک‌داون اصلی مشخص نشده است.");

            string fullEntryPath = Path.GetFullPath(entryMarkdownPath);
            if (!File.Exists(fullEntryPath))
                throw new FileNotFoundException("فایل مارک‌داون اصلی یافت نشد.", fullEntryPath);

            string templatePath = !string.IsNullOrWhiteSpace(customTemplatePath)
                ? Path.GetFullPath(customTemplatePath)
                : ResolveDefaultTemplatePath();

            if (!File.Exists(templatePath))
                throw new FileNotFoundException("فایل قالب template.html در کنار فایل‌های اصلی برنامه یافت نشد:\n" + templatePath, templatePath);

            string templateHtml = ReadUtf8Text(templatePath);

            // 1. Discover Markdown files in order according to single / all / same_dir
            List<string> orderedFiles = DiscoverMarkdownFiles(fullEntryPath, discoverMode);

            // Map full normalized file path -> section ID ("doc-01", "doc-02", ...)
            var fileToSectionId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < orderedFiles.Count; i++)
            {
                fileToSectionId[orderedFiles[i]] = string.Format("doc-{0:D2}", i + 1);
            }

            string rootDir = Path.GetDirectoryName(fullEntryPath) ?? string.Empty;
            var parser = new MarkdownParser();

            var tocBuilder = new StringBuilder();
            var sectionsBuilder = new StringBuilder();
            string masterTitle = null;
            bool hasAnyMermaidBlock = false;
            string currentGroupFolder = string.Empty;

            for (int idx = 0; idx < orderedFiles.Count; idx++)
            {
                string filePath = orderedFiles[idx];
                string secId = fileToSectionId[filePath];
                int docNum = idx + 1;

                string rawMd = ReadUtf8Text(filePath);
                MarkdownRenderResult parsed = parser.Parse(rawMd);

                string docTitle = !string.IsNullOrWhiteSpace(parsed.DocumentTitle)
                    ? parsed.DocumentTitle.Trim()
                    : PrettifyFileName(Path.GetFileNameWithoutExtension(filePath));

                if (usePersianDigits)
                {
                    docTitle = PersianDigitsHelper.ToPersianDigitsPlain(docTitle);
                }

                if (idx == 0)
                {
                    masterTitle = docTitle;
                }

                // Optional folder group header in TOC when discover=all crosses subdirectories
                string fileDir = Path.GetDirectoryName(filePath) ?? string.Empty;
                string relDirLabel = GetRelativeDirectoryLabel(rootDir, fileDir);
                if (!string.Equals(relDirLabel, currentGroupFolder, StringComparison.OrdinalIgnoreCase))
                {
                    currentGroupFolder = relDirLabel;
                    if (!string.IsNullOrEmpty(relDirLabel))
                    {
                        tocBuilder.Append("<li class=\"toc-group\"><span class=\"toc-group-label\">📁 ")
                                  .Append(HttpUtility.HtmlEncode(relDirLabel))
                                  .AppendLine("</span></li>");
                    }
                }

                string badgeText = string.Format("{0:D2}", docNum);
                if (usePersianDigits)
                {
                    badgeText = PersianDigitsHelper.ToPersianDigitsPlain(badgeText);
                }

                // Append TOC item
                tocBuilder.Append("<li><a href=\"#")
                          .Append(secId)
                          .Append("\" data-sec=\"")
                          .Append(secId)
                          .Append("\"><span class=\"toc-num\">")
                          .Append(HttpUtility.HtmlEncode(badgeText))
                          .Append("</span><span>")
                          .Append(HttpUtility.HtmlEncode(docTitle))
                          .AppendLine("</span></a></li>");

                // Transform rendered HTML so it matches template.html conventions & offline single-file guarantees
                string bodyHtml = parsed.Html ?? string.Empty;
                if (bodyHtml.IndexOf("class=\"mermaid\"", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hasAnyMermaidBlock = true;
                }

                bodyHtml = StripRedundantLeadingH1(bodyHtml, parsed.Headings);
                bodyHtml = AdaptHtmlForOfflineTemplate(
                    bodyHtml,
                    filePath,
                    secId,
                    fileToSectionId);

                if (usePersianDigits)
                {
                    bodyHtml = PersianDigitsHelper.ConvertHtmlTextDigitsToPersian(bodyHtml);
                }

                sectionsBuilder.Append("<section class=\"doc\" id=\"")
                               .Append(secId)
                               .Append("\" data-title=\"")
                               .Append(HttpUtility.HtmlEncode(docTitle))
                               .AppendLine("\">");

                sectionsBuilder.Append("<div class=\"doc-head\"><span class=\"badge\">")
                               .Append(HttpUtility.HtmlEncode(badgeText))
                               .Append("</span><h1 class=\"doc-title\">")
                               .Append(HttpUtility.HtmlEncode(docTitle))
                               .AppendLine("</h1></div>");

                sectionsBuilder.AppendLine(bodyHtml);
                sectionsBuilder.AppendLine("</section>");
            }

            if (string.IsNullOrWhiteSpace(masterTitle))
            {
                masterTitle = Path.GetFileNameWithoutExtension(fullEntryPath);
            }

            string docNamespace = ComputeShortNamespaceHash(fullEntryPath);
            string tocHtml = tocBuilder.ToString();
            string sectionsHtml = sectionsBuilder.ToString();

            // Replace template placeholders: @@TITLE@@, @@TOC1@@, @@TOC2@@, @@SECTIONS@@, @@DOC_NS@@
            string finalHtml = templateHtml
                .Replace("@@TITLE@@", HttpUtility.HtmlEncode(masterTitle))
                .Replace("@@TOC1@@", tocHtml)
                .Replace("@@TOC2@@", tocHtml)
                .Replace("@@SECTIONS@@", sectionsHtml)
                .Replace("@@DOC_NS@@", docNamespace);

            // Optional offline mermaid.min.js inlining if mermaid.min.js sits beside the app/template
            bool mermaidInlined = false;
            string mermaidPath = ResolveOptionalMermaidJsPath(templatePath);
            if (!string.IsNullOrEmpty(mermaidPath) && File.Exists(mermaidPath) && hasAnyMermaidBlock)
            {
                string mermaidJs = ReadUtf8Text(mermaidPath);
                string mermaidScriptBlock =
                    "<script>\n" + mermaidJs + "\n" +
                    "if(window.mermaid){window.mermaid.initialize({startOnLoad:true,theme:document.documentElement.dataset.theme==='dark'?'dark':'default'});}\n" +
                    "</script>\n</body>";

                int closeBodyIdx = finalHtml.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                if (closeBodyIdx >= 0)
                {
                    finalHtml = finalHtml.Substring(0, closeBodyIdx) + mermaidScriptBlock + finalHtml.Substring(closeBodyIdx + 7);
                    mermaidInlined = true;
                }
            }

            string outputPath = !string.IsNullOrWhiteSpace(explicitOutputPath)
                ? Path.GetFullPath(explicitOutputPath)
                : GetDefaultOutputHtmlPath(fullEntryPath);

            string outDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
            {
                Directory.CreateDirectory(outDir);
            }

            File.WriteAllText(outputPath, finalHtml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            return new OfflineHtmlBuildResult
            {
                OutputHtmlPath = outputPath,
                TemplateUsedPath = templatePath,
                IncludedFilesCount = orderedFiles.Count,
                IncludedFiles = orderedFiles,
                MermaidInlined = mermaidInlined
            };
        }

        public static List<string> DiscoverMarkdownFiles(string entryFilePath, MarkdownDiscoverMode mode)
        {
            string fullEntry = Path.GetFullPath(entryFilePath);
            var visitedOrder = new List<string>();
            var visitedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            visitedOrder.Add(fullEntry);
            visitedSet.Add(fullEntry);

            if (mode == MarkdownDiscoverMode.Single)
            {
                return visitedOrder;
            }

            string entryDir = NormalizeDirPath(Path.GetDirectoryName(fullEntry) ?? string.Empty);
            var queue = new Queue<string>();
            queue.Enqueue(fullEntry);

            while (queue.Count > 0)
            {
                string currentFile = queue.Dequeue();
                string currentDir = Path.GetDirectoryName(currentFile) ?? string.Empty;
                string markdown;
                try
                {
                    markdown = ReadUtf8Text(currentFile);
                }
                catch
                {
                    continue;
                }

                foreach (string rawTarget in ExtractMarkdownLinks(markdown))
                {
                    string resolved = TryResolveLinkedMarkdownFile(currentDir, rawTarget);
                    if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved))
                        continue;

                    if (mode == MarkdownDiscoverMode.SameDir)
                    {
                        string targetDir = NormalizeDirPath(Path.GetDirectoryName(resolved) ?? string.Empty);
                        if (!string.Equals(entryDir, targetDir, StringComparison.OrdinalIgnoreCase))
                            continue;
                    }

                    if (visitedSet.Add(resolved))
                    {
                        visitedOrder.Add(resolved);
                        queue.Enqueue(resolved);
                    }
                }
            }

            return visitedOrder;
        }

        private static IEnumerable<string> ExtractMarkdownLinks(string markdown)
        {
            if (string.IsNullOrEmpty(markdown))
                yield break;

            // Strip fenced code blocks before scanning links so code examples aren't crawled
            string stripped = Regex.Replace(markdown, @"(?m)^\s{0,3}(`{3,}|~{3,})[\s\S]*?^\s{0,3}\1", string.Empty);

            foreach (Match m in MarkdownInlineLinkRegex.Matches(stripped))
            {
                yield return m.Groups[1].Value;
            }

            foreach (Match m in MarkdownRefDefRegex.Matches(stripped))
            {
                yield return m.Groups[1].Value;
            }
        }

        private static string TryResolveLinkedMarkdownFile(string baseDir, string rawHref)
        {
            if (string.IsNullOrWhiteSpace(rawHref))
                return null;

            string href = rawHref.Trim();
            if (href.StartsWith("#") ||
                href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            int hashIdx = href.IndexOf('#');
            if (hashIdx >= 0)
                href = href.Substring(0, hashIdx);

            int qIdx = href.IndexOf('?');
            if (qIdx >= 0)
                href = href.Substring(0, qIdx);

            if (string.IsNullOrWhiteSpace(href))
                return null;

            try
            {
                string unescaped = Uri.UnescapeDataString(href).Replace('/', Path.DirectorySeparatorChar);
                string combined = Path.IsPathRooted(unescaped)
                    ? Path.GetFullPath(unescaped)
                    : Path.GetFullPath(Path.Combine(baseDir, unescaped));

                if (Directory.Exists(combined))
                {
                    string readme = Path.Combine(combined, "README.md");
                    string indexMd = Path.Combine(combined, "index.md");
                    if (File.Exists(readme)) return readme;
                    if (File.Exists(indexMd)) return indexMd;
                    return null;
                }

                if (!File.Exists(combined) && string.IsNullOrEmpty(Path.GetExtension(combined)) && File.Exists(combined + ".md"))
                {
                    combined += ".md";
                }

                string ext = Path.GetExtension(combined);
                if (ext.Equals(".md", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".markdown", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".mdown", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".mkd", StringComparison.OrdinalIgnoreCase))
                {
                    return combined;
                }
            }
            catch
            {
                return null;
            }

            return null;
        }

        private static string StripRedundantLeadingH1(string html, List<HeadingItem> headings)
        {
            if (string.IsNullOrEmpty(html) || headings == null || headings.Count == 0 || headings[0].Level != 1)
                return html;

            // Since <div class="doc-head"><h1 class="doc-title">...</h1></div> already renders the main title,
            // strip the first top-level <h1>...</h1> if it appears right at the start of the document body.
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

        private static string AdaptHtmlForOfflineTemplate(
            string html,
            string sourceFilePath,
            string sectionId,
            Dictionary<string, string> fileToSectionId)
        {
            string sourceDir = Path.GetDirectoryName(sourceFilePath) ?? string.Empty;

            // 1. Adapt table wrapper class to match template.html (.table-wrap)
            string result = html.Replace("class=\"md-table-wrapper\"", "class=\"table-wrap\"");

            // 2. Convert headings to prefix IDs with sectionId (prevents duplicate IDs across merged files)
            //    and add class="anchorable" on h2/h3 so template.html's copy-link button works!
            result = HeadingTagRegex.Replace(result, m =>
            {
                string level = m.Groups[1].Value;
                string origId = m.Groups[2].Value;
                string innerHtml = m.Groups[3].Value;
                string scopedId = sectionId + "-" + origId;
                string cls = (level == "2" || level == "3") ? " class=\"anchorable\"" : string.Empty;
                return "<h" + level + cls + " id=\"" + scopedId + "\">" + innerHtml + "</h" + level + ">";
            });

            // 3. Rewrite internal links:
            //    - #anchor -> #{sectionId}-{slug}
            //    - other-doc.md -> #doc-XX (if included in bundle!)
            //    - other-doc.md#sub -> #doc-XX-{slug} (if included in bundle!)
            result = HtmlHrefRegex.Replace(result, m =>
            {
                string fullOpenTag = m.Value;
                string rawHref = HttpUtility.HtmlDecode(m.Groups[1].Value);
                string newHref = RewriteLinkHrefForBundle(rawHref, sourceDir, sectionId, fileToSectionId);
                if (string.Equals(newHref, rawHref, StringComparison.Ordinal))
                    return fullOpenTag;

                return fullOpenTag.Replace("href=\"" + m.Groups[1].Value + "\"", "href=\"" + HttpUtility.HtmlEncode(newHref) + "\"");
            });

            // 4. Inline local relative images as data:image/...;base64,... so output HTML is truly 100% single-file offline!
            result = HtmlImgSrcRegex.Replace(result, m =>
            {
                string srcVal = HttpUtility.HtmlDecode(m.Groups[2].Value);
                string dataUri = TryConvertLocalImageToDataUri(sourceDir, srcVal);
                if (!string.IsNullOrEmpty(dataUri))
                {
                    return m.Groups[1].Value + dataUri + m.Groups[3].Value;
                }
                return m.Value;
            });

            // 5. Assign sequential data-eid="secId-e1", "secId-e2", ... to <p>, <li>, <blockquote>
            //    so template.html's inline editing, 5-color highlighter, comments, and bookmarks work out of the box!
            int eidCounter = 0;
            result = EditableBlockTagRegex.Replace(result, m =>
            {
                string tag = m.Groups[1].Value;
                string attrs = m.Groups[2].Value;
                if (attrs.IndexOf("data-eid=", StringComparison.OrdinalIgnoreCase) >= 0)
                    return m.Value;
                eidCounter++;
                string eid = string.Format("{0}-e{1}", sectionId, eidCounter);
                return "<" + tag + attrs + " data-eid=\"" + eid + "\">";
            });

            return result;
        }

        private static string RewriteLinkHrefForBundle(
            string rawHref,
            string currentDocDir,
            string currentSecId,
            Dictionary<string, string> fileToSectionId)
        {
            if (string.IsNullOrWhiteSpace(rawHref))
                return rawHref;

            string trimmed = rawHref.Trim();

            // Same-document heading anchor
            if (trimmed.StartsWith("#"))
            {
                string frag = Uri.UnescapeDataString(trimmed.Substring(1));
                if (frag.StartsWith("fn-") || frag.StartsWith("fnref-"))
                    return "#" + frag;

                string slug = MarkdownParser.GenerateSlug(frag);
                return "#" + currentSecId + "-" + slug;
            }

            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                return rawHref;
            }

            string anchorPart = null;
            string pathPart = trimmed;
            int hashIdx = trimmed.IndexOf('#');
            if (hashIdx >= 0)
            {
                anchorPart = Uri.UnescapeDataString(trimmed.Substring(hashIdx + 1));
                pathPart = trimmed.Substring(0, hashIdx);
            }

            string resolvedMd = TryResolveLinkedMarkdownFile(currentDocDir, pathPart);
            if (!string.IsNullOrEmpty(resolvedMd))
            {
                string targetSecId;
                if (fileToSectionId.TryGetValue(resolvedMd, out targetSecId))
                {
                    if (!string.IsNullOrWhiteSpace(anchorPart))
                    {
                        string targetSlug = MarkdownParser.GenerateSlug(anchorPart);
                        return "#" + targetSecId + "-" + targetSlug;
                    }
                    return "#" + targetSecId;
                }
            }

            return rawHref;
        }

        private static string TryConvertLocalImageToDataUri(string baseDir, string src)
        {
            if (string.IsNullOrWhiteSpace(src))
                return null;

            if (src.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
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
                    case ".webp": mime = "image/webp"; break;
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

        private static string ComputeShortNamespaceHash(string fullEntryPath)
        {
            using (var sha1 = SHA1.Create())
            {
                byte[] input = Encoding.UTF8.GetBytes(fullEntryPath.ToLowerInvariant());
                byte[] hash = sha1.ComputeHash(input);
                var sb = new StringBuilder(10);
                for (int i = 0; i < 5; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static string GetRelativeDirectoryLabel(string rootDir, string targetDir)
        {
            string normRoot = NormalizeDirPath(rootDir);
            string normTarget = NormalizeDirPath(targetDir);
            if (string.Equals(normRoot, normTarget, StringComparison.OrdinalIgnoreCase))
                return string.Empty;

            if (normTarget.StartsWith(normRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return normTarget.Substring(normRoot.Length + 1).Replace('\\', '/');
            }
            return Path.GetFileName(normTarget);
        }

        private static string NormalizeDirPath(string dir)
        {
            if (string.IsNullOrEmpty(dir))
                return string.Empty;
            return Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static string PrettifyFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "سند";
            string s = Regex.Replace(name, @"^\d+[-_.\s]+", "");
            return s.Replace('-', ' ').Replace('_', ' ').Trim();
        }

        private static string ReadUtf8Text(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                return sr.ReadToEnd();
            }
        }
    }
}
