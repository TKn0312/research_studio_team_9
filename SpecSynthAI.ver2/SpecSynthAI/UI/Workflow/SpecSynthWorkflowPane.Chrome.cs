using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// 2026-12-15 (user, sketch "UI" of 261215_SpecSynth changes.pdf): the small controls of the new chrome:
    /// the Material Importer pill and the SynthIA icon left of Background Light / Dark, and the round ‹ › icons
    /// (back / next) at the top of every tab.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        /// <summary>A pill in the shape of one half of the Light / Dark switch (10 pt bold, padding 10 × 3, blue outline).</summary>
        private static Border PillButton(string text, string tip, Action act)
        {
            var t = new TextBlock { Text = text, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = SpecSynthTheme.Blue, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
            var b = new Border
            {
                Child = t, BorderBrush = SpecSynthTheme.Blue, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 3, 10, 3), MinWidth = 52, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center, ToolTip = tip
            };
            b.MouseEnter += (_, _) => { b.Background = SpecSynthTheme.Blue; t.Foreground = Brushes.White; };
            b.MouseLeave += (_, _) => { b.Background = Brushes.Transparent; t.Foreground = SpecSynthTheme.Blue; };
            OnPress(b, act);
            return b;
        }

        /// <summary>A round icon button (blue outline, blue glyph; blue fill with a white glyph under the mouse).</summary>
        private static Border RoundIconButton(string glyph, string tip, Action? act, double size = 24)
        {
            bool on = act != null;
            var t = new TextBlock
            {
                Text = glyph, FontSize = size * 0.6, FontWeight = FontWeights.Bold, Foreground = on ? SpecSynthTheme.Blue : SpecSynthTheme.TextEyebrow,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -2, 0, 0), IsHitTestVisible = false
            };
            var b = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Child = t, Background = Brushes.Transparent,
                BorderBrush = on ? SpecSynthTheme.Blue : SpecSynthTheme.Line, BorderThickness = new Thickness(1.2),
                Cursor = on ? Cursors.Hand : Cursors.Arrow, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center
            };
            if (act == null) return b;
            b.MouseEnter += (_, _) => { b.Background = SpecSynthTheme.Blue; t.Foreground = Brushes.White; };
            b.MouseLeave += (_, _) => { b.Background = Brushes.Transparent; t.Foreground = SpecSynthTheme.Blue; };
            OnPress(b, act);
            return b;
        }

        /// <summary>‹ back and › next as two round icons, top left of a tab (an icon without an action is greyed out).</summary>
        private static UIElement BackNextIcons(Action? back, string backTip, Action? next, string nextTip)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 6) };
            row.Children.Add(RoundIconButton("‹", backTip, back));
            var n = RoundIconButton("›", nextTip, next);
            n.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(n);
            return row;
        }

        /// <summary>SynthIA, the catalogue chatbot of the Material Importer, as an icon: opens the importer with her chat ready.</summary>
        private Border SynthIAIcon()
        {
            var b = RoundIconButton("✦", "SynthIA: ask about the catalogue products (opens her chat in the Material Importer).", () =>
            {
                MaterialImporterWindow.OpenWithSynthIA = true;
                RunRibbonTool("Project", "MaterialImporter");
            }, 22);
            return b;
        }
    }
}
