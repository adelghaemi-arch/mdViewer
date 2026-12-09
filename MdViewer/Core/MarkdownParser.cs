using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

namespace MdViewer.Core
{
    public sealed class HeadingItem
    {
        public int Level { get; set; }
        public string Text { get; set; }
        public string Id { get; set; }
    }

    public sealed class MarkdownRenderResult
    {
        public string Html { get; set; }
        public string DocumentTitle { get; set; }
        public List<HeadingItem> Headings { get; set; }
        public Dictionary<string, string> FrontMatter { get; set; }

        public MarkdownRenderResult()
        {
            Headings = new List<HeadingItem>();
            FrontMatter = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Full-featured GitHub-Flavored Markdown (GFM) parser targeting .NET Framework 4.5
    /// with zero external NuGet dependencies.
    /// Supports:
    /// - YAML Front-Matter
    /// - ATX (#..######) and Setext (=== / ---) headings with Unicode/Persian anchor IDs
    /// - GFM Tables with column alignment (:---, :---:, ---:) and escaped pipes (\|)
    /// - Fenced code blocks (``` or ~~~) with language label & copy button + indented code blocks
    /// - Nested blockquotes & GitHub Alerts ([!NOTE], [!TIP], [!IMPORTANT], [!WARNING], [!CAUTION])
    /// - Ordered, Unordered, and Task lists (- [ ], - [x]) with multi-level nesting
    /// - Footnotes ([^1] and [^1]: definition)
    /// - Horizontal rules, inline HTML passthrough, images, links (including relative .md links & #anchors)
    /// - Bold, Italic, Bold+Italic, Strikethrough (~~), Highlight (==), Keyboard (<kbd>), Inline Code
    /// - Automatic URL / email linking
    /// </summary>
    public sealed class MarkdownParser
    {
        private readonly Dictionary<string, Tuple<string, string>> _linkRefs =
            new Dictionary<string, Tuple<string, string>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, string> _footnoteDefs =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private readonly List<string> _footnoteOrder = new List<string>();
        private readonly HashSet<string> _usedSlugIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _codeSlots = new List<string>();

        private static readonly Regex LinkRefDefRegex = new Regex(
            @"^\s{0,3}\[([^\]]+)\]:\s*<?([^\s>]+)>?(?:\s+[""'(](.+?)[""')])?\s*$",
            RegexOptions.Compiled);

        private static readonly Regex FootnoteDefRegex = new Regex(
            @"^\s{0,3}\[\^([^\]]+)\]:\s*(.*)$",
            RegexOptions.Compiled);

        private static readonly Regex AtxHeadingRegex = new Regex(
            @"^\s{0,3}(#{1,6})\s+(.+?)(?:\s+#+\s*)?$",
            RegexOptions.Compiled);

        private static readonly Regex HrRegex = new Regex(
            @"^\s{0,3}(?:(?:\*\s*){3,}|(?:-\s*){3,}|(?:_\s*){3,})$",
            RegexOptions.Compiled);

        private static readonly Regex FenceOpenRegex = new Regex(
            @"^\s{0,3}(`{3,}|~{3,})\s*([^`~]*?)\s*$",
            RegexOptions.Compiled);

        private static readonly Regex UnorderedListRegex = new Regex(
            @"^(\s*)([*+-])\s+(.*)$",
            RegexOptions.Compiled);

        private static readonly Regex OrderedListRegex = new Regex(
            @"^(\s*)(\d+)[.)]\s+(.*)$",
            RegexOptions.Compiled);

        private static readonly Regex TaskItemRegex = new Regex(
            @"^\[([ xX])\]\s+(.*)$",
            RegexOptions.Compiled);

        private static readonly Regex AlertHeaderRegex = new Regex(
            @"^\s*\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public MarkdownRenderResult Parse(string markdown)
        {
            _linkRefs.Clear();
            _footnoteDefs.Clear();
            _footnoteOrder.Clear();
            _usedSlugIds.Clear();
            _codeSlots.Clear();

            var result = new MarkdownRenderResult();
            if (string.IsNullOrEmpty(markdown))
            {
                result.Html = string.Empty;
                return result;
            }

            // Normalize line endings and strip UTF-8 BOM if present
            string normalized = markdown.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace("\r", "\n");
            string[] rawLines = normalized.Split('\n');

            int startLine = ParseFrontMatter(rawLines, result.FrontMatter);

            // Pre-pass: extract reference-style link definitions and footnote definitions
            var contentLines = new List<string>(rawLines.Length);
            bool inFence = false;
            char fenceChar = '\0';
            int fenceLen = 0;

            for (int i = startLine; i < rawLines.Length; i++)
            {
                string line = rawLines[i];

                if (!inFence)
                {
                    Match fm = FenceOpenRegex.Match(line);
                    if (fm.Success)
                    {
                        inFence = true;
                        fenceChar = fm.Groups[1].Value[0];
                        fenceLen = fm.Groups[1].Value.Length;
                        contentLines.Add(line);
                        continue;
                    }

                    Match fnMatch = FootnoteDefRegex.Match(line);
                    if (fnMatch.Success)
                    {
                        string fnId = fnMatch.Groups[1].Value.Trim();
                        var fnBody = new StringBuilder(fnMatch.Groups[2].Value);
                        while (i + 1 < rawLines.Length && (rawLines[i + 1].StartsWith("    ") || rawLines[i + 1].StartsWith("\t")))
                        {
                            i++;
                            fnBody.Append("\n").Append(rawLines[i].TrimStart());
                        }
                        _footnoteDefs[fnId] = fnBody.ToString().Trim();
                        continue;
                    }

                    Match refMatch = LinkRefDefRegex.Match(line);
                    if (refMatch.Success && !line.TrimStart().StartsWith("[^"))
                    {
                        string key = refMatch.Groups[1].Value.Trim();
                        string url = refMatch.Groups[2].Value.Trim();
                        string title = refMatch.Groups[3].Success ? refMatch.Groups[3].Value : string.Empty;
                        _linkRefs[key] = Tuple.Create(url, title);
                        continue;
                    }
                }
                else
                {
                    string trimmed = line.Trim();
                    if (IsClosingFence(trimmed, fenceChar, fenceLen))
                    {
                        inFence = false;
                    }
                }

                contentLines.Add(line);
            }

            var htmlBuilder = new StringBuilder(normalized.Length * 2);

            if (result.FrontMatter.Count > 0)
            {
                RenderFrontMatterBanner(result.FrontMatter, htmlBuilder);
            }

            ParseBlocks(contentLines, 0, contentLines.Count, htmlBuilder, result.Headings, collectHeadings: true);

            if (_footnoteOrder.Count > 0)
            {
                RenderFootnotesSection(htmlBuilder);
            }

            if (result.FrontMatter.ContainsKey("title") && !string.IsNullOrWhiteSpace(result.FrontMatter["title"]))
            {
                result.DocumentTitle = result.FrontMatter["title"];
            }
            else if (result.Headings.Count > 0)
            {
                result.DocumentTitle = result.Headings[0].Text;
            }

            result.Html = htmlBuilder.ToString();
            return result;
        }

        private static int ParseFrontMatter(string[] lines, Dictionary<string, string> frontMatter)
        {
            if (lines.Length < 3 || lines[0].Trim() != "---")
                return 0;

            for (int i = 1; i < lines.Length && i < 60; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed == "---" || trimmed == "...")
                {
                    for (int j = 1; j < i; j++)
                    {
                        int colonIdx = lines[j].IndexOf(':');
                        if (colonIdx > 0)
                        {
                            string k = lines[j].Substring(0, colonIdx).Trim();
                            string v = lines[j].Substring(colonIdx + 1).Trim().Trim('"', '\'');
                            if (!string.IsNullOrEmpty(k))
                                frontMatter[k] = v;
                        }
                    }
                    return i + 1;
                }
            }
            return 0;
        }

        private void RenderFrontMatterBanner(Dictionary<string, string> fm, StringBuilder sb)
        {
            sb.AppendLine("<div class=\"md-frontmatter\">");
            foreach (var kv in fm)
            {
                sb.Append("<span class=\"md-fm-chip\"><strong>")
                  .Append(HtmlEncode(kv.Key))
                  .Append(":</strong> ")
                  .Append(HtmlEncode(kv.Value))
                  .AppendLine("</span>");
            }
            sb.AppendLine("</div>");
        }

        private void ParseBlocks(
            List<string> lines,
            int start,
            int end,
            StringBuilder sb,
            List<HeadingItem> headings,
            bool collectHeadings)
        {
            int i = start;
            while (i < end)
            {
                string line = lines[i];

                if (string.IsNullOrWhiteSpace(line))
                {
                    i++;
                    continue;
                }

                // 1. Fenced code block (``` or ~~~)
                Match fenceMatch = FenceOpenRegex.Match(line);
                if (fenceMatch.Success)
                {
                    string fenceToken = fenceMatch.Groups[1].Value;
                    char fenceChar = fenceToken[0];
                    int fenceLen = fenceToken.Length;
                    string info = fenceMatch.Groups[2].Value.Trim();
                    string lang = info.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length > 0
                        ? info.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0]
                        : string.Empty;

                    i++;
                    var codeSb = new StringBuilder();
                    while (i < end)
                    {
                        if (IsClosingFence(lines[i].Trim(), fenceChar, fenceLen))
                        {
                            i++;
                            break;
                        }
                        if (codeSb.Length > 0)
                            codeSb.Append('\n');
                        codeSb.Append(lines[i]);
                        i++;
                    }
                    RenderCodeBlock(codeSb.ToString(), lang, sb);
                    continue;
                }

                // 2. ATX Heading (# .. ######)
                Match atxMatch = AtxHeadingRegex.Match(line);
                if (atxMatch.Success)
                {
                    int level = atxMatch.Groups[1].Value.Length;
                    string rawHeading = atxMatch.Groups[2].Value.Trim();
                    RenderHeading(level, rawHeading, sb, headings, collectHeadings);
                    i++;
                    continue;
                }

                // 3. Horizontal Rule (***, ---, ___)
                if (HrRegex.IsMatch(line))
                {
                    sb.AppendLine("<hr />");
                    i++;
                    continue;
                }

                // 4. Blockquote & GitHub Admonitions/Alerts (> ...)
                if (IsBlockquoteLine(line))
                {
                    var quoteLines = new List<string>();
                    while (i < end && (IsBlockquoteLine(lines[i]) || (!string.IsNullOrWhiteSpace(lines[i]) && quoteLines.Count > 0 && IsLazyBlockquoteContinuation(lines[i]))))
                    {
                        quoteLines.Add(StripBlockquotePrefix(lines[i]));
                        i++;
                    }
                    RenderBlockquote(quoteLines, sb, headings);
                    continue;
                }

                // 5. GFM Table (header row | delimiter row :--- | ---:)
                if (i + 1 < end && LooksLikeTableRow(line) && IsTableDelimiterRow(lines[i + 1]))
                {
                    string headerLine = lines[i];
                    string alignLine = lines[i + 1];
                    i += 2;
                    var bodyRows = new List<string>();
                    while (i < end && !string.IsNullOrWhiteSpace(lines[i]) && LooksLikeTableRow(lines[i]) && !FenceOpenRegex.IsMatch(lines[i]))
                    {
                        bodyRows.Add(lines[i]);
                        i++;
                    }
                    RenderTable(headerLine, alignLine, bodyRows, sb);
                    continue;
                }

                // 6. Lists (Ordered, Unordered, Task Lists)
                if (IsListItemStart(line))
                {
                    i = ParseList(lines, i, end, sb, headings);
                    continue;
                }

                // 7. Indented Code Block (4 spaces or tab)
                if (line.StartsWith("    ") || line.StartsWith("\t"))
                {
                    var codeSb = new StringBuilder();
                    while (i < end && (lines[i].StartsWith("    ") || lines[i].StartsWith("\t") || string.IsNullOrWhiteSpace(lines[i])))
                    {
                        string stripped = lines[i];
                        if (stripped.StartsWith("    "))
                            stripped = stripped.Substring(4);
                        else if (stripped.StartsWith("\t"))
                            stripped = stripped.Substring(1);
                        else
                            stripped = string.Empty;

                        if (codeSb.Length > 0)
                            codeSb.Append('\n');
                        codeSb.Append(stripped);
                        i++;
                    }
                    RenderCodeBlock(codeSb.ToString().TrimEnd('\n'), string.Empty, sb);
                    continue;
                }

                // 8. Setext Heading (Title underlined by === or ---)
                if (i + 1 < end && !string.IsNullOrWhiteSpace(line))
                {
                    string nextTrim = lines[i + 1].Trim();
                    if (nextTrim.Length >= 2 && IsAllSameChar(nextTrim, '='))
                    {
                        RenderHeading(1, line.Trim(), sb, headings, collectHeadings);
                        i += 2;
                        continue;
                    }
                    if (nextTrim.Length >= 2 && IsAllSameChar(nextTrim, '-') && !LooksLikeTableRow(line))
                    {
                        RenderHeading(2, line.Trim(), sb, headings, collectHeadings);
                        i += 2;
                        continue;
                    }
                }

                // 9. Raw HTML Block (<details>, <div>, <summary>, <table>, etc.)
                if (IsHtmlBlockStart(line))
                {
                    var htmlBlock = new StringBuilder();
                    while (i < end && !string.IsNullOrWhiteSpace(lines[i]))
                    {
                        htmlBlock.AppendLine(lines[i]);
                        i++;
                    }
                    sb.AppendLine(htmlBlock.ToString());
                    continue;
                }

                // 10. Standard Paragraph
                var paraLines = new List<string>();
                while (i < end && !string.IsNullOrWhiteSpace(lines[i]) && !StartsNewBlock(lines, i, end))
                {
                    paraLines.Add(lines[i]);
                    i++;
                }

                if (paraLines.Count > 0)
                {
                    RenderParagraph(paraLines, sb);
                }
                else
                {
                    // Safety fallback so loop always advances
                    RenderParagraph(new List<string> { lines[i] }, sb);
                    i++;
                }
            }
        }

        private bool StartsNewBlock(List<string> lines, int idx, int end)
        {
            string line = lines[idx];
            if (FenceOpenRegex.IsMatch(line)) return true;
            if (AtxHeadingRegex.IsMatch(line)) return true;
            if (HrRegex.IsMatch(line)) return true;
            if (IsBlockquoteLine(line)) return true;
            if (IsListItemStart(line)) return true;
            if (idx + 1 < end && LooksLikeTableRow(line) && IsTableDelimiterRow(lines[idx + 1])) return true;
            return false;
        }

        private void RenderHeading(int level, string rawText, StringBuilder sb, List<HeadingItem> headings, bool collectHeadings)
        {
            string plainText = StripMarkdownFormatting(rawText);
            string slug = GenerateUniqueSlug(plainText);
            string inlineHtml = ParseInline(rawText);

            sb.Append("<h").Append(level).Append(" id=\"").Append(HtmlEncode(slug)).Append("\">")
              .Append(inlineHtml)
              .Append("<a class=\"md-heading-anchor\" href=\"#").Append(HtmlEncode(slug)).Append("\" title=\"لینک به این بخش\">#</a>")
              .Append("</h").Append(level).AppendLine(">");

            if (collectHeadings && headings != null)
            {
                headings.Add(new HeadingItem
                {
                    Level = level,
                    Text = plainText,
                    Id = slug
                });
            }
        }

        private void RenderParagraph(List<string> paraLines, StringBuilder sb)
        {
            var combined = new StringBuilder();
            for (int i = 0; i < paraLines.Count; i++)
            {
                string current = paraLines[i];
                bool hardBreak = current.EndsWith("  ") || current.EndsWith("\\");
                if (current.EndsWith("\\"))
                    current = current.Substring(0, current.Length - 1);

                combined.Append(ParseInline(current.Trim()));

                if (i < paraLines.Count - 1)
                {
                    combined.Append(hardBreak ? "<br />\n" : "\n");
                }
            }

            sb.Append("<p dir=\"auto\">").Append(combined).AppendLine("</p>");
        }

        private void RenderBlockquote(List<string> quoteLines, StringBuilder sb, List<HeadingItem> headings)
        {
            if (quoteLines.Count > 0)
            {
                Match alertMatch = AlertHeaderRegex.Match(quoteLines[0]);
                if (alertMatch.Success)
                {
                    string alertType = alertMatch.Groups[1].Value.ToUpperInvariant();
                    string alertTitleFa = GetAlertTitlePersian(alertType);
                    string alertClass = "md-alert md-alert-" + alertType.ToLowerInvariant();

                    var bodyLines = quoteLines.GetRange(1, quoteLines.Count - 1);
                    var innerSb = new StringBuilder();
                    ParseBlocks(bodyLines, 0, bodyLines.Count, innerSb, headings, collectHeadings: false);

                    sb.Append("<div class=\"").Append(alertClass).AppendLine("\">");
                    sb.Append("<div class=\"md-alert-title\">").Append(alertTitleFa).AppendLine("</div>");
                    sb.Append("<div class=\"md-alert-body\">").Append(innerSb).AppendLine("</div>");
                    sb.AppendLine("</div>");
                    return;
                }
            }

            var quoteBody = new StringBuilder();
            ParseBlocks(quoteLines, 0, quoteLines.Count, quoteBody, headings, collectHeadings: false);
            sb.AppendLine("<blockquote>");
            sb.Append(quoteBody);
            sb.AppendLine("</blockquote>");
        }

        private static string GetAlertTitlePersian(string alertType)
        {
            switch (alertType)
            {
                case "NOTE": return "ℹ️ نکته";
                case "TIP": return "💡 پیشنهاد کاربردی";
                case "IMPORTANT": return "📌 مهم";
                case "WARNING": return "⚠️ هشدار";
                case "CAUTION": return "🛑 احتیاط";
                default: return alertType;
            }
        }

        private void RenderCodeBlock(string code, string lang, StringBuilder sb)
        {
            string safeLang = Regex.Replace(lang ?? string.Empty, @"[^a-zA-Z0-9_+#.-]", "");
            string displayLang = string.IsNullOrEmpty(safeLang) ? "code" : safeLang.ToUpperInvariant();
            string langClass = string.IsNullOrEmpty(safeLang) ? "nohighlight" : "language-" + safeLang.ToLowerInvariant();

            sb.AppendLine("<div class=\"md-code-container\" dir=\"ltr\">");
            sb.Append("<div class=\"md-code-toolbar\">")
              .Append("<span class=\"md-code-lang\">").Append(HtmlEncode(displayLang)).Append("</span>")
              .Append("<button type=\"button\" class=\"md-copy-btn\" onclick=\"window.copyCodeBlock(this)\" title=\"کپی کد\">کپی کد</button>")
              .AppendLine("</div>");

            if (string.Equals(safeLang, "mermaid", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append("<pre class=\"mermaid\">").Append(HtmlEncode(code)).AppendLine("</pre>");
            }
            else
            {
                sb.Append("<pre><code class=\"").Append(langClass).Append("\">")
                  .Append(SyntaxHighlightCode(code, safeLang))
                  .AppendLine("</code></pre>");
            }
            sb.AppendLine("</div>");
        }

        private void RenderTable(string headerLine, string alignLine, List<string> bodyRows, StringBuilder sb)
        {
            List<string> headers = SplitTableCells(headerLine);
            List<string> alignCells = SplitTableCells(alignLine);
            int colCount = headers.Count;

            var alignments = new string[colCount];
            for (int c = 0; c < colCount; c++)
            {
                string spec = c < alignCells.Count ? alignCells[c].Trim() : string.Empty;
                bool leftColon = spec.StartsWith(":");
                bool rightColon = spec.EndsWith(":");
                if (leftColon && rightColon)
                    alignments[c] = "center";
                else if (rightColon)
                    alignments[c] = "left"; // Note: in Markdown ---: is end/right-aligned; explicit CSS handles both RTL & LTR cleanly
                else if (leftColon)
                    alignments[c] = "right";
                else
                    alignments[c] = string.Empty;

                // Keep standard Markdown semantics: :---: = center, :--- = left/start, ---: = right/end
                if (leftColon && rightColon)
                    alignments[c] = "center";
                else if (leftColon)
                    alignments[c] = "start";
                else if (rightColon)
                    alignments[c] = "end";
                else
                    alignments[c] = string.Empty;
            }

            sb.AppendLine("<div class=\"md-table-wrapper\">");
            sb.AppendLine("<table class=\"md-table\">");
            sb.AppendLine("<thead><tr>");

            for (int c = 0; c < colCount; c++)
            {
                string styleAttr = GetAlignmentStyle(alignments[c]);
                sb.Append("<th").Append(styleAttr).Append(">")
                  .Append(ParseInline(headers[c].Trim()))
                  .AppendLine("</th>");
            }

            sb.AppendLine("</tr></thead>");

            if (bodyRows.Count > 0)
            {
                sb.AppendLine("<tbody>");
                foreach (string rowLine in bodyRows)
                {
                    List<string> cells = SplitTableCells(rowLine);
                    sb.AppendLine("<tr>");
                    for (int c = 0; c < colCount; c++)
                    {
                        string cellVal = c < cells.Count ? cells[c].Trim() : string.Empty;
                        string styleAttr = GetAlignmentStyle(alignments[c]);
                        sb.Append("<td").Append(styleAttr).Append(">")
                          .Append(ParseInline(cellVal))
                          .AppendLine("</td>");
                    }
                    sb.AppendLine("</tr>");
                }
                sb.AppendLine("</tbody>");
            }

            sb.AppendLine("</table>");
            sb.AppendLine("</div>");
        }

        private static string GetAlignmentStyle(string align)
        {
            if (string.IsNullOrEmpty(align))
                return string.Empty;
            if (align == "center")
                return " style=\"text-align:center;\"";
            if (align == "start")
                return " class=\"align-start\"";
            if (align == "end")
                return " class=\"align-end\"";
            return string.Empty;
        }

        private int ParseList(List<string> lines, int startIdx, int end, StringBuilder sb, List<HeadingItem> headings)
        {
            bool isOrdered;
            int baseIndent;
            string firstContent;
            int startNumber;

            if (!TryMatchListLine(lines[startIdx], out isOrdered, out baseIndent, out startNumber, out firstContent))
                return startIdx + 1;

            string listTag = isOrdered ? "ol" : "ul";
            string startAttr = (isOrdered && startNumber != 1) ? " start=\"" + startNumber + "\"" : string.Empty;

            var itemsHtml = new StringBuilder();
            bool anyTaskItems = false;

            int i = startIdx;
            while (i < end)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                {
                    if (i + 1 < end && IsContinuationOrNextItem(lines[i + 1], baseIndent))
                    {
                        i++;
                        continue;
                    }
                    break;
                }

                if (HrRegex.IsMatch(lines[i]) || FenceOpenRegex.IsMatch(lines[i]) || AtxHeadingRegex.IsMatch(lines[i]))
                    break;

                bool itemOrdered;
                int itemIndent;
                int itemNum;
                string itemContent;

                if (!TryMatchListLine(lines[i], out itemOrdered, out itemIndent, out itemNum, out itemContent))
                    break;

                if (itemIndent < baseIndent)
                    break;

                if (itemIndent == baseIndent && itemOrdered != isOrdered)
                    break;

                i++;
                var subLines = new List<string>();

                // Gather continuation lines and nested sub-lists belonging to this item
                while (i < end)
                {
                    string next = lines[i];
                    if (string.IsNullOrWhiteSpace(next))
                    {
                        if (i + 1 < end && GetLeadingIndent(lines[i + 1]) > baseIndent)
                        {
                            subLines.Add(string.Empty);
                            i++;
                            continue;
                        }
                        break;
                    }

                    int nextIndent = GetLeadingIndent(next);
                    bool nextIsList = IsListItemStart(next);

                    if (nextIsList && nextIndent <= baseIndent)
                        break;

                    if (!nextIsList && nextIndent <= baseIndent && StartsNewBlock(lines, i, end))
                        break;

                    if (nextIndent > baseIndent)
                    {
                        int stripCount = Math.Min(next.Length, baseIndent + 2);
                        int ws = 0;
                        while (ws < stripCount && (next[ws] == ' ' || next[ws] == '\t'))
                            ws++;
                        subLines.Add(next.Substring(ws));
                        i++;
                    }
                    else if (!nextIsList)
                    {
                        subLines.Add(next.TrimStart());
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                // Task list detection: - [x] or - [ ]
                Match taskMatch = TaskItemRegex.Match(itemContent);
                bool isTask = taskMatch.Success;
                if (isTask)
                {
                    anyTaskItems = true;
                    bool isChecked = taskMatch.Groups[1].Value.Equals("x", StringComparison.OrdinalIgnoreCase);
                    string taskText = taskMatch.Groups[2].Value;

                    itemsHtml.Append("<li class=\"md-task-item")
                             .Append(isChecked ? " is-checked" : "")
                             .Append("\"><label class=\"md-task-label\"><input type=\"checkbox\" disabled=\"disabled\"")
                             .Append(isChecked ? " checked=\"checked\"" : "")
                             .Append(" /><span>")
                             .Append(ParseInline(taskText))
                             .Append("</span></label>");
                }
                else
                {
                    itemsHtml.Append("<li>").Append(ParseInline(itemContent));
                }

                if (subLines.Count > 0)
                {
                    var nestedSb = new StringBuilder();
                    ParseBlocks(subLines, 0, subLines.Count, nestedSb, headings, collectHeadings: false);
                    itemsHtml.AppendLine().Append(nestedSb);
                }

                itemsHtml.AppendLine("</li>");
            }

            string taskClass = anyTaskItems ? " class=\"md-task-list\"" : string.Empty;
            sb.Append("<").Append(listTag).Append(startAttr).Append(taskClass).AppendLine(">");
            sb.Append(itemsHtml);
            sb.Append("</").Append(listTag).AppendLine(">");

            return i;
        }

        private void RenderFootnotesSection(StringBuilder sb)
        {
            sb.AppendLine("<section class=\"md-footnotes\"><hr /><ol>");
            for (int i = 0; i < _footnoteOrder.Count; i++)
            {
                string key = _footnoteOrder[i];
                string defText;
                if (!_footnoteDefs.TryGetValue(key, out defText))
                    defText = key;

                string safeId = HtmlEncode(key);
                sb.Append("<li id=\"fn-").Append(safeId).Append("\">")
                  .Append(ParseInline(defText))
                  .Append(" <a href=\"#fnref-").Append(safeId).Append("\" class=\"md-footnote-backref\" title=\"بازگشت به متن\">↩</a>")
                  .AppendLine("</li>");
            }
            sb.AppendLine("</ol></section>");
        }

        public string ParseInline(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            // Step 1: Protect inline code spans (`...` or ``...``) so markdown inside backticks is untouched
            int slotStart = _codeSlots.Count;
            string s = Regex.Replace(text, @"(`+)(.+?)\1", m =>
            {
                string inner = m.Groups[2].Value;
                if (inner.Length >= 2 && inner.StartsWith(" ") && inner.EndsWith(" "))
                    inner = inner.Substring(1, inner.Length - 2);
                string rendered = "<code dir=\"ltr\" class=\"md-inline-code\">" + HtmlEncode(inner) + "</code>";
                int idx = _codeSlots.Count;
                _codeSlots.Add(rendered);
                return "\u0001CODE" + idx + "\u0001";
            });

            // Step 2: Protect safe inline HTML tags (<kbd>, <br>, <sup>, <sub>, <mark>, <u>, <span>)
            s = Regex.Replace(s, @"<(/?(?:kbd|br|sup|sub|mark|u)\b[^>]*)>", m =>
            {
                int idx = _codeSlots.Count;
                _codeSlots.Add("<" + m.Groups[1].Value + ">");
                return "\u0001CODE" + idx + "\u0001";
            }, RegexOptions.IgnoreCase);

            // Step 3: Handle backslash escapes (\*, \_, \|, \[, \], \#, \\)
            s = Regex.Replace(s, @"\\([\\`*_{}\[\]()#+\-.!|~>])", m =>
            {
                int idx = _codeSlots.Count;
                _codeSlots.Add(HtmlEncode(m.Groups[1].Value));
                return "\u0001CODE" + idx + "\u0001";
            });

            // Step 4: Escape remaining raw HTML characters for XSS safety
            s = HtmlEncode(s);

            // Step 5: Images ![alt](url "title")
            s = Regex.Replace(s, @"!\[([^\]]*)\]\(([^)\s]+)(?:\s+&quot;([^&]*)&quot;)?\)", m =>
            {
                string alt = m.Groups[1].Value;
                string src = HtmlDecodeAttr(m.Groups[2].Value);
                string title = m.Groups[3].Success ? m.Groups[3].Value : string.Empty;
                string titleAttr = string.IsNullOrEmpty(title) ? "" : " title=\"" + title + "\"";
                int idx = _codeSlots.Count;
                _codeSlots.Add("<img class=\"md-image\" src=\"" + HtmlEncode(src) + "\" alt=\"" + alt + "\"" + titleAttr + " />");
                return "\u0001CODE" + idx + "\u0001";
            });

            // Step 6: Footnote references [^id]
            s = Regex.Replace(s, @"\[\^([^\]]+)\]", m =>
            {
                string fnKey = HtmlDecodeAttr(m.Groups[1].Value.Trim());
                int fnIndex = _footnoteOrder.IndexOf(fnKey);
                if (fnIndex < 0)
                {
                    _footnoteOrder.Add(fnKey);
                    fnIndex = _footnoteOrder.Count - 1;
                }
                int displayNum = fnIndex + 1;
                string safeId = HtmlEncode(fnKey);
                int idx = _codeSlots.Count;
                _codeSlots.Add("<sup id=\"fnref-" + safeId + "\" class=\"md-footnote-ref\"><a href=\"#fn-" + safeId + "\">[" + displayNum + "]</a></sup>");
                return "\u0001CODE" + idx + "\u0001";
            });

            // Step 7: Inline Links [label](url "title")
            s = Regex.Replace(s, @"\[([^\]]+)\]\(([^)\s]+)(?:\s+&quot;([^&]*)&quot;)?\)", m =>
            {
                string label = m.Groups[1].Value;
                string href = HtmlDecodeAttr(m.Groups[2].Value);
                string title = m.Groups[3].Success ? m.Groups[3].Value : string.Empty;
                return ProtectSlot(BuildAnchorTag(href, label, title));
            });

            // Step 8: Reference Links [label][ref] or [label]
            s = Regex.Replace(s, @"\[([^\]]+)\]\s*\[([^\]]*)\]", m =>
            {
                string label = m.Groups[1].Value;
                string refKey = string.IsNullOrEmpty(m.Groups[2].Value) ? HtmlDecodeAttr(label) : HtmlDecodeAttr(m.Groups[2].Value);
                Tuple<string, string> target;
                if (_linkRefs.TryGetValue(refKey, out target))
                {
                    return ProtectSlot(BuildAnchorTag(target.Item1, label, HtmlEncode(target.Item2)));
                }
                return m.Value;
            });

            // Shortcut reference links [label]
            if (_linkRefs.Count > 0)
            {
                s = Regex.Replace(s, @"\[([^\[\]]+)\]", m =>
                {
                    string label = m.Groups[1].Value;
                    string refKey = HtmlDecodeAttr(label);
                    Tuple<string, string> target;
                    if (_linkRefs.TryGetValue(refKey, out target))
                    {
                        return ProtectSlot(BuildAnchorTag(target.Item1, label, HtmlEncode(target.Item2)));
                    }
                    return m.Value;
                });
            }

            // Step 9: Angle-bracket autolinks <https://...> or <user@domain.com>
            s = Regex.Replace(s, @"&lt;(https?://[^\s&]+)&gt;", m =>
            {
                string url = HtmlDecodeAttr(m.Groups[1].Value);
                return ProtectSlot("<a href=\"" + HtmlEncode(url) + "\" class=\"md-link md-link-external\" dir=\"ltr\">" + HtmlEncode(url) + "</a>");
            });

            // Step 10: Bare URL autolinks
            s = Regex.Replace(s, @"(?<![""'=])(https?://[^\s<>&""\)]+)", m =>
            {
                string url = HtmlDecodeAttr(m.Groups[1].Value);
                return ProtectSlot("<a href=\"" + HtmlEncode(url) + "\" class=\"md-link md-link-external\" dir=\"ltr\">" + HtmlEncode(url) + "</a>");
            });

            // Step 11: Formatting — Bold+Italic, Bold, Italic, Strikethrough, Highlight
            s = Regex.Replace(s, @"\*\*\*(.+?)\*\*\*", "<strong><em>$1</em></strong>");
            s = Regex.Replace(s, @"(?<![\w])___(.+?)___(?![\w])", "<strong><em>$1</em></strong>");
            s = Regex.Replace(s, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            s = Regex.Replace(s, @"(?<![\w])__(.+?)__(?![\w])", "<strong>$1</strong>");
            s = Regex.Replace(s, @"~~(.+?)~~", "<del>$1</del>");
            s = Regex.Replace(s, @"==(.+?)==", "<mark>$1</mark>");
            s = Regex.Replace(s, @"\*(?!\s)(.+?)(?<!\s)\*", "<em>$1</em>");
            s = Regex.Replace(s, @"(?<![\w])_(?!\s)(.+?)(?<!\s)_(?![\w])", "<em>$1</em>");

            // Step 12: Restore protected slots (in reverse order so nested links containing inline code expand properly)
            for (int k = _codeSlots.Count - 1; k >= slotStart; k--)
            {
                string token = "\u0001CODE" + k + "\u0001";
                if (s.Contains(token))
                {
                    s = s.Replace(token, _codeSlots[k]);
                }
            }

            return s;
        }

        private string ProtectSlot(string html)
        {
            int idx = _codeSlots.Count;
            _codeSlots.Add(html);
            return "\u0001CODE" + idx + "\u0001";
        }

        private string BuildAnchorTag(string href, string labelAlreadyEncoded, string titleEncoded)
        {
            string formattedLabel = ParseInlinePreservingEncoded(labelAlreadyEncoded);
            string titleAttr = string.IsNullOrEmpty(titleEncoded) ? string.Empty : " title=\"" + titleEncoded + "\"";

            string cleanPath = href.Split('#')[0].Split('?')[0];
            bool isMarkdownLink = cleanPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                               || cleanPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)
                               || cleanPath.EndsWith(".mdown", StringComparison.OrdinalIgnoreCase);

            bool isAnchorLink = href.StartsWith("#");
            bool isExternal = href.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                           || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                           || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);

            string cssClass = "md-link";
            if (isMarkdownLink && !isExternal)
                cssClass += " md-link-doc";
            else if (isAnchorLink)
                cssClass += " md-link-anchor";
            else if (isExternal)
                cssClass += " md-link-external";

            return "<a href=\"" + HtmlEncode(href) + "\" class=\"" + cssClass + "\"" + titleAttr + ">" + formattedLabel + "</a>";
        }

        private static string ParseInlinePreservingEncoded(string label)
        {
            string s = label;
            s = Regex.Replace(s, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            s = Regex.Replace(s, @"\*(.+?)\*", "<em>$1</em>");
            s = Regex.Replace(s, @"~~(.+?)~~", "<del>$1</del>");
            return s;
        }

        /// <summary>
        /// Lightweight built-in syntax highlighter for common languages so offline WebBrowser
        /// code blocks look crisp without requiring external CDN scripts.
        /// </summary>
        private static string SyntaxHighlightCode(string code, string lang)
        {
            string escaped = HtmlEncode(code);
            if (string.IsNullOrEmpty(lang))
                return escaped;

            string l = lang.ToLowerInvariant();
            if (l == "json")
            {
                return Regex.Replace(
                    escaped,
                    @"(&quot;(?:\\.|[^&])*?&quot;)(\s*:)?|\b(true|false|null)\b|(-?\d+(?:\.\d+)?)",
                    m =>
                    {
                        if (m.Groups[1].Success)
                        {
                            if (m.Groups[2].Success)
                                return "<span class=\"hl-attr\">" + m.Groups[1].Value + "</span>" + m.Groups[2].Value;
                            return "<span class=\"hl-str\">" + m.Groups[1].Value + "</span>";
                        }
                        if (m.Groups[3].Success)
                            return "<span class=\"hl-kw\">" + m.Groups[3].Value + "</span>";
                        if (m.Groups[4].Success)
                            return "<span class=\"hl-num\">" + m.Groups[4].Value + "</span>";
                        return m.Value;
                    });
            }

            // General C#, JS, TS, Python, SQL, Bash, Go, Rust, Java, C++ token highlighting
            string pattern =
                @"(//[^\n]*|#[^\n]*|/\*[\s\S]*?\*/)" +
                @"|(&quot;(?:\\.|[^&\n])*?&quot;|&#39;(?:\\.|[^&\n])*?&#39;)" +
                @"|\b(using|namespace|class|struct|interface|enum|public|private|protected|internal|static|readonly|sealed|override|virtual|async|await|return|if|else|switch|case|for|foreach|while|do|break|continue|new|var|let|const|function|def|import|from|export|default|try|catch|finally|throw|true|false|null|void|string|int|bool|double|float|decimal|object|this|base|in|is|as|select|where|join|insert|update|delete|create|table)\b" +
                @"|\b(\d+(?:\.\d+)?)\b";

            return Regex.Replace(escaped, pattern, m =>
            {
                if (m.Groups[1].Success)
                    return "<span class=\"hl-cmt\">" + m.Groups[1].Value + "</span>";
                if (m.Groups[2].Success)
                    return "<span class=\"hl-str\">" + m.Groups[2].Value + "</span>";
                if (m.Groups[3].Success)
                    return "<span class=\"hl-kw\">" + m.Groups[3].Value + "</span>";
                if (m.Groups[4].Success)
                    return "<span class=\"hl-num\">" + m.Groups[4].Value + "</span>";
                return m.Value;
            });
        }

        public static string GenerateSlug(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "section";

            string s = text.Trim().ToLowerInvariant();
            // Keep Unicode letters/marks/numbers (including Persian/Arabic), spaces, hyphens, underscores, ZWNJ
            var sb = new StringBuilder(s.Length);
            bool prevDash = false;

            foreach (char ch in s)
            {
                if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '\u200C')
                {
                    sb.Append(ch == '\u200C' ? '-' : ch);
                    prevDash = (ch == '\u200C');
                }
                else if (char.IsWhiteSpace(ch) || ch == '-')
                {
                    if (!prevDash && sb.Length > 0)
                    {
                        sb.Append('-');
                        prevDash = true;
                    }
                }
            }

            string slug = sb.ToString().Trim('-');
            return string.IsNullOrEmpty(slug) ? "section" : slug;
        }

        private string GenerateUniqueSlug(string text)
        {
            string baseSlug = GenerateSlug(text);
            string candidate = baseSlug;
            int suffix = 1;
            while (_usedSlugIds.Contains(candidate))
            {
                candidate = baseSlug + "-" + suffix;
                suffix++;
            }
            _usedSlugIds.Add(candidate);
            return candidate;
        }

        private static string StripMarkdownFormatting(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return string.Empty;
            string s = Regex.Replace(raw, @"`([^`]+)`", "$1");
            s = Regex.Replace(s, @"!\[([^\]]*)\]\([^)]+\)", "$1");
            s = Regex.Replace(s, @"\[([^\]]+)\]\([^)]+\)", "$1");
            s = Regex.Replace(s, @"[*_~]{1,3}", "");
            return s.Trim();
        }

        private static bool IsClosingFence(string trimmedLine, char fenceChar, int minLen)
        {
            if (trimmedLine.Length < minLen)
                return false;
            for (int i = 0; i < trimmedLine.Length; i++)
            {
                if (trimmedLine[i] != fenceChar)
                    return false;
            }
            return true;
        }

        private static bool IsBlockquoteLine(string line)
        {
            string t = line.TrimStart();
            return t.StartsWith(">");
        }

        private static bool IsLazyBlockquoteContinuation(string line)
        {
            if (HrRegex.IsMatch(line) || AtxHeadingRegex.IsMatch(line) || FenceOpenRegex.IsMatch(line) || IsListItemStart(line))
                return false;
            return false; // Prefer strict '>' per line so adjacent paragraphs break cleanly
        }

        private static string StripBlockquotePrefix(string line)
        {
            string t = line.TrimStart();
            if (t.StartsWith("> "))
                return t.Substring(2);
            if (t.StartsWith(">"))
                return t.Substring(1);
            return line;
        }

        private static bool LooksLikeTableRow(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return false;
            // Must contain at least one unescaped pipe '|'
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == '|' && (i == 0 || line[i - 1] != '\\'))
                    return true;
            }
            return false;
        }

