using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace MdViewer.Core
{
    /// <summary>
    /// COM-visible bridge exposed as window.external inside the WPF WebBrowser control.
    /// Enables reliable handling of relative .md links, #anchor fragments, external URLs,
    /// clipboard copy operations, and synchronizing the toolbar's dark/light toggle when the
    /// user clicks the built-in #themeBtn rendered by template.html.
    /// </summary>
    [ComVisible(true)]
    public sealed class BrowserScriptBridge
    {
        private readonly Func<string, bool> _onLinkClicked;
        private readonly Action<bool> _onThemeChanged;

        public BrowserScriptBridge(Func<string, bool> onLinkClicked)
            : this(onLinkClicked, null)
        {
        }

        public BrowserScriptBridge(Func<string, bool> onLinkClicked, Action<bool> onThemeChanged)
        {
            _onLinkClicked = onLinkClicked;
            _onThemeChanged = onThemeChanged;
        }

        public bool HandleLinkClick(string rawHref)
        {
            if (string.IsNullOrWhiteSpace(rawHref))
                return false;

            if (_onLinkClicked != null)
            {
                return _onLinkClicked(rawHref);
            }
            return false;
        }

        public void NotifyThemeChanged(bool isDark)
        {
            if (_onThemeChanged != null)
            {
                try
                {
                    _onThemeChanged(isDark);
                }
                catch
                {
                    // Theme sync is best-effort; never break the WebBrowser host
                }
            }
        }

        public void CopyText(string text)
        {
            try
            {
                if (!string.IsNullOrEmpty(text))
                {
                    Clipboard.SetText(text);
                }
            }
            catch
            {
                // Ignore clipboard contention
            }
        }
    }
}
