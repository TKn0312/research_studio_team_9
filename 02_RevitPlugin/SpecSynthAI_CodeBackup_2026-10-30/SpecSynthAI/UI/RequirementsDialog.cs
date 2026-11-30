using SpecSynthAI.Requirements;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SpecSynthAI.UI
{
    /// <summary>
    /// A small modal WPF dialog for editing project requirements from inside Revit.
    /// </summary>
    public class RequirementsDialog : Window
    {
        private readonly TextBox _thermalConductivityTextBox;
        private readonly TextBlock _statusText;

        public RequirementsDialog()
        {
            Title = "SpecSynth AI - Project Requirements";
            Width = 540;
            Height = 340;
            MinWidth = 500;
            MinHeight = 320;
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = Brushes.White;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 13;

            var root = new Grid
            {
                Margin = new Thickness(22)
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            var heading = new TextBlock
            {
                Text = "Project Requirements",
                FontSize = 22,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(35, 55, 75)),
                Margin = new Thickness(0, 0, 0, 6)
            };
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            var subtitle = new TextBlock
            {
                Text = "Set the criteria SpecSynth AI should use when checking products.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 20)
            };
            Grid.SetRow(subtitle, 1);
            root.Children.Add(subtitle);

            var form = new Grid();
            form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var thermalLabel = new TextBlock
            {
                Text = "Maximum thermal conductivity",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 12)
            };
            Grid.SetRow(thermalLabel, 0);
            Grid.SetColumn(thermalLabel, 0);
            form.Children.Add(thermalLabel);

            ProjectRequirement currentRequirement =
                ProjectRequirementsStore.LoadThermalConductivity();

            _thermalConductivityTextBox = new TextBox
            {
                Text = currentRequirement.MaximumAllowedValue.ToString("0.###", CultureInfo.InvariantCulture),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 12),
                VerticalContentAlignment = VerticalAlignment.Center,
                MinWidth = 150
            };
            Grid.SetRow(_thermalConductivityTextBox, 0);
            Grid.SetColumn(_thermalConductivityTextBox, 1);
            form.Children.Add(_thermalConductivityTextBox);

            var unitLabel = new TextBlock
            {
                Text = "Unit: W/(m·K)",
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(unitLabel, 1);
            Grid.SetColumn(unitLabel, 1);
            form.Children.Add(unitLabel);

            var note = new TextBlock
            {
                Text = "This is a project-defined prototype requirement, not a universal regulatory limit.",
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brushes.DarkSlateGray,
                Margin = new Thickness(0, 6, 0, 0)
            };
            Grid.SetRow(note, 2);
            Grid.SetColumn(note, 0);
            Grid.SetColumnSpan(note, 2);
            form.Children.Add(note);

            Grid.SetRow(form, 2);
            root.Children.Add(form);

            _statusText = new TextBlock
            {
                Text = "Only thermal conductivity is configurable in this version.",
                Foreground = Brushes.DimGray,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 12)
            };
            Grid.SetRow(_statusText, 3);
            root.Children.Add(_statusText);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var saveButton = new Button
            {
                Content = "Save Requirements",
                Padding = new Thickness(16, 8, 16, 8),
                MinWidth = 140,
                Margin = new Thickness(0, 0, 8, 0),
                IsDefault = true
            };
            saveButton.Click += SaveButton_Click;
            buttons.Children.Add(saveButton);

            var cancelButton = new Button
            {
                Content = "Cancel",
                Padding = new Thickness(16, 8, 16, 8),
                MinWidth = 90,
                IsCancel = true
            };
            cancelButton.Click += (_, _) =>
            {
                DialogResult = false;
            };
            buttons.Children.Add(cancelButton);

            Grid.SetRow(buttons, 4);
            root.Children.Add(buttons);
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            string input = _thermalConductivityTextBox.Text.Trim();

            // Accept either the user's regional decimal separator or invariant decimal point.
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

            if (!parsed || double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
            {
                _statusText.Text = "Enter a valid positive number, for example 0.022.";
                _statusText.Foreground = Brushes.DarkRed;
                _thermalConductivityTextBox.Focus();
                _thermalConductivityTextBox.SelectAll();
                return;
            }

            try
            {
                ProjectRequirementsStore.SaveThermalConductivity(value);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                _statusText.Text = "Could not save the configuration: " + ex.Message;
                _statusText.Foreground = Brushes.DarkRed;
            }
        }
    }
}
