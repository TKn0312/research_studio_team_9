using ClosedXML.Excel;

using SpecSynthAI.Events;
using SpecSynthAI.Services;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// 2026-12-15 (user: "After clicking 'Schedule', create a wall schedule in excel and open it for users to check. Refer to
    /// 'ref_Wall Schedule' … the goal is to create a final wall schedule when all the walls are fixed"). One table per wall
    /// function (EXTERIOR, INTERIOR, …), as in the reference: TYPE · TYPE IMAGE (the section drawing) · ASSEMBLY DESCRIPTION
    /// (EXTERIOR TO INTERIOR) · FIRE RATING · ASSEMBLY DEPTH · COMMENTS, plus U-VALUE and CHECK (PASS / FAIL / CANNOT VERIFY,
    /// against the current rules, in the app's status colours). Values come from Revit (layers, fire rating, comments) and
    /// from the last project check (U, status). Saved in Documents\SpecSynth\Wall schedules and opened.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private bool _scheduleBusy;
        private string _scheduleMsg = "";
        private Brush _scheduleColour = SpecSynthTheme.Muted;

        private void MakeWallSchedule()
        {
            if (_event == null || _scheduleBusy) return;
            _scheduleBusy = true; _scheduleMsg = "";
            RefreshStage(Stage.Results);
            _handler.RequestWallSchedule((types, msg, title) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _scheduleBusy = false;
                if (types == null || types.Count == 0) { _scheduleMsg = msg; _scheduleColour = SpecSynthTheme.Amber; RefreshStage(Stage.Results); return; }
                try
                {
                    string path = WriteWallSchedule(types, title);
                    _scheduleMsg = "Saved and opened: " + path;
                    _scheduleColour = SpecSynthTheme.Muted;
                    try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
                    catch (Exception ex) { _scheduleMsg = $"Saved: {path} (could not open it: {ex.Message})"; }
                }
                catch (Exception ex)
                {
                    _scheduleMsg = "The schedule could not be written: " + ex.Message + (ex is IOException ? " Is a schedule with the same name open in Excel?" : "");
                    _scheduleColour = SpecSynthTheme.Amber;
                }
                RefreshStage(Stage.Results);
            })));
            _event.Raise();
        }

        private string WriteWallSchedule(List<ScheduleWallType> types, string title)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SpecSynth", "Wall schedules");
            Directory.CreateDirectory(dir);
            string stem = string.Concat((Path.GetFileNameWithoutExtension(title) is { Length: > 0 } tt ? tt : "Model").Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '-' : ch));
            string path = Path.Combine(dir, $"{stem}_Wall_Schedule_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");

            var (req, _, reqSummary) = CurrentLimits();
            using var wb = new XLWorkbook();
            IXLWorksheet ws = wb.Worksheets.Add("Wall Schedule");
            string[] heads = { "TYPE", "TYPE IMAGE", "ASSEMBLY DESCRIPTION (EXTERIOR TO INTERIOR)", "U-VALUE (W/m²K)", "CHECK", "FIRE RATING", "ASSEMBLY DEPTH (mm)", "COMMENTS" };
            double[] widths = { 16, 44, 52, 14, 16, 12, 14, 40 };
            for (int c = 0; c < widths.Length; c++) ws.Column(c + 1).Width = widths[c];
            ws.Style.Font.FontName = "Segoe UI";
            ws.Style.Font.FontSize = 9;

            int r = 1;
            ws.Cell(r, 1).Value = $"{stem} · wall schedule · {DateTime.Now:yyyy-MM-dd HH:mm}";
            ws.Cell(r, 1).Style.Font.Bold = true;
            ws.Cell(r, 1).Style.Font.FontSize = 11;
            r++;
            ws.Cell(r, 1).Value = req == null ? "Checked against: no rules chosen (CHECK shows CANNOT VERIFY)." : "Checked against: " + reqSummary;
            ws.Cell(r, 1).Style.Font.FontColor = XLColor.FromHtml("#5A6078");
            r += 2;

            string[] order = { "Exterior", "Interior" };
            foreach (var group in types.GroupBy(t => t.Function).OrderBy(g => Array.IndexOf(order, g.Key) is int i && i >= 0 ? i : 9).ThenBy(g => g.Key))
            {
                IXLRange titleRow = ws.Range(r, 1, r, heads.Length);
                titleRow.Merge();
                titleRow.FirstCell().Value = "WALL SCHEDULE - " + group.Key.ToUpperInvariant();
                titleRow.Style.Font.Bold = true; titleRow.Style.Font.FontSize = 11;
                titleRow.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                titleRow.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                ws.Row(r).Height = 24;
                r++;
                for (int c = 0; c < heads.Length; c++)
                {
                    IXLCell h = ws.Cell(r, c + 1);
                    h.Value = heads[c];
                    h.Style.Font.Bold = true;
                    h.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    h.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    h.Style.Alignment.WrapText = true;
                    h.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                }
                ws.Row(r).Height = 30;
                r++;

                foreach (ScheduleWallType t in group.OrderBy(x => x.TypeMark == "" ? x.Name : x.TypeMark, StringComparer.OrdinalIgnoreCase))
                {
                    InsightType? it = _insightsData?.Types.FirstOrDefault(x => x.Facts.TypeId == t.TypeId);
                    QueryCheckStatus? st = it != null && CheckType(it.Facts, req) is WallTypeCheckResult cr ? cr.Overall : null;
                    string check = it == null ? "not checked (finish wall or not read)" : st == null ? "no rule" : QueryCheckRules.StatusText(st.Value);
                    string desc = (t.TypeMark != "" ? t.Name + "\n" : "")
                                  + (t.Layers.Count == 0 ? $"{t.Kind} wall (no layers)"
                                     : string.Join(", ", t.Layers.Select(l => $"{l.ThicknessMm.ToString("0.#", CultureInfo.InvariantCulture)} mm {l.Material}")));
                    object?[] vals =
                    {
                        t.TypeMark != "" ? t.TypeMark : t.Name, "", desc,
                        it?.Facts.UValue is double u ? Math.Round(u, 3) : it?.Facts.UValueUpperBound is double ub ? "≤ " + ub.ToString("0.###", CultureInfo.InvariantCulture) + " (safe side)" : "–", check,
                        t.FireRating != "" ? t.FireRating : "–", Math.Round(t.WidthMm, 1),
                        t.Comments + (t.WallCount > 0 ? (t.Comments != "" ? "\n" : "") + $"{t.WallCount} placed wall(s)" : "")
                    };
                    for (int c = 0; c < vals.Length; c++)
                    {
                        IXLCell cell = ws.Cell(r, c + 1);
                        cell.Value = vals[c] switch { double d => d, int n => n, null => "", var o => o.ToString() };
                        cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                        cell.Style.Alignment.WrapText = true;
                        cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                        if (c is 0 or 3 or 4 or 5 or 6) cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                    }
                    if (st != null)
                    {
                        // the light theme's badge colours (SpecSynthTheme.StatusLook): PASS green, FAIL red, CANNOT VERIFY beige
                        var (fg, bg) = st == QueryCheckStatus.Pass ? ("#13867B", "#DDF3EF") : st == QueryCheckStatus.Fail ? ("#C8243A", "#FBE0E4") : ("#7A6D5E", "#F1EDE7");
                        IXLCell s = ws.Cell(r, 5);
                        s.Style.Font.Bold = true;
                        s.Style.Font.FontColor = XLColor.FromHtml(fg);
                        s.Style.Fill.BackgroundColor = XLColor.FromHtml(bg);
                    }
                    ws.Row(r).Height = 66;
                    if (SectionPng(t) is byte[] png)
                    {
                        using var ms = new MemoryStream(png);
                        ws.AddPicture(ms, ClosedXML.Excel.Drawings.XLPictureFormat.Png).MoveTo(ws.Cell(r, 2), 8, 18).WithSize(300, 52);
                    }
                    r++;
                }
                r += 2;
            }
            ws.Cell(r, 1).Value = "Layers, fire rating and comments: Revit wall types. U-value: SpecSynth's calculation (EN ISO 6946) from the last project check; CANNOT VERIFY where a layer has no λ. Made by SpecSynth.AI.";
            ws.Cell(r, 1).Style.Font.FontColor = XLColor.FromHtml("#5A6078");
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
            ws.PageSetup.FitToPages(1, 0);
            wb.SaveAs(path);
            return path;
        }

        /// <summary>The type's section in the app's drawing style (numbers in circles), as a PNG for the TYPE IMAGE column.</summary>
        private static byte[]? SectionPng(ScheduleWallType t)
        {
            try
            {
                if (t.Layers.Count == 0 || t.Layers.Sum(l => l.ThicknessMm) <= 0) return null;
                var d = new AssemblyDetail { Name = t.Name, TotalThicknessMm = t.WidthMm };
                int i = 1;
                foreach (ScheduleLayer l in t.Layers) d.Layers.Add(new AssemblyLayer { Index = i++, Material = l.Material, Role = l.Function, ThicknessMm = l.ThicknessMm });
                var host = new Border { Child = LayerVisuals.Section(d, 44, readable: true), Width = 300, Background = Brushes.White, Padding = new Thickness(2) };
                host.Measure(new Size(300, double.PositiveInfinity));
                host.Arrange(new Rect(0, 0, 300, host.DesiredSize.Height));
                host.UpdateLayout();
                int h = Math.Max(1, (int)Math.Ceiling(host.ActualHeight));
                var rtb = new RenderTargetBitmap(600, h * 2, 192, 192, PixelFormats.Pbgra32);
                rtb.Render(host);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using var ms = new MemoryStream();
                enc.Save(ms);
                return ms.ToArray();
            }
            catch (Exception ex)
            {
                PaneLog("Schedule picture failed for " + t.Name + ": " + ex.Message);
                return null;
            }
        }
    }
}
