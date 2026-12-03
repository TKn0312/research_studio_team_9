using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Win32;
using SpecSynthAI.Services;

namespace SpecSynthAI.UI
{
    public class AiAssistantPane : UserControl
    {
        private readonly TextBlock _liveStatusText;
        private readonly PasswordBox _apiKeyBox;
        private readonly TextBox _queryBox;
        private readonly TextBlock _answerText;
        private readonly StackPanel _resultsPanel;
        private readonly Button _searchBtn;
        private readonly Button _uploadPdfBtn;

        public AiAssistantPane()
        {
            MinWidth = 310;
            Background = SpecSynthTheme.BgCanvas;
            FontFamily = SpecSynthTheme.UiFont;

            var root = new DockPanel { LastChildFill = true, Background = SpecSynthTheme.BgCanvas };

            // ==========================================
            // 1. BRAND HEADER (Hexagon Logo + Live Pill)
            // ==========================================
            _liveStatusText = new TextBlock
            {
                Text = "● Checking...",
                Foreground = SpecSynthTheme.TextSecondary,
                FontFamily = SpecSynthTheme.MonoFont,
                FontSize = 10
            };

            var header = SpecSynthTheme.CreateBrandHeader(
                sectionTitle: "AI ENGINE",
                subtitle: "The AI-Empowered Enterprise Data Engine",
                liveStatusTarget: _liveStatusText
            );
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            // ==========================================
            // 2. SCROLLABLE BODY
            // ==========================================
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = SpecSynthTheme.BgCanvas
            };
            var body = new StackPanel { Margin = new Thickness(14) };

