using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SpecSynthAI.Services;
using SpecSynthAI.UI.Workflow;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// Material Importer, catalogue layout (2026-12-13, user: "use this image as reference for our material importer …
    /// use the color scheme, properties, information and style of our existing tool"): filter sections on the left,
    /// product cards in the middle, "View product" opens the existing detail tabs. The filter sections drive the same
    /// filter state as before (category / data status / readiness / properties), plus manufacturer, market, standard and
    /// evidence type. Every value on a card comes from the loaded catalogue; nothing is estimated.
    /// </summary>
    public sealed partial class MaterialImporterWindow
    {
        private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

        // new filters (state holders, like the existing combo boxes)
        private readonly ComboBox _manufacturer = new(), _market = new(), _standard = new(), _sourceType = new();
        private readonly StackPanel _nav = new();
        private readonly HashSet<string> _openSections = new(StringComparer.Ordinal) { "Categories" };
        private readonly WrapPanel _cards = new() { Margin = new Thickness(0, 0, 0, 8) };
        private readonly ScrollViewer _cardScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        private readonly TextBlock _noCards = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(4, 20, 4, 0), Visibility = Visibility.Collapsed };
        private readonly StackPanel _crumbs = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _scopeChip = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        private FrameworkElement _catalogueView = new Grid(), _detailView = new Grid();

        /// <summary>Products picked by a SynthIA answer ("Show all in the catalogue"); null = no assistant filter.</summary>
        private HashSet<CatalogueProduct>? _assistantScope;
        private string _assistantScopeLabel = "";

        private static readonly Regex StandardRx = new(@"\b(?:BS EN ISO|BS EN|EN ISO|EN|ISO|JIS|ASTM|DIN|BS|ACERMI)\s+(?:[A-Z]{1,2}\s+)?\d+(?:-\d+)?", RegexOptions.Compiled);

        // ================================================================== facets

        private IEnumerable<string> StandardsOf(CatalogueProduct p)
        {
            string env = p.Environmental is { } e ? ProductCatalogueWorkspace.Str(e, "standard") ?? "" : "";
            return StandardRx.Matches(p.Category + " " + p.Name + " " + env).Select(m => m.Value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private IEnumerable<string> SourceTypesOf(CatalogueProduct p)
        {
            if (_ws == null) return Enumerable.Empty<string>();
            return p.SourceIds.Concat(p.Variants.SelectMany(v => v.SourceIds)).Distinct(StringComparer.Ordinal)
                .Select(id => _ws.Sources.TryGetValue(id, out CatalogueSource? s) ? s.SourceType : "")
                .Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static IEnumerable<string> One(string s) => s.Length > 0 ? new[] { s } : Array.Empty<string>();

        private (ComboBox Box, string Title, string Noun, string Glyph, Func<CatalogueProduct, IEnumerable<string>> Keys)[] Facets() => new (ComboBox, string, string, string, Func<CatalogueProduct, IEnumerable<string>>)[]
        {
            (_category, "Categories", "categories", "", p => One(p.Category)),
            (_manufacturer, "Manufacturers", "manufacturers", "", p => One(p.Manufacturer)),
            (_dataStatus, "Data status", "statuses", "", p => One(p.DataStatus)),
            (_market, "Markets", "markets", "", p => One(p.Market)),
            (_standard, "Standards", "standards", "", StandardsOf),
            (_sourceType, "Evidence type", "types", "", SourceTypesOf),
        };

        private void FillFacetFilters(CatalogueWorkspace ws)
        {
            foreach (var f in Facets())
            {
                if (f.Box == _category || f.Box == _dataStatus) continue;   // filled by Load as before
                f.Box.ItemsSource = new[] { "All " + f.Noun }.Concat(ws.Products.SelectMany(f.Keys).Where(k => k.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase)).ToList();
                f.Box.SelectedIndex = 0;
            }
        }

        private IEnumerable<CatalogueProduct> ApplyFacetFilters(IEnumerable<CatalogueProduct> q)
        {
            foreach (var f in Facets())
            {
                if (f.Box == _category || f.Box == _dataStatus) continue;   // filtered by ApplyFilters as before
                if (f.Box.SelectedIndex > 0 && f.Box.SelectedItem is string want)
                {
                    var keys = f.Keys;
                    q = q.Where(p => keys(p).Contains(want, StringComparer.OrdinalIgnoreCase));
                }
            }
            if (_assistantScope != null) { var scope = _assistantScope; q = q.Where(scope.Contains); }
            return q;
        }

        private static readonly (string Label, Func<CatalogueProduct, bool> Test)[] ReadinessOptions =
        {
            ("Import ready", p => p.IsImportReady),
            ("Has incomplete variants", p => p.Variants.Any(v => v.Assessment.Readiness == VariantReadiness.Incomplete)),
            ("Has blocked variants", p => p.Variants.Any(v => v.Assessment.Readiness == VariantReadiness.Blocked)),
            ("No catalogue variants", p => p.Variants.Count == 0),
        };

        private bool AnyFilterOn =>
            Facets().Any(f => f.Box.SelectedIndex > 0) || _readiness.SelectedIndex > 0 || _selectedProperties.Count > 0 || _assistantScope != null;

        // ================================================================== left column

        private UIElement BuildFilterColumn()
        {
            var sp = new StackPanel();
            sp.Children.Add(_nav);

            // dataset card (replaces the reference's "Explore verified construction data" panel with the real catalogue numbers)
            var ds = new StackPanel { Margin = new Thickness(12, 12, 12, 12) };
            ds.Children.Add(SpecSynthTheme.Label("Catalogue workspace", SpecSynthTheme.Teal));
            _datasetLine.Foreground = SpecSynthTheme.Ink; _datasetLine.FontSize = 12; _datasetLine.Margin = new Thickness(0, 6, 0, 0);
            _pathLine.Foreground = SpecSynthTheme.Muted; _pathLine.FontSize = 10.5; _pathLine.Margin = new Thickness(0, 3, 0, 0);
            ds.Children.Add(_datasetLine); ds.Children.Add(_pathLine);
            var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };
            tiles.Children.Add(MiniStat("Products", _tProducts, SpecSynthTheme.Ink));
            tiles.Children.Add(MiniStat("Variants", _tVariants, SpecSynthTheme.Ink));
            tiles.Children.Add(MiniStat("Manufacturers", _tManufacturers, SpecSynthTheme.Ink));
            tiles.Children.Add(MiniStat("Import eligible", _tEligible, SpecSynthTheme.Teal));
            tiles.Children.Add(MiniStat("Incomplete", _tIncomplete, SpecSynthTheme.Amber));
            ds.Children.Add(tiles);
            _statusLine.Foreground = SpecSynthTheme.Muted;
            ds.Children.Add(_statusLine);
            sp.Children.Add(SpecSynthTheme.Card(ds, new Thickness(0, 4, 0, 0)));

            return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 4, 0) };
        }

        /// <summary>Rebuilds the filter sections (titles, counts, the selected option).</summary>
        private void RebuildNav()
        {
            _nav.Children.Clear();
            if (AnyFilterOn)
            {
                var clear = new TextBlock { Text = "✕  Clear all filters", Foreground = SpecSynthTheme.Accent, FontSize = 12, Cursor = Cursors.Hand, Margin = new Thickness(4, 0, 0, 8) };
                clear.MouseLeftButtonUp += (_, _) => ClearFilters();
                _nav.Children.Add(clear);
            }
            List<CatalogueProduct> all = _ws?.Products ?? new List<CatalogueProduct>();

            foreach (var f in Facets())
            {
                // order as in the reference: Categories, Manufacturers, Data status, Variant readiness, …, Technical properties, Standards, …
                if (f.Box == _market) AddReadinessSection(all);
                if (f.Box == _standard) AddPropertiesSection(all);
                var options = (f.Box.ItemsSource as IEnumerable<string>)?.Skip(1).ToList() ?? new List<string>();
                var keys = f.Keys;
                var rows = options.Select((o, i) => (o, all.Count(p => keys(p).Contains(o, StringComparer.OrdinalIgnoreCase)), i + 1)).ToList();
                ComboBox box = f.Box;
                _nav.Children.Add(NavSection(f.Title, f.Glyph, $"{options.Count} {f.Noun}", box.SelectedIndex > 0 ? box.SelectedItem as string : null,
                    () => SectionOptions(rows.Select(r => (r.o, r.Item2, box.SelectedIndex == r.Item3,
                        (Action)(() => SetFilter(box, box.SelectedIndex == r.Item3 ? 0 : r.Item3)))).ToList())));
            }
        }

        private void AddReadinessSection(List<CatalogueProduct> all)
        {
            var rows = ReadinessOptions.Select((o, i) => (o.Label, all.Count(o.Test), _readiness.SelectedIndex == i + 1,
                (Action)(() => SetFilter(_readiness, _readiness.SelectedIndex == i + 1 ? 0 : i + 1)))).ToList();
            _nav.Children.Add(NavSection("Variant readiness", "", $"{ReadinessOptions.Length} statuses",
                _readiness.SelectedIndex > 0 ? ReadinessOptions[_readiness.SelectedIndex - 1].Label : null, () => SectionOptions(rows)));
        }

        private void AddPropertiesSection(List<CatalogueProduct> all)
        {
            List<string> props = _ws?.FilterProperties ?? new List<string>();
            _nav.Children.Add(NavSection("Technical properties", "", $"{props.Count} properties",
                _selectedProperties.Count > 0 ? $"{_selectedProperties.Count} selected · {(_match.SelectedIndex == 1 ? "any" : "all")}" : null, () =>
                {
                    var sp = new StackPanel();
                    var mode = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
                    mode.Children.Add(MiniChip("Match ALL", _match.SelectedIndex == 0, () => SetFilter(_match, 0)));
                    mode.Children.Add(MiniChip("Match ANY", _match.SelectedIndex == 1, () => SetFilter(_match, 1)));
                    sp.Children.Add(mode);
                    foreach (string name in props)
                    {
                        string n = name;
                        var cb = new CheckBox
                        {
                            Content = $"{n}  ({all.Count(p => p.HasProperty(n))})", IsChecked = _selectedProperties.Contains(n),
                            Margin = new Thickness(2, 3, 2, 3), FontSize = 11.5, Foreground = SpecSynthTheme.Ink
                        };
                        cb.Checked += (_, _) => { _selectedProperties.Add(n); ShowCatalogue(); ApplyFilters(); RebuildNav(); };
                        cb.Unchecked += (_, _) => { _selectedProperties.Remove(n); ShowCatalogue(); ApplyFilters(); RebuildNav(); };
                        sp.Children.Add(cb);
                    }
                    sp.Children.Add(Muted("ALL = every ticked property is declared; ANY = at least one.", 10.5, new Thickness(2, 4, 0, 0)));
                    return sp;
                }));
        }

        private void SetFilter(ComboBox box, int index)
        {
            box.SelectedIndex = index;   // SelectionChanged → ApplyFilters
            ShowCatalogue();
            RebuildNav();
        }

        private void ClearFilters()
        {
            _syncing = true;
            foreach (var f in Facets()) f.Box.SelectedIndex = 0;
            _readiness.SelectedIndex = 0;
            _match.SelectedIndex = 0;
            _selectedProperties.Clear();
            _assistantScope = null;
            _syncing = false;
            ShowCatalogue();
            ApplyFilters();
            RebuildNav();
        }

        /// <summary>One filter section: icon, title, "(n categories)" or the chosen option, chevron; click opens the options.</summary>
        private UIElement NavSection(string title, string glyph, string summary, string? chosen, Func<UIElement> options)
        {
            bool open = _openSections.Contains(title);
            var head = new Grid { Cursor = Cursors.Hand, Background = Brushes.Transparent };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var iconBox = new Border
            {
                Width = 34, Height = 34, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 12, 0),
                Background = SpecSynthTheme.BgInput, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                Child = GlyphText(glyph, 15, chosen != null ? SpecSynthTheme.Blue : SpecSynthTheme.Accent)
            };
            head.Children.Add(iconBox);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink });
            text.Children.Add(new TextBlock
            {
                Text = chosen ?? $"({summary})", FontSize = 11.5, Foreground = chosen != null ? SpecSynthTheme.Accent : SpecSynthTheme.Muted,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0), ToolTip = chosen
            });
            Grid.SetColumn(text, 1);
            head.Children.Add(text);
            var chev = GlyphText(open ? "" : "", 11, SpecSynthTheme.Muted);
            chev.VerticalAlignment = VerticalAlignment.Center; chev.Margin = new Thickness(8, 0, 2, 0);
            Grid.SetColumn(chev, 2);
            head.Children.Add(chev);
            head.MouseLeftButtonUp += (_, _) =>
            {
                if (!_openSections.Remove(title)) _openSections.Add(title);
                RebuildNav();
            };

            var sp = new StackPanel();
            sp.Children.Add(head);
            if (open)
            {
                var body = new Border { Margin = new Thickness(0, 10, 0, 0), Child = options() };
                sp.Children.Add(body);
            }
            var card = new Border
            {
                Child = sp, Background = SpecSynthTheme.Panel, BorderBrush = chosen != null ? SpecSynthTheme.Blue : SpecSynthTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            card.MouseEnter += (_, _) => { if (chosen == null) card.BorderBrush = SpecSynthTheme.BorderStrong; };
            card.MouseLeave += (_, _) => { if (chosen == null) card.BorderBrush = SpecSynthTheme.Line; };
            return card;
        }

        private static UIElement SectionOptions(IEnumerable<(string Label, int Count, bool On, Action Pick)> rows)
        {
            var sp = new StackPanel();
            var list = rows.ToList();
            if (list.Count == 0) sp.Children.Add(Muted("Nothing in the loaded catalogue.", 11, new Thickness(2)));
            foreach (var r in list)
            {
                var g = new Grid { Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(0, 1, 0, 1) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = new TextBlock
                {
                    Text = (r.On ? "● " : "") + r.Label, FontSize = 11.5, TextWrapping = TextWrapping.Wrap,
                    Foreground = r.On ? SpecSynthTheme.Accent : SpecSynthTheme.Ink, FontWeight = r.On ? FontWeights.SemiBold : FontWeights.Normal
                };
                g.Children.Add(label);
                var n = new TextBlock { Text = r.Count.ToString(), FontSize = 11, FontFamily = SpecSynthTheme.Mono, Foreground = SpecSynthTheme.Muted, Margin = new Thickness(8, 0, 0, 0) };
                Grid.SetColumn(n, 1);
                g.Children.Add(n);
                var row = new Border { Child = g, Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(6), Background = r.On ? SpecSynthTheme.Raised : Brushes.Transparent };
                row.MouseEnter += (_, _) => row.Background = SpecSynthTheme.Raised;
                row.MouseLeave += (_, _) => row.Background = r.On ? SpecSynthTheme.Raised : Brushes.Transparent;
                Action pick = r.Pick;
                row.MouseLeftButtonUp += (_, e) => { e.Handled = true; pick(); };
                sp.Children.Add(row);
            }
            return new ScrollViewer { Content = sp, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        private static Border MiniChip(string text, bool on, Action click)
        {
            var b = new Border
            {
                Child = new TextBlock { Text = text, FontSize = 11, Foreground = on ? Brushes.White : SpecSynthTheme.Ink },
                Background = on ? SpecSynthTheme.Blue : SpecSynthTheme.Raised, BorderBrush = on ? SpecSynthTheme.Blue : SpecSynthTheme.BorderStrong,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3, 10, 4),
                Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand
            };
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
            return b;
        }

        private static Border MiniStat(string label, TextBlock value, Brush colour)
        {
            value.Foreground = colour;
            if (value.Text.Length == 0) value.Text = "—";
            value.Margin = new Thickness(0, 2, 0, 0);
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = label, FontSize = 10.5, Foreground = SpecSynthTheme.Muted, TextTrimming = TextTrimming.CharacterEllipsis });
            s.Children.Add(value);
            return new Border
            {
                Child = s, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 10, 7), Margin = new Thickness(0, 0, 6, 6)
            };
        }

        private static TextBlock GlyphText(string glyph, double size, Brush colour) => new()
        {
            Text = glyph, FontFamily = IconFont, FontSize = size, Foreground = colour,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };

        // ================================================================== breadcrumb + views

        private void UpdateCrumbs()
        {
            _crumbs.Children.Clear();
            bool detail = _detailView.Visibility == Visibility.Visible && _product != null;
            void Crumb(string text, Action? click, bool strong)
            {
                if (_crumbs.Children.Count > 0)
                    _crumbs.Children.Add(new TextBlock { Text = "  /  ", Foreground = SpecSynthTheme.Muted, FontSize = 12.5 });
                var t = new TextBlock
                {
                    Text = text, FontSize = 12.5, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = click != null ? SpecSynthTheme.Ink : SpecSynthTheme.Muted, MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis
                };
                if (click != null) { t.Cursor = Cursors.Hand; t.MouseLeftButtonUp += (_, _) => click(); }
                _crumbs.Children.Add(t);
            }
            Crumb("Material Importer", detail || AnyFilterOn ? ClearFiltersAndShow : null, true);
            Crumb("Product catalogue", detail ? ShowCatalogue : null, true);
            string tail = _category.SelectedIndex > 0 && _category.SelectedItem is string c ? c : "Construction products";
            if (detail) Crumb(_product!.Name, null, false);
            else Crumb(tail, null, false);

            _scopeChip.Visibility = _assistantScope != null && !detail ? Visibility.Visible : Visibility.Collapsed;
            if (_assistantScope != null)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new TextBlock { Text = "✦ SynthIA: " + _assistantScopeLabel, FontSize = 11.5, Foreground = SpecSynthTheme.Ink, MaxWidth = 260, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(new TextBlock { Text = "   ✕", FontSize = 11.5, Foreground = SpecSynthTheme.Muted });
                _scopeChip.Child = row;
                _scopeChip.Background = SpecSynthTheme.Raised; _scopeChip.BorderBrush = SpecSynthTheme.Blue; _scopeChip.BorderThickness = new Thickness(1);
                _scopeChip.CornerRadius = new CornerRadius(12); _scopeChip.Padding = new Thickness(10, 4, 10, 4); _scopeChip.Cursor = Cursors.Hand;
                _scopeChip.ToolTip = "Products picked by SynthIA. Click to show the whole catalogue again.";
            }
            bool sortVisible = !detail;
            _count.Visibility = _sort.Visibility = _direction.Visibility = sortVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ClearFiltersAndShow() { ClearFilters(); }

        private void ShowCatalogue()
        {
            if (_catalogueView.Visibility != Visibility.Visible)
            {
                _detailView.Visibility = Visibility.Collapsed;
                _catalogueView.Visibility = Visibility.Visible;
            }
            UpdateCrumbs();
        }

        /// <summary>Opens a product in the detail view (the existing tabs + import eligibility). tab: 0 Overview, 1 Properties, 2 Variants.</summary>
        private void ShowDetail(CatalogueProduct p, CatalogueVariant? v = null, int tab = 0)
        {
            if (_product != p) SelectProduct(p);
            if (v != null && _variant != v)
            {
                _syncing = true; _variantPicker.SelectedItem = v; _syncing = false;
                SelectVariant(v);
            }
            _tabs.SelectedIndex = tab;
            _catalogueView.Visibility = Visibility.Collapsed;
            _detailView.Visibility = Visibility.Visible;
            UpdateCrumbs();
        }

        private FrameworkElement BuildCardArea()
        {
            _scopeChip.MouseLeftButtonUp += (_, _) => { _assistantScope = null; ApplyFilters(); RebuildNav(); };
            // cards fill the width: as many ~236 px columns as fit, each stretched to share the row
            _cardScroll.SizeChanged += (_, e) =>
            {
                double avail = Math.Max(240, e.NewSize.Width - 20);
                int cols = Math.Max(1, (int)(avail / 236));
                _cards.ItemWidth = Math.Floor(avail / cols);
            };
            var sp = new StackPanel();
            sp.Children.Add(_noCards);
            sp.Children.Add(_cards);
            _cardScroll.Content = sp;
            return _cardScroll;
        }

        private FrameworkElement BuildDetailView()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var back = SpecSynthTheme.CreateSecondaryButton("‹  Back to catalogue");
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0, 0, 0, 10);
            back.Click += (_, _) => ShowCatalogue();
            g.Children.Add(back);
            UIElement detail = BuildDetail();
            Grid.SetRow(detail, 1);
            g.Children.Add(detail);
            return g;
        }

        // ================================================================== product cards

        private void RenderCards(List<CatalogueProduct> items)
        {
            _cards.Children.Clear();
            _noCards.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            _noCards.Text = _ws == null ? "No catalogue loaded. Click 'Open catalogue'." : "No products match these filters.";
            _noCards.Foreground = SpecSynthTheme.Muted;
            foreach (CatalogueProduct p in items) _cards.Children.Add(ProductTile(p));
            _cardScroll.ScrollToTop();
        }

        private UIElement ProductTile(CatalogueProduct p)
        {
            var sp = new StackPanel();
            var image = new Border
            {
                Height = 128, CornerRadius = new CornerRadius(8), Background = SpecSynthTheme.BgInput, Margin = new Thickness(0, 0, 0, 10),
                Child = new Viewbox { Child = MaterialBlock(KindOf(p)), Stretch = Stretch.Uniform, Margin = new Thickness(18, 12, 18, 12) }
            };
            sp.Children.Add(image);

            var (statusText, statusBrush, statusGlyph) = CardStatus(p);
            var status = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            var dot = GlyphText(statusGlyph, 11, statusBrush);
            dot.Margin = new Thickness(0, 1, 6, 0);
            status.Children.Add(dot);
            status.Children.Add(new TextBlock { Text = statusText, FontSize = 11.5, Foreground = statusBrush });
            sp.Children.Add(status);

            sp.Children.Add(new TextBlock
            {
                Text = p.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink, TextWrapping = TextWrapping.Wrap,
                Height = 38, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = p.Name
            });
            sp.Children.Add(new TextBlock { Text = Or(p.Manufacturer, "manufacturer not supplied"), FontSize = 12, Foreground = SpecSynthTheme.Muted, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            sp.Children.Add(new TextBlock
            {
                Text = KeyFact(p), FontSize = 11, FontFamily = SpecSynthTheme.Mono, Foreground = SpecSynthTheme.Accent,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 6, 0, 10), ToolTip = p.Category
            });

            var view = SpecSynthTheme.CreateSecondaryButton("View product");
            view.HorizontalAlignment = HorizontalAlignment.Stretch;
            view.Padding = new Thickness(10, 8, 10, 8);
            view.FontSize = 12.5;
            view.Click += (_, _) => ShowDetail(p);
            sp.Children.Add(view);

            bool current = _product == p;
            var card = new Border
            {
                Child = sp, Margin = new Thickness(0, 0, 14, 14), Padding = new Thickness(10, 10, 10, 12),
                Background = SpecSynthTheme.Panel, BorderBrush = current ? SpecSynthTheme.Blue : SpecSynthTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Cursor = Cursors.Hand
            };
            card.MouseEnter += (_, _) => card.BorderBrush = SpecSynthTheme.Blue;
            card.MouseLeave += (_, _) => card.BorderBrush = current ? SpecSynthTheme.Blue : SpecSynthTheme.Line;
            image.MouseLeftButtonUp += (_, _) => ShowDetail(p);
            return card;
        }

        private static (string Text, Brush Colour, string Glyph) CardStatus(CatalogueProduct p)
        {
            if (p.IsImportReady)
                return (p.Variants.Count > 0 ? $"Import eligible · {p.EligibleCount}/{p.Variants.Count} variants" : "Import eligible", SpecSynthTheme.Teal, "");
            if (p.Variants.Count == 0) return ("No catalogue variants", SpecSynthTheme.Muted, "");
            if (p.Variants.All(v => v.Assessment.Readiness == VariantReadiness.Blocked)) return ("Blocked", SpecSynthTheme.Red, "");
            return ("Incomplete", SpecSynthTheme.Amber, "");
        }

        /// <summary>One published value for the card: λ (range over the variants), else density, else the variant count.</summary>
        private static string KeyFact(CatalogueProduct p)
        {
            var lambdas = p.Variants.Select(v => v.ThermalConductivityWmK).Where(x => x is > 0).Select(x => x!.Value).ToList();
            if (lambdas.Count == 0 && p.Number("thermal_conductivity_W_mK") is double pl) lambdas.Add(pl);
            if (lambdas.Count > 0)
            {
                double lo = lambdas.Min(), hi = lambdas.Max();
                string l = lo == hi ? ProductCatalogueWorkspace.Fmt(lo) : $"{ProductCatalogueWorkspace.Fmt(lo)}–{ProductCatalogueWorkspace.Fmt(hi)}";
                return $"λ {l} W/(m·K)" + (p.Variants.Count > 0 ? $" · {p.Variants.Count} var." : "");
            }
            if (p.SortValue("density_kg_m3") is double d) return $"ρ {ProductCatalogueWorkspace.Fmt(d)} kg/m³";
            return p.Variants.Count > 0 ? $"{p.Variants.Count} variant{(p.Variants.Count == 1 ? "" : "s")}" : Or(p.MaterialGroup, p.Category);
        }

        // ================================================================== material picture (drawn, no photos)

        private enum BlockShape { Cube, Stack, Board, Panel, Glass }

        private static (MaterialKind Kind, BlockShape Shape) KindOf(CatalogueProduct p)
        {
            string t = (p.Category + " " + p.Name + " " + p.MaterialFamily + " " + p.MaterialGroup).ToLowerInvariant();
            bool Has(params string[] w) => w.Any(t.Contains);
            if (Has("glass unit", "glazing", "architectural glass", "coated glass", "float glass")) return (MaterialKind.Glass, BlockShape.Glass);
            if (Has("sandwich panel", "cladding", "facade panel", "façade panel", "composite panel")) return (MaterialKind.Metal, BlockShape.Panel);
            if (Has("wool", "insulat", "pir", "pur", "polyiso", "eps", "xps", "polystyrene", "cork", "phenolic", "aerogel", "wood fibre", "cellulose", "hemp"))
                return (MaterialKind.Insulation, BlockShape.Stack);
            if (Has("membrane", "vapour", "vapor", "breather", "foil")) return (MaterialKind.Membrane, BlockShape.Board);
            if (Has("render", "plaster ", "stucco")) return (MaterialKind.Render, BlockShape.Board);
            if (Has("gypsum", "plasterboard", "board", "cement particle", "fibre cement", "fiber cement")) return (MaterialKind.Board, BlockShape.Board);
            if (Has("brick", "block", "masonry", "clay", "stone", "calcium silicate", "aac", "aerated")) return (MaterialKind.Masonry, BlockShape.Cube);
            if (Has("concrete", "screed", "mortar", "cement")) return (MaterialKind.Concrete, BlockShape.Cube);
            if (Has("timber", "wood", "clt", "osb", "plywood", "lvl", "glulam")) return (MaterialKind.Timber, BlockShape.Cube);
            if (Has("steel", "metal", "alumin", "zinc", "copper")) return (MaterialKind.Metal, BlockShape.Panel);
            return (MaterialKind.Other, BlockShape.Cube);
        }

        /// <summary>Small isometric block in the layer colours of the wall drawings (LayerVisuals), hatched like a section.</summary>
        private static FrameworkElement MaterialBlock((MaterialKind Kind, BlockShape Shape) m)
        {
            double c = 0.866, s = 0.5;
            (double dl, double dr, double h) = m.Shape switch
            {
                BlockShape.Stack => (86.0, 86.0, 42.0),
                BlockShape.Board => (92.0, 92.0, 14.0),
                BlockShape.Panel => (96.0, 22.0, 84.0),
                BlockShape.Glass => (84.0, 10.0, 92.0),
                _ => (72.0, 72.0, 72.0)
            };
            double w = (dl + dr) * c, top = 2, cx = dl * c;
            Point T = new(cx, top), R = new(cx + dr * c, top + dr * s), F = new(cx + dr * c - dl * c, top + (dl + dr) * s), L = new(0, top + dl * s);
            Point Down(Point p, double d) => new(p.X, p.Y + d);
            var canvas = new Canvas { Width = w, Height = top + (dl + dr) * s + h + 2 };

            Color baseC = LayerVisuals.ColourOf(m.Kind);
            Color Shade(double f) => Color.FromArgb(m.Shape == BlockShape.Glass ? (byte)150 : (byte)255,
                (byte)Math.Clamp(baseC.R * f, 0, 255), (byte)Math.Clamp(baseC.G * f, 0, 255), (byte)Math.Clamp(baseC.B * f, 0, 255));
            var edge = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0));
            void Face(Brush fill, params Point[] pts) => canvas.Children.Add(new Polygon
            {
                Points = new PointCollection(pts), Fill = fill, Stroke = m.Shape == BlockShape.Glass ? SpecSynthTheme.Muted : edge, StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round
            });
            void DrawLine(Point a, Point b, Brush br) => canvas.Children.Add(new System.Windows.Shapes.Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = br, StrokeThickness = 1 });

            Brush leftFill = m.Shape == BlockShape.Glass ? new SolidColorBrush(Shade(0.75)) : LayerVisuals.Fill(m.Kind);
            Face(leftFill, L, F, Down(F, h), Down(L, h));
            Face(new SolidColorBrush(Shade(0.55)), F, R, Down(R, h), Down(F, h));
            Face(new SolidColorBrush(Shade(1.25)), T, R, F, L);

            if (m.Shape == BlockShape.Stack)
                for (int i = 1; i < 3; i++)
                {
                    double y = h * i / 3;
                    DrawLine(Down(L, y), Down(F, y), edge); DrawLine(Down(F, y), Down(R, y), edge);
                }
            if (m.Shape == BlockShape.Panel)
                for (int i = 1; i < 6; i++)
                {
                    Point a = new(L.X + (F.X - L.X) * i / 6, L.Y + (F.Y - L.Y) * i / 6);
                    DrawLine(a, Down(a, h), edge);
                }
            if (m.Shape == BlockShape.Glass)
            {
                var hl = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255));
                Point a = new(L.X + (F.X - L.X) * 0.25, L.Y + (F.Y - L.Y) * 0.25 + h * 0.2);
                Point b = new(L.X + (F.X - L.X) * 0.55, L.Y + (F.Y - L.Y) * 0.55 + h * 0.05);
                DrawLine(a, Down(b, h * 0.1), hl);
            }
            return canvas;
        }
    }
}
