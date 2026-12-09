using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using MdViewer.Core;
using Microsoft.Win32;

namespace MdViewer
{
    public partial class ExportOfflineHtmlDialog : Window
    {
        private readonly string _entryMarkdownPath;
        private readonly bool _usePersianDigits;
        private readonly bool _isLoaded;

        public MarkdownDiscoverMode SelectedDiscoverMode { get; private set; }
        public string CustomTemplatePath { get; private set; }
        public bool OpenAfterBuild { get; private set; }

        public ExportOfflineHtmlDialog(string entryMarkdownPath, bool usePersianDigits)
        {
            InitializeComponent();

            _entryMarkdownPath = Path.GetFullPath(entryMarkdownPath);
            _usePersianDigits = usePersianDigits;
            SelectedDiscoverMode = MarkdownDiscoverMode.All;

            TxtSourceFile.Text = _entryMarkdownPath;
            TxtOutputFile.Text = OfflineBundleExporter.GetDefaultOutputHtmlPath(_entryMarkdownPath);
            TxtCustomTemplate.Text = OfflineBundleExporter.ResolveDefaultTemplatePath();

            _isLoaded = true;
            UpdateDiscoveredCountPreview();
        }

        private MarkdownDiscoverMode GetCurrentModeFromUi()
        {
            if (RbDiscoverSingle.IsChecked == true)
                return MarkdownDiscoverMode.Single;
            if (RbDiscoverSameDir.IsChecked == true)
                return MarkdownDiscoverMode.SameDir;
            return MarkdownDiscoverMode.All;
        }

        private void DiscoverOption_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isLoaded)
                return;

            UpdateDiscoveredCountPreview();
        }

        private void UpdateDiscoveredCountPreview()
        {
            try
            {
                MarkdownDiscoverMode mode = GetCurrentModeFromUi();
                List<string> discovered = OfflineBundleExporter.DiscoverMarkdownFiles(_entryMarkdownPath, mode);
                string msg = string.Format("✓ تعداد اسناد آماده تجمیع در خروجی تک‌فایلی: {0} فایل مارک‌داون", discovered.Count);
                TxtPreviewCount.Text = _usePersianDigits
                    ? PersianDigitsHelper.ToPersianDigitsPlain(msg)
                    : msg;
            }
            catch
            {
                TxtPreviewCount.Text = "آماده ساخت HTML آفلاین";
            }
        }

        private void BtnBrowseTemplate_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "انتخاب فایل قالب HTML سفارشی",
                Filter = "HTML Template (*.html;*.htm)|*.html;*.htm|All Files (*.*)|*.*",
                CheckFileExists = true
            };

            if (!string.IsNullOrWhiteSpace(TxtCustomTemplate.Text) && File.Exists(TxtCustomTemplate.Text))
            {
                dlg.InitialDirectory = Path.GetDirectoryName(TxtCustomTemplate.Text);
                dlg.FileName = Path.GetFileName(TxtCustomTemplate.Text);
            }

            if (dlg.ShowDialog(this) == true)
            {
                TxtCustomTemplate.Text = dlg.FileName;
            }
        }

        private void BtnBuild_Click(object sender, RoutedEventArgs e)
        {
            SelectedDiscoverMode = GetCurrentModeFromUi();
            CustomTemplatePath = string.IsNullOrWhiteSpace(TxtCustomTemplate.Text)
                ? null
                : TxtCustomTemplate.Text.Trim();

            if (!string.IsNullOrEmpty(CustomTemplatePath) && !File.Exists(CustomTemplatePath))
            {
                MessageBox.Show(
                    "فایل قالب انتخاب‌شده یافت نشد:\n" + CustomTemplatePath,
                    "قالب نامعتبر",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            OpenAfterBuild = ChkOpenAfterBuild.IsChecked == true;
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