            // Editorial Hero Headline (matching slide aesthetic)
            body.Children.Add(SpecSynthTheme.CreateEyebrow("01 · SPEC DISCOVERY & EXTRACTION"));
            var headline = new TextBlock
            {
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = SpecSynthTheme.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            headline.Inlines.Add(new Run("Query verified specs, "));
            headline.Inlines.Add(new Run("in seconds.")
            {
                Foreground = SpecSynthTheme.AccentPeriwinkle,
                FontStyle = FontStyles.Italic
            });
            body.Children.Add(headline);

            // Backend Connection Controls
            var ctrlRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            var refreshBtn = SpecSynthTheme.CreateSecondaryButton("Check Sync");
            refreshBtn.FontSize = 11;
            refreshBtn.Padding = new Thickness(9, 4, 9, 4);
            refreshBtn.Margin = new Thickness(0, 0, 6, 0);
            refreshBtn.Click += async (_, _) => await RefreshBackendStatusAsync();

            var startBtn = SpecSynthTheme.CreateSecondaryButton("Start AI Backend");
            startBtn.FontSize = 11;
            startBtn.Padding = new Thickness(9, 4, 9, 4);
            startBtn.Click += async (_, _) =>
            {
                bool launched = AiBackendClient.TryLaunchLocalBackend(out string msg);
                if (!launched)
                {
                    _liveStatusText.Text = "○ Launch Failed";
                    _liveStatusText.Foreground = SpecSynthTheme.FailText;
                    _answerText.Text = msg;
                    _answerText.Foreground = SpecSynthTheme.FailText;
                    return;
                }
                _liveStatusText.Text = "● Starting...";
                _liveStatusText.Foreground = SpecSynthTheme.CvText;
                _answerText.Text = msg + " Waiting 3s...";
                await Task.Delay(3000);
                await RefreshBackendStatusAsync();
            };
            ctrlRow.Children.Add(refreshBtn);
            ctrlRow.Children.Add(startBtn);
            body.Children.Add(ctrlRow);

            // Collapsible API Key Card
            var apiExpander = new Expander
            {
                Header = new TextBlock
                {
                    Text = "GEMINI API KEY (FOR PDF EXTRACTION)",
                    Foreground = SpecSynthTheme.TextEyebrow,
                    FontFamily = SpecSynthTheme.MonoFont,
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold
                },
                IsExpanded = false,
                Foreground = SpecSynthTheme.TextSecondary,
                Margin = new Thickness(0, 0, 0, 10)
            };
            _apiKeyBox = new PasswordBox
            {
                Background = SpecSynthTheme.BgInput,
                Foreground = SpecSynthTheme.TextPrimary,
                BorderBrush = SpecSynthTheme.BorderSubtle,
                Padding = new Thickness(6),
                Margin = new Thickness(0, 6, 0, 0)
            };
            apiExpander.Content = _apiKeyBox;
            body.Children.Add(SpecSynthTheme.CreateCard(apiExpander, new Thickness(10)));

            // Query Input Card
            var queryStack = new StackPanel();
            queryStack.Children.Add(SpecSynthTheme.CreateEyebrow("NATURAL LANGUAGE QUERY · V3.0 CATALOGUE"));

            _queryBox = new TextBox
            {
                Text = "1 hour fire-rated partition under 150 mm with TLD >= 56",
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = false,
                Background = SpecSynthTheme.BgInput,
                Foreground = SpecSynthTheme.TextPrimary,
                CaretBrush = SpecSynthTheme.AccentCobaltHover,
                BorderBrush = SpecSynthTheme.BorderStrong,
                Padding = new Thickness(8),
                FontSize = 12.5,
                Margin = new Thickness(0, 2, 0, 8)
            };
            queryStack.Children.Add(_queryBox);

            // Quick Example Chips
            var chipsPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var (label, qText) in new[]
            {
                ("Hotel Party Wall (TLD >= 56)", "1 hour fire-rated partition under 150 mm with TLD >= 56"),
                ("Slim Fire Wall (< 120mm)", "1 hour fire-rated wall thickness <= 120 mm"),
                ("Wood Fibre External", "wood fibre external wall insulation U-value <= 0.25")
            })
            {
                var chip = new Button
                {
                    Content = label,
                    FontFamily = SpecSynthTheme.MonoFont,
                    FontSize = 10,
                    Padding = new Thickness(7, 3, 7, 3),
                    Margin = new Thickness(0, 0, 5, 5),
                    Background = SpecSynthTheme.BgSurfaceElevated,
                    Foreground = SpecSynthTheme.AccentPeriwinkle,
                    BorderBrush = SpecSynthTheme.BorderSubtle,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                chip.Click += async (_, _) =>
                {
                    _queryBox.Text = qText;
                    await RunQueryAsync();
                };
                chipsPanel.Children.Add(chip);
            }
            queryStack.Children.Add(chipsPanel);

            var actionRow = new Grid();
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _searchBtn = SpecSynthTheme.CreatePrimaryButton("Search Catalogue");
            _searchBtn.Margin = new Thickness(0, 0, 4, 0);
            _searchBtn.Click += async (_, _) => await RunQueryAsync();
            Grid.SetColumn(_searchBtn, 0);

            _uploadPdfBtn = SpecSynthTheme.CreateSecondaryButton("Upload PDF Cutsheet");
            _uploadPdfBtn.Margin = new Thickness(4, 0, 0, 0);
            _uploadPdfBtn.Click += async (_, _) => await UploadPdfAsync();
            Grid.SetColumn(_uploadPdfBtn, 1);

            actionRow.Children.Add(_searchBtn);
            actionRow.Children.Add(_uploadPdfBtn);
            queryStack.Children.Add(actionRow);

            body.Children.Add(SpecSynthTheme.CreateCard(queryStack));

            // AI Answer Card
            var answerStack = new StackPanel();
            answerStack.Children.Add(SpecSynthTheme.CreateEyebrow("SYNTHESIS"));
            _answerText = new TextBlock
            {
                Text = "Ask a question above or upload a PDF cutsheet to extract wall specifications.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = SpecSynthTheme.TextSecondary,
                LineHeight = 18
            };
            answerStack.Children.Add(_answerText);
            body.Children.Add(SpecSynthTheme.CreateCard(answerStack));

            // Matched Assemblies Panel
            _resultsPanel = new StackPanel();
            body.Children.Add(_resultsPanel);

            scroll.Content = body;
            root.Children.Add(scroll);
            Content = root;

            Loaded += async (_, _) => await RefreshBackendStatusAsync();
        }

        private async Task RefreshBackendStatusAsync()
        {
            var (ok, msg) = await AiBackendClient.CheckHealthAsync();
            _liveStatusText.Text = ok ? "● Live · synced" : "○ Offline";
            _liveStatusText.Foreground = ok ? SpecSynthTheme.PassText : SpecSynthTheme.CvText;
            if (!ok)
                _answerText.Text = $"Backend offline ({msg}). Click 'Start AI Backend' above to launch.";
        }

