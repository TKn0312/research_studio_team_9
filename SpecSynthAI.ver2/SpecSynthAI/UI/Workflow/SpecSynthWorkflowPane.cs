using ExternalEvent = Autodesk.Revit.UI.ExternalEvent;

using Microsoft.Win32;

using SpecSynthAI.Events;
using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// ver2 AI Assistant as an architect's journey, one screen per step:
    /// 1 Ask (natural language) → 2 Results (cards with layer thumbnails, or a cluster map) → 3 Assembly (section,
    /// layers, value tiles, General / Thermal / Source / BIM) → 4 Model (PASS / FAIL / CANNOT VERIFY) → 5 Optimise
    /// → 6 Project (Project Insights, read-only overview of all walls; SpecSynthWorkflowPane.Project.cs).
    /// Uses the team backend unchanged (/api/query, /api/assemblies, /api/clusters) plus ver2's /api/last-query.
    /// Nothing is drawn in Revit: "Link" only writes text type parameters (asks first).
    /// </summary>
    public partial class SpecSynthWorkflowPane : UserControl
    {
        private enum Step { Ask, Results, Assembly, Model, Optimise, Project }

        private readonly QueryModelCheckEventHandler _handler = new();
        private readonly ExternalEvent? _event;   // null only outside Revit (design preview)

        private readonly TextBlock _live = new() { FontFamily = SpecSynthTheme.Mono, FontSize = 10, Text = "● checking…", Foreground = SpecSynthTheme.Muted };
        private readonly Grid _stepper = new() { Margin = new Thickness(14, 12, 14, 4) };
        private readonly Dictionary<Step, ScrollViewer> _views = new();
        private readonly Dictionary<Step, (Border Dot, TextBlock Label)> _stepParts = new();
        private Step _current = Step.Ask;

        // state
        private AiQueryResponse? _response;
        private LastQuery? _lastQuery;
        private AiAssemblyMatch? _selected;
        private string _sort = "match";
        private bool _mapMode;
        private string _mapKind = "Clusters";
        private string _clusterView = "PCA";   // cluster map view: PCA (default) / UMAP / t-SNE
        private bool _backendOk;

        // Ask
        private readonly TextBox _queryBox;
        private readonly TextBlock _thinking;
        private readonly Border _offline;
        private readonly DispatcherTimer _dots = new() { Interval = TimeSpan.FromMilliseconds(400) };

        // Results / Assembly / Model / Optimise bodies (rebuilt on navigation)
        private readonly StackPanel _resultsBody = new() { Margin = new Thickness(14, 6, 14, 14) };
        private readonly StackPanel _assemblyBody = new() { Margin = new Thickness(14, 6, 14, 14) };
        private readonly StackPanel _optimiseBody = new() { Margin = new Thickness(14, 6, 14, 14) };
        private readonly QueryModelCheckPanel _check;
        private readonly TextBlock _modelQuery = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = SpecSynthTheme.Muted, Margin = new Thickness(0, 0, 0, 10) };
        private string _assemblyTab = "General";

        public SpecSynthWorkflowPane()
        {
            try { _event = ExternalEvent.Create(_handler); } catch { _event = null; }
            MinWidth = 300;
            Background = SpecSynthTheme.Ground;
            FontFamily = SpecSynthTheme.Sans;

            var root = new DockPanel { LastChildFill = true };

            var header = SpecSynthTheme.CreateBrandHeader("ASSISTANT", "From a design question to an evidence-based wall", _live);
            header.Padding = new Thickness(14, 11, 14, 11);
            // 2026-12-15 (user sketch: "same shape box" as Light / Dark): rounded 8, padding 10 × 3, at least 52 wide
            ((Border)_live.Parent).CornerRadius = new CornerRadius(8);
            ((Border)_live.Parent).Padding = new Thickness(10, 3, 10, 3);
            ((Border)_live.Parent).MinWidth = 52;
            _live.HorizontalAlignment = HorizontalAlignment.Center;
            _live.FontFamily = SpecSynthTheme.Sans;
            ((Border)_live.Parent).Cursor = Cursors.Hand;
            ((Border)_live.Parent).ToolTip = "AI backend status. Click to check again (starts the backend when it is offline).";
            ((Border)_live.Parent).MouseLeftButtonUp += async (_, _) => await LiveBadgeClickAsync();
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // Background: LIGHT / DARK switch below the title bar, right edge in line with the status pill's text
            // (header padding 14 + pill border 1 + pill padding 8).
            var themeSwitch = SpecSynthTheme.CreateThemeSwitch(23);
            // 2026-12-15 (user: "Place 'Material Importer' inside the SpecSynth.AI assistant … left top corner above 'Project
            // requirement/building code', and should align with 'Background' button" + "SynthIA … could appear as an icon and
            // when user click it it could open a chat"): left of the Light / Dark row, the same pill shape; both open the
            // Material Importer (the ribbon command), the icon with SynthIA's chat ready.
            var topRow = new Grid();
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 6, 0, 0) };
            tools.Children.Add(PillButton("Material Importer", "Open the Material Importer (product library, import materials into Revit).", () => RunRibbonTool("Project", "MaterialImporter")));
            var synthia = SynthIAIcon();
            synthia.Margin = new Thickness(6, 0, 0, 0);
            tools.Children.Add(synthia);
            topRow.Children.Add(tools);
            topRow.Children.Add(themeSwitch);
            DockPanel.SetDock(topRow, Dock.Top);
            root.Children.Add(topRow);

            BuildStepper();
            DockPanel.SetDock(_stepper, Dock.Top);
            root.Children.Add(_stepper);
            BuildStageChrome(root);   // 3-stage architect workflow (SpecSynthWorkflowPane.Stages.cs)

            var host = new Grid();
            root.Children.Add(host);

            // ---- 1 Ask
            var ask = new StackPanel { Margin = new Thickness(14, 10, 14, 14) };
            ask.Children.Add(SpecSynthTheme.Heading("What wall do", "you need?", 21));
            ask.Children.Add(new TextBlock
            {
                Text = "Describe it like you would to a colleague: performance, thickness, fire, acoustics.",
                Foreground = SpecSynthTheme.Muted, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12)
            });

            _queryBox = new TextBox
            {
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 74, MaxHeight = 160,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = SpecSynthTheme.Ink, CaretBrush = SpecSynthTheme.Ink, FontSize = 13, Padding = new Thickness(2, 2, 40, 2)
            };
            var placeholder = new TextBlock
            {
                Text = "e.g. External wall for Barcelona, U-value ≤ 0.25 W/m²K, under 300 mm",
                Foreground = SpecSynthTheme.TextEyebrow, FontSize = 13, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false,
                Margin = new Thickness(4, 2, 40, 0)
            };
            _queryBox.TextChanged += (_, _) => placeholder.Visibility = _queryBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _queryBox.PreviewKeyDown += async (_, e) =>
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                {
                    e.Handled = true;
                    await SearchAsync();
                }
            };
            var send = new Button
            {
                Content = "➤", Width = 32, Height = 32, FontSize = 13, Foreground = Brushes.White, Background = SpecSynthTheme.Blue,
                BorderThickness = new Thickness(0), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom, ToolTip = "Search the catalogue (Enter). Shift+Enter = new line."
            };
            send.Template = RoundButton();
            send.Click += async (_, _) => await SearchAsync();
            var inputGrid = new Grid();
            inputGrid.Children.Add(_queryBox);
            inputGrid.Children.Add(placeholder);
            inputGrid.Children.Add(send);
            ask.Children.Add(new Border
            {
                Child = inputGrid, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 9, 8, 8)
            });

            _thinking = new TextBlock { Foreground = SpecSynthTheme.Accent, FontSize = 12, Margin = new Thickness(2, 10, 0, 0), Visibility = Visibility.Collapsed };
            ask.Children.Add(_thinking);
            _dots.Tick += (_, _) =>
            {
                string t = _thinking.Text;
                _thinking.Text = t.EndsWith("…...", StringComparison.Ordinal) ? t.Replace("…...", "…") : t + ".";
            };

            _offline = OfflineCard();
            ask.Children.Add(_offline);

            var tryLabel = LayerVisuals.Tiny("TRY", SpecSynthTheme.Muted);
            tryLabel.Margin = new Thickness(0, 16, 0, 6);
            ask.Children.Add(tryLabel);
            foreach (string example in new[]
                     {
                         "External wall U-value below 0.25 under 300 mm",
                         "1 hour fire-rated partition under 150 mm with TLD >= 56",
                         "Acoustic partition with TLD above 50 dB",
                         "Slim fire wall under 120 mm"
                     })
                ask.Children.Add(ExampleChip(example));

            ask.Children.Add(PdfSection());
            AddView(host, Step.Ask, ask);

            // ---- 2 Results, 3 Assembly
            AddView(host, Step.Results, _resultsBody);
            AddView(host, Step.Assembly, _assemblyBody);

            // ---- 4 Model
            _check = new QueryModelCheckPanel(_handler, _event);
            _check.Checked += (p, f, c) => SetBadge(Step.Model, f > 0 ? SpecSynthTheme.Red : c > 0 ? SpecSynthTheme.CannotVerify : SpecSynthTheme.Teal);
            var model = new StackPanel { Margin = new Thickness(14, 10, 14, 14) };
            model.Children.Add(SpecSynthTheme.Heading("Check the", "model", 19));
            model.Children.Add(_modelRequirements);
            model.Children.Add(_modelQuery);
            _check.LimitsProvider = CurrentLimitsAsync;
            model.Children.Add(_check);
            AddView(host, Step.Model, model);

            // ---- 5 Optimise
            AddView(host, Step.Optimise, _optimiseBody);

            // ---- 6 Project (SpecSynthWorkflowPane.Project.cs)
            AddView(host, Step.Project, _projectBody);
            AddStageViews(host);

            // 2026-12-09 (look): everything 10 % larger, in proportion, so the text is easier to read
            root.LayoutTransform = new ScaleTransform(UiScale, UiScale);
            Content = root;
            if (_classicMode) Show(Step.Ask);
            else ShowStage(Stage.Project);
            RenderResults();
            RenderAssembly();
            RenderOptimise();
            RenderProject();
            Loaded += async (_, _) => { AutoReadProject(); await RefreshBackendAsync(); };
        }

        // ================================================================ stepper

        private static readonly (Step Step, string Label)[] Steps =
        {
            (Step.Ask, "Ask"), (Step.Results, "Results"), (Step.Assembly, "Assembly"), (Step.Model, "Model"), (Step.Optimise, "Optimise"), (Step.Project, "Project")
        };

        private void BuildStepper()
        {
            var line = new Border { Height = 1, Background = SpecSynthTheme.BorderStrong, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(28, 12, 28, 0) };
            Grid.SetColumnSpan(line, Steps.Length);
            _stepper.Children.Add(line);
            for (int i = 0; i < Steps.Length; i++)
            {
                _stepper.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var (step, label) = Steps[i];
                var dot = new Border
                {
                    Width = 25, Height = 25, CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1.5),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = (i + 1).ToString(CultureInfo.InvariantCulture), FontWeight = FontWeights.Bold, FontSize = 11.5,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                    }
                };
                var text = new TextBlock { Text = label, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
                var sp = new StackPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent };
                sp.Children.Add(dot);
                sp.Children.Add(text);
                sp.MouseLeftButtonUp += (_, _) => Navigate(step);
                Grid.SetColumn(sp, i);
                _stepper.Children.Add(sp);
                _stepParts[step] = (dot, text);
            }
        }

        private bool Available(Step s) => s switch
        {
            Step.Ask => true,
            Step.Results => _response != null,
            Step.Assembly => _selected != null,
            _ => true
        };

        private void PaintStepper()
        {
            foreach (var (step, (dot, label)) in _stepParts)
            {
                bool on = step == _current, ok = Available(step);
                var num = (TextBlock)dot.Child;
                Brush? badge = dot.Tag as Brush;
                dot.Background = on ? SpecSynthTheme.Blue : SpecSynthTheme.Ground;
                dot.BorderBrush = on ? SpecSynthTheme.Blue : badge ?? (ok ? SpecSynthTheme.Accent : SpecSynthTheme.BorderStrong);
                num.Foreground = on ? Brushes.White : ok ? SpecSynthTheme.Ink : SpecSynthTheme.TextEyebrow;
                label.Foreground = on ? SpecSynthTheme.Ink : ok ? SpecSynthTheme.Muted : SpecSynthTheme.TextEyebrow;
                label.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                ((FrameworkElement)dot.Parent).ToolTip = ok ? null : step == Step.Results ? "Ask a question first" : "Open an assembly from the results first";
            }
        }

        /// <summary>Colour ring on a step (e.g. Model red when a wall type FAILs).</summary>
        private void SetBadge(Step s, Brush colour)
        {
            _stepParts[s].Dot.Tag = colour;
            PaintStepper();
        }

        private void Navigate(Step s)
        {
            if (!Available(s)) return;
            if (s == Step.Model) RenderModelRequirements();
            if (s == Step.Optimise) RenderOptimise();
            if (s == Step.Project) RenderProject();
            Show(s);
        }

        private void Show(Step s)
        {
            if (!_classicMode) SetClassic(true, show: false);   // a classic page was asked for: show the 6-step view
            _current = s;
            foreach (ScrollViewer v in _stageViews.Values) v.Visibility = Visibility.Collapsed;
            foreach (var (step, view) in _views) view.Visibility = step == s ? Visibility.Visible : Visibility.Collapsed;
            _views[s].ScrollToTop();
            PaintStepper();
        }

        private void AddView(Grid host, Step s, UIElement content)
        {
            var sv = new ScrollViewer
            {
                Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Visibility = Visibility.Collapsed
            };
            _views[s] = sv;
            host.Children.Add(sv);
        }

        // ================================================================ backend status

        private async Task RefreshBackendAsync()
        {
            SetLiveBadge("● checking…", null);
            var (ok, _) = await AiBackendClient.CheckHealthAsync();
            _backendOk = ok;
            SetLiveBadge(ok ? "● live" : "○ offline", ok);
            _offline.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
        }

        private bool _badgeStarting;

        /// <summary>Size of the pane and the Fix window (1.0 = the size before 2026-12-09).</summary>
        internal const double UiScale = 1.1;

        // 2026-12-14 (user: "change the green hatch color for 'live' to blue"): brand blue (was green #1FA36B); name kept
        private static Brush LiveGreen => SpecSynthTheme.Blue;

        /// <summary>
        /// Status badge look (2026-12-09): the whole badge is filled, green when live and red when offline,
        /// with bold white text; neutral while checking / starting. Text and behaviour are unchanged.
        /// </summary>
        private void SetLiveBadge(string text, bool? live)
        {
            _live.Text = text.ToUpperInvariant();   // 2026-12-15 (user sketch: "change to capital"): ● LIVE / ○ OFFLINE / ● CHECKING…
            Border? pill = _live.Parent as Border;
            if (live is bool on)
            {
                Brush fill = on ? LiveGreen : SpecSynthTheme.Red;
                _live.Foreground = Brushes.White;
                _live.FontWeight = FontWeights.Bold;
                if (pill != null) { pill.Background = fill; pill.BorderBrush = fill; }
            }
            else
            {
                _live.Foreground = SpecSynthTheme.Muted;
                _live.FontWeight = FontWeights.Normal;
                if (pill != null) { pill.Background = SpecSynthTheme.BgInput; pill.BorderBrush = SpecSynthTheme.Line; }
            }
        }

        /// <summary>
        /// Status badge click: check again; when still offline, start the backend (same launcher as the
        /// "Start AI backend" button) and keep checking every 2 s for up to 30 s until it is live.
        /// </summary>
        private async Task LiveBadgeClickAsync()
        {
            if (_badgeStarting) return;
            _badgeStarting = true;
            try
            {
                await RefreshBackendAsync();
                if (_backendOk) return;
                bool launched = AiBackendClient.TryLaunchLocalBackend(out string msg);
                SetLiveBadge(launched ? "● starting…" : "○ launch failed", launched ? null : false);
                if (!launched) { MessageBox.Show(msg, "SpecSynth.AI"); return; }
                for (int i = 0; i < 15 && !_backendOk; i++) { await Task.Delay(2000); await RefreshBackendAsync(); }
            }
            finally { _badgeStarting = false; }
        }

        private Border OfflineCard()
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "The AI backend is not running.", Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, FontSize = 12 });
            sp.Children.Add(new TextBlock { Text = "It searches the catalogue. Start it once per session (about 10 s).", Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 8) });
            var start = SpecSynthTheme.CreatePrimaryButton("Start AI backend");
            start.HorizontalAlignment = HorizontalAlignment.Left;
            start.Click += async (_, _) =>
            {
                start.IsEnabled = false;
                bool launched = AiBackendClient.TryLaunchLocalBackend(out string msg);
                SetLiveBadge(launched ? "● starting…" : "○ launch failed", launched ? null : false);
                if (!launched) { MessageBox.Show(msg, "SpecSynth.AI"); start.IsEnabled = true; return; }
                for (int i = 0; i < 15 && !_backendOk; i++) { await Task.Delay(2000); await RefreshBackendAsync(); }
                start.IsEnabled = true;
            };
            sp.Children.Add(start);
            return new Border
            {
                Child = sp, Background = SpecSynthTheme.CvBg, BorderBrush = SpecSynthTheme.CvBorder, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 12, 0, 0),
                Visibility = Visibility.Collapsed
            };
        }

        // ================================================================ 1 ask

        private UIElement ExampleChip(string text)
        {
            var chip = new Border
            {
                Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5),
                Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "↗  " + text, Foreground = SpecSynthTheme.Ink, FontSize = 11.5, TextWrapping = TextWrapping.Wrap }
            };
            chip.MouseEnter += (_, _) => chip.BorderBrush = SpecSynthTheme.Blue;
            chip.MouseLeave += (_, _) => chip.BorderBrush = SpecSynthTheme.Line;
            chip.MouseLeftButtonUp += async (_, _) => { _queryBox.Text = text; await SearchAsync(); };
            return chip;
        }

        private async Task SearchAsync()
        {
            string q = _queryBox.Text.Trim();
            if (q.Length == 0) { _queryBox.Focus(); return; }

            _thinking.Text = "Understanding your request…";
            _thinking.Foreground = SpecSynthTheme.Accent;
            _thinking.Visibility = Visibility.Visible;
            _dots.Start();
            try
            {
                _response = await AiBackendClient.QueryAsync(q);
                var (last, _) = await LastQueryClient.GetAsync();
                _lastQuery = last;
                _selected = null;
                _sort = "match";
                _mapMode = false;
                _stepParts[Step.Model].Dot.Tag = null;
                _thinking.Visibility = Visibility.Collapsed;
                RenderResults();
                RenderAssembly();
                Show(Step.Results);
                _ = LoadThumbnailsAsync();
            }
            catch (Exception ex)
            {
                _thinking.Text = ex is System.Net.Http.HttpRequestException or TaskCanceledException
                    ? "Can't reach the AI backend. Start it below, then try again."
                    : "Search failed: " + ex.Message;
                _thinking.Foreground = SpecSynthTheme.Red;
                await RefreshBackendAsync();
            }
            finally
            {
                _dots.Stop();
            }
        }

        private UIElement PdfSection()
        {
            var body = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            body.Children.Add(new TextBlock
            {
                Text = "Extracts a product from a manufacturer PDF into the catalogue staging area (needs a Gemini API key).",
                Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
            });
            var key = new PasswordBox { Background = SpecSynthTheme.BgInput, Foreground = SpecSynthTheme.Ink, BorderBrush = SpecSynthTheme.BorderStrong, Padding = new Thickness(6, 4, 6, 4), ToolTip = "Gemini API key (kept only while Revit is open)" };
            body.Children.Add(key);
            var result = new TextBlock { Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            var pick = SpecSynthTheme.CreateSecondaryButton("Choose PDF…");
            pick.HorizontalAlignment = HorizontalAlignment.Left;
            pick.Margin = new Thickness(0, 6, 0, 0);
            pick.Click += async (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(key.Password)) { result.Text = "Paste your Gemini API key first."; result.Foreground = SpecSynthTheme.Amber; return; }
                var dlg = new OpenFileDialog { Filter = "PDF files (*.pdf)|*.pdf", Title = "Manufacturer cutsheet" };
                if (dlg.ShowDialog() != true) return;
                pick.IsEnabled = false;
                result.Text = "Reading the PDF…";
                result.Foreground = SpecSynthTheme.Muted;
                try
                {
                    AiPdfExtractionResponse r = await AiBackendClient.IngestPdfAsync(dlg.FileName, key.Password);
                    result.Text = $"Staged {r.ProductName} ({r.Manufacturer}) · {r.Category} · status {r.VerificationStatus}. " +
                                  "It is not in search results until it is reviewed.";
                    result.Foreground = SpecSynthTheme.Teal;
                }
                catch (Exception ex)
                {
                    result.Text = "Extraction failed: " + ex.Message;
                    result.Foreground = SpecSynthTheme.Red;
                }
                finally { pick.IsEnabled = true; }
            };
            body.Children.Add(pick);
            body.Children.Add(result);

            return new Expander
            {
                Header = new TextBlock { Text = "＋  Add a product from a PDF cutsheet", Foreground = SpecSynthTheme.Muted, FontSize = 11.5 },
                Content = body, Margin = new Thickness(0, 16, 0, 0), Foreground = SpecSynthTheme.Muted
            };
        }

        // ================================================================ 2 results

        private void RenderResults()
        {
            _resultsBody.Children.Clear();
            if (_response == null) return;

            _resultsBody.Children.Add(UnderstoodRow());

            var head = new Grid { Margin = new Thickness(0, 12, 0, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var count = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink, VerticalAlignment = VerticalAlignment.Center };
            count.Inlines.Add(new Run(_response.Assemblies.Count.ToString(CultureInfo.InvariantCulture)) { Foreground = SpecSynthTheme.Accent });
            count.Inlines.Add(new Run(_response.Assemblies.Count == 1 ? " matching wall" : " matching walls"));
            head.Children.Add(count);
            var toggle = Segmented(new[] { "List", "Map" }, _mapMode ? "Map" : "List", v => { _mapMode = v == "Map"; RenderResults(); });
            Grid.SetColumn(toggle, 1);
            head.Children.Add(toggle);
            _resultsBody.Children.Add(head);

            if (_response.Assemblies.Count == 0)
            {
                _resultsBody.Children.Add(Note("No catalogue wall meets all of these limits. Try relaxing one (for example a thicker wall).", SpecSynthTheme.Amber));
                _resultsBody.Children.Add(WebSearchCard());   // SpecSynthWorkflowPane.Web.cs
                AddAnswer();
                return;
            }

            if (_mapMode)
            {
                _resultsBody.Children.Add(Segmented(new[] { "Clusters", "Thickness × U" }, _mapKind, v => { _mapKind = v; RenderResults(); }, stretch: true));
                _resultsBody.Children.Add(_mapKind == "Clusters" ? PcaCard() : MapCard());
                AddAnswer();
                return;
            }

            var sort = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            sort.Children.Add(LayerVisuals.Tiny("SORT  "));
            foreach (var (key, label) in new[] { ("match", "Best match"), ("u", "Lowest U"), ("thin", "Thinnest") })
                sort.Children.Add(Chip(label, _sort == key, () => { _sort = key; RenderResults(); }));
            _resultsBody.Children.Add(sort);

            IEnumerable<AiAssemblyMatch> items = _sort switch
            {
                "u" => _response.Assemblies.OrderBy(a => a.UValue ?? double.MaxValue),
                "thin" => _response.Assemblies.OrderBy(a => a.TotalThicknessMm ?? double.MaxValue),
                _ => _response.Assemblies
            };
            foreach (AiAssemblyMatch a in items) _resultsBody.Children.Add(ResultCard(a));

            _resultsBody.Children.Add(EvidenceLegend());
            _resultsBody.Children.Add(WebSearchCard());   // SpecSynthWorkflowPane.Web.cs
            AddAnswer();
        }

        private void AddAnswer()
        {
            if (_response == null || string.IsNullOrWhiteSpace(_response.Answer)) return;
            _resultsBody.Children.Add(new Expander
            {
                Header = new TextBlock { Text = "AI summary", Foreground = SpecSynthTheme.Muted, FontSize = 11.5 },
                Margin = new Thickness(0, 12, 0, 0),
                Content = new TextBlock
                {
                    Text = _response.Answer, Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 0)
                }
            });
        }

        private UIElement UnderstoodRow()
        {
            var sp = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            var label = LayerVisuals.Tiny("YOU ASKED", SpecSynthTheme.Muted);
            sp.Children.Add(label);
            sp.Children.Add(new TextBlock
            {
                Text = "“" + (_lastQuery?.Query ?? _queryBox.Text.Trim()) + "”", Foreground = SpecSynthTheme.Ink, FontSize = 12.5,
                FontStyle = FontStyles.Italic, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6)
            });
            var pills = new WrapPanel();
            if (_lastQuery == null || _lastQuery.Limits.Count == 0)
                pills.Children.Add(Pill("no measurable limit understood", SpecSynthTheme.Amber));
            else
                foreach (QueryLimit l in _lastQuery.Limits) pills.Children.Add(Pill(PillText(l), SpecSynthTheme.Accent));
            sp.Children.Add(pills);
            return sp;
        }

        private static string PillText(QueryLimit l)
        {
            string n = l.Number?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
            return l.Field switch
            {
                "max_thickness_mm" => $"thickness ≤ {n} mm",
                "min_thickness_mm" => $"thickness ≥ {n} mm",
                "max_u_value" => $"U ≤ {n} W/m²K",
                "max_lambda" => $"λ ≤ {n} W/mK",
                "min_tld" => $"TLD ≥ {n} dB",
                "max_mass_kg_m2" => $"mass ≤ {n} kg/m²",
                "fire_resistance_contains" => $"fire {l.Text}",
                "manufacturer_contains" => $"maker {l.Text}",
                "assembly_class" => l.Text.ToLowerInvariant().Replace('_', ' '),
                _ => l.Describe()
            };
        }

        private UIElement ResultCard(AiAssemblyMatch a)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var thumbHost = new ContentControl { Content = LayerVisuals.Thumbnail(Cached(a.AssemblyId)), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top, Tag = a.AssemblyId };
            _thumbHosts[a.AssemblyId] = thumbHost;
            grid.Children.Add(thumbHost);

            var text = new StackPanel();
            var title = new Grid();
            title.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            title.Children.Add(new TextBlock
            {
                Text = Pretty(a.AssemblyName), Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = $"{a.AssemblyName}\n{a.AssemblyId}"
            });
            var (dotColour, dotText) = Evidence(a.DataStatus);
            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = dotColour, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = $"{dotText}\n{a.DataStatus}" };
            Grid.SetColumn(dot, 1);
            title.Children.Add(dot);
            text.Children.Add(title);
            text.Children.Add(new TextBlock
            {
                Text = a.Manufacturer + (string.IsNullOrWhiteSpace(a.ClusterLabel) ? "" : "  ·  " + a.ClusterLabel),
                Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 4)
            });
            var metrics = new WrapPanel();
            // Product-search results carry the product's lowest λ in u_value_W_m2K (team engine); show it as λ, W/(m·K).
            if (a.UValue.HasValue && IsProduct(a)) metrics.Children.Add(Metric("λ", a.UValue.Value.ToString("0.###", CultureInfo.InvariantCulture), "W/(m·K)", null));
            else if (a.UValue.HasValue) metrics.Children.Add(Metric("U", a.UValue.Value.ToString("0.###", CultureInfo.InvariantCulture), "W/m²K", LimitColour("max_u_value", a.UValue)));
            if (a.TotalThicknessMm.HasValue) metrics.Children.Add(Metric("", a.TotalThicknessMm.Value.ToString("0.#", CultureInfo.InvariantCulture), "mm", LimitColour("max_thickness_mm", a.TotalThicknessMm)));
            if (a.SoundTldDb.HasValue) metrics.Children.Add(Metric("TLD", a.SoundTldDb.Value.ToString("0", CultureInfo.InvariantCulture), "dB", LimitColour("min_tld", a.SoundTldDb, higherIsBetter: true)));
            if (!string.IsNullOrWhiteSpace(a.FireResistance)) metrics.Children.Add(Metric("Fire", ShortFire(a.FireResistance), "", null));
            text.Children.Add(metrics);
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            var chevron = new TextBlock { Text = "›", FontSize = 20, Foreground = SpecSynthTheme.Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(chevron, 2);
            grid.Children.Add(chevron);

            var card = new Border
            {
                Child = grid, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 9, 10, 9), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand
            };
            card.MouseEnter += (_, _) => { card.BorderBrush = SpecSynthTheme.Blue; chevron.Foreground = SpecSynthTheme.Ink; };
            card.MouseLeave += (_, _) => { card.BorderBrush = SpecSynthTheme.Line; chevron.Foreground = SpecSynthTheme.Muted; };
            card.MouseLeftButtonUp += (_, _) => Open(a);
            return card;
        }

        private readonly Dictionary<string, ContentControl> _thumbHosts = new();
        private readonly Dictionary<string, AssemblyDetail> _details = new();

        private AssemblyDetail? Cached(string id) => _details.TryGetValue(id, out AssemblyDetail? d) ? d : null;

        private async Task LoadThumbnailsAsync()
        {
            if (_response == null) return;
            var tasks = _response.Assemblies.Select(a => a.AssemblyId).Distinct().Where(id => !_details.ContainsKey(id))
                .Select(async id => (id, d: await AssemblyDetailClient.GetAsync(id))).ToList();
            foreach (var t in tasks)
            {
                var (id, d) = await t;
                if (d == null) continue;
                _details[id] = d;
                if (_thumbHosts.TryGetValue(id, out ContentControl? host)) host.Content = LayerVisuals.Thumbnail(d);
            }
        }

        private UIElement MapCard()
        {
            var map = new ClusterMap();
            var sp = new StackPanel();
            sp.Children.Add(map);
            sp.Children.Add(new TextBlock
            {
                Text = "Bubbles: catalogue clusters at their median thickness and U-value (size = number of walls; blue = contains your results). " +
                       "Dots: your results. Dashed lines: your limits. Click a dot to open it.",
                Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
            });
            var clustersText = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(clustersText);
            map.PointClicked += id => { AiAssemblyMatch? a = _response?.Assemblies.FirstOrDefault(x => x.AssemblyId == id); if (a != null) Open(a); };

            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                List<CatalogueCluster> clusters = await AssemblyDetailClient.GetClustersAsync();
                var points = (_response?.Assemblies ?? new()).Where(a => a.UValue.HasValue && a.TotalThicknessMm.HasValue)
                    .Select(a => new ClusterMap.Point2(a.AssemblyId, Pretty(a.AssemblyName), a.TotalThicknessMm!.Value, a.UValue!.Value, a.ClusterId)).ToList();
                map.SetData(clusters, points, Limit("max_thickness_mm"), Limit("max_u_value"), _selected?.AssemblyId);
                foreach (var g in (_response?.Assemblies ?? new()).Where(a => a.ClusterId.HasValue).GroupBy(a => a.ClusterId!.Value))
                {
                    CatalogueCluster? c = clusters.FirstOrDefault(x => x.Id == g.Key);
                    clustersText.Children.Add(new TextBlock
                    {
                        Text = $"● {c?.Label ?? g.First().ClusterLabel}: {g.Count()} of your results" + (c != null ? $" (cluster of {c.Count})" : ""),
                        Foreground = SpecSynthTheme.Ink, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1)
                    });
                }
                if (points.Count == 0) clustersText.Children.Add(Note("None of the results has both a U-value and a thickness, so they can't be placed on the map.", SpecSynthTheme.Amber));
            }));

            return Panel(sp);
        }

        private Dictionary<string, string> ResultNames() =>
            (_response?.Assemblies ?? new()).GroupBy(a => a.AssemblyId).ToDictionary(g => g.Key, g => Pretty(g.First().AssemblyName));

        /// <summary>Poster step 4: every catalogue wall on the team's PCA map, coloured by K-Means cluster; legend focuses a cluster.</summary>
        private UIElement PcaCard()
        {
            var scatter = new ClusterScatter(250);
            var legend = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var sp = new StackPanel();
            // Which clustering: v3.1 two-track (default) or the team's v3.0 map (kept as the old route).
            sp.Children.Add(Segmented(new[] { SourceV31, SourceTeam }, _clusterSource, v => { _clusterSource = v; RenderResults(); }, stretch: true));
            var sourceNote = new TextBlock { Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) };
            sp.Children.Add(sourceNote);
            var viewSwitch = new ContentControl { Margin = new Thickness(0, -6, 0, 8) };   // PCA / UMAP / t-SNE, only shown when the backend has the extra views
            var viewNote = new TextBlock { Foreground = SpecSynthTheme.Amber, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
            sp.Children.Add(viewSwitch);
            sp.Children.Add(viewNote);
            sp.Children.Add(scatter);
            sp.Children.Add(new TextBlock
            {
                Text = "Each dot is one of the catalogue's walls. Close dots are similar walls (thickness, layers, insulation, U, mass). " +
                       "Big dots are your results; the ring is the wall you opened. Click a cluster below to focus it.",
                Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
            });
            sp.Children.Add(legend);
            var method = LayerVisuals.Tiny("");
            method.TextWrapping = TextWrapping.Wrap;
            method.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(method);
            scatter.ResultClicked += id => { AiAssemblyMatch? a = _response?.Assemblies.FirstOrDefault(x => x.AssemblyId == id); if (a != null) Open(a); };

            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                ClusterMapData? map = await ClusterMapForSourceAsync();
                if (map == null)
                {
                    legend.Children.Add(Note("The cluster map needs the updated AI backend (restart it after installing). Showing nothing rather than a guess.", SpecSynthTheme.Amber));
                    return;
                }
                bool v31 = ShowingV31;
                if (_clusterSource == SourceV31 && !v31)
                {
                    sourceNote.Text = "The v3.1 clustering needs the updated AI backend (restart it after installing). Showing the team's v3.0 clusters.";
                    sourceNote.Foreground = SpecSynthTheme.Amber;
                }
                else
                    sourceNote.Text = v31
                        ? "Real walls (R) are grouped by type, not clustered. Computed walls (W) are clustered on their own and are PRELIMINARY. Walls without a U-value have no point on the map."
                        : "The team's original K-Means clusters on catalogue v3.0 (real and computed walls together).";
                var mine = (_response?.Assemblies ?? new()).Select(a => a.AssemblyId).ToHashSet();
                var views = new[] { ("PCA", "pca"), ("UMAP", "umap"), ("t-SNE", "tsne") }.Where(v => v.Item2 == "pca" || map.HasView(v.Item2)).ToArray();
                if (!views.Any(v => v.Item1 == _clusterView)) _clusterView = "PCA";
                void ShowView()
                {
                    string key = views.First(v => v.Item1 == _clusterView).Item2;
                    ClusterMapData shown = key == "pca" ? map : map.WithView(key);
                    scatter.ClusterCodeFor = v31 ? id => ClusterCode(map, id, true) : null;
                    scatter.SetData(shown, mine, ResultNames(), _selected?.AssemblyId);
                    method.Text = $"{shown.Points.Count:N0} walls · {map.Clusters.Count} {(v31 ? "groups" : "clusters")} · {(key == "pca" ? map.Method : map.ViewsMethod)}";
                    viewNote.Text = key == "pca" ? "" : $"{_clusterView} pulls similar walls into clear groups, but the distance between two groups means little. Use PCA to judge how far apart walls are.";
                    viewNote.Visibility = key == "pca" ? Visibility.Collapsed : Visibility.Visible;
                    if (views.Length > 1)
                        viewSwitch.Content = Segmented(views.Select(v => v.Item1).ToArray(), _clusterView, v => { _clusterView = v; ShowView(); }, stretch: true);
                }
                ShowView();
                var mineByCluster = map.Points.Where(p => mine.Contains(p.Id)).GroupBy(p => p.ClusterId).ToDictionary(g => g.Key, g => g.Count());
                Border? active = null;
                foreach (CatalogueCluster c in map.Clusters.OrderByDescending(c => mineByCluster.GetValueOrDefault(c.Id)).ThenBy(c => c.Id))
                {
                    int n = mineByCluster.GetValueOrDefault(c.Id);
                    var row = ClusterRow(c, n, ClusterCode(map, c.Id, v31));
                    row.MouseLeftButtonUp += (_, _) =>
                    {
                        bool off = active == row;
                        if (active != null) active.Background = Brushes.Transparent;
                        active = off ? null : row;
                        if (!off) row.Background = SpecSynthTheme.Raised;
                        scatter.Focus(off ? null : c.Id);
                    };
                    legend.Children.Add(row);
                }
            }));
            return Panel(sp);
        }

        private static Border ClusterRow(CatalogueCluster c, int mine, string? code = null)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 9, Height = 9, Fill = new SolidColorBrush(ClusterScatter.ColourOf(c.Id)), VerticalAlignment = VerticalAlignment.Center
            });
            var t = new TextBlock { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            t.Inlines.Add(new Run((code ?? $"C{c.Id}") + " ") { Foreground = SpecSynthTheme.Muted, FontFamily = SpecSynthTheme.Mono, FontSize = 10 });
            t.Inlines.Add(new Run(c.Label) { Foreground = mine > 0 ? SpecSynthTheme.Ink : SpecSynthTheme.Muted, FontWeight = mine > 0 ? FontWeights.SemiBold : FontWeights.Normal });
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            var n = new TextBlock
            {
                Text = mine > 0 ? $"{mine} yours · {c.Count}" : c.Count.ToString("N0", CultureInfo.InvariantCulture),
                Foreground = mine > 0 ? SpecSynthTheme.Accent : SpecSynthTheme.TextEyebrow, FontFamily = SpecSynthTheme.Mono, FontSize = 10,
                Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(n, 2);
            g.Children.Add(n);
            return new Border
            {
                Child = g, Padding = new Thickness(4, 3, 4, 3), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, Background = Brushes.Transparent,
                ToolTip = $"{c.Label}\n{c.Count} walls · median {c.MedianThicknessMm:0} mm · median U {c.MedianU:0.###} W/m²K\nClick to focus on the map"
            };
        }

        /// <summary>Assembly step: where this wall sits among similar walls (its cluster focused, the wall ringed).</summary>
        private UIElement SimilarWallsCard(AiAssemblyMatch a)
        {
            var sp = new StackPanel();
            var source = LayerVisuals.Tiny("SIMILAR WALLS · CLUSTERING", SpecSynthTheme.Muted);
            sp.Children.Add(source);
            var scatter = new ClusterScatter(150) { Margin = new Thickness(0, 6, 0, 0) };
            sp.Children.Add(scatter);
            var text = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = SpecSynthTheme.Muted };
            sp.Children.Add(text);
            var more = new TextBlock { Text = "Open the full cluster map  ›", Foreground = SpecSynthTheme.Accent, FontSize = 11, Cursor = Cursors.Hand, Margin = new Thickness(0, 6, 0, 0) };
            more.MouseLeftButtonUp += (_, _) => { _mapMode = true; _mapKind = "Clusters"; RenderResults(); Show(Step.Results); };
            sp.Children.Add(more);
            scatter.ResultClicked += id => { AiAssemblyMatch? m = _response?.Assemblies.FirstOrDefault(x => x.AssemblyId == id); if (m != null && m != _selected) Open(m); };

            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                ClusterMapData? map = await ClusterMapForSourceAsync();
                if (map == null) { text.Text = "Cluster map not available (restart the AI backend after installing)."; return; }
                bool v31 = ShowingV31;
                source.Text = v31 ? "SIMILAR WALLS · CLUSTERING v3.1" : "SIMILAR WALLS · CLUSTERING (TEAM v3.0)";
                ClusterPoint me = map.Points.FirstOrDefault(p => p.Id == a.AssemblyId);
                scatter.ClusterCodeFor = v31 ? id => ClusterCode(map, id, true) : null;
                scatter.SetData(map, (_response?.Assemblies ?? new()).Select(x => x.AssemblyId), ResultNames(), a.AssemblyId);
                if (me.Id == null)
                {
                    if (map.Unplaced.TryGetValue(a.AssemblyId, out int g))
                    {
                        scatter.Focus(g);
                        CatalogueCluster? gc = map.Clusters.FirstOrDefault(x => x.Id == g);
                        text.Text = $"{ClusterCode(map, g, v31)} {gc?.Label}. This wall has no U-value in the catalogue, so it has no point on the map; its group is highlighted.";
                    }
                    else text.Text = "This wall is not in the clustering run.";
                    return;
                }
                scatter.Focus(me.ClusterId);
                CatalogueCluster? c = map.Clusters.FirstOrDefault(x => x.Id == me.ClusterId);
                text.Inlines.Clear();
                text.Inlines.Add(new Run("● ") { Foreground = new SolidColorBrush(ClusterScatter.ColourOf(me.ClusterId)) });
                text.Inlines.Add(new Run($"{ClusterCode(map, me.ClusterId, v31)} {c?.Label}") { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
                if (c != null)
                    text.Inlines.Add(new Run($"\n{c.Count} walls, typically {c.MedianThicknessMm:0} mm and U {c.MedianU:0.###} W/m²K. " +
                        $"This wall: {(a.TotalThicknessMm.HasValue ? a.TotalThicknessMm.Value.ToString("0.#", CultureInfo.InvariantCulture) + " mm" : "– mm")}, " +
                        $"U {(a.UValue.HasValue ? a.UValue.Value.ToString("0.###", CultureInfo.InvariantCulture) : "–")} W/m²K."));
            }));
            return Panel(sp);
        }

        private static UIElement EvidenceLegend()
        {
            var wp = new WrapPanel { Margin = new Thickness(2, 6, 0, 0) };
            foreach (var (b, t) in new[] { (SpecSynthTheme.Teal, "verified"), (SpecSynthTheme.Amber, "partly verified"), (SpecSynthTheme.Muted, "calculated / estimated") })
            {
                wp.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = b, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
                wp.Children.Add(new TextBlock { Text = t, Foreground = SpecSynthTheme.Muted, FontSize = 10, Margin = new Thickness(0, 0, 12, 0) });
            }
            return wp;
        }

        // ================================================================ 3 assembly

        private void Open(AiAssemblyMatch a)
        {
            _selected = a;
            _assemblyTab = "General";
            RenderAssembly();
            Show(Step.Assembly);
        }

        private async void RenderAssembly()
        {
            _assemblyBody.Children.Clear();
            AiAssemblyMatch? a = _selected;
            if (a == null) return;

            var back = new TextBlock { Text = "‹  All results", Foreground = SpecSynthTheme.Accent, FontSize = 11.5, Cursor = Cursors.Hand, Margin = new Thickness(0, 4, 0, 8) };
            back.MouseLeftButtonUp += (_, _) => Show(Step.Results);
            _assemblyBody.Children.Add(back);

            _assemblyBody.Children.Add(new TextBlock { Text = Pretty(a.AssemblyName), Foreground = SpecSynthTheme.Ink, FontSize = 16, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var (dotColour, dotText) = Evidence(a.DataStatus);
            var sub = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 10) };
            sub.Inlines.Add(new Run(a.Manufacturer + "  ·  ") { Foreground = SpecSynthTheme.Muted });
            sub.Inlines.Add(new Run("● " + dotText) { Foreground = dotColour });
            _assemblyBody.Children.Add(sub);

            AssemblyDetail? d = Cached(a.AssemblyId);
            if (d == null)
            {
                _assemblyBody.Children.Add(Note("Loading layers…", SpecSynthTheme.Muted));
                d = await AssemblyDetailClient.GetAsync(a.AssemblyId);
                if (_selected != a) return;               // user moved on
                if (d != null) _details[a.AssemblyId] = d;
                _assemblyBody.Children.RemoveAt(_assemblyBody.Children.Count - 1);
            }

            // section + layers
            if (d != null && d.Layers.Count > 0)
            {
                var sec = new StackPanel();
                var secHead = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                secHead.Children.Add(LayerVisuals.Tiny($"LAYERS ({d.Layers.Count})", SpecSynthTheme.Muted));
                var tag = LayerVisuals.Tiny("section, to scale");
                tag.HorizontalAlignment = HorizontalAlignment.Right;
                secHead.Children.Add(tag);
                sec.Children.Add(secHead);
                sec.Children.Add(LayerVisuals.Section(d));
                var table = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (AssemblyLayer l in d.Layers)
                {
                    var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });   // number circle (2026-12-14)
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });    // the old number column, now in the circle
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    row.Children.Add(LayerVisuals.Swatch(l));
                    var idx = LayerVisuals.Tiny(l.Index.ToString(CultureInfo.InvariantCulture));
                    idx.VerticalAlignment = VerticalAlignment.Center;
                    idx.Visibility = Visibility.Collapsed;
                    Grid.SetColumn(idx, 1);
                    row.Children.Add(idx);
                    var mat = new TextBlock
                    {
                        Text = l.Material, Foreground = SpecSynthTheme.Ink, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
                        ToolTip = l.Material + (l.Product != "" ? "\nProduct: " + l.Product : "") + (l.Manufacturer != "" ? " (" + l.Manufacturer + ")" : "")
                    };
                    Grid.SetColumn(mat, 2);
                    row.Children.Add(mat);
                    var mm = new TextBlock { Text = LayerVisuals.Mm(l.ThicknessMm), FontFamily = SpecSynthTheme.Mono, FontSize = 10.5, Foreground = SpecSynthTheme.Muted, Margin = new Thickness(8, 0, 0, 0) };
                    Grid.SetColumn(mm, 3);
                    row.Children.Add(mm);
                    table.Children.Add(row);
                }
                sec.Children.Add(table);
                _assemblyBody.Children.Add(Panel(sec));
            }
            else
            {
                _assemblyBody.Children.Add(Note(d == null ? "Couldn't load the layers (is the AI backend running?)." : "No layers recorded for this assembly.", SpecSynthTheme.Amber));
            }

            // detail drawing (Yoshino walls; see SpecSynthWorkflowPane.Drawings.cs)
            UIElement? drawing = DetailDrawingCard(a.AssemblyId);
            if (drawing != null) _assemblyBody.Children.Add(drawing);

            // value tiles
            var tiles = new UniformGrid2();
            tiles.Add(Tile("TOTAL THICKNESS", a.TotalThicknessMm.HasValue ? a.TotalThicknessMm.Value.ToString("0.#", CultureInfo.InvariantCulture) : "–", "mm", LimitColour("max_thickness_mm", a.TotalThicknessMm), LimitText("max_thickness_mm", a.TotalThicknessMm)));
            if (IsProduct(a))   // product search: the value is the product's lowest declared λ, not a wall U-value
                tiles.Add(Tile("THERMAL CONDUCTIVITY λ", a.UValue.HasValue ? a.UValue.Value.ToString("0.###", CultureInfo.InvariantCulture) : "–", "W/(m·K)", null, "lowest declared λ of the product"));
            else
                tiles.Add(Tile("U-VALUE", a.UValue.HasValue ? a.UValue.Value.ToString("0.###", CultureInfo.InvariantCulture) : "–", "W/m²K", LimitColour("max_u_value", a.UValue), LimitText("max_u_value", a.UValue) + UType(a.DataStatus)));
            if (a.SoundTldDb.HasValue) tiles.Add(Tile("SOUND TLD", a.SoundTldDb.Value.ToString("0", CultureInfo.InvariantCulture), "dB", LimitColour("min_tld", a.SoundTldDb, higherIsBetter: true), LimitText("min_tld", a.SoundTldDb, higherIsBetter: true)));
            if (!string.IsNullOrWhiteSpace(a.FireResistance)) tiles.Add(Tile("FIRE", ShortFire(a.FireResistance), "", null, a.DataStatus.Contains("national", StringComparison.OrdinalIgnoreCase) ? "national rating, not EN 13501-2" : a.FireResistance));
            _assemblyBody.Children.Add(tiles.Build());
            _assemblyBody.Children.Add(SimilarWallsCard(a));

            // tabs
            _assemblyBody.Children.Add(Segmented(new[] { "General", "Thermal", "Source", "BIM", "Compare" }, _assemblyTab, v => { _assemblyTab = v; RenderAssembly(); }, stretch: true));
            _assemblyBody.Children.Add(Panel(TabBody(a, d)));
        }

        private UIElement TabBody(AiAssemblyMatch a, AssemblyDetail? d)
        {
            var sp = new StackPanel();
            switch (_assemblyTab)
            {
                case "Compare":   // SpecSynthWorkflowPane.Compare.cs
                    sp.Children.Add(CompareBody(a, d));
                    break;

                case "Thermal":
                    if (IsProduct(a))
                        sp.Children.Add(KeyValue("Thermal conductivity λ", a.UValue.HasValue ? $"{a.UValue:0.###} W/(m·K) (lowest declared)" : "not in catalogue"));
                    else
                        sp.Children.Add(KeyValue("U-value", a.UValue.HasValue ? $"{a.UValue:0.###} W/m²K" : "not in catalogue"));
                    sp.Children.Add(KeyValue("How it was found", UTypeLong(a.DataStatus)));
                    if (d != null && d.Layers.Any(l => l.LambdaWmK.HasValue || l.RM2KW.HasValue))
                    {
                        sp.Children.Add(LayerVisuals.Tiny("LAYER  ·  λ W/mK  ·  R m²K/W", SpecSynthTheme.Muted));
                        foreach (AssemblyLayer l in d.Layers)
                            sp.Children.Add(new TextBlock
                            {
                                Text = $"{l.Index}. {l.Material}  ·  {(l.LambdaWmK.HasValue ? l.LambdaWmK.Value.ToString("0.###", CultureInfo.InvariantCulture) : "–")}  ·  {(l.RM2KW.HasValue ? l.RM2KW.Value.ToString("0.###", CultureInfo.InvariantCulture) : "–")}",
                                Foreground = SpecSynthTheme.Ink, FontSize = 10.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 1)
                            });
                    }
                    else
                        sp.Children.Add(Note("Layer λ / R values are not in the catalogue for this assembly, so the U-value can't be recalculated here.", SpecSynthTheme.Muted));
                    break;

                case "Source":
                    if (d != null && d.HasSource)
                    {
                        sp.Children.Add(KeyValue("Document", d.SourceTitle != "" ? d.SourceTitle : d.SourceName));
                        sp.Children.Add(KeyValue("Issued by", d.SourceName));
                        sp.Children.Add(KeyValue("Catalogue status", a.DataStatus));
                        var open = SpecSynthTheme.CreateSecondaryButton("Open source document ↗");
                        open.HorizontalAlignment = HorizontalAlignment.Left;
                        open.Margin = new Thickness(0, 8, 0, 0);
                        open.ToolTip = d.SourceUrl;
                        string url = d.SourceUrl;
                        open.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
                        sp.Children.Add(open);
                    }
                    else
                    {
                        sp.Children.Add(SpecSynthTheme.CreateStatusPill("CANNOT VERIFY", "CV"));
                        sp.Children.Add(Note("No manufacturer document: this is a computed template from the SpecSynth thermal engine. Use it to compare, not as a product specification.", SpecSynthTheme.Muted));
                    }
                    break;

                case "BIM":
                    sp.Children.Add(new TextBlock
                    {
                        Text = "Link this catalogue wall to a wall type in your model. SpecSynth writes its ID and evidence link into text type parameters. Nothing is drawn or changed in the geometry.",
                        Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
                    });
                    CatalogueMatch m = MatchFor(a, d);
                    var status = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
                    var link = SpecSynthTheme.CreatePrimaryButton("Link to the selected wall type");
                    link.HorizontalAlignment = HorizontalAlignment.Stretch;
                    link.IsEnabled = m.HasEvidence;
                    link.ToolTip = m.HasEvidence ? "Select one wall in Revit first. You'll be asked to confirm." : "No source document, so it can't be linked with evidence.";
                    ToolTipService.SetShowOnDisabled(link, true);
                    link.Click += (_, _) =>
                    {
                        link.IsEnabled = false;
                        status.Text = "Waiting for Revit…";
                        status.Foreground = SpecSynthTheme.Muted;
                        _handler.RequestLinkToSelection(m, _lastQuery, (ok, msg) => Dispatcher.BeginInvoke(new Action(() =>
                        {
                            status.Text = msg;
                            status.Foreground = ok ? SpecSynthTheme.Teal : SpecSynthTheme.Amber;
                            link.IsEnabled = true;
                        })));
                        _event?.Raise();
                    };
                    sp.Children.Add(link);
                    var check = SpecSynthTheme.CreateSecondaryButton("Check my model against the question  ›");
                    check.HorizontalAlignment = HorizontalAlignment.Stretch;
                    check.Margin = new Thickness(0, 6, 0, 0);
                    check.Click += async (_, _) => { Navigate(Step.Model); await _check.CheckAsync(); };
                    sp.Children.Add(check);
                    sp.Children.Add(status);
                    break;

                default:
                    if (d != null)
                    {
                        if (d.Application != "") sp.Children.Add(KeyValue("Use", d.Application));
                        if (d.SystemReference != "") sp.Children.Add(KeyValue("System ref.", d.SystemReference));
                        sp.Children.Add(KeyValue("Type", Pretty(d.Class.Replace('_', ' ').ToLowerInvariant())));
                        if (d.Framing != "") sp.Children.Add(KeyValue("Framing", d.Framing.Trim('{', '}').Replace("\"", "").Replace(", ", " · ")));
                    }
                    sp.Children.Add(KeyValue("Catalogue ID", a.AssemblyId));
                    if (!string.IsNullOrWhiteSpace(a.ClusterLabel)) sp.Children.Add(KeyValue("Cluster", a.ClusterLabel));
                    break;
            }
            return sp;
        }

        /// <summary>The match with its evidence: from /api/last-query when present, else from the assembly detail.</summary>
        private CatalogueMatch MatchFor(AiAssemblyMatch a, AssemblyDetail? d)
        {
            CatalogueMatch? m = _lastQuery?.Matches.FirstOrDefault(x => x.Id == a.AssemblyId);
            if (m != null) return m;
            return new CatalogueMatch
            {
                Id = a.AssemblyId, Name = a.AssemblyName, Manufacturer = a.Manufacturer, ThicknessMm = a.TotalThicknessMm,
                UValue = a.UValue, TldDb = a.SoundTldDb, Fire = a.FireResistance, DataStatus = a.DataStatus,
                SourceName = d?.SourceName ?? "", SourceTitle = d?.SourceTitle ?? "", SourceUrl = d?.SourceUrl ?? ""
            };
        }

        // ================================================================ 4 model / 5 optimise

        private void UpdateModelQueryText()
        {
            _modelQuery.Text = _lastQuery == null
                ? "Uses the limits of your last question. Ask one in step 1 first, or press Check to use the last one the AI backend remembers."
                : $"Against “{_lastQuery.Query}”: " + (_lastQuery.Limits.Count == 0 ? "no limits understood." : string.Join(" · ", _lastQuery.Limits.Select(PillText)));
        }

        // ================================================================ small building blocks

        private double? Limit(string field) => _lastQuery?.Limits.FirstOrDefault(l => l.Field == field)?.Number;

        private Brush? LimitColour(string field, double? value, bool higherIsBetter = false)
        {
            double? lim = Limit(field);
            if (lim == null || value == null) return null;
            bool ok = higherIsBetter ? value >= lim - 1e-9 : value <= lim + 1e-9;
            return ok ? SpecSynthTheme.Teal : SpecSynthTheme.Red;
        }

        private string LimitText(string field, double? value, bool higherIsBetter = false)
        {
            double? lim = Limit(field);
            if (lim == null) return "no limit in your question";
            if (value == null) return "CANNOT VERIFY: no value";
            return VsLimit(value.Value, lim.Value, "0.###") + (higherIsBetter ? " · limit is a minimum" : "");   // 2026-12-16, was "PASS · limit ≤ x"
        }

        /// <summary>
        /// 2026-12-16 (user: "show U-value New 0.247 is less than symbol 0.3 instead of saying 'PASS max 0.3', same for other tabs.
        /// Wall should be listed similarly; 340mm less than symbol 350mm"): "0.247 < 0.3", "340 < 350", "0.3 = 0.3". The sign
        /// compares the value as shown (rounded with <paramref name="fmt"/>) with the limit. The box colour still says PASS / FAIL.
        /// </summary>
        private static string VsLimit(double value, double limit, string fmt)
        {
            string vs = value.ToString(fmt, CultureInfo.InvariantCulture);
            double shown = double.Parse(vs, CultureInfo.InvariantCulture);
            string op = Math.Abs(shown - limit) < 1e-9 ? "=" : shown < limit ? "<" : ">";
            return $"{vs} {op} {limit.ToString("0.###", CultureInfo.InvariantCulture)}";
        }

        private static string UType(string status)
        {
            string s = status.ToUpperInvariant();
            return s.Contains("U ESTIMATED") ? " · estimated" : s.Contains("U CALCULATED") ? " · calculated" : s.Contains("U MANUFACTURER") || s.Contains("U DECLARED") ? " · declared" : "";
        }

        private static string UTypeLong(string status)
        {
            string s = status.ToUpperInvariant();
            if (s.Contains("U ESTIMATED")) return "Estimated by the dataset author (not a manufacturer value)";
            if (s.Contains("U CALCULATED")) return "Calculated by the SpecSynth thermal engine (EN ISO 6946)";
            if (s.Contains("U MANUFACTURER") || s.Contains("U DECLARED")) return "Declared by the manufacturer";
            return "Not stated in the catalogue";
        }

        private static (Brush, string) Evidence(string status)
        {
            string s = status.ToUpperInvariant();
            if (s.StartsWith("VERIFIED", StringComparison.Ordinal) && !s.Contains("ESTIMATED")) return (SpecSynthTheme.Teal, "verified");
            if (s.Contains("PARTIAL")) return (SpecSynthTheme.Amber, "partly verified");
            return (SpecSynthTheme.Muted, "calculated / estimated");
        }

        private static string ShortFire(string fire)
        {
            string f = fire.Split('(')[0].Trim();
            return f.Length > 14 ? f[..14] + "…" : f;
        }

        private static string Pretty(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "(unnamed)";
            string n = name.Replace('_', ' ').Trim();
            return n.Length > 0 ? char.ToUpperInvariant(n[0]) + n[1..] : n;
        }

        private static UIElement Metric(string label, string value, string unit, Brush? colour)
        {
            var t = new TextBlock { Margin = new Thickness(0, 0, 12, 0), FontSize = 11.5 };
            if (label != "") t.Inlines.Add(new Run(label + " ") { Foreground = SpecSynthTheme.Muted, FontSize = 10.5 });
            t.Inlines.Add(new Run(value) { Foreground = colour ?? SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, FontFamily = SpecSynthTheme.Mono });
            if (unit != "") t.Inlines.Add(new Run(" " + unit) { Foreground = SpecSynthTheme.Muted, FontSize = 10 });
            return t;
        }

        private static Border Tile(string label, string value, string unit, Brush? colour, string foot)
        {
            // 2026-12-12 (user: "match the U-value now box color with 'Cannot verify' grey"): colour = SpecSynthTheme.CannotVerify
            // gives a #B8A898 box (light fill, #B8A898 edge) with normal dark text; no caller passed it before
            bool cv = colour == SpecSynthTheme.CannotVerify;
            // 2026-12-14 (user: "Say 'CANNOT VERIFY' instead of ?. Do not repeat 'CANNOT VERIFY' twice in the same box"):
            // a missing value reads CANNOT VERIFY, and the foot then gives only the reason.
            // Later the same day (user: "Should say CANNOT VERIFY for Mean U exterior too. all the items with 'CANNOT VERIFY'
            // should say so in the box"): also a "–" / empty value whose foot starts with CANNOT VERIFY (then no unit).
            bool unknown = value == "?" || ((value == "–" || value == "") && foot.TrimStart().StartsWith("CANNOT VERIFY", StringComparison.Ordinal));
            if (unknown)
            {
                value = "CANNOT VERIFY";
                unit = "";
                foot = System.Text.RegularExpressions.Regex.Replace(foot, @"^\s*CANNOT VERIFY\s*[:·]?\s*", "");
                if (foot.Length > 0) foot = char.ToUpperInvariant(foot[0]) + foot[1..];
            }
            // 2026-12-15 (user: PASS / CANNOT VERIFY / FAIL text and fill consistent throughout, matching the status badge):
            // a status tile takes the badge's text colour, fill and edge (SpecSynthTheme.StatusLook). Was: CANNOT VERIFY a
            // see-through #B8A898 fill with dark text.
            // 2026-12-15 (user: "change the black color of the 'CANNOT VERIFY' to be consistent with others"): a tile whose
            // value reads CANNOT VERIFY takes the CANNOT VERIFY badge look too, also when the caller gave no colour.
            var look = SpecSynthTheme.StatusLookFor(colour) ?? (unknown || value == "CANNOT VERIFY" ? SpecSynthTheme.StatusLook("CANNOT VERIFY") : null);
            var sp = new StackPanel();
            sp.Children.Add(LayerVisuals.Tiny(label, look?.Text ?? SpecSynthTheme.Muted));
            var v = new TextBlock { Margin = new Thickness(0, 3, 0, 2) };
            v.Inlines.Add(new Run(value) { FontFamily = SpecSynthTheme.Display, FontSize = unknown ? 15 : 20, FontWeight = FontWeights.SemiBold, Foreground = look?.Text ?? colour ?? SpecSynthTheme.Ink });
            if (unit != "") v.Inlines.Add(new Run(" " + unit) { FontSize = 11, Foreground = look?.Text ?? SpecSynthTheme.Muted });
            sp.Children.Add(v);
            sp.Children.Add(new TextBlock { Text = foot, FontSize = 9.5, Foreground = look?.Text ?? colour ?? SpecSynthTheme.TextEyebrow, TextWrapping = TextWrapping.Wrap });
            return new Border
            {
                Child = sp, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 6, 6),
                Background = look?.Fill ?? SpecSynthTheme.Raised,
                BorderBrush = look?.Edge ?? SpecSynthTheme.Line,
                BorderThickness = new Thickness(1)
            };
        }

        /// <summary>Two tiles per row, filling the width.</summary>
        private sealed class UniformGrid2
        {
            private readonly List<Border> _tiles = new();
            public void Add(Border b) => _tiles.Add(b);
            /// <summary>2026-12-13: restyle every tile already added (1 · Project headline boxes, Stages.HeadlineBox).</summary>
            public void Recolour(Func<Border, Border> f) { foreach (Border b in _tiles) f(b); }
            public UIElement Build()
            {
                var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 10, -6, 4) };
                foreach (Border b in _tiles) g.Children.Add(b);
                return g;
            }
        }

        private static UIElement KeyValue(string key, string value)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Text = key, Foreground = SpecSynthTheme.Muted, FontSize = 11 });
            var v = new TextBlock { Text = value, Foreground = SpecSynthTheme.Ink, FontSize = 11, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(v, 1);
            g.Children.Add(v);
            return g;
        }

        private static Border Pill(string text, Brush colour) => new()
        {
            BorderBrush = colour, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(0, 0, 5, 5),
            Child = new TextBlock { Text = text, Foreground = colour, FontSize = 10.5 }
        };

        private static Border Chip(string text, bool on, Action click)
        {
            var chip = new Border
            {
                Background = on ? SpecSynthTheme.Blue : SpecSynthTheme.Raised, BorderBrush = on ? SpecSynthTheme.Blue : SpecSynthTheme.BorderStrong,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(9, 2, 9, 3),
                Margin = new Thickness(0, 0, 5, 0), Cursor = Cursors.Hand,
                Child = new TextBlock { Text = text, FontSize = 10.5, Foreground = on ? Brushes.White : SpecSynthTheme.Ink }
            };
            chip.MouseLeftButtonUp += (_, _) => click();
            return chip;
        }

        private static UIElement Segmented(string[] options, string current, Action<string> pick, bool stretch = false)
        {
            var g = new Grid { Margin = stretch ? new Thickness(0, 6, 0, 0) : new Thickness(0) };
            var outer = new Border
            {
                Background = SpecSynthTheme.PanelFlat, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = g,
                HorizontalAlignment = stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Right
            };
            for (int i = 0; i < options.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = stretch ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                string o = options[i];
                bool on = o == current;
                var b = new Border
                {
                    Background = on ? SpecSynthTheme.Blue : Brushes.Transparent, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 3, 10, 4), Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = o, FontSize = 11, Foreground = on ? Brushes.White : SpecSynthTheme.Muted, HorizontalAlignment = HorizontalAlignment.Center, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal }
                };
                b.MouseLeftButtonUp += (_, _) => { if (!on) pick(o); };
                Grid.SetColumn(b, i);
                g.Children.Add(b);
            }
            return outer;
        }

        private static Border Panel(UIElement child) => new()
        {
            Child = child, Background = SpecSynthTheme.Panel, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12), Margin = new Thickness(0, 6, 0, 6)
        };

        private static TextBlock Note(string text, Brush colour) => new()
        {
            Text = text, Foreground = colour, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6)
        };

        private static ControlTemplate RoundButton()
        {
            var t = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(16));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(cp);
            t.VisualTree = border;
            return t;
        }
    }
}
