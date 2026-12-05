using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// Detail drawings in the Assembly step (2026-12-05). These are SpecSynth's own section drawings of the Yoshino
    /// partition systems, made by data\Yoshino\make_section_drawings.py from the transcribed dataset (not copied from
    /// the catalogue, whose PDF does not allow copying). install.ps1 puts them next to the add-in in YoshinoDrawings\
    /// (index.json + PNG files). A wall without a drawing, or an install without the folder, shows the pane as before.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private sealed record DetailDrawing(string Png, int Page);

        private static Dictionary<string, DetailDrawing>? _drawings;
        private static string _drawingsDir = "";

        private static Dictionary<string, DetailDrawing> Drawings()
        {
            if (_drawings != null) return _drawings;
            var map = new Dictionary<string, DetailDrawing>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "", "YoshinoDrawings");
                string index = Path.Combine(dir, "index.json");
                if (File.Exists(index))
                {
                    _drawingsDir = dir;
                    using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(index));
                    foreach (JsonElement e in doc.RootElement.GetProperty("drawings").EnumerateArray())
                    {
                        string id = JsonText(e, "catalogue_assembly_id");
                        string png = JsonText(e, "png");
                        if (id == "" || png == "" || !File.Exists(Path.Combine(dir, png))) continue;
                        int page = e.TryGetProperty("catalogue_page", out JsonElement p) && p.TryGetInt32(out int n) ? n : 0;
                        map[id] = new DetailDrawing(png, page);
                    }
                }
            }
            catch
            {
                // No drawings: the Assembly step works exactly as before.
            }
            return _drawings = map;
        }

        private static string JsonText(JsonElement e, string key) =>
            e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        /// <summary>The drawing card for a catalogue wall, or null when there is no drawing for it.</summary>
        private static UIElement? DetailDrawingCard(string assemblyId)
        {
            if (!Drawings().TryGetValue(assemblyId, out DetailDrawing? dd)) return null;
            string pngPath = Path.Combine(_drawingsDir, dd.Png);
            var bmp = new BitmapImage();
            try
            {
                bmp.BeginInit();
                bmp.UriSource = new Uri(pngPath, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
            }
            catch
            {
                return null;
            }

            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            head.Children.Add(LayerVisuals.Tiny("DETAIL DRAWING", SpecSynthTheme.Muted));
            var tag = LayerVisuals.Tiny("click to open full size");
            tag.HorizontalAlignment = HorizontalAlignment.Right;
            head.Children.Add(tag);
            sp.Children.Add(head);

            var img = new Image { Source = bmp, Stretch = Stretch.Uniform, Cursor = Cursors.Hand, ToolTip = "Open the drawing full size" };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.MouseLeftButtonUp += (_, _) =>
            {
                try { Process.Start(new ProcessStartInfo(pngPath) { UseShellExecute = true }); } catch { }
            };
            sp.Children.Add(new Border { Child = img, CornerRadius = new CornerRadius(6), ClipToBounds = true });
            sp.Children.Add(Note("Drawn by SpecSynth from the transcribed Yoshino data, not a copy of the catalogue drawing. "
                + "Thickness is to scale; stud size and spacing are schematic. Check against the Yoshino Fire & Sound "
                + $"Partition Systems catalogue, p.{dd.Page}.", SpecSynthTheme.Muted));
            return Panel(sp);
        }
    }
}