        private static bool IsTableDelimiterRow(string line)
        {
            if (!LooksLikeTableRow(line))
                return false;

            List<string> cells = SplitTableCells(line);
            if (cells.Count == 0)
                return false;

            foreach (string cell in cells)
            {
                string t = cell.Trim();
                if (t.Length == 0)
                    return false;
                if (!Regex.IsMatch(t, @"^:?-{1,}:?$"))
                    return false;
            }
            return true;
        }

        private static List<string> SplitTableCells(string rowLine)
        {
            string s = rowLine.Trim();
            if (s.StartsWith("|"))
                s = s.Substring(1);
            if (s.EndsWith("|") && !s.EndsWith("\\|"))
                s = s.Substring(0, s.Length - 1);

            var cells = new List<string>();
            var current = new StringBuilder();
            bool inCode = false;

            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '`')
                {
                    inCode = !inCode;
                    current.Append(ch);
                }
                else if (ch == '\\' && i + 1 < s.Length && s[i + 1] == '|' && !inCode)
                {
                    current.Append('|');
                    i++;
                }
                else if (ch == '|' && !inCode)
                {
                    cells.Add(current.ToString());
                    current.Clear();
                }
                else
                {
                    current.Append(ch);
                }
            }
            cells.Add(current.ToString());
            return cells;
        }

        private static bool IsListItemStart(string line)
        {
            bool ordered;
            int indent;
            int startNum;
            string content;
            return TryMatchListLine(line, out ordered, out indent, out startNum, out content);
        }

        private static bool TryMatchListLine(string line, out bool isOrdered, out int indent, out int startNumber, out string content)
        {
            isOrdered = false;
            indent = 0;
            startNumber = 1;
            content = string.Empty;

            if (HrRegex.IsMatch(line))
                return false;

            Match ul = UnorderedListRegex.Match(line);
            if (ul.Success)
            {
                isOrdered = false;
                indent = ExpandTabsLength(ul.Groups[1].Value);
                content = ul.Groups[3].Value;
                return true;
            }

            Match ol = OrderedListRegex.Match(line);
            if (ol.Success)
            {
                isOrdered = true;
                indent = ExpandTabsLength(ol.Groups[1].Value);
                int parsed;
                startNumber = int.TryParse(ol.Groups[2].Value, out parsed) ? parsed : 1;
                content = ol.Groups[3].Value;
                return true;
            }

            return false;
        }

        private static bool IsContinuationOrNextItem(string line, int baseIndent)
        {
            if (string.IsNullOrWhiteSpace(line))
                return false;
            if (IsListItemStart(line))
                return GetLeadingIndent(line) >= baseIndent;
            return GetLeadingIndent(line) > baseIndent;
        }

        private static int GetLeadingIndent(string line)
        {
            int count = 0;
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] == ' ') count++;
                else if (line[i] == '\t') count += 4;
                else break;
            }
            return count;
        }

        private static int ExpandTabsLength(string ws)
        {
            int count = 0;
            foreach (char c in ws)
                count += (c == '\t') ? 4 : 1;
            return count;
        }

        private static bool IsAllSameChar(string s, char ch)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != ch) return false;
            }
            return s.Length > 0;
        }

        private static bool IsHtmlBlockStart(string line)
        {
            string t = line.TrimStart();
            return Regex.IsMatch(t, @"^<(?:details|summary|div|table|thead|tbody|tr|td|th|section|article|aside|figure|figcaption|blockquote|dl|dt|dd)\b", RegexOptions.IgnoreCase);
        }

        private static string HtmlEncode(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            return HttpUtility.HtmlEncode(text);
        }

        private static string HtmlDecodeAttr(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            return HttpUtility.HtmlDecode(text);
        }
    }
}
