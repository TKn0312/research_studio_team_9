using SpecSynthAI.Requirements;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// Professional WPF requirements dialog for SpecSynth AI.
    /// The dialog is built entirely in C#; no XAML file is required.
    /// </summary>
    public class RequirementsDialog : Window
    {
        private const double DefaultThermalConductivity = 0.022;

        private readonly TextBox _thermalConductivityTextBox;
        private readonly TextBlock _statusText;
        private readonly Border _statusIndicator;

        private static readonly Brush Navy = BrushFromHex("#142B45");
        private static readonly Brush Teal = BrushFromHex("#087E8B");
        private static readonly Brush PageBackground = BrushFromHex("#F3F6FA");
        private static readonly Brush CardBackground = Brushes.White;
        private static readonly Brush MainText = BrushFromHex("#243447");
        private static readonly Brush MutedText = BrushFromHex("#68788A");
        private static readonly Brush BorderBrush = BrushFromHex("#DCE4ED");
        private static readonly Brush PaleTeal = BrushFromHex("#E8F4F5");
        private static readonly Brush ErrorRed = BrushFromHex("#C0392B");

        public RequirementsDialog()
        {
            Title = "SpecSynth AI | Project Requirements";
            Width = 700;
            Height = 570;
            MinWidth = 640;
            MinHeight = 520;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = PageBackground;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            // Header
            var header = new Border
            {
                Background = Navy,
                Padding = new Thickness(28, 22, 28, 22)
            };

            var headerContent = new StackPanel();

            headerContent.Children.Add(new TextBlock
            {
                Text = "SPECSYNTH AI",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = BrushFromHex("#8ED3D6")
            });

            headerContent.Children.Add(new TextBlock
            {
                Text = "Project Requirements",
                FontSize = 25,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 7, 0, 4)
            });

            headerContent.Children.Add(new TextBlock
            {
                Text = "Define the project criteria used to evaluate construction products.",
                FontSize = 13,
                Foreground = BrushFromHex("#D6E1EB"),
                TextWrapping = TextWrapping.Wrap
            });

            header.Child = headerContent;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Main content
            var contentScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(28, 22, 28, 18)
            };

            var content = new StackPanel();

            content.Children.Add(new TextBlock
            {
                Text = "REQUIREMENT CONFIGURATION",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = MutedText,
                Margin = new Thickness(0, 0, 0, 12)
            });

            // Thermal requirement card
            var thermalCard = new Border
            {
                Background = CardBackground,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(20),
                Margin = new Thickness(0, 0, 0, 14)
            };

            var thermalContent = new StackPanel();

            var cardHeading = new DockPanel { LastChildFill = true };

            var activeBadge = new Border
            {
                Background = PaleTeal,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock
                {
                    Text = "ACTIVE",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = Teal
                }
            };

            DockPanel.SetDock(activeBadge, Dock.Right);
            cardHeading.Children.Add(activeBadge);

            cardHeading.Children.Add(new TextBlock
            {
                Text = "Thermal performance",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = MainText,
                VerticalAlignment = VerticalAlignment.Center
            });

            thermalContent.Children.Add(cardHeading);

            thermalContent.Children.Add(new TextBlock
            {
                Text = "Set the maximum permitted thermal conductivity for products in this project.",
                Foreground = MutedText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 18)
            });

            thermalContent.Children.Add(new TextBlock
            {
                Text = "MAXIMUM THERMAL CONDUCTIVITY",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = MutedText,
                Margin = new Thickness(0, 0, 0, 7)
            });

            var inputRow = new Grid();
            inputRow.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inputRow.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });

            var inputBorder = new Border
            {
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Background = Brushes.White,
                Padding = new Thickness(11, 2, 11, 2)
            };

            _thermalConductivityTextBox = new TextBox
            {
                Text = ProjectRequirementsStore.LoadThermalConductivity()
                    .MaximumAllowedValue.ToString("0.###", CultureInfo.InvariantCulture),
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = MainText,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0, 7, 0, 7),
                VerticalContentAlignment = VerticalAlignment.Center,
                MinWidth = 180,
                ToolTip = "Enter a positive maximum thermal conductivity value."
            };

            inputBorder.Child = _thermalConductivityTextBox;
            Grid.SetColumn(inputBorder, 0);
            inputRow.Children.Add(inputBorder);

            var unit = new Border
            {
                Background = PageBackground,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(10, 0, 0, 0),
                Padding = new Thickness(13, 0, 13, 0),
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = new TextBlock
                {
                    Text = "W/(m·K)",
                    FontWeight = FontWeights.SemiBold,
                    Foreground = MainText,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            Grid.SetColumn(unit, 1);
            inputRow.Children.Add(unit);

            thermalContent.Children.Add(inputRow);

            thermalContent.Children.Add(new TextBlock
            {
                Text = "Lower values indicate lower thermal conductivity.",
                FontSize = 11,
                Foreground = MutedText,
                Margin = new Thickness(0, 8, 0, 10)
            });

            // Status message: positioned directly below the input
            _statusIndicator = new Border
            {
                Width = 4,
                Background = Teal,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 2, 10, 2)
            };

            var statusRow = new DockPanel
            {
                LastChildFill = true,
                Margin = new Thickness(0, 2, 0, 0)
            };

            DockPanel.SetDock(_statusIndicator, Dock.Left);
            statusRow.Children.Add(_statusIndicator);

            _statusText = new TextBlock
            {
                Text = "Only thermal conductivity is configurable in this version.",
                Foreground = MutedText,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 12
            };

            statusRow.Children.Add(_statusText);
            thermalContent.Children.Add(statusRow);

            thermalCard.Child = thermalContent;
            content.Children.Add(thermalCard);

            // Configuration information card
            var infoCard = new Border
            {
                Background = Brushes.White,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(18),
                Margin = new Thickness(0, 0, 0, 14)
            };

            var infoContent = new StackPanel();

            infoContent.Children.Add(new TextBlock
            {
                Text = "ABOUT THIS CONFIGURATION",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = MutedText,
                Margin = new Thickness(0, 0, 0, 8)
            });

            infoContent.Children.Add(new TextBlock
            {
                Text = "This value is a project-defined prototype requirement. It is not a universal regulatory limit or proof of complete building-code compliance.",
                Foreground = MainText,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 20
            });

            infoCard.Child = infoContent;
            content.Children.Add(infoCard);

            contentScroll.Content = content;
            Grid.SetRow(contentScroll, 1);
            root.Children.Add(contentScroll);

            // Bottom action bar
            var footer = new Border
            {
                Background = Brushes.White,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(28, 15, 28, 15)
            };

            var buttonRow = new DockPanel { LastChildFill = false };

            var cancelButton = CreateButton(
                "Cancel", Brushes.White, MainText, BorderBrush);

            cancelButton.MinWidth = 95;
            cancelButton.Margin = new Thickness(0, 0, 9, 0);
            cancelButton.IsCancel = true;
            cancelButton.Click += (_, _) => DialogResult = false;

            DockPanel.SetDock(cancelButton, Dock.Right);
            buttonRow.Children.Add(cancelButton);

            var saveButton = CreateButton(
                "Save Requirements", Teal, Brushes.White, Teal);

            saveButton.MinWidth = 165;
            saveButton.IsDefault = true;
            saveButton.Click += SaveButton_Click;

            DockPanel.SetDock(saveButton, Dock.Right);
            buttonRow.Children.Add(saveButton);

            var resetButton = CreateButton(
                "Reset to Default", Brushes.Transparent, Teal, Brushes.Transparent);

            resetButton.HorizontalAlignment = HorizontalAlignment.Left;

            resetButton.Click += (_, _) =>
            {
                _thermalConductivityTextBox.Text =
                    DefaultThermalConductivity.ToString(
                        "0.###", CultureInfo.InvariantCulture);

                SetStatus(
                    "Default value restored in the form. Click Save Requirements to apply it.",
                    Teal);
            };

            DockPanel.SetDock(resetButton, Dock.Left);
            buttonRow.Children.Add(resetButton);

            footer.Child = buttonRow;
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);
        }

        private static Button CreateButton(
            string text,
            Brush background,
            Brush foreground,
            Brush border)
        {
            var button = new Button
            {
                Content = text,
                Background = background,
                Foreground = foreground,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(15, 9, 15, 9),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = System.Windows.Input.Cursors.Hand
            };

            button.Template = CreateButtonTemplate();
            return button;
        }

        private static ControlTemplate CreateButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));

            var borderFactory = new FrameworkElementFactory(typeof(Border));

            borderFactory.SetValue(
                Border.CornerRadiusProperty, new CornerRadius(6));

            borderFactory.SetValue(
                Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));

            borderFactory.SetValue(
                Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));

            borderFactory.SetValue(
                Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));

            var contentFactory =
                new FrameworkElementFactory(typeof(ContentPresenter));

            contentFactory.SetValue(
                ContentPresenter.HorizontalAlignmentProperty,
                HorizontalAlignment.Center);

            contentFactory.SetValue(
                ContentPresenter.VerticalAlignmentProperty,
                VerticalAlignment.Center);

            contentFactory.SetValue(
                ContentPresenter.MarginProperty,
                new TemplateBindingExtension(Control.PaddingProperty));

            borderFactory.AppendChild(contentFactory);
            template.VisualTree = borderFactory;

            return template;
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            string input = _thermalConductivityTextBox.Text.Trim();

            bool parsed = double.TryParse(
                input,
                NumberStyles.Float,
                CultureInfo.CurrentCulture,
                out double value);

            if (!parsed)
            {
                parsed = double.TryParse(
                    input,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out value);
            }

            if (!parsed ||
                double.IsNaN(value) ||
                double.IsInfinity(value) ||
                value <= 0)
            {
                SetStatus(
                    "Invalid value. Enter a positive number, for example 0.022.",
                    ErrorRed);

                _thermalConductivityTextBox.Focus();
                _thermalConductivityTextBox.SelectAll();

                return;
            }

            try
            {
                ProjectRequirementsStore.SaveThermalConductivity(value);

                SetStatus("Requirements saved successfully.", Teal);

                MessageBox.Show(
                    this,
                    "Project requirements saved successfully.\n\nConfiguration file:\n" +
                    ProjectRequirementsStore.FilePath,
                    "SpecSynth AI",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                DialogResult = true;
            }
            catch (Exception ex)
            {
                SetStatus(
                    "Could not save the configuration: " + ex.Message,
                    ErrorRed);
            }
        }

        private void SetStatus(string message, Brush accent)
        {
            _statusText.Text = message;
            _statusText.Foreground = accent;
            _statusIndicator.Background = accent;
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(hex));
        }
    }
}