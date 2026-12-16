using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using SpecSynthAI.Models;
using SpecSynthAI.Services;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// Material Importer — "Construction Product Intelligence".
    /// Workflow: open catalogue → filter in Product Explorer → choose a product → choose an exact
    /// catalogue variant → automatic variant-level verification → Import into Revit.
    /// Eligibility comes from <see cref="ProductCatalogueWorkspace"/>; the existing
    /// RevitMaterialCreationService validation runs again before the request is sent.
    /// </summary>
    /// 2026-12-13 (user: "use this image as reference for our material importer, rename specsynth ai assistant to SynthIA,
    /// use the color scheme, properties, information and style of our existing tool"): the page is now laid out like a
    /// product catalogue: top search bar, filter sections on the left (MaterialImporterWindow.Catalogue.cs), product cards
    /// in the middle, "View product" opens the existing detail tabs + import eligibility, and the SynthIA assistant on the
    /// right (MaterialImporterWindow.SynthIA.cs). Filters, checks and the import path are the same as before.
    public sealed partial class MaterialImporterWindow : Window
    {
        public event Action<Product>? ImportRequested;

        private CatalogueWorkspace? _ws;
        private CatalogueProduct? _product;
        private CatalogueVariant? _variant;
        private bool _syncing;

        // header / dataset card
        private readonly TextBlock _datasetLine = new() { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _pathLine = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
        private readonly TextBlock _statusLine = new() { Margin = new Thickness(0, 8, 0, 0), FontSize = 11, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock _tProducts = TileValue(), _tVariants = TileValue(), _tManufacturers = TileValue(),
                                   _tEligible = TileValue(), _tIncomplete = TileValue();
        private readonly Button _exportQuality = new() { Content = "Export quality report", Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
        private readonly Button _exportSku = new() { Content = "Export SKU readiness", Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };

        // explorer
        private readonly TextBox _search = new() { Padding = new Thickness(8, 6, 8, 6) };
        private readonly ComboBox _category = new();
        private readonly ComboBox _dataStatus = new();
        private readonly ComboBox _readiness = new();
        private readonly ComboBox _match = new();
        private readonly ComboBox _sort = new() { MinWidth = 210 };
        private readonly ComboBox _direction = new() { MinWidth = 110 };
        private readonly TextBlock _count = new() { Margin = new Thickness(0, 0, 12, 0), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        private readonly HashSet<string> _selectedProperties = new(StringComparer.Ordinal);

        // detail
        private readonly TabControl _tabs = new() { Margin = new Thickness(8) };
        private readonly StackPanel _overview = new(), _properties = new(), _variantDetail = new(), _compare = new(), _quality = new();
        private readonly ComboBox _variantPicker = new() { Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 6, 8, 6) };
        private readonly TextBox _raw = new()
        {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontSize = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0)
        };

        // eligibility
        private readonly TextBlock _eligibility = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10) };
        private readonly Button _import = new() { Content = "Import into Revit", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 7, 16, 7) };

        /// <summary>2026-12-15: set by the SpecSynth.AI Assistant's SynthIA icon before it opens this window (read once on Loaded).</summary>
        public static bool OpenWithSynthIA;

        public MaterialImporterWindow()
        {
            Title = "SpecSynth AI | Material Importer";
            Width = 1500; Height = 940; MinWidth = 1150; MinHeight = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = SpecSynthTheme.Ground;
            Loaded += (_, _) =>
            {
                SpecSynthTheme.Apply(this);
                // 2026-12-15: opened from the SynthIA icon in the SpecSynth.AI Assistant: SynthIA open, the question box ready
                if (OpenWithSynthIA) { OpenWithSynthIA = false; SetAssistant(AssistantState.Open); }
            };
            BuildUi();
            LoadDefault();
        }

        // ================================================================== layout

        private void BuildUi()
        {
            var root = new Grid { Margin = new Thickness(18, 14, 18, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // -- top bar (reference: brand, wide search, actions)
            var bar = new Grid { Margin = new Thickness(14, 10, 14, 10) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            FrameworkElement brand = SpecSynthTheme.Brandbar("Material Importer");
            brand.Margin = new Thickness(0, 0, 24, 0);
            brand.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(brand);

            var searchRow = new Grid { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var searchHost = new Grid();
            _search.Padding = new Thickness(32, 8, 10, 8);
            _search.FontSize = 13;
            var lens = GlyphText("", 13, SpecSynthTheme.Muted);
            lens.Margin = new Thickness(11, 0, 0, 0); lens.VerticalAlignment = VerticalAlignment.Center; lens.HorizontalAlignment = HorizontalAlignment.Left; lens.IsHitTestVisible = false;
            var hint = Muted("Search products, manufacturers, IDs or variants", 13, new Thickness(33, 0, 0, 0));
            hint.VerticalAlignment = VerticalAlignment.Center; hint.IsHitTestVisible = false;
            searchHost.Children.Add(_search); searchHost.Children.Add(lens); searchHost.Children.Add(hint);
            _search.TextChanged += (_, _) =>
            {
                hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (_search.Text.Length > 0) ShowCatalogue();
                ApplyFilters();
            };
            _search.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { ShowCatalogue(); ApplyFilters(); } };
            searchRow.Children.Add(searchHost);
            var go = SpecSynthTheme.CreatePrimaryButton("Search");
            go.Margin = new Thickness(8, 0, 0, 0); go.Padding = new Thickness(18, 8, 18, 8);
            go.Click += (_, _) => { ShowCatalogue(); ApplyFilters(); };
            Grid.SetColumn(go, 1);
            searchRow.Children.Add(go);
            Grid.SetColumn(searchRow, 1);
            bar.Children.Add(searchRow);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            var open = SpecSynthTheme.CreateSecondaryButton("Open catalogue");
            open.Click += (_, _) => Browse();
            _exportQuality.Click += (_, _) => Export("SpecSynth_catalogue_quality_report", ProductCatalogueWorkspace.ExportQualityReport);
            _exportSku.Click += (_, _) => Export("SpecSynth_SKU_readiness", ProductCatalogueWorkspace.ExportSkuReadiness);
            _assistantToggle.Click += (_, _) => SetAssistant(_assistantHidden || _assistantMinimised ? AssistantState.Open : AssistantState.Hidden);
            foreach (Button b in new[] { _exportQuality, _exportSku })
            {
                b.Background = SpecSynthTheme.Raised; b.Foreground = SpecSynthTheme.Ink; b.BorderBrush = SpecSynthTheme.BorderStrong;
            }
            foreach (Button b in new[] { open, _exportQuality, _exportSku, _assistantToggle }) { b.Padding = new Thickness(12, 8, 12, 8); b.Margin = new Thickness(8, 0, 0, 0); actions.Children.Add(b); }
            Grid.SetColumn(actions, 2);
            bar.Children.Add(actions);
            root.Children.Add(SpecSynthTheme.Card(bar, new Thickness(0, 0, 0, 10)));

            // -- breadcrumb + sort row
            var crumbRow = new DockPanel { Margin = new Thickness(4, 0, 0, 10), LastChildFill = false };
            var sortRow = new StackPanel { Orientation = Orientation.Horizontal };
            _direction.ItemsSource = new[] { "Low → High", "High → Low" }; _direction.SelectedIndex = 0;
            _direction.Margin = new Thickness(6, 0, 0, 0);
            sortRow.Children.Add(_scopeChip);
            sortRow.Children.Add(_count);
            sortRow.Children.Add(_sort);
            sortRow.Children.Add(_direction);
            DockPanel.SetDock(sortRow, Dock.Right);
            crumbRow.Children.Add(sortRow);
            crumbRow.Children.Add(_crumbs);
            Grid.SetRow(crumbRow, 1);
            root.Children.Add(crumbRow);

            _match.ItemsSource = new[] { "Match ALL", "Match ANY" }; _match.SelectedIndex = 0;
            _readiness.ItemsSource = new[] { "All variant readiness", "Import ready", "Has incomplete variants", "Has blocked variants", "No catalogue variants" };
            _readiness.SelectedIndex = 0;
            foreach (ComboBox c in new[] { _category, _dataStatus, _readiness, _match, _sort, _direction, _manufacturer, _market, _standard, _sourceType })
                c.SelectionChanged += (_, _) => ApplyFilters();

            // -- body: filters | cards or product detail | SynthIA
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(272) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(_assistantColumn);

            body.Children.Add(BuildFilterColumn());

            var centre = new Grid { Margin = new Thickness(12, 0, 12, 0) };
            _catalogueView = BuildCardArea();
            centre.Children.Add(_catalogueView);
            _detailView = BuildDetailView();
            _detailView.Visibility = Visibility.Collapsed;
            centre.Children.Add(_detailView);
            Grid.SetColumn(centre, 1);
            body.Children.Add(centre);

            FrameworkElement assistant = BuildAssistant();
            Grid.SetColumn(assistant, 2);
            body.Children.Add(assistant);

            Grid.SetRow(body, 2);
            root.Children.Add(body);

            Content = root;
            UpdateCrumbs();
        }

        private UIElement BuildDetail()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _tabs.Items.Add(Tab("Overview", "Product identity, catalogue status, classification and completeness overview.", _overview));
            _tabs.Items.Add(Tab("Properties & evidence", "Declared technical properties with their status, linked evidence and source documents.", _properties));

            var variants = new StackPanel();
            var pickerLabel = SpecSynthTheme.Label("Product thickness / variant", SpecSynthTheme.Ink);
            variants.Children.Add(pickerLabel);
            _variantPicker.DisplayMemberPath = nameof(CatalogueVariant.Display);
            _variantPicker.SelectionChanged += (_, _) => { if (!_syncing) SelectVariant(_variantPicker.SelectedItem as CatalogueVariant); };
            variants.Children.Add(_variantPicker);
            variants.Children.Add(_variantDetail);
            _tabs.Items.Add(Tab("Variants", "Choose an exact catalogue variant to inspect its own technical data, provenance and strict SKU import assessment.", variants));

            _tabs.Items.Add(Tab("Compare", "All catalogue variants of this product side by side. Values are shown as published; nothing is estimated.", _compare));
            _tabs.Items.Add(Tab("Data quality", "Completeness, QA flags and readiness reasons for this product and its variants.", _quality));

            _raw.FontFamily = SpecSynthTheme.Mono;
            _tabs.Items.Add(new TabItem { Header = "RAW JSON", Content = _raw });
            var tabsCard = SpecSynthTheme.Card(_tabs, new Thickness(0));
            grid.Children.Add(tabsCard);

            var elig = new StackPanel { Margin = new Thickness(14, 12, 14, 14) };
            elig.Children.Add(SpecSynthTheme.Label("Revit import eligibility", SpecSynthTheme.Ink));
            elig.Children.Add(new ScrollViewer { Content = _eligibility, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            _import.Click += (_, _) => RequestImport();
            elig.Children.Add(_import);
            var eligCard = SpecSynthTheme.Card(elig, new Thickness(0, 10, 0, 0));
            Grid.SetRow(eligCard, 1);
            grid.Children.Add(eligCard);
            return grid;
        }

        private static TabItem Tab(string header, string intro, Panel content)
        {
            var stack = new StackPanel { Margin = new Thickness(14, 12, 14, 14) };
            stack.Children.Add(Muted(intro, 12, new Thickness(0, 0, 0, 10)));
            stack.Children.Add(content);
            return new TabItem
            {
                Header = header.ToUpperInvariant(),
                Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }
            };
        }

        // ================================================================== loading

        private void LoadDefault()
        {
            string dir = Path.GetDirectoryName(GetType().Assembly.Location) ?? "";
            string? path = new[]
            {
                SpecSynthSettings.Current.ProductDatasetPath,
                Path.Combine(dir, "ProductCatalogue", "master-1.0", "products.json"),
                Path.Combine(dir, "specsynth_products_seed_v1.0.0.json"),
                Path.Combine(dir, "products.json")
            }.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
            if (path != null) Load(path);
            else
            {
                _datasetLine.Text = "No catalogue loaded.";
                _pathLine.Text = "Click 'Open catalogue' and select the master-1.0 products.json (with variants.json and sources.json next to it).";
                ShowEmptyDetail();
                RebuildNav();
                GreetAssistant();
            }
        }

        private void Browse()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Open SpecSynth product catalogue (products.json)",
                Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) == true) Load(dialog.FileName);
        }

        private void Load(string path)
        {
            try
            {
                System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
                _ws = ProductCatalogueWorkspace.Load(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SpecSynth AI - Catalogue loading failed", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            finally { System.Windows.Input.Mouse.OverrideCursor = null; }

            CatalogueWorkspace ws = _ws;
            _datasetLine.Text = $"Dataset: {ws.DatasetName}  |  Version: {ws.DatasetVersion}" +
                                (ws.ReleaseStatus.Length > 0 ? $"  |  Release: {ws.ReleaseStatus}" : "");
            _pathLine.Text = $"Products: {ws.SourcePath}   ·   {ws.Format}";
            _tProducts.Text = ws.Products.Count.ToString("N0");
            _tVariants.Text = ws.VariantCount.ToString("N0");
            _tManufacturers.Text = ws.ManufacturerCount.ToString("N0");
            _tEligible.Text = (ws.EligibleVariants + ws.StandaloneEligible).ToString("N0");
            _tIncomplete.Text = ws.IncompleteVariants.ToString("N0");
            _statusLine.Text = $"Catalogue loaded  ·  Eligible variants: {ws.EligibleVariants:N0}  ·  Incomplete variants: {ws.IncompleteVariants:N0}  ·  Blocked variants: {ws.BlockedVariants:N0}" +
                               (ws.StandaloneEligible > 0 ? $"  ·  Eligible standalone records: {ws.StandaloneEligible:N0}" : "") +
                               $"  ·  Sources: {ws.Sources.Count:N0}";
            _exportQuality.IsEnabled = _exportSku.IsEnabled = true;

            _syncing = true;
            _category.ItemsSource = new[] { "All categories" }.Concat(ws.Products.Select(p => p.Category).Where(c => c.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase)).ToList();
            _category.SelectedIndex = 0;
            _dataStatus.ItemsSource = new[] { "All data statuses" }.Concat(ws.Products.Select(p => p.DataStatus).Where(c => c.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c)).ToList();
            _dataStatus.SelectedIndex = 0;
            _readiness.SelectedIndex = 0;
            _sort.ItemsSource = new[] { "Sort: none", "Sort: product name" }.Concat(ws.NumericProperties.Select(p => "Sort: " + p)).ToList();
            _sort.SelectedIndex = 0;
            _selectedProperties.Clear();
            _match.SelectedIndex = 0;
            FillFacetFilters(ws);   // MaterialImporterWindow.Catalogue.cs: manufacturer, market, standard, evidence type
            _assistantScope = null;
            _syncing = false;

            RebuildNav();
            ApplyFilters();
            SelectProduct(null);
            ShowCatalogue();
            GreetAssistant();
        }

        // ================================================================== filtering

        private void ApplyFilters()
        {
            if (_syncing || _ws == null) return;
            IEnumerable<CatalogueProduct> q = _ws.Products;

            string text = _search.Text.Trim();
            if (text.Length > 0)
                q = q.Where(p => Contains(p.Name, text) || Contains(p.Manufacturer, text) || Contains(p.Id, text) ||
                                 Contains(p.Category, text) || p.Variants.Any(v => Contains(v.Id, text) || Contains(v.ProductCode, text)));
            if (_category.SelectedIndex > 0 && _category.SelectedItem is string cat)
                q = q.Where(p => string.Equals(p.Category, cat, StringComparison.OrdinalIgnoreCase));
            if (_dataStatus.SelectedIndex > 0 && _dataStatus.SelectedItem is string st)
                q = q.Where(p => string.Equals(p.DataStatus, st, StringComparison.OrdinalIgnoreCase));
            q = _readiness.SelectedIndex switch
            {
                1 => q.Where(p => p.IsImportReady),
                2 => q.Where(p => p.Variants.Any(v => v.Assessment.Readiness == VariantReadiness.Incomplete)),
                3 => q.Where(p => p.Variants.Any(v => v.Assessment.Readiness == VariantReadiness.Blocked)),
                4 => q.Where(p => p.Variants.Count == 0),
                _ => q
            };
            q = ApplyFacetFilters(q);   // MaterialImporterWindow.Catalogue.cs
            if (_selectedProperties.Count > 0)
                q = _match.SelectedIndex == 1
                    ? q.Where(p => _selectedProperties.Any(p.HasProperty))
                    : q.Where(p => _selectedProperties.All(p.HasProperty));

            List<CatalogueProduct> items = q.ToList();
            bool descending = _direction.SelectedIndex == 1;
            if (_sort.SelectedIndex == 1)
                items = (descending ? items.OrderByDescending(p => p.Name) : items.OrderBy(p => p.Name)).ToList();
            else if (_sort.SelectedIndex > 1 && _sort.SelectedItem is string s)
            {
                string field = s.Substring("Sort: ".Length);
                // Products without the value always go last; nothing is filled in.
                var with = items.Where(p => p.SortValue(field).HasValue);
                var without = items.Where(p => !p.SortValue(field).HasValue);
                items = (descending ? with.OrderByDescending(p => p.SortValue(field)) : with.OrderBy(p => p.SortValue(field)))
                    .Concat(without).ToList();
            }

            _count.Text = $"{items.Count:N0} product{(items.Count == 1 ? "" : "s")}";
            RenderCards(items);   // MaterialImporterWindow.Catalogue.cs
            UpdateCrumbs();
        }

        private static bool Contains(string? hay, string needle) =>
            hay != null && hay.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

        // ================================================================== selection

        private void SelectProduct(CatalogueProduct? product)
        {
            _product = product;
            _variant = null;
            _syncing = true;
            _variantPicker.ItemsSource = product?.Variants;
            _variantPicker.SelectedIndex = -1;
            _variantPicker.IsEnabled = product != null && product.Variants.Count > 0;
            _syncing = false;
            if (product == null) { ShowEmptyDetail(); return; }
            RenderAll();
        }

        private void SelectVariant(CatalogueVariant? variant)
        {
            _variant = variant;
            RenderAll();
        }

        private void RenderAll()
        {
            if (_product == null) return;
            RenderOverview(_product);
            RenderProperties(_product);
            RenderVariant(_product, _variant);
            RenderCompare(_product);
            RenderQuality(_product);
            RenderRaw(_product, _variant);
            RenderEligibility(_product, _variant);
        }

        private void ShowEmptyDetail()
        {
            foreach (Panel p in new Panel[] { _overview, _properties, _variantDetail, _compare, _quality }) p.Children.Clear();
            _overview.Children.Add(InfoCard("Select a product", "Choose a product from Product Explorer to inspect its identity, catalogue metadata, variant snapshot and completeness."));
            _properties.Children.Add(Muted("Select a product to see its declared properties and evidence.", 12, new Thickness(0)));
            _variantDetail.Children.Add(Muted("Select a product first.", 12, new Thickness(0, 10, 0, 0)));
            _compare.Children.Add(Muted("Select a product to compare its variants.", 12, new Thickness(0)));
            _quality.Children.Add(Muted("Select a product to review its data quality.", 12, new Thickness(0)));
            _raw.Text = "";
            _eligibility.Text = "Select a product and one of its catalogue variants. SpecSynth will assess the required technical values, provenance and linked source evidence.";
            _eligibility.Foreground = SpecSynthTheme.Muted;
            _import.IsEnabled = false;
        }

        // ================================================================== tabs

        private void RenderOverview(CatalogueProduct p)
        {
            _overview.Children.Clear();

            var idGrid = new Grid();
            idGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            idGrid.ColumnDefinitions.Add(new ColumnDefinition());
            idGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new Border
            {
                Width = 54, Height = 54, CornerRadius = new CornerRadius(10), Background = SpecSynthTheme.Raised,
                BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 14, 0),
                Child = new TextBlock { Text = "▦", FontSize = 26, Foreground = SpecSynthTheme.Accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            idGrid.Children.Add(icon);
            var idText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            idText.Children.Add(new TextBlock { Text = p.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink, TextWrapping = TextWrapping.Wrap });
            idText.Children.Add(Muted($"{p.Manufacturer}  ·  {p.Category}", 12, new Thickness(0, 3, 0, 0)));
            idText.Children.Add(new TextBlock { Text = $"PRODUCT ID  ·  {p.Id}", FontSize = 11, FontFamily = SpecSynthTheme.Mono, Foreground = SpecSynthTheme.Accent, Margin = new Thickness(0, 4, 0, 0) });
            Grid.SetColumn(idText, 1);
            idGrid.Children.Add(idText);
            var status = Badge(string.IsNullOrWhiteSpace(p.DataStatus) ? "STATUS NOT SUPPLIED" : p.DataStatus, StatusBrush(p.DataStatus));
            status.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(status, 2);
            idGrid.Children.Add(status);
            _overview.Children.Add(Box(idGrid));

            var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };   // 2026-12-13: 2 columns (was 3), the detail column is narrower next to SynthIA
            tiles.Children.Add(SmallTile("Catalogue variants", p.Variants.Count.ToString("N0"), SpecSynthTheme.Accent));
            tiles.Children.Add(SmallTile("Import-ready variants", p.StandaloneImport != null ? "standalone record" : p.EligibleCount.ToString("N0"), SpecSynthTheme.Teal));
            tiles.Children.Add(SmallTile("Data status", Or(p.DataStatus, "not supplied"), StatusBrush(p.DataStatus)));
            tiles.Children.Add(SmallTile("Parent thickness", PropText(p, "thickness_mm") ?? "not supplied in parent record", SpecSynthTheme.Ink));
            tiles.Children.Add(SmallTile("Thermal conductivity",
                _variant?.ThermalConductivityWmK is double vl ? $"{ProductCatalogueWorkspace.Fmt(vl)} W/(m·K)" : PropText(p, "thermal_conductivity_W_mK") ?? "not supplied", SpecSynthTheme.Ink));
            tiles.Children.Add(SmallTile("Thermal resistance",
                _variant?.DeclaredResistanceM2KW is double r ? $"{ProductCatalogueWorkspace.Fmt(r)} m²K/W (declared)" : "Not supplied", SpecSynthTheme.Ink));
            _overview.Children.Add(tiles);

            _overview.Children.Add(SectionLabel("Catalogue metadata"));
            _overview.Children.Add(Box(KeyValues(new (string, string)[]
            {
                ("Record origin", Or(p.RecordOrigin, "not supplied")),
                ("Dataset version", Or(p.DatasetVersionAdded, "not supplied")),
                ("Record status", Or(p.RecordStatus, "not supplied")),
                ("Provenance channel", Or(p.ProvenanceChannel, "not supplied")),
                ("Market", Or(p.Market, "not supplied")),
                ("Material group", Or(p.MaterialGroup, "not supplied")),
                ("Material family", Or(p.MaterialFamily, "not supplied")),
                ("Applications", p.Applications.Count == 0 ? "none declared" : string.Join(", ", p.Applications)),
                ("Revit mapping", p.RevitMaterialName.Length > 0 ? p.RevitMaterialName
                    : p.Variants.Count > 0 ? "generated per variant at import: '<product> - <variant ID>'" : "not supplied"),
                ("QA flags", p.QaFlags.Count == 0 ? "none supplied" : string.Join(", ", p.QaFlags)),
                ("Data status basis", Or(p.DataStatusBasis, "not supplied")),
            })));

            _overview.Children.Add(SectionLabel("Selected variant"));
            _overview.Children.Add(_variant == null
                ? Box(Muted(p.Variants.Count == 0 ? "This record has no catalogue variants." : "No variant selected. Open the VARIANTS tab to choose an exact thickness.", 12, new Thickness(0)))
                : Box(VariantSummary(_variant)));
        }

        private void RenderProperties(CatalogueProduct p)
        {
            _properties.Children.Clear();
            if (p.Properties.Count == 0)
                _properties.Children.Add(Box(Muted("No product-level properties are supplied in this record. Variant values are on the VARIANTS tab.", 12, new Thickness(0))));
            else
            {
                var grid = DataTable(p.Properties.OrderBy(x => x.Usable ? 0 : 1).ThenBy(x => x.Name).ToList(),
                    ("Property", nameof(CatalogueProperty.Name), 1.3), ("Value", nameof(CatalogueProperty.Value), 1.0),
                    ("Unit", nameof(CatalogueProperty.Unit), 0.6), ("Status", nameof(CatalogueProperty.Status), 1.3),
                    ("Use", nameof(CatalogueProperty.UsableLabel), 0.7), ("Evidence", nameof(CatalogueProperty.EvidenceId), 1.3),
                    ("Conditions", nameof(CatalogueProperty.Conditions), 1.4));
                _properties.Children.Add(grid);
                _properties.Children.Add(Muted("'not usable' = the source does not state a single declared value (not stated / not extracted / range only); it is shown but never used.", 11, new Thickness(0, 6, 0, 0)));
            }

            if (p.Environmental is JsonObject env)
            {
                _properties.Children.Add(SectionLabel("Environmental (EPD)"));
                var rows = new List<(string, string)>
                {
                    ("EPD number", Or(ProductCatalogueWorkspace.Str(env, "epd_number"), "not supplied")),
                    ("Programme operator", Or(ProductCatalogueWorkspace.Str(env, "programme_operator"), "not supplied")),
                    ("Standard", Or(ProductCatalogueWorkspace.Str(env, "standard"), "not supplied")),
                    ("Valid until", Or(ProductCatalogueWorkspace.Str(env, "epd_valid_until"), "not supplied")),
                    ("Declared unit", Or(ProductCatalogueWorkspace.Str(env, "declared_unit_original"), "not supplied")),
                };
                foreach (var (k, label) in new[] { ("gwp_a1_a3_kgco2e_per_m3", "GWP A1-A3 (kgCO₂e/m³)"), ("gwp_a1_a3_kgco2e_per_kg", "GWP A1-A3 (kgCO₂e/kg)"), ("gwp_a1_a3_kgco2e_per_m2", "GWP A1-A3 (kgCO₂e/m²)") })
                    if (ProductCatalogueWorkspace.Num(env, k) is double g) rows.Add((label, ProductCatalogueWorkspace.Fmt(g)));
                rows.Add(("Evidence", Or(ProductCatalogueWorkspace.Str(env, "evidence_id"), "not supplied")));
                if (ProductCatalogueWorkspace.Str(env, "note") is string note) rows.Add(("Note", note));
                _properties.Children.Add(Box(KeyValues(rows)));
            }

            _properties.Children.Add(SectionLabel("Source evidence"));
            var ids = p.SourceIds.Concat(p.Variants.SelectMany(v => v.SourceIds)).Distinct(StringComparer.Ordinal).ToList();
            if (ids.Count == 0) _properties.Children.Add(Box(Muted("No source IDs are linked to this record.", 12, new Thickness(0))));
            foreach (string id in ids)
            {
                if (_ws != null && _ws.Sources.TryGetValue(id, out CatalogueSource? s))
                {
                    var st = new StackPanel();
                    st.Children.Add(new TextBlock { Text = id, FontFamily = SpecSynthTheme.Mono, FontSize = 11, Foreground = SpecSynthTheme.Accent });
                    st.Children.Add(new TextBlock { Text = s.Document, Foreground = SpecSynthTheme.Ink, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                    st.Children.Add(Muted($"{s.Publisher}  ·  {s.SourceType}  ·  role: {Or(s.EvidenceRole, "not supplied")}  ·  accessed {Or(s.Accessed, "n/a")}", 11, new Thickness(0, 2, 0, 0)));
                    if (s.Supports.Count > 0) st.Children.Add(Muted("Supports: " + string.Join(", ", s.Supports), 11, new Thickness(0, 2, 0, 0)));
                    if (s.Url.Length > 0) st.Children.Add(Link(s.Url));
                    _properties.Children.Add(Box(st, new Thickness(0, 0, 0, 6)));
                }
                else _properties.Children.Add(Box(new TextBlock { Text = $"{id} — not present in the catalogue source register.", Foreground = SpecSynthTheme.Red }, new Thickness(0, 0, 0, 6)));
            }
        }

        private void RenderVariant(CatalogueProduct p, CatalogueVariant? v)
        {
            _variantDetail.Children.Clear();
            if (p.Variants.Count == 0)
            {
                _variantDetail.Children.Add(Box(Muted("This record has no catalogue variants. " +
                    (p.StandaloneImport != null ? "It is a complete standalone record; see Revit import eligibility below." : "A thickness-specific variant is required before import."), 12, new Thickness(0)), new Thickness(0, 10, 0, 0)));
                return;
            }
            if (v == null)
            {
                _variantDetail.Children.Add(SectionLabel("Variant-level verification"));
                _variantDetail.Children.Add(Box(Muted("Select a catalogue variant to run its independent data, provenance and evidence checks.", 12, new Thickness(0))));
                return;
            }

            _variantDetail.Children.Add(Box(VariantSummary(v), new Thickness(0, 10, 0, 0)));
            _variantDetail.Children.Add(SectionLabel("Variant-level verification"));

            VariantAssessment a = v.Assessment;
            var sb = new StringBuilder();
            sb.AppendLine("AUTOMATIC VARIANT VERIFICATION");
            sb.AppendLine($"Assessment: {(a.Readiness == VariantReadiness.Eligible ? "VERIFIED" : a.Readiness.ToString().ToUpperInvariant())}");
            sb.AppendLine("Basis: dataset completeness + resolved source evidence");
            sb.AppendLine("Meaning: " + ProductCatalogueWorkspace.AssessmentMeaning);
            sb.AppendLine($"Variant ID: {v.Id}");
            sb.AppendLine(v.ProductCode.Length > 0 ? $"Manufacturer SKU: {v.ProductCode}" : "Manufacturer SKU: not supplied — internal variant ID used for Revit material naming");
            sb.AppendLine($"Published catalogue data_status: {Or(v.DataStatus, "not supplied")}");
            sb.AppendLine($"λ evidence status: {Or(a.LambdaEvidenceStatus, "not supplied")}");
            sb.AppendLine();
            sb.AppendLine("REQUIRED PROPERTY TRACEABILITY");
            if (a.Traceability.Count == 0) sb.AppendLine("No required value can be traced.");
            foreach (string line in a.Traceability) sb.AppendLine(line);
            sb.AppendLine();
            if (a.Readiness == VariantReadiness.Eligible)
                sb.AppendLine(a.Warnings.Count == 0
                    ? "All required variant values, provenance and source references passed."
                    : "Required values passed. It can be imported, but with the source warnings below.");
            else
            {
                foreach (string s in a.Incomplete) sb.AppendLine("• INCOMPLETE: " + s);
                foreach (string s in a.Blocked) sb.AppendLine("• BLOCKED: " + s);
            }
            foreach (string s in a.Warnings) sb.AppendLine("• WARNING: " + s);
            _variantDetail.Children.Add(Box(new TextBlock
            {
                Text = sb.ToString().TrimEnd(), TextWrapping = TextWrapping.Wrap, FontSize = 12.5,
                Foreground = a.Readiness == VariantReadiness.Eligible ? (a.Warnings.Count == 0 ? SpecSynthTheme.Ink : SpecSynthTheme.Amber)
                    : a.Readiness == VariantReadiness.Blocked ? SpecSynthTheme.Red : SpecSynthTheme.Amber
            }));
        }

        private void RenderCompare(CatalogueProduct p)
        {
            _compare.Children.Clear();
            if (p.Variants.Count == 0) { _compare.Children.Add(Box(Muted("No catalogue variants to compare.", 12, new Thickness(0)))); return; }
            var grid = DataTable(p.Variants,
                ("Variant", nameof(CatalogueVariant.Id), 2.8), ("mm", nameof(CatalogueVariant.ThicknessText), 0.6),
                ("λ W/(m·K)", nameof(CatalogueVariant.LambdaText), 0.9), ("R declared", nameof(CatalogueVariant.ResistanceText), 0.9),
                ("R status", nameof(CatalogueVariant.RStatus), 1.2), ("Published", nameof(CatalogueVariant.DataStatus), 1.3),
                ("Readiness", nameof(CatalogueVariant.ReadinessText), 1.0), ("Reasons", nameof(CatalogueVariant.ReasonText), 2.2));
            grid.SelectedItem = _variant;
            grid.SelectionChanged += (_, _) =>
            {
                if (grid.SelectedItem is CatalogueVariant v && v != _variant)
                {
                    _syncing = true; _variantPicker.SelectedItem = v; _syncing = false;
                    SelectVariant(v);
                }
            };
            _compare.Children.Add(grid);
            _compare.Children.Add(Muted("Click a row to select that variant. R is shown only where the source declares it.", 11, new Thickness(0, 6, 0, 0)));
        }

        private void RenderQuality(CatalogueProduct p)
        {
            _quality.Children.Clear();
            int ok = p.EligibleCount;
            int inc = p.Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Incomplete);
            int blk = p.Variants.Count(v => v.Assessment.Readiness == VariantReadiness.Blocked);
            var tiles = new UniformGrid { Columns = 4 };
            tiles.Children.Add(SmallTile("Variants", p.Variants.Count.ToString("N0"), SpecSynthTheme.Accent));
            tiles.Children.Add(SmallTile("Import ready", ok.ToString("N0"), SpecSynthTheme.Teal));
            tiles.Children.Add(SmallTile("Incomplete", inc.ToString("N0"), SpecSynthTheme.Amber));
            tiles.Children.Add(SmallTile("Blocked", blk.ToString("N0"), SpecSynthTheme.Red));
            _quality.Children.Add(tiles);

            _quality.Children.Add(SectionLabel("Record quality"));
            var notUsable = p.Properties.Where(x => !x.Usable).ToList();
            _quality.Children.Add(Box(KeyValues(new (string, string)[]
            {
                ("Published data status", Or(p.DataStatus, "not supplied")),
                ("Basis", Or(p.DataStatusBasis, "not supplied")),
                ("QA flags", p.QaFlags.Count == 0 ? "none supplied" : string.Join(", ", p.QaFlags)),
                ("Declared properties", p.Properties.Count(x => x.Usable).ToString()),
                ("Properties not usable", notUsable.Count == 0 ? "none" : string.Join(", ", notUsable.Select(x => $"{x.Name} ({x.Status})"))),
                ("Linked sources", p.SourceIds.Count == 0 ? "none" : string.Join(", ", p.SourceIds)),
            })));

            var reasons = p.Variants.SelectMany(v => v.Assessment.Incomplete.Select(r => "INCOMPLETE: " + r).Concat(v.Assessment.Blocked.Select(r => "BLOCKED: " + r))
                    .Concat(v.Assessment.Warnings.Select(r => "WARNING (import allowed): " + r)))
                .GroupBy(r => r).OrderByDescending(g => g.Count()).ToList();
            _quality.Children.Add(SectionLabel("Variant readiness reasons"));
            _quality.Children.Add(Box(reasons.Count == 0
                ? Muted(p.Variants.Count == 0 ? "No catalogue variants." : "Every catalogue variant passed the automatic checks.", 12, new Thickness(0))
                : new TextBlock { Text = string.Join("\n", reasons.Select(g => $"{g.Count()} × {g.Key}")), TextWrapping = TextWrapping.Wrap, Foreground = SpecSynthTheme.Ink }));

            var vFlags = p.Variants.SelectMany(v => v.QaFlags).GroupBy(f => f).OrderByDescending(g => g.Count()).ToList();
            if (vFlags.Count > 0)
            {
                _quality.Children.Add(SectionLabel("Variant QA flags (as published)"));
                _quality.Children.Add(Box(new TextBlock { Text = string.Join("\n", vFlags.Select(g => $"{g.Count()} × {g.Key}")), TextWrapping = TextWrapping.Wrap, Foreground = SpecSynthTheme.Ink }));
            }
            if (_ws != null && (_ws.ReleaseStatus.Length > 0 || _ws.NullPolicy.Length > 0))
            {
                _quality.Children.Add(SectionLabel("Catalogue"));
                _quality.Children.Add(Box(KeyValues(new (string, string)[] { ("Release status", Or(_ws.ReleaseStatus, "not supplied")), ("Null policy", Or(_ws.NullPolicy, "not supplied")) })));
            }
        }

        private void RenderRaw(CatalogueProduct p, CatalogueVariant? v)
        {
            var o = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            var sb = new StringBuilder();
            sb.AppendLine("// product record");
            sb.AppendLine(p.Raw.ToJsonString(o));
            if (v != null) { sb.AppendLine(); sb.AppendLine("// selected variant record"); sb.AppendLine(v.Raw.ToJsonString(o)); }
            _raw.Text = sb.ToString();
        }

        // ================================================================== eligibility + import

        private void RenderEligibility(CatalogueProduct p, CatalogueVariant? v)
        {
            _import.IsEnabled = false;
            if (p.Variants.Count == 0)
            {
                if (p.StandaloneImport != null && RevitMaterialCreationService.ValidateProduct(p.StandaloneImport).IsValid)
                {
                    Eligibility(SpecSynthTheme.Teal, "RECORD IMPORT ELIGIBLE",
                        $"Product: {p.Name}", $"Revit material: {p.StandaloneImport.RevitMaterialName}",
                        "All library checks passed. Final Revit validation runs again before import.");
                    _import.IsEnabled = true;
                }
                else
                    Eligibility(SpecSynthTheme.Red, "NOT ELIGIBLE FOR REVIT IMPORT", p.StandaloneDiagnostics.Count > 0
                        ? p.StandaloneDiagnostics.Select(d => "• " + d).ToArray()
                        : new[] { "• This record has no catalogue variants; a thickness-specific variant with traceable evidence is required." });
                return;
            }
            if (v == null)
            {
                int inc = p.Variants.Count(x => x.Assessment.Readiness == VariantReadiness.Incomplete);
                int blk = p.Variants.Count(x => x.Assessment.Readiness == VariantReadiness.Blocked);
                Eligibility(p.EligibleCount > 0 ? SpecSynthTheme.Muted : SpecSynthTheme.Amber,
                    "Select a variant. SpecSynth will automatically assess its required technical values, provenance and linked source evidence.",
                    "",
                    $"This product has {p.Variants.Count} catalogue variant{(p.Variants.Count == 1 ? "" : "s")}: {p.EligibleCount} import-ready, {inc} incomplete, {blk} blocked.",
                    "The product (family) record itself is never imported; each thickness is imported as its own SKU-level Revit material.");
                return;
            }

            VariantAssessment a = v.Assessment;
            if (a.Readiness == VariantReadiness.Eligible && a.ImportProduct != null &&
                RevitMaterialCreationService.ValidateProduct(a.ImportProduct).IsValid)
            {
                Eligibility(SpecSynthTheme.Teal, "SKU IMPORT ELIGIBLE",
                    $"Variant: {v.Id}",
                    $"Revit material: {a.RevitMaterialName}",
                    "Automatic verification passed: required variant values and source evidence are complete and traceable. This is a dataset-readiness status, not an independent manufacturer audit.",
                    $"Published catalogue data_status: {Or(v.DataStatus, "not supplied")}.",
                    v.ProductCode.Length > 0 ? $"Manufacturer SKU: {v.ProductCode}." : "No manufacturer SKU was supplied; the unique variant ID is used for Revit material naming.");
                _import.IsEnabled = true;
                return;
            }

            var lines = new List<string> { $"Variant: {v.Id}" };
            if (a.Incomplete.Count > 0) { lines.Add("TECHNICAL DATA:"); lines.AddRange(a.Incomplete.Select(s => "• " + s)); }
            if (a.Blocked.Count > 0) { lines.Add("TRACEABILITY / VALIDATION:"); lines.AddRange(a.Blocked.Select(s => "• " + s)); }
            lines.Add("Nothing is estimated to fill a gap. Choose another variant or complete the catalogue record.");
            Eligibility(SpecSynthTheme.Red, "NOT ELIGIBLE FOR REVIT IMPORT", lines.ToArray());
        }

        private void Eligibility(Brush colour, string head, params string[] lines)
        {
            _eligibility.Foreground = colour;
            _eligibility.Text = head + (lines.Length > 0 ? "\n" + string.Join("\n", lines.Where(l => l != null)) : "");
        }

        private void RequestImport()
        {
            if (_product == null || !_import.IsEnabled) return;
            Product? product = _variant?.Assessment.ImportProduct ?? (_product.Variants.Count == 0 ? _product.StandaloneImport : null);
            if (product == null) return;

            MaterialImportValidationResult final = RevitMaterialCreationService.ValidateProduct(product);
            if (!final.IsValid)
            {
                Eligibility(SpecSynthTheme.Red, "REJECTED BY FINAL REVIT VALIDATION:", final.Errors.Select(e => "• " + e).ToArray());
                _import.IsEnabled = false;
                return;
            }
            _import.IsEnabled = false;
            Eligibility(SpecSynthTheme.Teal, "VALIDATION PASSED — IMPORT REQUEST SENT TO REVIT",
                _variant != null ? $"Variant: {_variant.Id}" : $"Product: {product.ProductName}",
                "The request has been dispatched to the Revit importer. Check the Revit confirmation for the final creation result.");
            ImportRequested?.Invoke(product);
        }

        private void Export(string stem, Action<CatalogueWorkspace, string> writer)
        {
            if (_ws == null) return;
            var dialog = new SaveFileDialog
            {
                Title = "Export " + stem.Replace('_', ' '),
                Filter = "CSV (*.csv)|*.csv",
                FileName = $"{stem}_{_ws.DatasetVersion}_{DateTime.Now:yyyyMMdd-HHmm}.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                writer(_ws, dialog.FileName);
                MessageBox.Show(this, "Saved:\n" + dialog.FileName, "SpecSynth AI - Export", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SpecSynth AI - Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ================================================================== small builders

        private UIElement VariantSummary(CatalogueVariant v) => KeyValues(new (string, string)[]
        {
            ("Variant ID", v.Id),
            ("Variant name", Or(v.Name, "not supplied")),
            ("Thickness", v.ThicknessMm.HasValue ? $"{v.ThicknessText} mm" : "not supplied"),
            ("Thermal conductivity", v.ThermalConductivityWmK.HasValue ? $"{v.LambdaText} W/(m·K)" : "not supplied"),
            ("Thermal resistance", v.DeclaredResistanceM2KW.HasValue ? $"{v.ResistanceText} m²K/W ({Or(v.RStatus, "status not supplied")})" : "not supplied"),
            ("Manufacturer SKU", Or(v.ProductCode, "not supplied")),
            ("Variant source status", Or(v.VariantSourceStatus, "not supplied")),
            ("Published data status", Or(v.DataStatus, "not supplied")),
            ("Linked evidence IDs", v.SourceIds.Count == 0 ? "none" : v.SourceText),
            ("QA flags", v.QaFlags.Count == 0 ? "none supplied" : string.Join(", ", v.QaFlags)),
            ("Readiness", v.ReadinessText),
        }, "Readiness reflects the existing dataset and evidence checks; it is not an independent manufacturer audit.");

        private static UIElement KeyValues(IEnumerable<(string Key, string Value)> rows, string? footnote = null)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            int r = 0;
            foreach (var (k, v) in rows)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var kt = new TextBlock { Text = k, Foreground = SpecSynthTheme.Muted, FontSize = 12, Margin = new Thickness(0, 2, 10, 2) };
                var vt = new TextBox { Text = v, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = SpecSynthTheme.Ink, FontSize = 12, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(0), Margin = new Thickness(0, 2, 0, 2) };
                Grid.SetRow(kt, r); Grid.SetRow(vt, r); Grid.SetColumn(vt, 1);
                g.Children.Add(kt); g.Children.Add(vt);
                r++;
            }
            if (footnote == null) return g;
            var s = new StackPanel();
            s.Children.Add(g);
            s.Children.Add(Muted(footnote, 11, new Thickness(0, 8, 0, 0)));
            return s;
        }

        private static DataGrid DataTable<T>(IEnumerable<T> items, params (string Header, string Path, double Star)[] columns)
        {
            var grid = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, HeadersVisibility = DataGridHeadersVisibility.Column,
                CanUserAddRows = false, SelectionMode = DataGridSelectionMode.Single, MaxHeight = 460,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, ItemsSource = items.ToList()
            };
            foreach (var (h, path, star) in columns)
                grid.Columns.Add(new DataGridTextColumn
                {
                    Header = h, Binding = new Binding(path), Width = new DataGridLength(star, DataGridLengthUnitType.Star),
                    // IDs have no spaces: keep them on one line (trimmed, full text in the tooltip) instead of breaking mid-token.
                    ElementStyle = h is "Variant" or "Property" or "Evidence"
                        ? new Style(typeof(TextBlock)) { Setters = {
                            new Setter(TextBlock.TextWrappingProperty, TextWrapping.NoWrap),
                            new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis),
                            new Setter(FrameworkElement.ToolTipProperty, new Binding(path)) } }
                        : new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap) } }
                });
            return grid;
        }

        private static Border Box(UIElement child, Thickness? margin = null) => new()
        {
            Child = child, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 12, 14, 12), Margin = margin ?? new Thickness(0)
        };

        private static UIElement InfoCard(string title, string text)
        {
            var s = new StackPanel();
            s.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink });
            s.Children.Add(Muted(text, 12, new Thickness(0, 4, 0, 0)));
            return Box(s);
        }

        private static TextBlock SectionLabel(string text)
        {
            TextBlock t = SpecSynthTheme.Label(text, SpecSynthTheme.Ink);
            t.Margin = new Thickness(0, 16, 0, 6);
            return t;
        }

        private static TextBlock Muted(string text, double size, Thickness margin) => new()
        {
            Text = text, FontSize = size, Foreground = SpecSynthTheme.Muted, TextWrapping = TextWrapping.Wrap, Margin = margin
        };

        private static TextBlock TileValue() => new() { FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0) };

        private static Border Tile(string label, TextBlock value, Brush colour)
        {
            value.Foreground = colour;
            value.Text = "—";
            var s = new StackPanel();
            s.Children.Add(SpecSynthTheme.Label(label));
            s.Children.Add(value);
            return new Border
            {
                Child = s, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 8, 0)
            };
        }

        private static Border SmallTile(string label, string value, Brush colour)
        {
            var s = new StackPanel();
            TextBlock head = SpecSynthTheme.Label(label);
            head.TextWrapping = TextWrapping.Wrap;   // 2026-12-13: narrower detail column next to SynthIA; labels wrap instead of being cut
            s.Children.Add(head);
            s.Children.Add(new TextBlock { Text = value, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = colour, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            return new Border
            {
                Child = s, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 8, 8)
            };
        }

        private static Border Badge(string text, Brush colour) => new()
        {
            BorderBrush = colour, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(8, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock { Text = text, Foreground = colour, FontSize = 10.5, FontWeight = FontWeights.SemiBold }
        };

        private static Grid TwoColumns(FrameworkElement a, FrameworkElement b, double leftShare)
        {
            var g = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(leftShare, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - leftShare, GridUnitType.Star) });
            a.Margin = new Thickness(0, 0, 4, 0);
            b.Margin = new Thickness(4, 0, 0, 0);
            Grid.SetColumn(b, 1);
            g.Children.Add(a); g.Children.Add(b);
            return g;
        }

        private static TextBlock Link(string url)
        {
            var h = new Hyperlink(new Run(url)) { Foreground = SpecSynthTheme.Accent };
            h.Click += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { /* no browser available */ }
            };
            return new TextBlock(h) { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
        }

        private static Brush StatusBrush(string status) =>
            status.Equals("VERIFIED", StringComparison.OrdinalIgnoreCase) ? SpecSynthTheme.Teal
            : status.Length == 0 ? SpecSynthTheme.Muted : SpecSynthTheme.Amber;

        private static string? PropText(CatalogueProduct p, string name)
        {
            CatalogueProperty? x = p.Properties.FirstOrDefault(q => q.Name == name && q.Usable);
            return x == null ? null : $"{x.Value} {x.Unit}".Trim();
        }

        private static string Or(string? s, string fallback) => string.IsNullOrWhiteSpace(s) ? fallback : s!;
    }
}
