using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace MdViewer.Core
{
    /// <summary>
    /// COM-visible bridge exposed as window.external inside the WPF WebBrowser control.
    /// Enables reliable handling of relative .md links, #anchor fragments, external URLs,
    /// and clipboard copy operations without browser security prompts.
    /// </summary>
    [ComVisible(true)]
    public sealed class BrowserScriptBridge
    {
        private readonly Func<string, bool> _onLinkClicked;

        public BrowserScriptBridge(Func<string, bool> onLinkClicked)
        {
            _onLinkClicked = onLinkClicked;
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
