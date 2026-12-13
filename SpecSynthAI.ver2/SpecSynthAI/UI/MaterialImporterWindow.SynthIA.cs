using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using SpecSynthAI.Services;
using SpecSynthAI.UI.Workflow;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// SynthIA, the Material Importer assistant (2026-12-13, user: "rename specsynth ai assistant to SynthIA"; the catalogue
    /// search removed from "2 · Fix a wall" was meant to move here). Answers come from the loaded catalogue only: products are
    /// matched on the words of the question, ranked on a published value (λ, R, carbon, density, strength, thickness) and
    /// every value is shown with its evidence ID. Products without the value are left out and counted (CANNOT VERIFY);
    /// nothing is estimated. "Ask the AI backend" sends the same question to the existing RAG backend (127.0.0.1:8000).
    /// </summary>
    public sealed partial class MaterialImporterWindow
    {
        private enum AssistantState { Open, Minimised, Hidden }

        private readonly ColumnDefinition _assistantColumn = new() { Width = new GridLength(370) };
        private readonly Button _assistantToggle = SpecSynthTheme.CreateSecondaryButton("✦ SynthIA");
        private readonly StackPanel _chat = new();
        private readonly ScrollViewer _chatScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        private readonly TextBox _ask = new() { FontSize = 13, Padding = new Thickness(12, 9, 44, 9), TextWrapping = TextWrapping.Wrap, MaxHeight = 90, AcceptsReturn = false };
        private Border _assistantFull = new(), _assistantStrip = new();
        private bool _assistantHidden, _assistantMinimised;

        // ================================================================== panel

        private FrameworkElement BuildAssistant()
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var head = new StackPanel { Margin = new Thickness(16, 14, 12, 10) };
            var title = new Grid();
            title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            title.ColumnDefinitions.Add(new ColumnDefinition());
            title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var spark = new TextBlock { Text = "✦", FontSize = 20, Foreground = SpecSynthTheme.Accent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            title.Children.Add(spark);
            var name = new TextBlock { FontSize = 17, FontWeight = FontWeights.SemiBold, FontFamily = SpecSynthTheme.Display, Foreground = SpecSynthTheme.Ink, VerticalAlignment = VerticalAlignment.Center };
            name.Inlines.Add(new Run("Synth"));
            name.Inlines.Add(new Run("IA") { FontFamily = SpecSynthTheme.Serif, FontStyle = FontStyles.Italic, FontWeight = FontWeights.Normal, Foreground = SpecSynthTheme.Accent });
            Grid.SetColumn(name, 1);
            title.Children.Add(name);
            var min = HeadButton("", "Minimise SynthIA", () => SetAssistant(AssistantState.Minimised));
            Grid.SetColumn(min, 2);
            title.Children.Add(min);
            var close = HeadButton("", "Close SynthIA (reopen with the ✦ SynthIA button at the top)", () => SetAssistant(AssistantState.Hidden));
            Grid.SetColumn(close, 3);
            title.Children.Add(close);
            head.Children.Add(title);
            head.Children.Add(Muted("Ask anything about products, specifications or compliance in the loaded catalogue.", 12, new Thickness(0, 6, 0, 0)));
            g.Children.Add(head);

            _chat.Margin = new Thickness(14, 4, 14, 8);
            _chatScroll.Content = _chat;
            _chatScroll.BorderThickness = new Thickness(0);
            var chatHost = new Border { BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = _chatScroll };
            Grid.SetRow(chatHost, 1);
            g.Children.Add(chatHost);

            var input = new Grid { Margin = new Thickness(14, 8, 14, 14) };
            var hint = Muted("Ask a question…", 13, new Thickness(13, 0, 0, 0));
            hint.VerticalAlignment = VerticalAlignment.Center; hint.IsHitTestVisible = false;
            _ask.TextChanged += (_, _) => hint.Visibility = _ask.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _ask.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SendQuestion(); } };
            input.Children.Add(_ask);
            input.Children.Add(hint);
            var send = new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = SpecSynthTheme.Blue, Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0),
                Child = GlyphText("", 13, Brushes.White), ToolTip = "Send (Enter)"
            };
            send.MouseLeftButtonUp += (_, _) => SendQuestion();
            input.Children.Add(send);
            Grid.SetRow(input, 2);
            g.Children.Add(input);

            _assistantFull = new Border
            {
                Child = g, Background = SpecSynthTheme.Panel, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14)
            };

            // minimised: a slim strip that opens the panel again
            var strip = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 14) };
            strip.Children.Add(new TextBlock { Text = "✦", FontSize = 18, Foreground = SpecSynthTheme.Accent, HorizontalAlignment = HorizontalAlignment.Center });
            strip.Children.Add(new TextBlock
            {
                Text = "SynthIA", FontSize = 12, Foreground = SpecSynthTheme.Ink, Margin = new Thickness(0, 10, 0, 0),
                LayoutTransform = new RotateTransform(90), HorizontalAlignment = HorizontalAlignment.Center
            });
            _assistantStrip = new Border
            {
                Child = strip, Background = SpecSynthTheme.Panel, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14), Cursor = Cursors.Hand, Visibility = Visibility.Collapsed, ToolTip = "Open SynthIA"
            };
            _assistantStrip.MouseLeftButtonUp += (_, _) => SetAssistant(AssistantState.Open);

            var host = new Grid();
            host.Children.Add(_assistantFull);
            host.Children.Add(_assistantStrip);
            _assistantToggle.ToolTip = "Show or hide the SynthIA assistant";
            return host;
        }

        private static Border HeadButton(string glyph, string tip, Action click)
        {
            var b = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = Cursors.Hand,
                Child = GlyphText(glyph, 11, SpecSynthTheme.Ink), ToolTip = tip, Margin = new Thickness(2, 0, 0, 0)
            };
            b.MouseEnter += (_, _) => b.Background = SpecSynthTheme.Raised;
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (_, _) => click();
            return b;
        }

        private void SetAssistant(AssistantState state)
        {
            _assistantHidden = state == AssistantState.Hidden;
            _assistantMinimised = state == AssistantState.Minimised;
            _assistantFull.Visibility = state == AssistantState.Open ? Visibility.Visible : Visibility.Collapsed;
            _assistantStrip.Visibility = state == AssistantState.Minimised ? Visibility.Visible : Visibility.Collapsed;
            _assistantColumn.Width = state switch
            {
                AssistantState.Open => new GridLength(370),
                AssistantState.Minimised => new GridLength(46),
                _ => new GridLength(0)
            };
            if (state == AssistantState.Open) _ask.Focus();
        }

        // ================================================================== transcript

        private void GreetAssistant()
        {
            _chat.Children.Clear();
            if (_ws == null)
            {
                AddAssistant(Para("Hi, I'm SynthIA. Open a catalogue first (Open catalogue at the top), then ask me about its products."));
                return;
            }
            var sp = new StackPanel();
            sp.Children.Add(Para(("Hi, I'm SynthIA. I answer from the loaded catalogue ", false), ($"{_ws.DatasetName} {_ws.DatasetVersion}", true),
                ($" ({_ws.Products.Count:N0} products). Every value comes with its evidence ID; I don't estimate missing values.", false)));
            AddAssistant(sp, Chips(
                ("Best thermal performance (insulation)", () => Ask("Which insulation product has the best thermal performance?")),
                ("Lowest carbon concrete", () => Ask("Which concrete has the lowest carbon (GWP A1-A3)?")),
                ("Import-ready insulation", () => Ask("Show import-ready insulation"))));
        }

        private void SendQuestion()
        {
            string q = _ask.Text.Trim();
            if (q.Length == 0) return;
            _ask.Text = "";
            Ask(q);
        }

        private void Ask(string question)
        {
            AddUser(question);
            try { Answer(question); }
            catch (Exception ex) { AddAssistant(Para("Sorry, something went wrong while reading the catalogue: " + ex.Message)); }
        }

        private void AddUser(string text)
        {
            var row = new Grid { Margin = new Thickness(36, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Right };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var person = GlyphText("", 13, SpecSynthTheme.Accent);
            person.VerticalAlignment = VerticalAlignment.Top; person.Margin = new Thickness(0, 2, 8, 0);
            row.Children.Add(person);
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = SpecSynthTheme.Ink };
            Grid.SetColumn(t, 1);
            row.Children.Add(t);
            _chat.Children.Add(new Border
            {
                Child = row, Background = new SolidColorBrush(Color.FromArgb(0x30, 0x43, 0x61, 0xEE)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0x43, 0x61, 0xEE)),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 10),
                Margin = new Thickness(40, 8, 0, 8), HorizontalAlignment = HorizontalAlignment.Right
            });
            ScrollChatToEnd();
        }

        /// <summary>SynthIA message: logo on the left, the answer in a raised bubble, optional chips under it.</summary>
        private StackPanel AddAssistant(UIElement content, UIElement? chips = null)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var logo = new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = SpecSynthTheme.BgInput, BorderBrush = SpecSynthTheme.Line,
                BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 8, 0),
                Child = new Viewbox { Width = 18, Height = 18, Child = SpecSynthTheme.Logo(22) }
            };
            g.Children.Add(logo);
            var body = new StackPanel();
            body.Children.Add(new Border
            {
                Child = content, Background = SpecSynthTheme.Raised, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 11)
            });
            if (chips != null) body.Children.Add(chips);
            Grid.SetColumn(body, 1);
            g.Children.Add(body);
            _chat.Children.Add(g);
            ScrollChatToEnd();
            return body;
        }

        private void ScrollChatToEnd() => Dispatcher.BeginInvoke(new Action(() => _chatScroll.ScrollToEnd()), System.Windows.Threading.DispatcherPriority.Background);

        private static TextBlock Para(string text) => Para((text, false));

        private static TextBlock Para(params (string Text, bool Bold)[] parts)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = SpecSynthTheme.Ink, Margin = new Thickness(0, 0, 0, 6), LineHeight = 19 };
            foreach (var (text, bold) in parts)
                t.Inlines.Add(new Run(text) { FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal });
            return t;
        }

        private static TextBlock Small(string text, Brush? colour = null) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = colour ?? SpecSynthTheme.Muted, Margin = new Thickness(0, 2, 0, 4)
        };

        private static WrapPanel Chips(params (string Label, Action Click)[] chips)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var (label, click) in chips)
            {
                var b = new Border
                {
                    Child = new TextBlock { Text = label, FontSize = 11.5, Foreground = SpecSynthTheme.Accent },
                    Background = SpecSynthTheme.Panel, BorderBrush = SpecSynthTheme.BorderStrong, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14), Padding = new Thickness(11, 5, 11, 6), Margin = new Thickness(0, 0, 6, 6), Cursor = Cursors.Hand
                };
                b.MouseEnter += (_, _) => b.BorderBrush = SpecSynthTheme.Blue;
                b.MouseLeave += (_, _) => b.BorderBrush = SpecSynthTheme.BorderStrong;
                Action a = click;
                b.MouseLeftButtonUp += (_, _) => a();
                w.Children.Add(b);
            }
            return w;
        }

        /// <summary>Product mini card inside an answer: block picture, name, maker, "View product →".</summary>
        private UIElement MiniProduct(CatalogueProduct p, CatalogueVariant? v, string? fact = null)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var pic = new Border
            {
                Width = 72, Height = 56, CornerRadius = new CornerRadius(8), Background = SpecSynthTheme.BgInput, Margin = new Thickness(0, 0, 12, 0),
                Child = new Viewbox { Child = MaterialBlock(KindOf(p)), Margin = new Thickness(8) }, VerticalAlignment = VerticalAlignment.Top
            };
            g.Children.Add(pic);
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = p.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = Or(p.Manufacturer, "manufacturer not supplied"), FontSize = 11.5, Foreground = SpecSynthTheme.Muted, TextWrapping = TextWrapping.Wrap });
            if (fact != null) sp.Children.Add(new TextBlock { Text = fact, FontSize = 11, FontFamily = SpecSynthTheme.Mono, Foreground = SpecSynthTheme.Accent, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            var view = SpecSynthTheme.CreateSecondaryButton("View product  →");
            view.HorizontalAlignment = HorizontalAlignment.Left; view.Margin = new Thickness(0, 7, 0, 0); view.Padding = new Thickness(12, 5, 12, 5);
            view.Click += (_, _) => ShowDetail(p, v);
            sp.Children.Add(view);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);
            return new Border
            {
                Child = g, Background = SpecSynthTheme.Panel, BorderBrush = SpecSynthTheme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(0, 4, 0, 6)
            };
        }

        // ================================================================== answering (catalogue only)

        private enum Metric { None, Lambda, Resistance, Gwp, Density, Strength, Thickness }

        private sealed record Hit(CatalogueProduct P, CatalogueVariant? V, double Value, string Unit, string Evidence);

        private sealed record Scope(List<CatalogueProduct> Products, string Label, List<string> Words, List<CatalogueProduct>? NotReady = null);

        private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "which","what","who","where","when","how","the","and","for","with","has","have","had","is","are","was","were","that","this","these","those",
            "best","better","good","most","least","lowest","highest","low","high","lower","higher","top","show","find","list","give","get","me","all",
            "any","some","product","products","material","materials","option","options","our","data","catalogue","catalog","from","per","value","values",
            "does","do","can","could","would","should","please","available","only","about","than","between","compare","comparison","there","their",
            "a","an","of","in","on","to","by","or","it","its","be","as","at","my","we","you","your","i","is","which's","performance","perform",
            "performing","thermal","conductivity","lambda","resistance","carbon","embodied","gwp","co2","emission","emissions","density","dense",
            "heavy","heaviest","light","lightest","strength","strong","strongest","compressive","thick","thickness","thin","thinnest","thickest",
            "ready","eligible","import","importable","imported","revit","verified","maximum","minimum","max","min","most","efficient","insulating",
            "rated","rating","r-value","u-value","a1-a3","sweden","swedish","nordic","nordics","uk","britain","british","spain","spanish","france",
            "french","germany","german","japan","japanese","greece","greek","romania","romanian","italy","italian","europe","european","eu","market",
        };

        private static readonly (string[] Words, string Code, string Name)[] Markets =
        {
            (new[] { "sweden", "swedish", "nordic", "nordics" }, "SE", "Sweden / Nordics"),
            (new[] { "uk", "britain", "british" }, "UK", "UK"),
            (new[] { "spain", "spanish" }, "ES", "Spain"),
            (new[] { "france", "french" }, "FR", "France"),
            (new[] { "germany", "german" }, "DE", "Germany"),
            (new[] { "japan", "japanese" }, "JP", "Japan"),
            (new[] { "greece", "greek" }, "GR", "Greece"),
            (new[] { "romania", "romanian" }, "RO", "Romania"),
            (new[] { "italy", "italian" }, "IT", "Italy"),
            (new[] { "europe", "european", "eu" }, "EU", "EU"),
        };

        /// <summary>A question word that names a material group: matched on the product's material, not on its text.</summary>
        private static readonly Dictionary<string, MaterialKind> KindWords = new(StringComparer.OrdinalIgnoreCase)
        {
            ["glass"] = MaterialKind.Glass, ["glazing"] = MaterialKind.Glass, ["window"] = MaterialKind.Glass, ["igu"] = MaterialKind.Glass,
            ["insulation"] = MaterialKind.Insulation, ["insulant"] = MaterialKind.Insulation,
            ["concrete"] = MaterialKind.Concrete,
            ["masonry"] = MaterialKind.Masonry, ["brick"] = MaterialKind.Masonry, ["block"] = MaterialKind.Masonry,
            ["board"] = MaterialKind.Board, ["plasterboard"] = MaterialKind.Board, ["drywall"] = MaterialKind.Board,
            ["timber"] = MaterialKind.Timber, ["wood"] = MaterialKind.Timber,
            ["panel"] = MaterialKind.Metal, ["cladding"] = MaterialKind.Metal,
            ["membrane"] = MaterialKind.Membrane,
        };

        private static string ProductText(CatalogueProduct p) =>
            (p.Name + " " + p.Manufacturer + " " + p.Category + " " + p.MaterialFamily.Replace('_', ' ') + " " + p.MaterialGroup + " " + p.Id).ToLowerInvariant();

        private static List<string> Words(string q) =>
            q.ToLowerInvariant().Split(new[] { ' ', ',', '.', '?', '!', ';', ':', '(', ')', '"', '\'', '/' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        private Scope FindScope(string q, List<string> words)
        {
            IEnumerable<CatalogueProduct> all = _ws!.Products;
            var labels = new List<string>();

            // the words that name something in the catalogue (category, maker, product…)
            var texts = _ws.Products.ToDictionary(p => p, ProductText);
            string Stem(string w) => w.Length > 4 && w.EndsWith("s") && !w.EndsWith("ss") ? w[..^1] : w;
            bool HasWord(string text, string w) => System.Text.RegularExpressions.Regex.IsMatch(text, @"(^|[^a-z0-9])" + System.Text.RegularExpressions.Regex.Escape(w));
            var content = words.Where(w => w.Length >= 2 && !StopWords.Contains(w)).Select(Stem).Distinct()
                .Where(w => KindWords.ContainsKey(w) || texts.Values.Any(t => HasWord(t, w))).ToList();
            if (content.Count > 0)
            {
                string phrase = string.Join(" ", content);
                // 1) the words together as written ("glass wool", "stone wool"), 2) a material word = that material
                //    (glass = glazing products, not glass wool), 3) every word, 4) the non-material words, 5) any word
                bool Match(CatalogueProduct p, string w) => KindWords.TryGetValue(w, out MaterialKind k) ? KindOf(p).Kind == k : HasWord(texts[p], w);
                var hit = content.Count > 1 ? all.Where(p => texts[p].Contains(phrase)).ToList() : new List<CatalogueProduct>();
                if (hit.Count == 0) hit = all.Where(p => content.All(w => Match(p, w))).ToList();
                // "XPS board": XPS is insulation, so keep the specific words and drop the material word
                var specific = content.Where(w => !KindWords.ContainsKey(w)).ToList();
                if (hit.Count == 0 && specific.Count > 0 && specific.Count < content.Count) hit = all.Where(p => specific.All(w => HasWord(texts[p], w))).ToList();
                if (hit.Count == 0) hit = all.Where(p => content.Any(w => Match(p, w))).ToList();
                all = hit;
                labels.Add("'" + phrase + "'");
            }

            foreach (var (mw, code, mname) in Markets)
                if (words.Any(w => mw.Contains(w)))
                {
                    all = all.Where(p => p.Market.ToUpperInvariant().Split('/', ' ', ',').Any(x => x == code) ||
                                         (code == "SE" && p.Market.Contains("Nordic", StringComparison.OrdinalIgnoreCase)));
                    labels.Add("market " + mname);
                    break;
                }

            List<CatalogueProduct>? beforeReady = null;
            if (System.Text.RegularExpressions.Regex.IsMatch(q.ToLowerInvariant(), @"\bimport[- ]?ready\b|\beligible\b|\bimportable\b|\bready (to|for) import|\bcan (be )?import"))
            {
                beforeReady = all.ToList();
                all = beforeReady.Where(p => p.IsImportReady);
                labels.Add("import-ready only");
            }
            return new Scope(all.ToList(), string.Join(" · ", labels), content, beforeReady);
        }

        private static (Metric Metric, bool Highest) FindMetric(string q, List<string> words, Scope scope)
        {
            string l = q.ToLowerInvariant();
            bool Any(params string[] w) => w.Any(l.Contains);
            bool hi = Any("highest", "most", "max", "heaviest", "strongest", "thickest", "biggest", "largest");
            bool lo = Any("lowest", "least", "min", "lightest", "thinnest", "smallest", "weakest");
            if (Any("carbon", "gwp", "co2", "co₂", "embodied", "emission")) return (Metric.Gwp, hi && !lo);
            if (Any("resistance", "r-value", "r value", "r-wert")) return (Metric.Resistance, !lo);
            if (Any("lambda", "λ", "conductiv", "thermal", "u-value", "u value", "insulating performance")) return (Metric.Lambda, hi && !lo && Any("conductiv", "lambda", "λ"));
            if (Any("density", "dense", "heav", "lightest", "light weight", "lightweight")) return (Metric.Density, hi || Any("dense", "heav") && !lo);
            if (Any("strength", "compressive", "strong")) return (Metric.Strength, !lo);
            if (Any("thickness", "thick", "thin")) return (Metric.Thickness, hi || (!lo && !Any("thin")));
            // "best insulation" without a property: rank on λ
            if (Any("best", "better", "efficient", "perform") && scope.Products.Count > 0 &&
                scope.Products.Count(p => KindOf(p).Kind == MaterialKind.Insulation) * 2 >= scope.Products.Count)
                return (Metric.Lambda, false);
            return (Metric.None, false);
        }

        private static string MetricName(Metric m) => m switch
        {
            Metric.Lambda => "thermal conductivity λ",
            Metric.Resistance => "thermal resistance R",
            Metric.Gwp => "carbon (GWP A1-A3)",
            Metric.Density => "density",
            Metric.Strength => "compressive strength",
            Metric.Thickness => "thickness",
            _ => ""
        };

        private static string Ev(IEnumerable<string> ids) { var l = ids.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList(); return l.Count == 0 ? "no evidence ID" : string.Join(", ", l); }

        /// <summary>The best published value of one product for the metric (per variant where the catalogue has variants).</summary>
        private static Hit? ValueOf(CatalogueProduct p, Metric m, bool highest, string? gwpKey = null)
        {
            IEnumerable<Hit> hits = Enumerable.Empty<Hit>();
            Hit? Prop(string name, string unit)
            {
                CatalogueProperty? x = p.Properties.FirstOrDefault(q => q.Name == name && q.Usable && q.Number.HasValue);
                return x == null ? null : new Hit(p, null, x.Number!.Value, Or(x.Unit, unit), Ev(new[] { x.EvidenceId }));
            }
            IEnumerable<Hit> Var(Func<CatalogueVariant, double?> get, string unit) =>
                p.Variants.Where(v => get(v) is > 0).Select(v => new Hit(p, v, get(v)!.Value, unit, Ev(v.SourceIds)));
            switch (m)
            {
                case Metric.Lambda:
                    hits = Var(v => v.ThermalConductivityWmK, "W/(m·K)");
                    if (!hits.Any() && Prop("thermal_conductivity_W_mK", "W/(m·K)") is Hit lp) hits = new[] { lp };
                    break;
                case Metric.Resistance:
                    hits = Var(v => v.DeclaredResistanceM2KW, "m²K/W");
                    if (!hits.Any() && Prop("thermal_resistance_m2K_W", "m²K/W") is Hit rp) hits = new[] { rp };
                    break;
                case Metric.Thickness:
                    hits = Var(v => v.ThicknessMm, "mm");
                    if (!hits.Any() && Prop("thickness_mm", "mm") is Hit tp) hits = new[] { tp };
                    break;
                case Metric.Density:
                    hits = Var(v => v.Number("density_kg_m3"), "kg/m³");
                    if (Prop("density_kg_m3", "kg/m³") is Hit dp) hits = hits.Append(dp);
                    break;
                case Metric.Strength:
                    hits = Var(v => v.Number("compressive_strength_kPa"), "kPa");
                    if (Prop("compressive_strength_kPa", "kPa") is Hit sp) hits = hits.Append(sp);
                    break;
                case Metric.Gwp:
                    if (gwpKey != null && p.Environmental is JsonObject env && ProductCatalogueWorkspace.Num(env, gwpKey) is double g)
                        hits = new[] { new Hit(p, null, g, GwpUnit(gwpKey), Ev(new[] { ProductCatalogueWorkspace.Str(env, "evidence_id") ?? "" })) };
                    break;
            }
            var list = hits.ToList();
            if (list.Count == 0) return null;
            return highest ? list.OrderByDescending(h => h.Value).First() : list.OrderBy(h => h.Value).First();
        }

        private static readonly string[] GwpKeys = { "gwp_a1_a3_kgco2e_per_m3", "gwp_a1_a3_kgco2e_per_m2", "gwp_a1_a3_kgco2e_per_kg" };
        private static string GwpUnit(string key) => key.EndsWith("m3") ? "kg CO₂e/m³" : key.EndsWith("m2") ? "kg CO₂e/m²" : "kg CO₂e/kg";

        private string HitFact(Hit h) =>
            $"{(h.V != null ? h.V.Id + " · " : "")}{ProductCatalogueWorkspace.Fmt(h.Value)} {h.Unit}";

        private void Answer(string q)
        {
            if (_ws == null) { AddAssistant(Para("No catalogue is loaded yet. Click Open catalogue at the top first.")); return; }
            List<string> words = Words(q);
            Scope scope = FindScope(q, words);
            var (metric, highest) = FindMetric(q, words, scope);
            string inScope = scope.Label.Length > 0 ? $" ({scope.Label})" : "";

            if (scope.Products.Count == 0 && scope.NotReady is { Count: > 0 } notReady)
            {
                var anyway = new Scope(notReady, scope.Label.Replace(" · import-ready only", "").Replace("import-ready only", ""), scope.Words);
                AddAssistant(new StackPanel { Children =
                {
                    Para(($"{notReady.Count} product{(notReady.Count == 1 ? "" : "s")} match", false), (anyway.Label.Length > 0 ? $" ({anyway.Label})" : "", false),
                        (", but none is import eligible yet", true), (": their variants are incomplete or not traceable to evidence.", false)),
                    Small("Open one to see what is missing (DATA QUALITY tab)."),
                } }, Chips(($"Show the {notReady.Count} in the catalogue", () => ShowScope(anyway)), ("Ask the AI backend", () => _ = AskBackendAsync(q))));
                return;
            }

            if (scope.Products.Count == 0)
            {
                AddAssistant(new StackPanel { Children =
                {
                    Para($"I couldn't find products matching that in the loaded catalogue{inScope}."),
                    Small("Try a category (insulation, glass, concrete…), a manufacturer, or a property such as λ, density or carbon.")
                } }, Chips(("Ask the AI backend", () => _ = AskBackendAsync(q))));
                return;
            }

            if (metric == Metric.None)
            {
                ListAnswer(q, scope, inScope);
                return;
            }

            // rank on the published value
            string? gwpKey = null;
            if (metric == Metric.Gwp)
                gwpKey = GwpKeys.OrderByDescending(k => scope.Products.Count(p => p.Environmental is JsonObject e && ProductCatalogueWorkspace.Num(e, k).HasValue)).First();
            var hits = scope.Products.Select(p => ValueOf(p, metric, highest, gwpKey)).Where(h => h != null).Select(h => h!).ToList();
            hits = (highest ? hits.OrderByDescending(h => h.Value) : hits.OrderBy(h => h.Value)).ToList();
            int missing = scope.Products.Count - hits.Count;

            if (hits.Count == 0)
            {
                AddAssistant(new StackPanel { Children =
                {
                    Para(($"None of the {scope.Products.Count} matching products{inScope} has a declared {MetricName(metric)}. ", false), ("CANNOT VERIFY", true), (" from this catalogue.", false)),
                } }, Chips(("Show them in the catalogue", () => ShowScope(scope)), ("Ask the AI backend", () => _ = AskBackendAsync(q))));
                return;
            }

            Hit best = hits[0];
            bool better = metric == Metric.Lambda && !highest;
            var sp = new StackPanel();
            sp.Children.Add(Para(("Based on the loaded catalogue, ", false), (best.P.Name, true), ($" by {Or(best.P.Manufacturer, "an unnamed manufacturer")} has the {(highest ? "highest" : "lowest")} declared {MetricName(metric)}: ", false),
                ($"{ProductCatalogueWorkspace.Fmt(best.Value)} {best.Unit}", true), (best.V != null ? $" (variant {best.V.Id})." : ".", false)));
            sp.Children.Add(Small("Evidence: " + best.Evidence, SpecSynthTheme.Accent));
            if (better) sp.Children.Add(Small("Lower λ = less heat through each mm, so the best thermal performance per thickness."));
            if (metric == Metric.Gwp && gwpKey != null) sp.Children.Add(Small($"Compared per {GwpUnit(gwpKey).Replace("kg CO₂e/", "")} as declared in each EPD (modules A1-A3). Products declared in another unit were not compared."));
            sp.Children.Add(Small($"Compared {hits.Count} product{(hits.Count == 1 ? "" : "s")}{inScope}." +
                (missing > 0 ? $" {missing} had no declared value and were left out (CANNOT VERIFY)." : "")));
            sp.Children.Add(MiniProduct(best.P, best.V, HitFact(best)));
            sp.Children.Add(Para("Would you like to compare other options, see the specs or check import compliance?"));
            AddAssistant(sp, Chips(
                ("Compare options", () => CompareAnswer(hits, metric, highest, inScope)),
                ("Show specs", () => SpecsAnswer(best.P, best.V)),
                ("Check compliance", () => ComplianceAnswer(best.P, best.V)),
                ("Ask the AI backend", () => _ = AskBackendAsync(q))));
        }

        private void ListAnswer(string q, Scope scope, string inScope)
        {
            var ps = scope.Products.OrderByDescending(p => p.IsImportReady).ThenBy(p => p.Name).ToList();
            var sp = new StackPanel();
            if (ps.Count == 1)
            {
                CatalogueProduct p = ps[0];
                sp.Children.Add(Para(("I found ", false), (p.Name, true), ($" by {Or(p.Manufacturer, "an unnamed manufacturer")}{inScope}.", false)));
                sp.Children.Add(MiniProduct(p, null, KeyFact(p)));
                AddAssistant(sp, Chips(("Show specs", () => SpecsAnswer(p, null)), ("Check compliance", () => ComplianceAnswer(p, null)), ("Ask the AI backend", () => _ = AskBackendAsync(q))));
                return;
            }
            int ready = ps.Count(p => p.IsImportReady);
            sp.Children.Add(Para(("I found ", false), ($"{ps.Count} products", true), ($"{inScope}; {ready} of them import eligible.", false)));
            foreach (CatalogueProduct p in ps.Take(5)) sp.Children.Add(ProductLine(p, KeyFact(p)));
            if (ps.Count > 5) sp.Children.Add(Small($"…and {ps.Count - 5} more."));
            AddAssistant(sp, Chips(($"Show all {ps.Count} in the catalogue", () => ShowScope(scope)), ("Ask the AI backend", () => _ = AskBackendAsync(q))));
        }

        /// <summary>One clickable line: status dot, name · maker, value.</summary>
        private UIElement ProductLine(CatalogueProduct p, string fact, CatalogueVariant? v = null, string? rank = null)
        {
            var (_, colour, glyph) = CardStatus(p);
            var g = new Grid { Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var dot = GlyphText(glyph, 10, colour);
            dot.VerticalAlignment = VerticalAlignment.Top; dot.Margin = new Thickness(0, 3, 7, 0);
            g.Children.Add(dot);
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            if (rank != null) t.Inlines.Add(new Run(rank + "  ") { Foreground = SpecSynthTheme.Muted, FontFamily = SpecSynthTheme.Mono });
            t.Inlines.Add(new Run(p.Name) { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
            t.Inlines.Add(new Run($" · {Or(p.Manufacturer, "–")}") { Foreground = SpecSynthTheme.Muted });
            t.Inlines.Add(new LineBreak());
            t.Inlines.Add(new Run(fact) { Foreground = SpecSynthTheme.Accent, FontFamily = SpecSynthTheme.Mono, FontSize = 11 });
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            var row = new Border { Child = g, Padding = new Thickness(6, 3, 6, 3), CornerRadius = new CornerRadius(6), ToolTip = "Open this product" };
            row.MouseEnter += (_, _) => row.Background = SpecSynthTheme.Panel;
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, _) => ShowDetail(p, v);
            return row;
        }

        private void ShowScope(Scope scope)
        {
            _assistantScope = new HashSet<CatalogueProduct>(scope.Products);
            _assistantScopeLabel = scope.Label.Length > 0 ? scope.Label : $"{scope.Products.Count} products";
            ShowCatalogue();
            ApplyFilters();
            RebuildNav();
        }

        private void CompareAnswer(List<Hit> hits, Metric metric, bool highest, string inScope)
        {
            AddUser("Compare options");
            var sp = new StackPanel();
            sp.Children.Add(Para(($"Top {Math.Min(5, hits.Count)} by {(highest ? "highest" : "lowest")} declared {MetricName(metric)}{inScope}:", false)));
            int i = 1;
            foreach (Hit h in hits.Take(5)) sp.Children.Add(ProductLine(h.P, HitFact(h) + "  ·  " + h.Evidence, h.V, $"{i++}."));
            sp.Children.Add(Small("Click a line to open the product. Values as published; the evidence ID is after each value."));
            var scope = new Scope(hits.Select(h => h.P).ToList(), "compared " + MetricName(metric), new List<string>());
            AddAssistant(sp, Chips(($"Show all {hits.Count} in the catalogue", () => ShowScope(scope))));
        }

        private void SpecsAnswer(CatalogueProduct p, CatalogueVariant? v)
        {
            AddUser("Show specs");
            ShowDetail(p, v, 1);
            var sp = new StackPanel();
            sp.Children.Add(Para(("Declared values for ", false), (p.Name, true), (v != null ? $" (variant {v.Id})" : "", false), (":", false)));
            var rows = new List<string>();
            if (v != null)
            {
                if (v.ThicknessMm.HasValue) rows.Add($"thickness: {v.ThicknessText} mm  ({Ev(v.SourceIds)})");
                if (v.ThermalConductivityWmK.HasValue) rows.Add($"λ: {v.LambdaText} W/(m·K)  ({Ev(v.SourceIds)})");
                if (v.DeclaredResistanceM2KW.HasValue) rows.Add($"R: {v.ResistanceText} m²K/W, {Or(v.RStatus, "status not supplied")}  ({Ev(v.SourceIds)})");
            }
            foreach (CatalogueProperty x in p.Properties.Where(x => x.Usable).Take(8))
                rows.Add($"{x.Name}: {x.Value} {x.Unit}".TrimEnd() + $"  ({Or(x.EvidenceId, "no evidence ID")})");
            if (rows.Count == 0) rows.Add("No declared product-level values in this record. Variant values are on the VARIANTS tab.");
            foreach (string r in rows) sp.Children.Add(new TextBlock { Text = "• " + r, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = SpecSynthTheme.Ink, Margin = new Thickness(0, 1, 0, 1) });
            sp.Children.Add(Small("The full table with status, conditions and source documents is open in PROPERTIES & EVIDENCE."));
            AddAssistant(sp, Chips(("Check compliance", () => ComplianceAnswer(p, v))));
        }

        /// <summary>The catalogue's own import check for one variant, worded PASS / FAIL / CANNOT VERIFY.</summary>
        private void ComplianceAnswer(CatalogueProduct p, CatalogueVariant? v)
        {
            AddUser("Check compliance");
            var sp = new StackPanel();
            string verdict; var reasons = new List<string>();
            v ??= p.Variants.FirstOrDefault(x => x.Assessment.Readiness == VariantReadiness.Eligible) ?? p.Variants.FirstOrDefault();
            if (v == null)
            {
                bool ok = p.StandaloneImport != null && RevitMaterialCreationService.ValidateProduct(p.StandaloneImport).IsValid;
                verdict = ok ? "PASS" : "CANNOT VERIFY";
                if (ok) reasons.Add("Complete standalone record; all library checks passed.");
                else if (p.StandaloneDiagnostics.Count > 0) reasons.AddRange(p.StandaloneDiagnostics);
                else reasons.Add("No catalogue variant: a thickness-specific variant with traceable evidence is required.");
            }
            else
            {
                VariantAssessment a = v.Assessment;
                bool valid = a.ImportProduct != null && RevitMaterialCreationService.ValidateProduct(a.ImportProduct).IsValid;
                verdict = a.Readiness == VariantReadiness.Eligible && valid ? "PASS"
                    : a.Readiness == VariantReadiness.Incomplete ? "CANNOT VERIFY" : "FAIL";
                if (verdict == "PASS") reasons.Add("Required values (thickness, λ) are present and every linked source resolves to evidence.");
                reasons.AddRange(a.Incomplete.Select(r => "Missing: " + r));
                reasons.AddRange(a.Blocked.Select(r => "Not traceable: " + r));
                reasons.AddRange(a.Warnings.Select(r => "Warning (import allowed): " + r));
                if (a.Readiness == VariantReadiness.Eligible && !valid) reasons.Add("Rejected by the final Revit material validation.");
            }
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            head.Children.Add(SpecSynthTheme.CreateStatusPill(verdict, verdict));
            head.Children.Add(new TextBlock { Text = "Revit import check", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = SpecSynthTheme.Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
            sp.Children.Add(head);
            sp.Children.Add(Small(p.Name + (v != null ? " · variant " + v.Id : ""), SpecSynthTheme.Accent));
            foreach (string r in reasons.Take(6)) sp.Children.Add(new TextBlock { Text = "• " + r, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = SpecSynthTheme.Ink, Margin = new Thickness(0, 1, 0, 1) });
            sp.Children.Add(Small("This checks the catalogue record for import (values + evidence), not your project rules. Project rules are checked in the Workflow pane."));
            var chips = new List<(string, Action)> { ("Open in Variants", () => ShowDetail(p, v, 2)) };
            if (p.Variants.Count > 1) chips.Add(("Other variants", () => VariantsAnswer(p)));
            AddAssistant(sp, Chips(chips.ToArray()));
        }

        private void VariantsAnswer(CatalogueProduct p)
        {
            AddUser("Other variants");
            var sp = new StackPanel();
            sp.Children.Add(Para(($"{p.Variants.Count} variants of ", false), (p.Name, true), (":", false)));
            foreach (CatalogueVariant v in p.Variants.Take(10))
            {
                string verdict = v.Assessment.Readiness switch { VariantReadiness.Eligible => "PASS", VariantReadiness.Incomplete => "CANNOT VERIFY", _ => "FAIL" };
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                row.Children.Add(SpecSynthTheme.CreateStatusPill(verdict, verdict));
                row.Children.Add(new TextBlock { Text = $"{(v.ThicknessMm.HasValue ? v.ThicknessText + " mm" : "– mm")} · λ {Or(v.LambdaText, "–")}", FontSize = 12, Foreground = SpecSynthTheme.Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
                CatalogueVariant vv = v;
                row.MouseLeftButtonUp += (_, _) => ShowDetail(p, vv, 2);
                sp.Children.Add(row);
            }
            if (p.Variants.Count > 10) sp.Children.Add(Small($"…and {p.Variants.Count - 10} more on the VARIANTS tab."));
            AddAssistant(sp);
        }

        // ================================================================== AI backend (existing RAG search)

        private async Task AskBackendAsync(string q)
        {
            AddUser("Ask the AI backend: " + q);
            var sp = new StackPanel();
            var status = Para("Asking the AI backend (v3.0 catalogue)…");
            sp.Children.Add(status);
            StackPanel body = AddAssistant(sp);
            try
            {
                var (ok, msg) = await AiBackendClient.CheckHealthAsync();
                if (!ok)
                {
                    status.Text = $"The AI backend is offline ({msg}).";
                    var chips = Chips(("Start AI backend", () => _ = StartBackendThenAskAsync(q)));
                    body.Children.Add(chips);
                    return;
                }
                AiQueryResponse res = await AiBackendClient.QueryAsync(q, Ver2BackendClient.SessionGeminiKey);
                status.Text = string.IsNullOrWhiteSpace(res.Answer) ? $"The backend found {res.Count} result(s)." : res.Answer;
                foreach (AiAssemblyMatch a in res.Assemblies.Take(6))
                {
                    CatalogueProduct? local = _ws?.Products.FirstOrDefault(p =>
                        string.Equals(p.Name, a.AssemblyName, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Id, a.AssemblyId, StringComparison.OrdinalIgnoreCase));
                    string val = a.UValue is double u ? (a.AssemblyClass == "PRODUCT" ? $"λ {u:0.###} W/(m·K)" : $"U {u:0.###} W/(m²K)") : "value not supplied";
                    var line = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 3, 0, 3) };
                    line.Inlines.Add(new Run(a.AssemblyName) { Foreground = SpecSynthTheme.Ink, FontWeight = FontWeights.SemiBold });
                    line.Inlines.Add(new Run($" · {Or(a.Manufacturer, "–")} · {Or(a.DataStatus, "status not supplied")}") { Foreground = SpecSynthTheme.Muted });
                    line.Inlines.Add(new LineBreak());
                    line.Inlines.Add(new Run($"{val} · {a.AssemblyId}") { Foreground = SpecSynthTheme.Accent, FontFamily = SpecSynthTheme.Mono, FontSize = 11 });
                    if (local != null)
                    {
                        line.Inlines.Add(new LineBreak());
                        var link = new Hyperlink(new Run("View product in this catalogue →")) { Foreground = SpecSynthTheme.Accent };
                        CatalogueProduct lp = local;
                        link.Click += (_, _) => ShowDetail(lp);
                        line.Inlines.Add(link);
                    }
                    sp.Children.Add(line);
                }
                sp.Children.Add(Small("From the AI backend's v3.0 catalogue. These results are not import-checked here; open a product in this catalogue to check it."));
            }
            catch (Exception ex)
            {
                status.Text = "The AI backend did not answer: " + ex.Message;
            }
            ScrollChatToEnd();
        }

        private async Task StartBackendThenAskAsync(string q)
        {
            if (!AiBackendClient.TryLaunchLocalBackend(out string info))
            {
                AddAssistant(Para("Could not start the AI backend: " + info));
                return;
            }
            AddAssistant(Para("Starting the AI backend… (this can take up to 30 s)"));
            for (int i = 0; i < 15; i++)
            {
                await Task.Delay(2000);
                if ((await AiBackendClient.CheckHealthAsync()).Ok) { await AskBackendAsync(q); return; }
            }
            AddAssistant(Para("The AI backend did not come online. You can start it with Start-AI-Backend.cmd in the Team9_AI_Backend folder."));
        }
    }
}
