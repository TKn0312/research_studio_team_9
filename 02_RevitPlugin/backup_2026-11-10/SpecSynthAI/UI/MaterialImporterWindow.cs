using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using SpecSynthAI.Models;
using SpecSynthAI.Services;

namespace SpecSynthAI.UI
{
    public class MaterialImporterWindow : Window
    {
        // =====================================================
        // 1. DATA
        // =====================================================

        private readonly List<Product> _products;

        private Product? _selectedProduct;

        public event Action<Product>? ImportRequested;


        // =====================================================
        // 2. UI CONTROLS
        // =====================================================

        private ListBox ProductListBox = null!;

        private TextBlock ManufacturerText = null!;
        private TextBlock ProductNameText = null!;
        private TextBlock ProductIdText = null!;
        private TextBlock CategoryText = null!;
        private TextBlock ThicknessText = null!;
        private TextBlock ConductivityText = null!;
        private TextBlock FireText = null!;

        private TextBlock ValidationStatusText = null!;
        private TextBlock ValidationErrorsText = null!;

        private Border ValidationBorder = null!;

        private Button ImportButton = null!;


        // =====================================================
        // 3. CONSTRUCTORS
        // =====================================================

        // Default constructor loads the existing JSON catalogue.
        public MaterialImporterWindow()
        {
            _products = LoadProductsFromCatalogue();

            BuildInterface();

            ProductListBox.ItemsSource = _products;

            ResetProductDetails();
        }


        // Optional constructor for supplying products directly.
        public MaterialImporterWindow(
            IEnumerable<Product> products)
        {
            _products = products.ToList();

            BuildInterface();

            ProductListBox.ItemsSource = _products;

            ResetProductDetails();
        }


        // =====================================================
        // 4. LOAD EXISTING PRODUCT CATALOGUE
        // =====================================================

        private static List<Product> LoadProductsFromCatalogue()
        {
            // Resolve the catalogue beside the SpecSynth AI plugin DLL.
            // AppContext.BaseDirectory points to the Revit installation folder
            // when this add-in runs inside Revit.
            string assemblyDirectory =
                Path.GetDirectoryName(typeof(MaterialImporterWindow).Assembly.Location)!;

            string cataloguePath = Path.Combine(
                assemblyDirectory,
                "products.json");

            if (!File.Exists(cataloguePath))
            {
                MessageBox.Show(
                    $"Product catalogue was not found:\n\n{cataloguePath}",
                    "SpecSynth AI - Catalogue Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return new List<Product>();
            }

            try
            {
                ProductCatalog catalog =
                    ProductCatalog.Load(cataloguePath);

                return catalog.Products ?? new List<Product>();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Unable to load the product catalogue.\n\n{ex.Message}",
                    "SpecSynth AI - Catalogue Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return new List<Product>();
            }
        }


        // =====================================================
        // 5. BUILD INTERFACE
        // =====================================================

        private void BuildInterface()
        {
            Title = "SpecSynth AI | Material Importer";

            Width = 1100;
            Height = 720;

            MinWidth = 900;
            MinHeight = 600;

            WindowStartupLocation =
                WindowStartupLocation.CenterScreen;

            Background =
                new SolidColorBrush(Color.FromRgb(243, 245, 248));


            Grid mainGrid = new Grid();

            mainGrid.Margin = new Thickness(22);

            mainGrid.RowDefinitions.Add(
                new RowDefinition { Height = GridLength.Auto });

            mainGrid.RowDefinitions.Add(
                new RowDefinition
                {
                    Height = new GridLength(1, GridUnitType.Star)
                });

            mainGrid.RowDefinitions.Add(
                new RowDefinition { Height = GridLength.Auto });


            // HEADER

            Border header = CreateCard();

            header.Padding = new Thickness(20);
            header.Margin = new Thickness(0, 0, 0, 18);

            StackPanel headerPanel = new StackPanel();

            headerPanel.Children.Add(
                CreateText(
                    "SPECSYNTH AI",
                    13,
                    FontWeights.Bold,
                    Color.FromRgb(57, 118, 197)));

            headerPanel.Children.Add(
                CreateText(
                    "Manufacturer Material Importer",
                    25,
                    FontWeights.Bold,
                    Color.FromRgb(23, 43, 77)));

            headerPanel.Children.Add(
                CreateText(
                    "Import verified construction products directly into Revit.",
                    13,
                    FontWeights.Normal,
                    Color.FromRgb(104, 119, 141)));

            header.Child = headerPanel;

            Grid.SetRow(header, 0);

            mainGrid.Children.Add(header);


            // CONTENT GRID

            Grid contentGrid = new Grid();

            contentGrid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(1.1, GridUnitType.Star)
                });