        private async Task RunQueryAsync()
        {
            string q = _queryBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(q)) return;

            _searchBtn.IsEnabled = false;
            _answerText.Text = "Querying v3.0 SQLite + ChromaDB...";
            _resultsPanel.Children.Clear();

            try
            {
                var res = await AiBackendClient.QueryAsync(q, _apiKeyBox.Password);
                _answerText.Text = $"[{res.Route.ToUpper()}] ({res.Count} result(s))\n{res.Answer}";
                _answerText.Foreground = (res.Route == "unsupported_category" || res.Route == "no_match")
                    ? SpecSynthTheme.CvText
                    : SpecSynthTheme.TextPrimary;

                foreach (var item in res.Assemblies)
                {
                    var sp = new StackPanel();

                    // Top row: Name + Status Pill
                    var topRow = new Grid();
                    topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var titleTb = new TextBlock
                    {
                        Text = item.AssemblyName,
                        FontWeight = FontWeights.Bold,
                        FontSize = 13,
                        Foreground = SpecSynthTheme.TextPrimary,
                        TextWrapping = TextWrapping.Wrap
                    };
                    Grid.SetColumn(titleTb, 0);
                    topRow.Children.Add(titleTb);

                    string statusKind = item.DataStatus.Contains("VERIFIED", StringComparison.OrdinalIgnoreCase) &&
                                        !item.DataStatus.Contains("PARTIALLY", StringComparison.OrdinalIgnoreCase) &&
                                        !item.DataStatus.Contains("STAGING", StringComparison.OrdinalIgnoreCase)
                        ? "PASS"
                        : "CV";
                    var pill = SpecSynthTheme.CreateStatusPill(
                        string.IsNullOrWhiteSpace(item.DataStatus) ? "CATALOGUE" : item.DataStatus,
                        statusKind
                    );
                    Grid.SetColumn(pill, 1);
                    topRow.Children.Add(pill);
                    sp.Children.Add(topRow);

                    sp.Children.Add(new TextBlock
                    {
                        Text = $"{item.Manufacturer} · {item.AssemblyId}",
                        FontFamily = SpecSynthTheme.MonoFont,
                        FontSize = 10.5,
                        Foreground = SpecSynthTheme.TextEyebrow,
                        Margin = new Thickness(0, 3, 0, 4)
                    });

                    if (!string.IsNullOrWhiteSpace(item.ClusterLabel))
                    {
                        string badgeTxt = item.ClusterId.HasValue
                            ? $"C{item.ClusterId.Value} · {item.ClusterLabel}"
                            : item.ClusterLabel;
                        sp.Children.Add(new Border
                        {
                            Background = SpecSynthTheme.BgSurfaceElevated,
                            BorderBrush = SpecSynthTheme.BorderSubtle,
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(6, 2, 6, 2),
                            Margin = new Thickness(0, 0, 0, 6),
                            HorizontalAlignment = HorizontalAlignment.Left,
                            Child = new TextBlock
                            {
                                Text = badgeTxt,
                                FontFamily = SpecSynthTheme.MonoFont,
                                FontSize = 9.5,
                                Foreground = SpecSynthTheme.AccentPeriwinkle
                            }
                        });
                    }

                    bool isAssembly = item.AssemblyClass != "PRODUCT" && !item.AssemblyClass.StartsWith("STAGED_");
                    string thk = item.TotalThicknessMm.HasValue ? $"{item.TotalThicknessMm:0.#} mm" : "N/A";
                    string uval = item.UValue.HasValue
                        ? (item.AssemblyClass == "PRODUCT" ? $"λ={item.UValue:0.###}" : $"U={item.UValue:0.###}")
                        : (item.AssemblyClass == "PRODUCT" ? "λ=N/A" : "U=N/A");
                    string tld = item.SoundTldDb.HasValue ? $"TLD={item.SoundTldDb:0.#} dB" : "";
                    string fire = string.IsNullOrWhiteSpace(item.FireResistance) ? "" : item.FireResistance;
                    sp.Children.Add(new TextBlock
                    {
                        Text = isAssembly
                            ? $"{thk}  |  {uval}" + (tld != "" ? $"  |  {tld}" : "") + (fire != "" ? $"  |  {fire}" : "")
                            : $"{uval}  |  Class: {item.AssemblyClass}",
                        FontFamily = SpecSynthTheme.MonoFont,
                        FontSize = 11,
                        Foreground = SpecSynthTheme.AccentPeriwinkle,
                        TextWrapping = TextWrapping.Wrap
                    });

                    if (isAssembly)
                    {
                        var layersDetail = new TextBlock
                        {
                            Visibility = Visibility.Collapsed,
                            FontFamily = SpecSynthTheme.MonoFont,
                            FontSize = 10.5,
                            Foreground = SpecSynthTheme.TextSecondary,
                            Margin = new Thickness(0, 8, 0, 0),
                            TextWrapping = TextWrapping.Wrap
                        };
                        var viewLayersBtn = SpecSynthTheme.CreateSecondaryButton("View Layers");
                        viewLayersBtn.FontSize = 10.5;
                        viewLayersBtn.Padding = new Thickness(8, 3, 8, 3);
                        viewLayersBtn.Margin = new Thickness(0, 8, 0, 0);
                        viewLayersBtn.HorizontalAlignment = HorizontalAlignment.Left;

                        string capturedId = item.AssemblyId;
                        viewLayersBtn.Click += async (_, _) =>
                        {
                            if (layersDetail.Visibility == Visibility.Visible)
                            {
                                layersDetail.Visibility = Visibility.Collapsed;
                                viewLayersBtn.Content = "View Layers";
                                return;
                            }
                            viewLayersBtn.IsEnabled = false;
                            try
                            {
                                layersDetail.Text = await AiBackendClient.GetAssemblyDetailSummaryAsync(capturedId);
                                layersDetail.Visibility = Visibility.Visible;
                                viewLayersBtn.Content = "Hide Layers";
                            }
                            catch (Exception ex)
                            {
                                layersDetail.Text = "Failed to load layers: " + ex.Message;
                                layersDetail.Visibility = Visibility.Visible;
                            }
                            finally
                            {
                                viewLayersBtn.IsEnabled = true;
                            }
                        };
                        sp.Children.Add(viewLayersBtn);
                        sp.Children.Add(layersDetail);
                    }

                    _resultsPanel.Children.Add(SpecSynthTheme.CreateCard(sp));
                }
            }
            catch (Exception ex)
            {
                _answerText.Text = "Query failed: " + ex.Message;
                _answerText.Foreground = SpecSynthTheme.FailText;
            }
            finally
            {
                _searchBtn.IsEnabled = true;
            }
        }

