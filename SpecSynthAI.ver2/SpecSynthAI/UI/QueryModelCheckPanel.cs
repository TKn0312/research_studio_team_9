using Autodesk.Revit.UI;

using SpecSynthAI.Events;
using SpecSynthAI.Services;
using SpecSynthAI.UI.Workflow;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// ver2 workflow step 4 "Check model": checks every placed wall type against the last question's limits
    /// (PASS / FAIL / CANNOT VERIFY, evidence on hover), shows a summary bar and one-line rows.
    /// Clicking a row selects its walls in Revit and opens its details; selecting walls in Revit highlights the row.
    /// </summary>
    public class QueryModelCheckPanel : Border
    {
        private readonly QueryModelCheckEventHandler _handler;
        private readonly ExternalEvent? _event;

        private readonly StackPanel _summary;
        private readonly WrapPanel _filters;
        private readonly TextBlock _status;
        private readonly StackPanel _list;
        private readonly Button _checkButton;
        private readonly Button _colourButton;
        private LastQuery? _lastQuery;
        private List<WallTypeCheckResult> _results = new();
        private QueryCheckStatus? _filter;
        private readonly Dictionary<long, Border> _rows = new();
        private readonly Dictionary<long, FrameworkElement> _details = new();
        private long? _selectedTypeId;

        /// <summary>Raised after a check with the PASS / FAIL / CANNOT VERIFY counts (for the step badge).</summary>
        public event Action<int, int, int>? Checked;

        /// <summary>Where the limits come from (question, project, building code). Default: the last question.</summary>
        public Func<System.Threading.Tasks.Task<(LastQuery? Query, string Problem)>> LimitsProvider { get; set; } = LastQueryClient.GetAsync;

        public QueryModelCheckPanel(QueryModelCheckEventHandler handler, ExternalEvent? ev)
        {
            _handler = handler;
            _event = ev;
            Background = Brushes.Transparent;

            var root = new StackPanel();

            var buttons = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _checkButton = SpecSynthTheme.CreatePrimaryButton("▶  Check model");
            _checkButton.ToolTip = "Check every wall type placed in this model against the limits of your question.";
            _checkButton.Click += async (_, _) => await CheckAsync();
            buttons.Children.Add(_checkButton);
            _colourButton = SpecSynthTheme.CreateSecondaryButton("◐  Colour walls");
            _colourButton.ToolTip = "Colour the walls in the active view: teal PASS, red FAIL, amber CANNOT VERIFY.\n" +
                                    "Reset with Check › Compliance Mode.";
            _colourButton.IsEnabled = false;
            ToolTipService.SetShowOnDisabled(_colourButton, true);
            _colourButton.Click += (_, _) => OnColour();
            Grid.SetColumn(_colourButton, 2);
            buttons.Children.Add(_colourButton);
            root.Children.Add(buttons);

            _summary = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8) };
            root.Children.Add(_summary);

            _filters = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6) };
            root.Children.Add(_filters);

            _status = new TextBlock
            {
                Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
                Text = "Checks the wall types placed in this model against the requirements above."
            };
            root.Children.Add(_status);

            _list = new StackPanel();
            root.Children.Add(_list);

            Child = root;

            _handler.WallTypeSelectedInRevit += typeId =>
                Dispatcher.BeginInvoke(new Action(() => Select(typeId, fromRevit: true)));
        }

        public async System.Threading.Tasks.Task CheckAsync()
        {
            _checkButton.IsEnabled = false;
            _colourButton.IsEnabled = false;
            Say("Reading the requirements…", SpecSynthTheme.Muted);
            _list.Children.Clear();
            _rows.Clear();
            _details.Clear();
            _selectedTypeId = null;
            _summary.Visibility = _filters.Visibility = Visibility.Collapsed;

            var (query, problem) = await LimitsProvider();
            if (query == null) { Problem(problem); return; }

            _lastQuery = query;
            if (!query.Limits.Any(l => !QueryCheckRules.CatalogueOnly.Contains(l.Field)))
            {
                Problem(query.Limits.Count == 0
                    ? "Your question has no measurable limit (thickness, U-value, TLD, fire). Try e.g. \"wall under 150 mm with TLD above 50 dB\"."
                    : "These limits only filter the catalogue (manufacturer, class, λ); none apply to model walls.");
                return;
            }

            Say("Checking the wall types in the model…", SpecSynthTheme.Muted);
            _handler.RequestCheck(query, (results, message) =>
                Dispatcher.BeginInvoke(new Action(() => ShowResults(results, message))));
            _event?.Raise();
        }

        private void OnColour()
        {
            _colourButton.IsEnabled = false;
            _handler.RequestColour(message => Dispatcher.BeginInvoke(new Action(() =>
            {
                Say(message, SpecSynthTheme.Ink);
                _colourButton.IsEnabled = true;
            })));
            _event?.Raise();
        }

        private void Say(string text, Brush colour)
        {
            _status.Text = text;
            _status.Foreground = colour;
        }

        private void Problem(string text)
        {
            Say(text, SpecSynthTheme.Amber);
            _checkButton.IsEnabled = true;
        }

        private void ShowResults(List<WallTypeCheckResult>? results, string message)
        {
            _checkButton.IsEnabled = true;
            if (results == null) { Problem(message); return; }

            _results = results;
            int pass = results.Count(r => r.Overall == QueryCheckStatus.Pass);
            int fail = results.Count(r => r.Overall == QueryCheckStatus.Fail);
            int cv = results.Count(r => r.Overall == QueryCheckStatus.CannotVerify);
            _colourButton.IsEnabled = results.Count > 0;
            Checked?.Invoke(pass, fail, cv);

            if (results.Count == 0) { Say(message != "" ? message : "No walls are placed in this model.", SpecSynthTheme.Amber); return; }

            BuildSummary(pass, fail, cv);
            BuildFilters(pass, fail, cv);
            Say(message != "" ? message : "Click a wall type to select it in Revit and see why.", SpecSynthTheme.Muted);
            FillList();
        }

        // ------------------------------------------------------------ summary bar

        private void BuildSummary(int pass, int fail, int cv)
        {
            _summary.Children.Clear();
            int total = Math.Max(1, pass + fail + cv);

            var bar = new Grid { Height = 10, Margin = new Thickness(0, 0, 0, 8) };
            void Seg(int n, Brush b)
            {
                if (n == 0) return;
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(n, GridUnitType.Star) });
                var r = new Border { Background = b, Margin = new Thickness(0, 0, 2, 0), CornerRadius = new CornerRadius(3) };
                Grid.SetColumn(r, bar.ColumnDefinitions.Count - 1);
                bar.Children.Add(r);
            }
            Seg(pass, SpecSynthTheme.Teal);
            Seg(fail, SpecSynthTheme.Red);
            Seg(cv, SpecSynthTheme.CannotVerify);
            _summary.Children.Add(bar);

            var counts = new Grid();
            for (int i = 0; i < 3; i++) counts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            void Count(int col, int n, string label, Brush colour)
            {
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = n.ToString(), FontFamily = SpecSynthTheme.Display, FontSize = 22, FontWeight = FontWeights.SemiBold,
                    Foreground = colour
                });
                sp.Children.Add(LayerVisuals.Tiny(label));
                Grid.SetColumn(sp, col);
                counts.Children.Add(sp);
            }
            Count(0, pass, "PASS", SpecSynthTheme.Teal);
            Count(1, fail, "FAIL", SpecSynthTheme.Red);
            Count(2, cv, "CANNOT VERIFY", SpecSynthTheme.CannotVerify);
            _summary.Children.Add(counts);
            _summary.Visibility = Visibility.Visible;
        }

        private void BuildFilters(int pass, int fail, int cv)
        {
            _filters.Children.Clear();
            void Chip(string text, QueryCheckStatus? f)
            {
                bool on = _filter == f;
                var chip = new Border
                {
                    Background = on ? SpecSynthTheme.Blue : SpecSynthTheme.Raised,
                    BorderBrush = on ? SpecSynthTheme.Blue : SpecSynthTheme.BorderStrong, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4), Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 6, 4),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Child = new TextBlock { Text = text, FontSize = 10.5, Foreground = on ? Brushes.White : SpecSynthTheme.Ink }
                };
                chip.MouseLeftButtonUp += (_, _) => { _filter = f; BuildFilters(pass, fail, cv); FillList(); };
                _filters.Children.Add(chip);
            }
            Chip($"All {pass + fail + cv}", null);
            if (fail > 0) Chip($"Fail {fail}", QueryCheckStatus.Fail);
            if (cv > 0) Chip($"Can't verify {cv}", QueryCheckStatus.CannotVerify);
            if (pass > 0) Chip($"Pass {pass}", QueryCheckStatus.Pass);
            _filters.Visibility = Visibility.Visible;
        }

        // ------------------------------------------------------------ rows

        private void FillList()
        {
            _list.Children.Clear();
            _rows.Clear();
            _details.Clear();
            foreach (WallTypeCheckResult r in _results.Where(r => _filter == null || r.Overall == _filter))
                _list.Children.Add(Row(r));
            if (_selectedTypeId is long id) Select(id, fromRevit: false, raise: false);
        }

        private UIElement Row(WallTypeCheckResult r)
        {
            var box = new StackPanel();

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.Children.Add(new Border
            {
                Width = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 1, 9, 1), Background = Colour(r.Overall)
            });
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new TextBlock
            {
                Text = r.Facts.TypeName, Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold, FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = r.Facts.TypeName
            });
            name.Children.Add(LayerVisuals.Tiny($"{r.Facts.InstanceIds.Count} wall{(r.Facts.InstanceIds.Count == 1 ? "" : "s")} · {r.Facts.Function}"));
            Grid.SetColumn(name, 1);
            top.Children.Add(name);
            var pill = SpecSynthTheme.CreateStatusPill(Short(r.Overall), Kind(r.Overall));
            pill.VerticalAlignment = VerticalAlignment.Center;
            pill.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(pill, 2);
            top.Children.Add(pill);
            box.Children.Add(top);

            FrameworkElement detail = Detail(r);
            detail.Visibility = Visibility.Collapsed;
            box.Children.Add(detail);
            _details[r.Facts.TypeId] = detail;

            var row = new Border
            {
                Child = box, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 7, 10, 7), Margin = new Thickness(0, 0, 0, 5),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            row.MouseEnter += (_, _) => { if (_selectedTypeId != r.Facts.TypeId) row.BorderBrush = SpecSynthTheme.BorderStrong; };
            row.MouseLeave += (_, _) => { if (_selectedTypeId != r.Facts.TypeId) row.BorderBrush = SpecSynthTheme.Line; };
            top.MouseLeftButtonUp += (_, _) => Select(r.Facts.TypeId, fromRevit: false);
            _rows[r.Facts.TypeId] = row;
            return row;
        }

        /// <summary>Opened on click: one line per limit (✓ ✗ ?), evidence on hover, then catalogue options.</summary>
        private FrameworkElement Detail(WallTypeCheckResult r)
        {
            var sp = new StackPanel { Margin = new Thickness(13, 8, 0, 2) };
            foreach (QueryCheckItem item in r.Items)
            {
                var line = new Grid { ToolTip = item.Evidence, Margin = new Thickness(0, 1, 0, 1) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.Children.Add(new TextBlock
                {
                    Text = item.Status == QueryCheckStatus.Pass ? "✓" : item.Status == QueryCheckStatus.Fail ? "✗" : "?",
                    Foreground = Colour(item.Status), FontWeight = FontWeights.Bold, FontSize = 12
                });
                var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
                t.Inlines.Add(new System.Windows.Documents.Run(item.Requirement) { Foreground = SpecSynthTheme.Ink });
                t.Inlines.Add(new System.Windows.Documents.Run("   model: " + item.ModelValue) { Foreground = SpecSynthTheme.Muted });
                Grid.SetColumn(t, 1);
                line.Children.Add(t);
                sp.Children.Add(line);
            }

            if (r.Overall != QueryCheckStatus.Pass && _lastQuery != null && _lastQuery.Matches.Count > 0)
            {
                var head = LayerVisuals.Tiny("BETTER CATALOGUE OPTIONS", SpecSynthTheme.Accent);
                head.Margin = new Thickness(0, 8, 0, 2);
                sp.Children.Add(head);
                foreach (CatalogueMatch m in QueryCheckRules.OptionsFor(r.Facts, _lastQuery.Matches))
                    sp.Children.Add(Option(r, m));
            }
            return sp;
        }

        private UIElement Option(WallTypeCheckResult r, CatalogueMatch m)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel { ToolTip = m.EvidenceText + (m.HasEvidence ? Environment.NewLine + m.SourceUrl : "") };
            text.Children.Add(new TextBlock
            {
                Text = $"{m.Name} · {m.Manufacturer}", Foreground = SpecSynthTheme.Ink, FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            text.Children.Add(new TextBlock
            {
                Text = QueryCheckRules.Gap(m, r.Facts), Foreground = SpecSynthTheme.Accent, FontFamily = SpecSynthTheme.Mono,
                FontSize = 9.5, TextWrapping = TextWrapping.Wrap
            });
            row.Children.Add(text);

            var link = SpecSynthTheme.CreateSecondaryButton("Link");
            link.FontSize = 10.5;
            link.Padding = new Thickness(9, 3, 9, 3);
            link.Margin = new Thickness(8, 0, 0, 0);
            link.VerticalAlignment = VerticalAlignment.Top;
            link.IsEnabled = m.HasEvidence;
            link.ToolTip = m.HasEvidence
                ? $"Write {m.Id} and its source link into the SpecSynth type parameters of '{r.Facts.TypeName}' (asks first). Geometry is not changed."
                : "No source document (computed template): can't be linked with evidence.";
            ToolTipService.SetShowOnDisabled(link, true);
            link.Click += (_, _) => OnLink(r, m, link);
            Grid.SetColumn(link, 1);
            row.Children.Add(link);
            return row;
        }

        private void Select(long typeId, bool fromRevit, bool raise = true)
        {
            if (_selectedTypeId is long old && old != typeId)
            {
                if (_rows.TryGetValue(old, out Border? prev)) { prev.BorderBrush = SpecSynthTheme.Line; prev.BorderThickness = new Thickness(1); }
                if (_details.TryGetValue(old, out FrameworkElement? d)) d.Visibility = Visibility.Collapsed;
            }
            if (!_rows.TryGetValue(typeId, out Border? row))
            {
                // Selected in Revit but hidden by the filter: show all again.
                if (fromRevit && _filter != null && _results.Any(r => r.Facts.TypeId == typeId))
                {
                    _filter = null;
                    BuildFilters(_results.Count(r => r.Overall == QueryCheckStatus.Pass),
                        _results.Count(r => r.Overall == QueryCheckStatus.Fail),
                        _results.Count(r => r.Overall == QueryCheckStatus.CannotVerify));
                    _selectedTypeId = typeId;
                    FillList();
                }
                return;
            }

            bool toggleClose = !fromRevit && raise && _selectedTypeId == typeId && _details[typeId].Visibility == Visibility.Visible;
            _selectedTypeId = typeId;
            row.BorderBrush = SpecSynthTheme.Blue;
            row.BorderThickness = new Thickness(1.5);
            _details[typeId].Visibility = toggleClose ? Visibility.Collapsed : Visibility.Visible;
            if (fromRevit) row.BringIntoView();

            if (fromRevit || !raise || toggleClose) return;
            WallTypeCheckResult r = _results.First(x => x.Facts.TypeId == typeId);
            Say($"Selecting '{r.Facts.TypeName}' in Revit…", SpecSynthTheme.Muted);
            _handler.RequestShow(r.Facts.InstanceIds, message => Dispatcher.BeginInvoke(new Action(() => Say(message, SpecSynthTheme.Ink))));
            _event?.Raise();
        }

        private void OnLink(WallTypeCheckResult r, CatalogueMatch m, Button button)
        {
            button.IsEnabled = false;
            Say($"Linking {m.Id} to '{r.Facts.TypeName}'…", SpecSynthTheme.Muted);
            _handler.RequestLink(r.Facts.TypeId, m, (ok, message) => Dispatcher.BeginInvoke(new Action(() =>
            {
                Say(message, ok ? SpecSynthTheme.Teal : SpecSynthTheme.Amber);
                button.IsEnabled = true;
                if (ok) button.Content = "Linked ✓";
            })));
            _event?.Raise();
        }

        private static Brush Colour(QueryCheckStatus s) =>
            s == QueryCheckStatus.Pass ? SpecSynthTheme.Teal : s == QueryCheckStatus.Fail ? SpecSynthTheme.Red : SpecSynthTheme.CannotVerify;

        private static string Short(QueryCheckStatus s) =>
            s == QueryCheckStatus.Pass ? "PASS" : s == QueryCheckStatus.Fail ? "FAIL" : "CANNOT VERIFY";

        private static string Kind(QueryCheckStatus s) =>
            s == QueryCheckStatus.Pass ? "PASS" : s == QueryCheckStatus.Fail ? "FAIL" : "CV";
    }
}