            contentGrid.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(1.8, GridUnitType.Star)
                });


            // PRODUCT LIST

            Border productCard = CreateCard();

            productCard.Padding = new Thickness(18);
            productCard.Margin = new Thickness(0, 0, 12, 0);

            StackPanel productPanel = new StackPanel();

            productPanel.Children.Add(
                CreateSectionTitle("Manufacturer Products"));

            ProductListBox = new ListBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent
            };

            ProductListBox.SelectionChanged +=
                ProductListBox_SelectionChanged;

            DataTemplate productTemplate = new DataTemplate();

            FrameworkElementFactory productName =
                new FrameworkElementFactory(typeof(TextBlock));

            productName.SetBinding(
                TextBlock.TextProperty,
                new System.Windows.Data.Binding("ProductName"));

            productName.SetValue(
                TextBlock.FontWeightProperty,
                FontWeights.SemiBold);

            productName.SetValue(
                TextBlock.FontSizeProperty,
                14.0);

            productName.SetValue(
                TextBlock.MarginProperty,
                new Thickness(8));

            productTemplate.VisualTree = productName;

            ProductListBox.ItemTemplate = productTemplate;

            productPanel.Children.Add(ProductListBox);

            productCard.Child = productPanel;

            Grid.SetColumn(productCard, 0);

            contentGrid.Children.Add(productCard);


            // PRODUCT DETAILS

            Border detailsCard = CreateCard();

            detailsCard.Padding = new Thickness(22);

            Grid.SetColumn(detailsCard, 1);

            ScrollViewer scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility =
                    ScrollBarVisibility.Auto
            };

            StackPanel detailsPanel = new StackPanel();

            detailsPanel.Children.Add(
                CreateSectionTitle("Product Information"));

            detailsPanel.Children.Add(
                CreateSubheading("PRODUCT IDENTITY"));

            ManufacturerText =
                AddDetail(detailsPanel, "Manufacturer");

            ProductNameText =
                AddDetail(detailsPanel, "Product Name");

            ProductIdText =
                AddDetail(detailsPanel, "Product ID");


            detailsPanel.Children.Add(CreateSeparator());

            detailsPanel.Children.Add(
                CreateSubheading("TECHNICAL PROPERTIES"));

            CategoryText =
                AddDetail(detailsPanel, "Category");

            ThicknessText =
                AddDetail(detailsPanel, "Thickness");

            ConductivityText =
                AddDetail(detailsPanel, "Thermal Conductivity");

            FireText =
                AddDetail(detailsPanel, "Reaction to Fire");


            detailsPanel.Children.Add(CreateSeparator());

            detailsPanel.Children.Add(
                CreateSubheading("PRODUCT VALIDATION"));


            ValidationBorder = new Border
            {
                Background = new SolidColorBrush(
                    Color.FromRgb(240, 242, 245)),

                CornerRadius = new CornerRadius(6),

                Padding = new Thickness(12),

                Margin = new Thickness(0, 8, 0, 12)
            };

            StackPanel validationPanel = new StackPanel();

            ValidationStatusText = CreateText(
                "Select a product to validate.",
                14,
                FontWeights.Bold,
                Color.FromRgb(104, 119, 141));

            ValidationErrorsText = CreateText(
                "",
                12,
                FontWeights.Normal,
                Color.FromRgb(192, 57, 43));

            ValidationErrorsText.TextWrapping =
                TextWrapping.Wrap;

            validationPanel.Children.Add(ValidationStatusText);
            validationPanel.Children.Add(ValidationErrorsText);

            ValidationBorder.Child = validationPanel;

            detailsPanel.Children.Add(ValidationBorder);


            // IMPORT BUTTON

            ImportButton = new Button
            {
                Content = "IMPORT MATERIAL TO REVIT",

                Height = 48,

                Margin = new Thickness(0, 18, 0, 0),

                Background = new SolidColorBrush(
                    Color.FromRgb(57, 118, 197)),

                Foreground = Brushes.White,

                FontWeight = FontWeights.Bold,

                BorderThickness = new Thickness(0),

                IsEnabled = false
            };

            ImportButton.Click += ImportButton_Click;

            detailsPanel.Children.Add(ImportButton);

            scrollViewer.Content = detailsPanel;

            detailsCard.Child = scrollViewer;

            contentGrid.Children.Add(detailsCard);

            Grid.SetRow(contentGrid, 1);

            mainGrid.Children.Add(contentGrid);


            // FOOTER

            TextBlock footer = CreateText(
                "SpecSynth AI | Intelligent Construction Product Integration",
                11,
                FontWeights.Normal,
                Color.FromRgb(132, 146, 166));

            footer.HorizontalAlignment =
                HorizontalAlignment.Right;

            footer.Margin = new Thickness(0, 12, 0, 0);

            Grid.SetRow(footer, 2);

            mainGrid.Children.Add(footer);

            Content = mainGrid;
        }


        // =====================================================
        // 6. PRODUCT SELECTION
        // =====================================================

        private void ProductListBox_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            _selectedProduct =
                ProductListBox.SelectedItem as Product;

            if (_selectedProduct == null)
            {
                ResetProductDetails();
                return;
            }

            DisplayProductDetails(_selectedProduct);
        }


        // =====================================================
        // 7. DISPLAY PRODUCT DETAILS
        // =====================================================

        private void DisplayProductDetails(Product product)
        {
            ManufacturerText.Text =
                product.Manufacturer ?? "Not available";

            ProductNameText.Text =
                product.ProductName ?? "Not available";

            ProductIdText.Text =
                product.ProductId ?? "Not available";

            CategoryText.Text =
                product.Category ?? "Not available";

            ThicknessText.Text =
                product.ThicknessMm + " mm";

            ConductivityText.Text =
                product.ThermalConductivityWmK.HasValue
                    ? product.ThermalConductivityWmK.Value
                        .ToString("0.000")
                        + " W/(m·K)"
                    : "Not available";

            FireText.Text =
                product.ReactionToFire ?? "Not available";

            ValidateSelectedProduct(product);
        }


        // =====================================================
        // 8. PRODUCT VALIDATION
        // =====================================================

        private void ValidateSelectedProduct(Product product)
        {
            MaterialImportValidationResult validation =
                RevitMaterialCreationService.ValidateProduct(product);

            if (validation.IsValid)
            {
                ValidationStatusText.Text =
                    "PASS - Product ready for import";

                ValidationStatusText.Foreground =
                    Brushes.DarkGreen;

                ValidationBorder.Background =
                    new SolidColorBrush(
                        Color.FromRgb(230, 247, 237));

                ValidationErrorsText.Text = "";

                ImportButton.IsEnabled = true;
            }
            else
            {
                ValidationStatusText.Text =
                    "BLOCKED - Product validation failed";

                ValidationStatusText.Foreground =
                    Brushes.DarkRed;

                ValidationBorder.Background =
                    new SolidColorBrush(
                        Color.FromRgb(253, 235, 235));

                ValidationErrorsText.Text =
                    string.Join(
                        Environment.NewLine,
                        validation.Errors.Select(
                            error => "• " + error));

                ImportButton.IsEnabled = false;
            }
        }


        // =====================================================
        // 9. IMPORT REQUEST
        // =====================================================

        private void ImportButton_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (_selectedProduct == null)
                return;

            MaterialImportValidationResult validation =
                RevitMaterialCreationService.ValidateProduct(
                    _selectedProduct);

            if (!validation.IsValid)
            {
                MessageBox.Show(
                    string.Join(
                        Environment.NewLine,
                        validation.Errors),

                    "Product Validation Failed",

                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            ImportRequested?.Invoke(_selectedProduct);
        }


        // =====================================================
        // 10. RESET PRODUCT DETAILS
        // =====================================================

        private void ResetProductDetails()
        {
            ManufacturerText.Text = "";
            ProductNameText.Text = "";
            ProductIdText.Text = "";
            CategoryText.Text = "";
            ThicknessText.Text = "";
            ConductivityText.Text = "";
            FireText.Text = "";

            ValidationStatusText.Text =
                "Select a product to validate.";

            ValidationErrorsText.Text = "";

            ImportButton.IsEnabled = false;
        }


        // =====================================================
        // 11. UI HELPER METHODS
        // =====================================================

        private static Border CreateCard()
        {
            return new Border
            {
                Background = Brushes.White,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(15)
            };
        }


        private static TextBlock CreateText(
            string text,
            double fontSize,
            FontWeight fontWeight,
            Color color)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = fontWeight,
                Foreground = new SolidColorBrush(color),
                Margin = new Thickness(0, 4, 0, 6)
            };
        }


        private static TextBlock CreateSectionTitle(string title)
        {
            return CreateText(
                title,
                18,
                FontWeights.Bold,
                Color.FromRgb(23, 43, 77));
        }


        private static TextBlock CreateSubheading(string title)
        {
            return CreateText(
                title,
                11,
                FontWeights.Bold,
                Color.FromRgb(57, 118, 197));
        }


        private static TextBlock AddDetail(
            StackPanel panel,
            string label)
        {
            panel.Children.Add(
                CreateText(
                    label,
                    12,
                    FontWeights.Normal,
                    Color.FromRgb(104, 119, 141)));

            TextBlock value = CreateText(
                "",
                14,
                FontWeights.SemiBold,
                Color.FromRgb(23, 43, 77));

            value.TextWrapping = TextWrapping.Wrap;

            panel.Children.Add(value);

            return value;
        }


        private static Separator CreateSeparator()
        {
            return new Separator
            {
                Margin = new Thickness(0, 14, 0, 14)
            };
        }
    }

}
