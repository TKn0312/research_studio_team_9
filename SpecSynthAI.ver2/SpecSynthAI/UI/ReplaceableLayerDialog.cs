using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using SpecSynthAI.AssemblyOptimisation.Models.MultiObjective.Integration;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// Asks which layer of the inspected wall the optimiser may replace. Shows the wall as a section
    /// (layer widths in proportion to thickness) and a list, with the recommended layer pre-selected.
    /// 0 mm layers (membranes) cannot be chosen.
    /// </summary>
    public sealed class ReplaceableLayerDialog : Window
    {
        private readonly IReadOnlyList<BaselineAssemblyLayer> _layers;
        private readonly ListBox _list;
        private readonly StackPanel _section;
        private readonly Button _okButton;
        private readonly TextBlock _singleLayerNote;

        public int? SelectedLayerOrder { get; private set; }

        public ReplaceableLayerDialog(
            string wallName,
            IReadOnlyList<BaselineAssemblyLayer> layers,
            int? recommendedOrder,
            string? recommendationReason)
        {
            _layers = layers;
            Title = "SpecSynth AI - Choose the layer to optimise";
            Width = 560;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Loaded += (_, _) => SpecSynthTheme.Apply(this);

            var root = new StackPanel { Margin = new Thickness(22) };

            root.Children.Add(SpecSynthTheme.Brandbar("Optimisation"));
            root.Children.Add(SpecSynthTheme.Heading("Layer to", "optimise", 20));
            root.Children.Add(new TextBlock
            {
                Text = $"{wallName}: the optimiser keeps every other layer and tries alternatives for the layer you choose. " +
                       "Click a layer in the section or in the list.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = SpecSynthTheme.Muted,
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 14)
            });

            // ---- wall section (interior → exterior as Revit lists the layers) ----
            root.Children.Add(SpecSynthTheme.Label("Wall section"));
            _section = new StackPanel { Orientation = Orientation.Horizontal, Height = 74, Margin = new Thickness(0, 6, 0, 4) };
            root.Children.Add(new Border
            {
                Child = _section,
                Background = SpecSynthTheme.PanelFlat,
                BorderBrush = SpecSynthTheme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 0, 12)
            });

            // ---- layer list ----
            root.Children.Add(SpecSynthTheme.Label("Layers"));
            _list = new ListBox { Margin = new Thickness(0, 6, 0, 10), MaxHeight = 260 };
            foreach (var layer in layers)
            {
                bool selectable = layer.ThicknessMm > 0;
                string lambda = layer.ThermalConductivityWmK is > 0 ? $"λ {layer.ThermalConductivityWmK:0.###} W/(m·K)" : "λ unknown";
                var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
                text.Inlines.Add(new System.Windows.Documents.Run($"{layer.LayerOrder}. {layer.MaterialName}") { FontWeight = FontWeights.SemiBold });
                text.Inlines.Add(new System.Windows.Documents.Run($"   {layer.ThicknessMm:0.#} mm · {lambda}") { Foreground = SpecSynthTheme.Muted });
                if (!selectable)
                    text.Inlines.Add(new System.Windows.Documents.Run("   0 mm - cannot be replaced") { Foreground = SpecSynthTheme.Muted });
                if (layer.LayerOrder == recommendedOrder)
                    text.Inlines.Add(new System.Windows.Documents.Run("   RECOMMENDED") { Foreground = SpecSynthTheme.Teal, FontWeight = FontWeights.SemiBold });

                _list.Items.Add(new ListBoxItem
                {
                    Content = text,
                    Tag = layer.LayerOrder,
                    IsEnabled = selectable,
                    Opacity = selectable ? 1.0 : 0.45
                });
            }
            _list.SelectionChanged += (_, _) => OnSelectionChanged();
            _list.MouseDoubleClick += (_, _) => { if (_okButton!.IsEnabled) Accept(); };
            root.Children.Add(_list);

            if (!string.IsNullOrWhiteSpace(recommendationReason))
            {
                root.Children.Add(new TextBlock
                {
                    Text = "Recommended: " + recommendationReason,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = SpecSynthTheme.Teal,
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 0, 14)
                });
            }

            _singleLayerNote = new TextBlock
            {
                Text = "This wall has only one layer in Revit, so optimising it replaces the whole wall: each result is the " +
                       "insulation product alone. For a real comparison, give the wall type its layers in Revit " +
                       "(Edit Type > Structure > Edit) and inspect it again.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = SpecSynthTheme.Amber,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 14),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(_singleLayerNote);

            // ---- buttons ----
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button
            {
                Content = "Cancel",
                Background = SpecSynthTheme.Raised,
                Foreground = SpecSynthTheme.Ink,
                BorderBrush = SpecSynthTheme.Line,
                Margin = new Thickness(0, 0, 8, 0),
                IsCancel = true
            };
            _okButton = new Button { Content = "Optimise this layer", IsDefault = true, IsEnabled = false };
            _okButton.Click += (_, _) => Accept();
            buttons.Children.Add(cancel);
            buttons.Children.Add(_okButton);
            root.Children.Add(buttons);

            Content = root;

            ListBoxItem? recommended = _list.Items.Cast<ListBoxItem>()
                .FirstOrDefault(i => Equals(i.Tag, recommendedOrder) && i.IsEnabled);
            if (recommended != null)
                _list.SelectedItem = recommended;
            else
                DrawSection(); // nothing selected yet

            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        }

        private int? CurrentOrder => (_list.SelectedItem as ListBoxItem)?.Tag as int?;

        private void OnSelectionChanged()
        {
            _okButton.IsEnabled = CurrentOrder.HasValue;
            bool onlyLayer = CurrentOrder is int order && !_layers.Any(l => l.LayerOrder != order && l.ThicknessMm > 0);
            _singleLayerNote.Visibility = onlyLayer ? Visibility.Visible : Visibility.Collapsed;
            DrawSection();
        }

        private void Accept()
        {
            SelectedLayerOrder = CurrentOrder;
            DialogResult = SelectedLayerOrder.HasValue;
        }

        /// <summary>Layer strips, width in proportion to thickness (min 14 px so thin layers stay clickable).</summary>
        private void DrawSection()
        {
            _section.Children.Clear();
            const double available = 490;
            double total = Math.Max(1, _layers.Sum(l => Math.Max(0, l.ThicknessMm)));
            int? current = CurrentOrder;

            foreach (var layer in _layers.Where(l => l.ThicknessMm > 0))
            {
                bool selected = layer.LayerOrder == current;
                bool unknown = layer.ThermalConductivityWmK is not > 0;
                var strip = new Border
                {
                    Width = Math.Max(14, available * layer.ThicknessMm / total),
                    Margin = new Thickness(0, 0, 2, 0),
                    CornerRadius = new CornerRadius(3),
                    Background = selected ? SpecSynthTheme.Blue : (unknown ? SpecSynthTheme.Brush("#2A2112") : SpecSynthTheme.Raised),
                    BorderBrush = selected ? SpecSynthTheme.Accent : (unknown ? SpecSynthTheme.Amber : SpecSynthTheme.Line),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = $"{layer.LayerOrder}. {layer.MaterialName} - {layer.ThicknessMm:0.#} mm" +
                              (unknown ? " - λ unknown" : $" - λ {layer.ThermalConductivityWmK:0.###}"),
                    Child = new TextBlock
                    {
                        Text = layer.LayerOrder.ToString(),
                        FontSize = 10,
                        Foreground = selected ? Brushes.White : SpecSynthTheme.Muted,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                int order = layer.LayerOrder;
                strip.MouseLeftButtonUp += (_, _) =>
                    _list.SelectedItem = _list.Items.Cast<ListBoxItem>().First(i => Equals(i.Tag, order));
                _section.Children.Add(strip);
            }
        }
    }
}
