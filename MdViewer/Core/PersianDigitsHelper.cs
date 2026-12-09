using System;
using System.Text;

namespace MdViewer.Core
{
    /// <summary>
    /// Converts ASCII digits (0-9) inside HTML text nodes to Persian digits (۰-۹),
    /// while carefully preserving:
    /// - HTML tag names & attributes (href, src, id, style, class...)
    /// - Inside &lt;code&gt;, &lt;pre&gt;, &lt;script&gt;, &lt;style&gt;, and &lt;kbd&gt; elements
    /// - HTML character entities (&amp;#39;, &amp;#123;, &amp;#x200C;)
    /// </summary>
    public static class PersianDigitsHelper
    {
        private static readonly char[] PersianDigits =
        {
            '\u06F0', // ۰
            '\u06F1', // ۱
            '\u06F2', // ۲
            '\u06F3', // ۳
            '\u06F4', // ۴
            '\u06F5', // ۵
            '\u06F6', // ۶
            '\u06F7', // ۷
            '\u06F8', // ۸
            '\u06F9'  // ۹
        };

        public static string ToPersianDigitsPlain(string input)
        {
            if (string.IsNullOrEmpty(input))
                return input;

            var sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= '0' && c <= '9')
                    sb.Append(PersianDigits[c - '0']);
                else if (c >= '\u0660' && c <= '\u0669') // Arabic-Indic -> Persian
                    sb.Append(PersianDigits[c - '\u0660']);
                else
                    sb.Append(c);
            }
            return sb.ToString();
        }

        public static string ConvertHtmlTextDigitsToPersian(string html)
        {
            if (string.IsNullOrEmpty(html))
                return html;

            var sb = new StringBuilder(html.Length);
            int len = html.Length;
            int skipDepth = 0; // > 0 when inside <pre>, <code>, <script>, <style>, <kbd>
            int i = 0;

            while (i < len)
            {
                char c = html[i];

                if (c == '<')
                {
                    int tagEnd = html.IndexOf('>', i);
                    if (tagEnd < 0)
                    {
                        sb.Append(html.Substring(i));
                        break;
                    }

                    string fullTag = html.Substring(i, tagEnd - i + 1);
                    sb.Append(fullTag);

                    string tagInner = fullTag.Substring(1, fullTag.Length - 2).Trim();
                    if (!tagInner.EndsWith("/"))
                    {
                        bool isClosing = tagInner.StartsWith("/");
                        string namePart = isClosing ? tagInner.Substring(1).TrimStart() : tagInner;
                        int spaceIdx = namePart.IndexOfAny(new[] { ' ', '\t', '\r', '\n', '/' });
                        string tagName = (spaceIdx >= 0 ? namePart.Substring(0, spaceIdx) : namePart).ToLowerInvariant();

                        if (IsCodeOrProtectedTag(tagName))
                        {
                            if (isClosing)
                                skipDepth = Math.Max(0, skipDepth - 1);
                            else
                                skipDepth++;
                        }
                    }

                    i = tagEnd + 1;
                    continue;
                }

                // Preserve numeric HTML entities like &#39; or &#x1F4C4;
                if (c == '&')
                {
                    int semi = html.IndexOf(';', i);
                    if (semi > i && semi - i <= 12)
                    {
                        sb.Append(html, i, semi - i + 1);
                        i = semi + 1;
                        continue;
                    }
                }

                if (skipDepth == 0)
                {
                    if (c >= '0' && c <= '9')
                    {
                        sb.Append(PersianDigits[c - '0']);
                        i++;
                        continue;
                    }
                    if (c >= '\u0660' && c <= '\u0669')
                    {
                        sb.Append(PersianDigits[c - '\u0660']);
                        i++;
                        continue;
                    }
                }

                sb.Append(c);
                i++;
            }

            return sb.ToString();
        }

        private static bool IsCodeOrProtectedTag(string tagName)
        {
            return tagName == "code"
                || tagName == "pre"
                || tagName == "script"
                || tagName == "style"
                || tagName == "kbd";
        }
    }
}
