using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using MdViewer.Core;
using Microsoft.Win32;

namespace MdViewer
{
    public sealed class TocEntryViewModel
    {
        public string Id { get; set; }
        public string DisplayTitle { get; set; }
        public Thickness IndentMargin { get; set; }
    }

    public sealed class FileEntryViewModel
    {
        public string FullPath { get; set; }
        public string FileName { get; set; }
        public string DirectoryName { get; set; }
    }

    public sealed class FontOptionItem
    {
        public string DisplayName { get; set; }
        public string CssFontFamily { get; set; }

        public override string ToString()
        {
            return DisplayName;
        }
    }

    public partial class MainWindow : Window
    {
        private readonly MarkdownParser _parser = new MarkdownParser();
        private readonly Stack<string> _backStack = new Stack<string>();
        private readonly Stack<string> _forwardStack = new Stack<string>();

        private AppSettings _settings;
        private FileSystemWatcher _fileWatcher;
        private string _currentFilePath;
        private string _currentMarkdownContent;
        private string _pendingAnchorId;
        private string _tempRenderHtmlPath;
        private int _previewSeq;
        private bool _isInitializing = true;
        private bool _suppressSelectionEvents;

        public MainWindow(string initialFilePath = null)
        {
            InitializeComponent();

            _settings = AppSettings.Load();
            MarkdownBrowser.ObjectForScripting = new BrowserScriptBridge(OnDocumentLinkClicked, OnBrowserThemeChanged);

            PopulateFontSelector();
            ApplySettingsToToolbarUi();
            RefreshRecentFilesList();

            _isInitializing = false;

            Loaded += (s, e) =>
            {
                SuppressWebBrowserScriptErrors(MarkdownBrowser);

                if (!string.IsNullOrWhiteSpace(initialFilePath) && File.Exists(initialFilePath))
                {
                    OpenMarkdownFile(initialFilePath, pushHistory: false);
                }
                else
                {
                    string bundledSample = FindSampleWelcomeFile();
                    if (!string.IsNullOrEmpty(bundledSample) && File.Exists(bundledSample))
                    {
                        OpenMarkdownFile(bundledSample, pushHistory: false);
                    }
                    else
                    {
                        LoadBuiltInWelcomeScreen();
                    }
                }
            };

            Closed += (s, e) =>
            {
                DisposeFileWatcher();
                CleanupTempHtml();
                _settings.Save();
            };
        }

        private void PopulateFontSelector()
        {
            var options = new List<FontOptionItem>
            {
                new FontOptionItem { DisplayName = "Vazirmatn (پیش‌فرض - اعداد فارسی)", CssFontFamily = "Vazirmatn FD" },
                new FontOptionItem { DisplayName = "Vazirmatn (استاندارد)", CssFontFamily = "Vazirmatn" }
            };

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Vazirmatn FD",
                "Vazirmatn"
            };

            // Prioritize popular Persian & clean reading fonts if installed on Windows, followed by all installed system fonts
            string[] preferredFonts =
            {
                "IRANSansX", "IRANSans", "IRANYekan", "Dana", "Sahel", "Samim", "Shabnam",
                "Parastoo", "Tanha", "Nahid", "B Nazanin", "B Mitra", "B Zar", "Tahoma",
                "Segoe UI", "Calibri", "Arial", "Georgia", "Consolas"
            };

