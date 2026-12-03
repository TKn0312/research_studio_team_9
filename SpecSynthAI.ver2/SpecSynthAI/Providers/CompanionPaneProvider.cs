using Autodesk.Revit.UI;

using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

using SpecSynthAI.Services;
using SpecSynthAI.UI;

using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace SpecSynthAI
{
    /// <summary>
    /// Dockable pane that shows the team's Streamlit "Technical Companion" (companion_app.py, unchanged) inside Revit,
    /// in WebView2 (supplied by Revit 2027). View-only: it reads the catalogue / cluster / staging databases and does not
    /// see or change the Revit model. The app is started on 127.0.0.1:8501 when the pane is first shown.
    /// Same approach as the ver4 Hub pane.
    /// </summary>
    public class CompanionPaneProvider : IDockablePaneProvider
    {
        public static readonly DockablePaneId PaneId =
            new DockablePaneId(new Guid("6E0B8C4D-2F1A-4B7E-9C35-8A1D0F6B52E7"));

        private readonly CompanionPane _pane = new();

        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = _pane;
            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Right,
                MinimumWidth = 420
            };
            data.VisibleByDefault = false;
        }
    }

    public class CompanionPane : Grid
    {
        private readonly StackPanel _statusBox = new() { Margin = new Thickness(18) };
        private readonly TextBlock _status = new()
        {
            Text = "Loading the SpecSynth.AI companion…", TextWrapping = TextWrapping.Wrap,
            Foreground = SpecSynthTheme.Ink, FontSize = 12.5
        };
        private WebView2? _web;
        private bool _started, _busy;

        public CompanionPane()
        {
            Background = SpecSynthTheme.Ground;
            var eyebrow = new TextBlock
            {
                Text = "TECHNICAL COMPANION", FontFamily = SpecSynthTheme.Mono, FontSize = 10.5,
                Foreground = SpecSynthTheme.Muted, Margin = new Thickness(0, 0, 0, 8)
            };
            _statusBox.Children.Add(eyebrow);
            _statusBox.Children.Add(_status);
            var hint = new TextBlock
            {
                Text = "The team's catalogue viewer: cluster map (UMAP / t-SNE / PCA), Pareto, database. " +
                       "It reads the catalogue only; it does not see your Revit model or the Assistant's results.",
                TextWrapping = TextWrapping.Wrap, Foreground = SpecSynthTheme.TextEyebrow, FontSize = 11, Margin = new Thickness(0, 10, 0, 0)
            };
            _statusBox.Children.Add(hint);
            var links = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 12, 0, 0) };
            var retry = new Hyperlink(new Run("Try again")) { Foreground = SpecSynthTheme.Accent };
            retry.Click += (_, _) => Start();
            var browser = new Hyperlink(new Run("Open in browser ↗")) { Foreground = SpecSynthTheme.Accent };
            browser.Click += (_, _) => CompanionLauncher.OpenInBrowser();
            links.Inlines.Add(retry);
            links.Inlines.Add(new Run("     "));
            links.Inlines.Add(browser);
            _statusBox.Children.Add(links);
            Children.Add(_statusBox);

            Loaded += (_, _) => { if (!_started) { _started = true; Start(); } };
        }

        private async void Start()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                _status.Text = "Checking the companion app…";
                _status.Foreground = SpecSynthTheme.Ink;
                string problem = await CompanionLauncher.EnsureRunningAsync(TimeSpan.FromSeconds(90),
                    msg => Dispatcher.Invoke(() => _status.Text = msg));
                if (problem != "") { ShowError(problem); return; }

                if (_web == null)
                {
                    // WebView2's default data folder is next to Revit.exe (Program Files, read-only).
                    string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "SpecSynthAI", "ver2_Companion_WebView2");
                    Directory.CreateDirectory(dataDir);
                    CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, dataDir);
                    _web = new WebView2 { Visibility = Visibility.Hidden };
                    Children.Add(_web);
                    await _web.EnsureCoreWebView2Async(env);

                    // Links to other sites open in the normal browser, not inside Revit.
                    _web.CoreWebView2.NewWindowRequested += (_, a) => { a.Handled = true; OpenExternal(a.Uri); };
                    _web.CoreWebView2.NavigationStarting += (_, a) =>
                    {
                        if (Uri.TryCreate(a.Uri, UriKind.Absolute, out Uri? u) && (u.Scheme == "http" || u.Scheme == "https") &&
                            !(u.Host == "127.0.0.1" && u.Port == CompanionLauncher.Port))
                        {
                            a.Cancel = true;
                            OpenExternal(a.Uri);
                        }
                    };
                    _web.CoreWebView2.NavigationCompleted += (_, a) =>
                    {
                        if (a.IsSuccess) { _web.Visibility = Visibility.Visible; _statusBox.Visibility = Visibility.Collapsed; }
                        else ShowError($"The companion page did not load ({a.WebErrorStatus}).");
                    };
                }
                _status.Text = "Opening the companion…";
                _web.CoreWebView2.Navigate(CompanionLauncher.Url);
            }
            catch (Exception ex)
            {
                ShowError($"The companion could not open inside Revit ({ex.GetType().Name}: {ex.Message}). Use “Open in browser” instead.");
            }
            finally { _busy = false; }
        }

        private void ShowError(string text)
        {
            if (_web != null) _web.Visibility = Visibility.Hidden;
            _statusBox.Visibility = Visibility.Visible;
            _status.Text = text;
            _status.Foreground = SpecSynthTheme.Amber;
        }

        private static void OpenExternal(string uri)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); }
            catch { /* ignore */ }
        }
    }
}