        private async Task UploadPdfAsync()
        {
            string apiKey = _apiKeyBox.Password.Trim();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                _answerText.Text = "Expand 'GEMINI API KEY' above and enter your Google AI Studio key before uploading a PDF cutsheet.";
                _answerText.Foreground = SpecSynthTheme.CvText;
                return;
            }

            var dlg = new OpenFileDialog
            {
                Title = "Select Construction Product Cutsheet (PDF)",
                Filter = "PDF Files (*.pdf)|*.pdf"
            };
            if (dlg.ShowDialog() != true) return;

            _uploadPdfBtn.IsEnabled = false;
            _answerText.Text = $"Parsing {System.IO.Path.GetFileName(dlg.FileName)} with Docling & Gemini...";
            _resultsPanel.Children.Clear();

            try
            {
                var res = await AiBackendClient.IngestPdfAsync(dlg.FileName, apiKey);
                _answerText.Foreground = SpecSynthTheme.PassText;
                _answerText.Text = $"Staged [{res.StagedId}] · {res.VerificationStatus}\n" +
                                   $"Category: {res.Category} ({res.ProductType})\n" +
                                   $"Product: {res.ProductName} | Manufacturer: {res.Manufacturer} | Model: {res.ModelNumber}\n\n" +
                                   res.AttributesJson;
            }
            catch (Exception ex)
            {
                _answerText.Foreground = SpecSynthTheme.FailText;
                _answerText.Text = "PDF extraction failed: " + ex.Message;
            }
            finally
            {
                _uploadPdfBtn.IsEnabled = true;
            }
        }
    }
}