            var installedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var collection = new InstalledFontCollection())
                {
                    foreach (var fam in collection.Families)
                    {
                        if (!string.IsNullOrWhiteSpace(fam.Name))
                            installedNames.Add(fam.Name);
                    }
                }
            }
            catch
            {
                // Fallback to WPF Fonts.SystemFontFamilies if GDI+ enumeration fails
                foreach (var fam in System.Windows.Media.Fonts.SystemFontFamilies)
                {
                    if (!string.IsNullOrWhiteSpace(fam.Source))
                        installedNames.Add(fam.Source);
                }
            }

            foreach (string pref in preferredFonts)
            {
                if (installedNames.Contains(pref) && seen.Add(pref))
                {
                    options.Add(new FontOptionItem { DisplayName = pref, CssFontFamily = pref });
                }
            }

            foreach (string sysFont in installedNames.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                if (seen.Add(sysFont))
                {
                    options.Add(new FontOptionItem { DisplayName = sysFont, CssFontFamily = sysFont });
                }
            }

            CmbFontFamily.ItemsSource = options;

            FontOptionItem match = options.FirstOrDefault(o =>
                string.Equals(o.CssFontFamily, _settings.FontFamily, StringComparison.OrdinalIgnoreCase))
                ?? options[0];

            CmbFontFamily.SelectedItem = match;
        }

        private void ApplySettingsToToolbarUi()
        {
            TglRtl.IsChecked = _settings.IsRtl;
            TxtDirectionLabel.Text = _settings.IsRtl ? "جهت: راست‌به‌چپ (RTL)" : "جهت: چپ‌به‌راست (LTR)";

            TglPersianDigits.IsChecked = _settings.UsePersianDigits;
            TglDarkTheme.IsChecked = _settings.IsDarkTheme;
            TxtThemeLabel.Text = _settings.IsDarkTheme ? "☀️ حالت روز" : "🌙 حالت شب";

            TglSidebar.IsChecked = _settings.ShowSidebar;
            ApplySidebarVisibility(_settings.ShowSidebar);

            UpdateFontSizeBadge();
        }

        private void UpdateFontSizeBadge()
        {
            string numStr = _settings.FontSizePx.ToString();
            TxtFontSize.Text = _settings.UsePersianDigits
                ? PersianDigitsHelper.ToPersianDigitsPlain(numStr)
                : numStr;
        }

        private void ApplySidebarVisibility(bool visible)
        {
            if (visible)
            {
                SidebarPanel.Visibility = Visibility.Visible;
                MainSplitter.Visibility = Visibility.Visible;
                ColSidebar.Width = new GridLength(290);
                ColSidebar.MinWidth = 200;
                ColSplitter.Width = new GridLength(5);
            }
            else
            {
                SidebarPanel.Visibility = Visibility.Collapsed;
                MainSplitter.Visibility = Visibility.Collapsed;
                ColSidebar.MinWidth = 0;
                ColSidebar.Width = new GridLength(0);
                ColSplitter.Width = new GridLength(0);
            }
        }

        public void OpenMarkdownFile(string filePath, bool pushHistory = true, string anchorId = null)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(filePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("مسیر فایل معتبر نیست:\n" + ex.Message, "خطا در باز کردن فایل", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!File.Exists(fullPath))
            {
                MessageBox.Show("فایل مورد نظر یافت نشد:\n" + fullPath, "فایل پیدا نشد", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (pushHistory && !string.IsNullOrEmpty(_currentFilePath) &&
                !string.Equals(_currentFilePath, fullPath, StringComparison.OrdinalIgnoreCase))
            {
                _backStack.Push(_currentFilePath);
                _forwardStack.Clear();
            }

            _currentFilePath = fullPath;
            _pendingAnchorId = anchorId;

            try
            {
                _currentMarkdownContent = ReadAllTextSmartEncoding(fullPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("خطا در خواندن فایل:\n" + ex.Message, "خطای خواندن فایل", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _settings.AddRecentFile(fullPath);
            _settings.Save();

            RefreshRecentFilesList();
            PopulateFolderFilesList(Path.GetDirectoryName(fullPath));
            SetupLiveFileWatcher(fullPath);
            UpdateNavigationButtons();

            RenderCurrentMarkdown();
        }

        private static string ReadAllTextSmartEncoding(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                return reader.ReadToEnd();
            }
        }

        private void RenderCurrentMarkdown()
        {
            string markdown = _currentMarkdownContent ?? string.Empty;
            MarkdownRenderResult parsed = _parser.Parse(markdown);

            string baseDir = !string.IsNullOrEmpty(_currentFilePath)
                ? Path.GetDirectoryName(_currentFilePath)
                : GetApplicationBaseDirectory();

            var options = new ViewerRenderOptions
            {
                FontFamily = _settings.FontFamily,
                FontSizePx = _settings.FontSizePx,
                IsRtl = _settings.IsRtl,
                UsePersianDigits = _settings.UsePersianDigits,
                IsDarkTheme = _settings.IsDarkTheme,
                BaseDirectory = baseDir,
                FontsDirectory = GetBundledFontsDirectory(),
                CurrentFilePath = _currentFilePath
            };

            string fullHtml = HtmlDocumentBuilder.BuildFullDocument(parsed, options);

            // Populate Table of Contents in Sidebar
            PopulateTableOfContents(parsed.Headings);

            // Update Window Title & Bottom Status Bar
            string docTitle = !string.IsNullOrWhiteSpace(parsed.DocumentTitle)
                ? parsed.DocumentTitle
                : (!string.IsNullOrEmpty(_currentFilePath) ? Path.GetFileName(_currentFilePath) : "خوش آمدید");

            Title = docTitle + " — نمایشگر مارک‌داون";
            TxtStatusPath.Text = !string.IsNullOrEmpty(_currentFilePath)
                ? _currentFilePath
                : "پیش‌نمایش داخلی";

            int wordCount = CountWords(markdown);
            int lineCount = string.IsNullOrEmpty(markdown) ? 0 : markdown.Split('\n').Length;
            string statsText = string.Format("{0} کلمه  |  {1} خط  |  {2} سرفصل", wordCount, lineCount, parsed.Headings.Count);
            TxtStats.Text = _settings.UsePersianDigits
                ? PersianDigitsHelper.ToPersianDigitsPlain(statsText)
                : statsText;

            NavigateBrowserToHtmlFile(fullHtml);
        }

        /// <summary>
        /// Writes UTF-8 HTML to a local temp file and navigates WebBrowser via file:// URI.
        /// A fresh file name is used on every render (preview_&lt;pid&gt;_&lt;seq&gt;.html) and the previous
        /// preview file is deleted, so IE11/Trident never serves a stale cached DOM when the user
        /// changes font, size, direction, theme, or the underlying Markdown changes on disk.
        /// Navigating to a local file (rather than NavigateToString) guarantees:
        /// 1) Zero 2MB string limit
        /// 2) Full UTF-8 Persian rendering without mojibake
        /// 3) Local @font-face (Vazirmatn) and relative local images load cleanly without about:blank zone blocks
        /// </summary>
        private void NavigateBrowserToHtmlFile(string html)
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "MdViewerCache");
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                int seq = unchecked(++_previewSeq);
                string newPath = Path.Combine(dir, "preview_" + Process.GetCurrentProcess().Id + "_" + seq + ".html");
                File.WriteAllText(newPath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

                string previous = _tempRenderHtmlPath;
                _tempRenderHtmlPath = newPath;

                try
                {
                    if (!string.IsNullOrEmpty(previous) &&
                        !string.Equals(previous, newPath, StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(previous))
                    {
                        File.Delete(previous);
                    }
                }
                catch
                {
                    // Old preview cleanup is best-effort
                }

                MarkdownBrowser.Navigate(new Uri(newPath));
            }
            catch
            {
                // Fallback to NavigateToString if temp directory is unavailable
                MarkdownBrowser.NavigateToString(html);
            }
        }

        /// <summary>
        /// Applies the current font family / font size / direction / theme to the ALREADY-RENDERED
        /// document in-place via the applyViewerStyle() bridge script, preserving scroll position
        /// and sidebar editing state with zero flicker. Falls back to a full re-render when the
        /// script bridge is unavailable (e.g. document still loading or an unexpected script error).
        /// </summary>
        private void ApplyLiveStyleToBrowserOrRender()
        {
            try
            {
                string fontStack = HtmlDocumentBuilder.BuildFontStackCss(_settings.FontFamily, _settings.UsePersianDigits);
                string css = HtmlDocumentBuilder.BuildDynamicTypographyCss(fontStack, _settings.FontSizePx, _settings.IsRtl);
                string dir = _settings.IsRtl ? "rtl" : "ltr";
                string theme = _settings.IsDarkTheme ? "dark" : "light";

                object result = MarkdownBrowser.InvokeScript("applyViewerStyle", new object[] { css, dir, theme });
                if (result is bool)
                {
                    if ((bool)result)
                        return;
                }
                else if (result != null)
                {
                    return;
                }
            }
            catch
            {
                // Bridge unavailable — fall through to full re-render
            }

            RenderCurrentMarkdown();
        }

        /// <summary>
        /// Called by the in-page theme button (#themeBtn rendered by template.html) through the
        /// window.external bridge so the WPF toolbar toggle stays in sync with the in-page state.
        /// </summary>
        private void OnBrowserThemeChanged(bool isDark)
        {
            try
            {
                if (_settings.IsDarkTheme != isDark)
                {
                    _settings.IsDarkTheme = isDark;
                    _settings.Save();
                }

                if (Dispatcher.CheckAccess())
                {
                    TglDarkTheme.IsChecked = isDark;
                    TxtThemeLabel.Text = isDark ? "☀️ حالت روز" : "🌙 حالت شب";
                }
                else
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        TglDarkTheme.IsChecked = isDark;
                        TxtThemeLabel.Text = isDark ? "☀️ حالت روز" : "🌙 حالت شب";
                    }));
                }
            }
            catch
            {
                // Toolbar sync failure is non-critical
            }
        }

        private void PopulateTableOfContents(List<HeadingItem> headings)
        {
            _suppressSelectionEvents = true;
            try
            {
                var items = new List<TocEntryViewModel>();
                if (headings != null)
                {
                    foreach (var h in headings)
                    {
                        int indent = Math.Max(0, (h.Level - 1) * 14);
                        string title = _settings.UsePersianDigits
                            ? PersianDigitsHelper.ToPersianDigitsPlain(h.Text)
                            : h.Text;
                        items.Add(new TocEntryViewModel
                        {
                            Id = h.Id,
                            DisplayTitle = (h.Level == 1 ? "◈ " : "• ") + title,
                            IndentMargin = new Thickness(6 + indent, 4, 6, 4)
                        });
                    }
                }
                LstHeadings.ItemsSource = items;
            }
            finally
            {
                _suppressSelectionEvents = false;
            }
        }

        private void PopulateFolderFilesList(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return;

            _suppressSelectionEvents = true;
            try
            {
                TxtCurrentFolderName.Text = "پوشه: " + Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar));

                string[] extensions = { ".md", ".markdown", ".mdown", ".mkd" };
                var files = Directory.GetFiles(folderPath)
                    .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                    .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                    .Select(f => new FileEntryViewModel
                    {
                        FullPath = f,
                        FileName = Path.GetFileName(f),
                        DirectoryName = folderPath
                    })
                    .ToList();

                LstFolderFiles.ItemsSource = files;

                if (!string.IsNullOrEmpty(_currentFilePath))
                {
                    LstFolderFiles.SelectedItem = files.FirstOrDefault(x =>
                        string.Equals(x.FullPath, _currentFilePath, StringComparison.OrdinalIgnoreCase));
                }
            }
            catch
            {
                // Ignore directory permission errors
            }
            finally
            {
                _suppressSelectionEvents = false;
            }
        }

        private void RefreshRecentFilesList()
        {
            _suppressSelectionEvents = true;
            try
            {
                var items = _settings.RecentFiles
                    .Where(File.Exists)
                    .Select(f => new FileEntryViewModel
                    {
                        FullPath = f,
                        FileName = Path.GetFileName(f),
                        DirectoryName = Path.GetDirectoryName(f)
                    })
                    .ToList();
                LstRecentFiles.ItemsSource = items;
            }
            finally
            {
                _suppressSelectionEvents = false;
            }
        }

        /// <summary>
        /// Central link resolver for clicks inside rendered Markdown:
        /// - #anchor -> smooth scroll in current document
        /// - relative or absolute .md/.markdown/.mdown (with optional #anchor!) -> opens directly inside MD Viewer with Back/Forward history!
        /// - http://, https://, mailto: -> opens safely in user's default system browser
        /// - other local files (PDF, images, folders) -> opens with default OS handler
        /// </summary>
        private bool OnDocumentLinkClicked(string rawHref)
        {
            if (string.IsNullOrWhiteSpace(rawHref))
                return false;

            string href = rawHref.Trim();

            // 1. In-page anchor
            if (href.StartsWith("#"))
            {
                ScrollToHeadingAnchor(href.Substring(1));
                return true;
            }

            // 2. Web / Mail external links
            if (href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(href) { UseShellExecute = true });
                }
                catch { }
                return true;
            }

            // 3. Local or relative link (e.g. "./guide.md", "../docs/tables.md#بخش-دوم", "file:///C:/.../other.md")
            string anchorFragment = null;
            int hashIdx = href.IndexOf('#');
            if (hashIdx >= 0)
            {
                anchorFragment = Uri.UnescapeDataString(href.Substring(hashIdx + 1));
                href = href.Substring(0, hashIdx);
            }

            int queryIdx = href.IndexOf('?');
            if (queryIdx >= 0)
            {
                href = href.Substring(0, queryIdx);
            }

            string resolvedPath = ResolveLocalTargetPath(href);
            if (string.IsNullOrEmpty(resolvedPath))
                return false;

            // If user wrote [راهنما](guide) without .md extension, automatically check guide.md as well
            if (!File.Exists(resolvedPath) && File.Exists(resolvedPath + ".md"))
            {
                resolvedPath += ".md";
            }
            // If link points to a directory containing README.md or index.md, open it seamlessly!
            else if (Directory.Exists(resolvedPath))
            {
                string readme = Path.Combine(resolvedPath, "README.md");
                string indexMd = Path.Combine(resolvedPath, "index.md");
                if (File.Exists(readme))
                    resolvedPath = readme;
                else if (File.Exists(indexMd))
                    resolvedPath = indexMd;
            }

            if (IsMarkdownFilePath(resolvedPath))
            {
                if (File.Exists(resolvedPath))
                {
                    // Same file with #anchor? Just scroll without reloading
                    if (!string.IsNullOrEmpty(_currentFilePath) &&
                        string.Equals(Path.GetFullPath(resolvedPath), Path.GetFullPath(_currentFilePath), StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrEmpty(anchorFragment))
                    {
                        ScrollToHeadingAnchor(anchorFragment);
                        return true;
                    }

                    OpenMarkdownFile(resolvedPath, pushHistory: true, anchorId: anchorFragment);
                }
                else
                {
                    MessageBox.Show(
                        "فایل مارک‌داون لینک‌شده پیدا نشد:\n" + resolvedPath,
                        "لینک مارک‌داون ناموجود",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                return true;
            }

            // Other existing local files (e.g. PDF, image, zip)
            if (File.Exists(resolvedPath) || Directory.Exists(resolvedPath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(resolvedPath) { UseShellExecute = true });
                }
                catch { }
                return true;
            }

            return true;
        }

        private string ResolveLocalTargetPath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
                return null;

            try
            {
                if (rawPath.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                {
                    var fileUri = new Uri(rawPath);
                    return fileUri.LocalPath;
                }

                string unescaped = Uri.UnescapeDataString(rawPath).Replace('/', Path.DirectorySeparatorChar);

                if (Path.IsPathRooted(unescaped))
                    return Path.GetFullPath(unescaped);

                string baseDir = !string.IsNullOrEmpty(_currentFilePath)
                    ? Path.GetDirectoryName(_currentFilePath)
                    : GetApplicationBaseDirectory();

                return Path.GetFullPath(Path.Combine(baseDir, unescaped));
            }
            catch
            {
                return null;
            }
        }

        private static bool IsMarkdownFilePath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;
            string ext = Path.GetExtension(path);
            return ext.Equals(".md", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".markdown", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".mdown", StringComparison.OrdinalIgnoreCase)
                || ext.Equals(".mkd", StringComparison.OrdinalIgnoreCase);
        }

        private void ScrollToHeadingAnchor(string anchorId)
        {
            if (string.IsNullOrWhiteSpace(anchorId))
                return;

            try
            {
                string slug = MarkdownParser.GenerateSlug(anchorId);
                MarkdownBrowser.InvokeScript("scrollToAnchor", new object[] { anchorId });
                // Also try slugified version if raw heading name was used in href="#عنوان بخش"
                if (!string.Equals(slug, anchorId, StringComparison.OrdinalIgnoreCase))
                {
                    MarkdownBrowser.InvokeScript("scrollToAnchor", new object[] { slug });
                }
            }
            catch
            {
                // Ignore if document is still loading
            }
        }

        // ==================== WEB BROWSER NAVIGATION GUARD ====================
        private void MarkdownBrowser_Navigating(object sender, NavigatingCancelEventArgs e)
        {
            if (e.Uri == null)
                return;

            // Always allow our generated preview temp files (preview_<pid>_<seq>.html)
            if (e.Uri.IsFile)
            {
                try
                {
                    string local = e.Uri.LocalPath;
                    string name = Path.GetFileName(local);
                    string tempRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MdViewerCache"));
                    string parent = Path.GetFullPath(Path.GetDirectoryName(local) ?? string.Empty);
                    string expectedPrefix = "preview_" + Process.GetCurrentProcess().Id + "_";

                    if (string.Equals(parent, tempRoot, StringComparison.OrdinalIgnoreCase) &&
                        name.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase) &&
                        name.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }
                catch
                {
                    // Fall through to the checks below
                }
            }

            // Backward-compatible allow for the legacy single preview path
            if (!string.IsNullOrEmpty(_tempRenderHtmlPath) &&
                e.Uri.IsFile &&
                string.Equals(Path.GetFullPath(e.Uri.LocalPath), Path.GetFullPath(_tempRenderHtmlPath), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (e.Uri.Scheme.Equals("about", StringComparison.OrdinalIgnoreCase))
                return;

            // Intercept any direct navigation (e.g. middle click or drag-dropped link inside browser)
            e.Cancel = true;
            OnDocumentLinkClicked(e.Uri.OriginalString);
        }

        private void MarkdownBrowser_LoadCompleted(object sender, NavigationEventArgs e)
        {
            if (!string.IsNullOrEmpty(_pendingAnchorId))
            {
                string anchor = _pendingAnchorId;
                _pendingAnchorId = null;
                ScrollToHeadingAnchor(anchor);
            }
        }

        private static void SuppressWebBrowserScriptErrors(WebBrowser browser)
        {
            try
            {
                FieldInfo fiComWebBrowser = typeof(WebBrowser).GetField("_axIWebBrowser2", BindingFlags.Instance | BindingFlags.NonPublic);
                if (fiComWebBrowser == null) return;
                object objComWebBrowser = fiComWebBrowser.GetValue(browser);
                if (objComWebBrowser == null) return;
                objComWebBrowser.GetType().InvokeMember("Silent", BindingFlags.SetProperty, null, objComWebBrowser, new object[] { true });
            }
            catch
            {
                // Non-critical
            }
        }

        // ==================== LIVE FILE WATCHER (AUTO-RELOAD ON SAVE) ====================
        private void SetupLiveFileWatcher(string fullFilePath)
        {
            DisposeFileWatcher();
            try
            {
                string dir = Path.GetDirectoryName(fullFilePath);
                string file = Path.GetFileName(fullFilePath);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                    return;

                _fileWatcher = new FileSystemWatcher(dir, file)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                    EnableRaisingEvents = true
                };

                _fileWatcher.Changed += (s, e) =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
                        {
                            try
                            {
                                string updated = ReadAllTextSmartEncoding(_currentFilePath);
                                if (updated != _currentMarkdownContent)
                                {
                                    _currentMarkdownContent = updated;
                                    RenderCurrentMarkdown();
                                }
                            }
                            catch { }
                        }
                    }));
                };
            }
            catch
            {
                // Ignore if network share doesn't support FileSystemWatcher
            }
        }

        private void DisposeFileWatcher()
        {
            if (_fileWatcher != null)
            {
                _fileWatcher.EnableRaisingEvents = false;
                _fileWatcher.Dispose();
                _fileWatcher = null;
            }
        }

        private void CleanupTempHtml()
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "MdViewerCache");
                if (Directory.Exists(dir))
                {
                    foreach (string f in Directory.GetFiles(dir, "preview_" + Process.GetCurrentProcess().Id + "_*.html"))
                    {
                        try { File.Delete(f); } catch { }
                    }
                }

                if (!string.IsNullOrEmpty(_tempRenderHtmlPath) && File.Exists(_tempRenderHtmlPath))
                    File.Delete(_tempRenderHtmlPath);
            }
            catch { }
        }

        // ==================== TOOLBAR & UI EVENT HANDLERS ====================
        private void BtnOpenFile_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "انتخاب فایل مارک‌داون",
                Filter = "Markdown Files (*.md;*.markdown;*.mdown;*.mkd)|*.md;*.markdown;*.mdown;*.mkd|All Files (*.*)|*.*",
                CheckFileExists = true
            };

            if (!string.IsNullOrEmpty(_currentFilePath))
            {
                dlg.InitialDirectory = Path.GetDirectoryName(_currentFilePath);
            }

            if (dlg.ShowDialog(this) == true)
            {
                OpenMarkdownFile(dlg.FileName, pushHistory: true);
            }
        }

        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            using (var folderDlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderDlg.Description = "پوشه حاوی فایل‌های مارک‌داون (.md) را انتخاب کنید:";
                if (!string.IsNullOrEmpty(_currentFilePath))
                    folderDlg.SelectedPath = Path.GetDirectoryName(_currentFilePath);

                if (folderDlg.ShowDialog() == System.Windows.Forms.DialogResult.OK &&
                    Directory.Exists(folderDlg.SelectedPath))
                {
                    PopulateFolderFilesList(folderDlg.SelectedPath);
                    SidebarTabs.SelectedIndex = 1; // Switch to Folder tab
                    if (!_settings.ShowSidebar)
                    {
                        _settings.ShowSidebar = true;
                        TglSidebar.IsChecked = true;
                        ApplySidebarVisibility(true);
                    }

                    string readme = Path.Combine(folderDlg.SelectedPath, "README.md");
                    string indexMd = Path.Combine(folderDlg.SelectedPath, "index.md");
                    if (File.Exists(readme))
                        OpenMarkdownFile(readme, pushHistory: true);
                    else if (File.Exists(indexMd))
                        OpenMarkdownFile(indexMd, pushHistory: true);
                    else
                    {
                        string firstMd = Directory.GetFiles(folderDlg.SelectedPath, "*.md").FirstOrDefault();
                        if (!string.IsNullOrEmpty(firstMd))
                            OpenMarkdownFile(firstMd, pushHistory: true);
                    }
                }
            }
        }

        private void BtnSampleDocs_Click(object sender, RoutedEventArgs e)
        {
            string sampleFile = FindSampleWelcomeFile();
            if (!string.IsNullOrEmpty(sampleFile) && File.Exists(sampleFile))
            {
                OpenMarkdownFile(sampleFile, pushHistory: true);
            }
            else
            {
                LoadBuiltInWelcomeScreen();
            }
        }

        private void BtnNavBack_Click(object sender, RoutedEventArgs e)
        {
            NavigateBack();
        }

        private void BtnNavForward_Click(object sender, RoutedEventArgs e)
        {
            NavigateForward();
        }

        private void NavigateBack()
        {
            if (_backStack.Count == 0)
                return;

            string prev = _backStack.Pop();
            if (!string.IsNullOrEmpty(_currentFilePath))
                _forwardStack.Push(_currentFilePath);

            UpdateNavigationButtons();
            OpenMarkdownFile(prev, pushHistory: false);
        }

        private void NavigateForward()
        {
            if (_forwardStack.Count == 0)
                return;

            string next = _forwardStack.Pop();
            if (!string.IsNullOrEmpty(_currentFilePath))
                _backStack.Push(_currentFilePath);

            UpdateNavigationButtons();
            OpenMarkdownFile(next, pushHistory: false);
        }

        private void UpdateNavigationButtons()
        {
            BtnNavBack.IsEnabled = _backStack.Count > 0;
            BtnNavForward.IsEnabled = _forwardStack.Count > 0;
        }

        private void BtnReload_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
            {
                _currentMarkdownContent = ReadAllTextSmartEncoding(_currentFilePath);
            }
            RenderCurrentMarkdown();
        }

        private void CmbFontFamily_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing)
                return;

            var selected = CmbFontFamily.SelectedItem as FontOptionItem;
            if (selected != null)
            {
                _settings.FontFamily = selected.CssFontFamily;
                _settings.Save();
                ApplyLiveStyleToBrowserOrRender();
            }
        }

        private void BtnFontSmaller_Click(object sender, RoutedEventArgs e)
        {
            ChangeFontSize(-1);
        }

        private void BtnFontLarger_Click(object sender, RoutedEventArgs e)
        {
            ChangeFontSize(+1);
        }

        private void ChangeFontSize(int delta)
        {
            int next = Math.Max(11, Math.Min(34, _settings.FontSizePx + delta));
            if (next != _settings.FontSizePx)
            {
                _settings.FontSizePx = next;
                UpdateFontSizeBadge();
                _settings.Save();
                ApplyLiveStyleToBrowserOrRender();
            }
        }

        private void TglRtl_Click(object sender, RoutedEventArgs e)
        {
            _settings.IsRtl = TglRtl.IsChecked == true;
            TxtDirectionLabel.Text = _settings.IsRtl ? "جهت: راست‌به‌چپ (RTL)" : "جهت: چپ‌به‌راست (LTR)";
            _settings.Save();
            ApplyLiveStyleToBrowserOrRender();
        }

        private void TglPersianDigits_Click(object sender, RoutedEventArgs e)
        {
            _settings.UsePersianDigits = TglPersianDigits.IsChecked == true;
            UpdateFontSizeBadge();
            _settings.Save();
            RenderCurrentMarkdown();
        }

        private void TglDarkTheme_Click(object sender, RoutedEventArgs e)
        {
            _settings.IsDarkTheme = TglDarkTheme.IsChecked == true;
            TxtThemeLabel.Text = _settings.IsDarkTheme ? "☀️ حالت روز" : "🌙 حالت شب";
            _settings.Save();
            ApplyLiveStyleToBrowserOrRender();
        }

        private void TglSidebar_Click(object sender, RoutedEventArgs e)
        {
            _settings.ShowSidebar = TglSidebar.IsChecked == true;
            ApplySidebarVisibility(_settings.ShowSidebar);
            _settings.Save();
        }

        private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
        {
            string entryMdPath = _currentFilePath;

            // If no file is currently open, prompt user once to pick the root/index .md file
            if (string.IsNullOrWhiteSpace(entryMdPath) || !File.Exists(entryMdPath))
            {
                var openDlg = new OpenFileDialog
                {
                    Title = "انتخاب فایل مارک‌داون اصلی (ایندکس) برای ساخت HTML آفلاین",
                    Filter = "Markdown Files (*.md;*.markdown;*.mdown;*.mkd)|*.md;*.markdown;*.mdown;*.mkd|All Files (*.*)|*.*",
                    CheckFileExists = true
                };

                if (openDlg.ShowDialog(this) != true)
                    return;

                OpenMarkdownFile(openDlg.FileName, pushHistory: true);
                entryMdPath = _currentFilePath;
            }

            var exportDialog = new ExportOfflineHtmlDialog(entryMdPath, _settings.UsePersianDigits)
            {
                Owner = this
            };

            if (exportDialog.ShowDialog() != true)
                return;

            try
            {
                var exporter = new OfflineBundleExporter();
                OfflineHtmlBuildResult buildResult = exporter.BuildOfflineHtml(
                    entryMarkdownPath: entryMdPath,
                    discoverMode: exportDialog.SelectedDiscoverMode,
                    usePersianDigits: _settings.UsePersianDigits,
                    customTemplatePath: exportDialog.CustomTemplatePath,
                    explicitOutputPath: null); // Automatically saved next to source .md with same base name!

                string countDisplay = _settings.UsePersianDigits
                    ? PersianDigitsHelper.ToPersianDigitsPlain(buildResult.IncludedFilesCount.ToString())
                    : buildResult.IncludedFilesCount.ToString();

                TxtStatusPath.Text = "ساخته شد: " + buildResult.OutputHtmlPath;

                if (exportDialog.OpenAfterBuild && File.Exists(buildResult.OutputHtmlPath))
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(buildResult.OutputHtmlPath) { UseShellExecute = true });
                    }
                    catch { }
                }
                else
                {
                    MessageBox.Show(
                        string.Format(
                            "فایل HTML آفلاین تک‌فایلی با موفقیت در کنار سورس ساخته شد!\n\nتعداد فایل‌های مارک‌داون تجمیع‌شده: {0}\nمسیر خروجی:\n{1}",
                            countDisplay,
                            buildResult.OutputHtmlPath),
                        "ساخت HTML آفلاین تکمیل شد",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "خطا هنگام ساخت خروجی HTML آفلاین:\n" + ex.Message,
                    "خطا در ساخت HTML آفلاین",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void BtnPrint_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                MarkdownBrowser.InvokeScript("eval", new object[] { "window.print();" });
            }
            catch { }
        }

        private void LstHeadings_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelectionEvents)
                return;

            var item = LstHeadings.SelectedItem as TocEntryViewModel;
            if (item != null && !string.IsNullOrEmpty(item.Id))
            {
                ScrollToHeadingAnchor(item.Id);
            }
        }

        private void LstFolderFiles_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelectionEvents)
                return;

            var item = LstFolderFiles.SelectedItem as FileEntryViewModel;
            if (item != null && File.Exists(item.FullPath) &&
                !string.Equals(item.FullPath, _currentFilePath, StringComparison.OrdinalIgnoreCase))
            {
                OpenMarkdownFile(item.FullPath, pushHistory: true);
            }
        }

        private void LstRecentFiles_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelectionEvents)
                return;

            var item = LstRecentFiles.SelectedItem as FileEntryViewModel;
            if (item != null && File.Exists(item.FullPath))
            {
                OpenMarkdownFile(item.FullPath, pushHistory: true);
            }
        }

        // ==================== DRAG & DROP + KEYBOARD SHORTCUTS ====================
        private void Window_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            var dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped == null || dropped.Length == 0)
                return;

            string first = dropped[0];
            if (Directory.Exists(first))
            {
                PopulateFolderFilesList(first);
                string md = Directory.GetFiles(first, "*.md").FirstOrDefault();
                if (!string.IsNullOrEmpty(md))
                    OpenMarkdownFile(md, pushHistory: true);
            }
            else if (File.Exists(first))
            {
                OpenMarkdownFile(first, pushHistory: true);
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (e.Key == Key.O)
                {
                    BtnOpenFile_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
                else if (e.Key == Key.E)
                {
                    BtnExportHtml_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
                else if (e.Key == Key.P)
                {
                    BtnPrint_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
                else if (e.Key == Key.OemPlus || e.Key == Key.Add)
                {
                    ChangeFontSize(+1);
                    e.Handled = true;
                }
                else if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
                {
                    ChangeFontSize(-1);
                    e.Handled = true;
                }
                else if (e.Key == Key.D0 || e.Key == Key.NumPad0)
                {
                    _settings.FontSizePx = 16;
                    _settings.Save();
                    UpdateFontSizeBadge();
                    ApplyLiveStyleToBrowserOrRender();
                    e.Handled = true;
                }
            }
            else if ((Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
            {
                Key sysKey = (e.Key == Key.System) ? e.SystemKey : e.Key;
                if (sysKey == Key.Right || sysKey == Key.BrowserBack)
                {
                    NavigateBack();
                    e.Handled = true;
                }
                else if (sysKey == Key.Left || sysKey == Key.BrowserForward)
                {
                    NavigateForward();
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.F5)
            {
                BtnReload_Click(this, new RoutedEventArgs());
                e.Handled = true;
            }
        }

        // ==================== BUILT-IN & SAMPLE DOCUMENT HELPERS ====================
        private void LoadBuiltInWelcomeScreen()
        {
            _currentFilePath = null;
            _currentMarkdownContent =
@"# به نمایشگر حرفه‌ای مارک‌داون (MD Viewer) خوش آمدید!

این نرم‌افزار ویژه ویندوز بر پایه **.NET Framework 4.5** طراحی شده تا فایل‌های مارک‌داون (`.md`) فارسی و دوزبانه را با زیباترین صفحه‌آرایی وب، چیدمان پیش‌فرض **راست‌به‌چپ (RTL)** و فونت توکار **Vazirmatn با اعداد فارسی (۱۲۳۴۵۶۷۸۹۰)** نمایش دهد.

> [!TIP]
> همین حالا می‌توانید هر فایل `.md` را با کشیدن و رها کردن (**Drag & Drop**) به داخل این پنجره بیندازید یا با کلید <kbd>Ctrl</kbd> + <kbd>O</kbd> باز کنید!

## جدول نمونه با اعداد فارسی و تراز ستون‌ها

| ردیف | قابلیت کلیدی | وضعیت پشتیبانی | میانبر صفحه‌کلید | امتیاز |
| :---: | :--- | :---: | :---: | :---: |
| 1 | پشتیبانی کامل از جداول پیشرفته GFM | فعال ✓ | خودکار | 100% |
| 2 | پیمایش مستقیم لینک به فایل‌های `.md` دیگر | فعال ✓ | `Alt + Right / Left` | 100% |
| 3 | فونت پیش‌فرض **وزیرمتن (Vazirmatn FD)** با اعداد فارسی | فعال ✓ | قابل تغییر از نوار ابزار | 100% |
| 4 | بزرگ‌نمایی، حالت شب و خروجی مستقل وب | فعال ✓ | `Ctrl + +` / `Ctrl + -` | 100% |

## نمونه قطعه کد (با جهت خودکار چپ‌به‌راست)

```csharp
// در بلوک‌های کد، ارقام انگلیسی و جهت چپ‌به‌راست حفظ می‌شوند
public void OpenLinkedDoc(string relativePath)
{
    int version = 45; // .NET Framework 4.5
    Console.WriteLine(""Opening Markdown: "" + relativePath);
}
```
";
            RenderCurrentMarkdown();
        }

        private static string GetApplicationBaseDirectory()
        {
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        private static string GetBundledFontsDirectory()
        {
            string baseDir = GetApplicationBaseDirectory();
            string candidate1 = Path.Combine(baseDir, "Assets", "Fonts");
            if (Directory.Exists(candidate1))
                return candidate1;

            // Helpful when running directly from bin\Debug or bin\Release during development
            string candidate2 = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "Assets", "Fonts"));
            if (Directory.Exists(candidate2))
                return candidate2;

            return candidate1;
        }

        private static string FindSampleWelcomeFile()
        {
            string baseDir = GetApplicationBaseDirectory();
            string[] candidates =
            {
                Path.Combine(baseDir, "Samples", "راهنمای-اصلی.md"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Samples", "راهنمای-اصلی.md")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "Samples", "راهنمای-اصلی.md"))
            };

            return candidates.FirstOrDefault(File.Exists);
        }

        private static int CountWords(string s)
        {
            if (string.IsNullOrWhiteSpace(s))
                return 0;
            return s.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }
    }
}
