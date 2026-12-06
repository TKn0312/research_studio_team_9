using SpecSynthAI.Services;

using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace SpecSynthAI.UI.Workflow
{
    /// <summary>
    /// Results step, "Not in the catalogue? Search manufacturer websites" (2026-12-05).
    /// The ver2 backend (web_search_ver2.py) uses Gemini with Google Search to find manufacturer pages or
    /// datasheets, then pulls λ, thickness, fire class and density from them, each with a verbatim quote.
    /// Every result is PARTIALLY VERIFIED (web) at best: a lead, not catalogue data. "Send to review" puts it in
    /// the same staging area as the PDF import (NEEDS_REVIEW). Nothing is added to the catalogue or the model.
    /// </summary>
    public partial class SpecSynthWorkflowPane
    {
        private UIElement WebSearchCard()
        {
            var body = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            body.Children.Add(Note(
                "Searches manufacturer websites and datasheets with Gemini + Google Search. Each value comes with the sentence it was " +
                "copied from and the link. Web values are PARTIALLY VERIFIED at most: check them, then send them to review.",
                SpecSynthTheme.Muted));

            var query = new TextBox
            {
                Text = _lastQuery?.Query ?? _queryBox.Text.Trim(), Background = SpecSynthTheme.BgInput, Foreground = SpecSynthTheme.Ink,
                BorderBrush = SpecSynthTheme.BorderStrong, Padding = new Thickness(6, 4, 6, 4), CaretBrush = SpecSynthTheme.Ink,
                ToolTip = "Product name, e.g. \"ROCKWOOL Frontrock S\""
            };
            body.Children.Add(LayerVisuals.Tiny("PRODUCT", SpecSynthTheme.Muted));
            body.Children.Add(query);

            var key = new PasswordBox
            {
                Password = Ver2BackendClient.SessionGeminiKey, Background = SpecSynthTheme.BgInput, Foreground = SpecSynthTheme.Ink,
                BorderBrush = SpecSynthTheme.BorderStrong, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 0),
                ToolTip = "Gemini API key (kept only while Revit is open)"
            };
            var keyLabel = LayerVisuals.Tiny("GEMINI API KEY", SpecSynthTheme.Muted);
            keyLabel.Margin = new Thickness(0, 6, 0, 0);
            body.Children.Add(keyLabel);
            body.Children.Add(key);

            var status = new TextBlock { Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            var results = new StackPanel();
            var go = SpecSynthTheme.CreateSecondaryButton("Search the web");
            go.HorizontalAlignment = HorizontalAlignment.Left;
            go.Margin = new Thickness(0, 8, 0, 0);
            go.Click += async (_, _) =>
            {
                if (string.IsNullOrWhiteSpace(query.Text)) { status.Text = "Type a product name first."; status.Foreground = SpecSynthTheme.Amber; return; }
                if (string.IsNullOrWhiteSpace(key.Password)) { status.Text = "Paste your Gemini API key first."; status.Foreground = SpecSynthTheme.Amber; return; }
                Ver2BackendClient.SessionGeminiKey = key.Password;
                go.IsEnabled = false;
                results.Children.Clear();
                status.Text = "Searching and reading the pages… (this can take a minute)";
                status.Foreground = SpecSynthTheme.Muted;
                try
                {
                    WebSearchResponse r = await Ver2BackendClient.WebProductSearchAsync(query.Text.Trim(), key.Password);
                    status.Text = r.Results.Count == 0
                        ? "No page with product values was found. Try the exact product name with the manufacturer."
                        : $"{r.Results.Count} page(s) with values. Not checked by a person yet.";
                    status.Foreground = r.Results.Count == 0 ? SpecSynthTheme.Amber : SpecSynthTheme.Muted;
                    foreach (WebProductResult w in r.Results) results.Children.Add(WebResultCard(w));
                    if (r.Skipped.Count > 0)
                    {
                        var sk = new StackPanel();
                        foreach (string s in r.Skipped)
                            sk.Children.Add(new TextBlock { Text = "• " + s, Foreground = SpecSynthTheme.Muted, FontSize = 10.5, TextWrapping = TextWrapping.Wrap });
                        results.Children.Add(new Expander
                        {
                            Header = new TextBlock { Text = $"{r.Skipped.Count} page(s) skipped", Foreground = SpecSynthTheme.Muted, FontSize = 11 },
                            Content = sk, Margin = new Thickness(0, 6, 0, 0), Foreground = SpecSynthTheme.Muted
                        });
                    }
                }
                catch (Exception ex)
                {
                    status.Text = "Web search failed: " + ex.Message;
                    status.Foreground = SpecSynthTheme.Red;
                }
                finally { go.IsEnabled = true; }
            };
            body.Children.Add(go);
            body.Children.Add(status);
            body.Children.Add(results);

            return new Expander
            {
                Header = new TextBlock { Text = "🔎  Not in the catalogue? Search manufacturer websites", Foreground = SpecSynthTheme.Muted, FontSize = 11.5 },
                Content = body, Margin = new Thickness(0, 14, 0, 0), Foreground = SpecSynthTheme.Muted
            };
        }

        private UIElement WebResultCard(WebProductResult w)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(w.Manufacturer) ? w.ProductName : $"{w.ProductName} · {w.Manufacturer}",
                Foreground = SpecSynthTheme.Ink, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            var pills = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
            pills.Children.Add(Pill("PARTIALLY VERIFIED (web)", SpecSynthTheme.Amber));
            pills.Children.Add(Pill(w.DocumentKind == "pdf" ? "PDF datasheet" : "web page", SpecSynthTheme.Muted));
            if (!string.IsNullOrWhiteSpace(w.Category)) pills.Children.Add(Pill(w.Category, SpecSynthTheme.Muted));
            sp.Children.Add(pills);
            sp.Children.Add(LinkLine(w.Url, w.Domain, w.Accessed));

            foreach (WebValue v in w.Values)
            {
                bool ok = v.Status.StartsWith("PARTIALLY", StringComparison.OrdinalIgnoreCase);
                var row = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                var line = new WrapPanel();
                line.Children.Add(new TextBlock { Text = FieldLabel(v.Field) + "  ", Foreground = SpecSynthTheme.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
                line.Children.Add(new TextBlock
                {
                    Text = $"{v.ValueText} {v.Unit}".Trim() + (string.IsNullOrWhiteSpace(v.Condition) ? "" : $"  ({v.Condition})") + "  ",
                    Foreground = SpecSynthTheme.Ink, FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
                });
                line.Children.Add(Pill(ok ? "PARTIALLY VERIFIED" : "CANNOT VERIFY", ok ? SpecSynthTheme.Amber : SpecSynthTheme.Muted));
                row.Children.Add(line);
                if (!string.IsNullOrWhiteSpace(v.Quote))
                    row.Children.Add(new TextBlock
                    {
                        Text = "“" + v.Quote + "”", Foreground = SpecSynthTheme.Muted, FontSize = 10.5, FontStyle = FontStyles.Italic,
                        TextWrapping = TextWrapping.Wrap
                    });
                string check = v.QuoteCheck + (string.IsNullOrWhiteSpace(v.Notes) ? "" : " · " + v.Notes);
                row.Children.Add(new TextBlock { Text = check, Foreground = ok ? SpecSynthTheme.Muted : SpecSynthTheme.Amber, FontSize = 10, TextWrapping = TextWrapping.Wrap });
                sp.Children.Add(row);
            }

            var msg = new TextBlock { Foreground = SpecSynthTheme.Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            var send = SpecSynthTheme.CreateSecondaryButton("Send to review");
            send.HorizontalAlignment = HorizontalAlignment.Left;
            send.Margin = new Thickness(0, 10, 0, 0);
            send.ToolTip = "Adds this result to the staging area (NEEDS_REVIEW), like the PDF import. It is not added to the catalogue.";
            send.Click += async (_, _) =>
            {
                send.IsEnabled = false;
                try
                {
                    string id = await Ver2BackendClient.StageWebProductAsync(w);
                    msg.Text = $"Staged as {id} · NEEDS_REVIEW. It is not in search results until a person reviews it.";
                    msg.Foreground = SpecSynthTheme.Teal;
                }
                catch (Exception ex)
                {
                    msg.Text = "Could not stage it: " + ex.Message;
                    msg.Foreground = SpecSynthTheme.Red;
                    send.IsEnabled = true;
                }
            };
            sp.Children.Add(send);
            sp.Children.Add(msg);
            return Panel(sp);
        }

        private static UIElement LinkLine(string url, string domain, string accessed)
        {
            var tb = new TextBlock { FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Foreground = SpecSynthTheme.Muted };
            var link = new Hyperlink(new Run(string.IsNullOrWhiteSpace(domain) ? url : domain)) { Foreground = SpecSynthTheme.Accent, ToolTip = url };
            link.Click += (_, _) =>
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri? u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp))
                    try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { }
            };
            tb.Inlines.Add(new Run("Source: "));
            tb.Inlines.Add(link);
            if (!string.IsNullOrWhiteSpace(accessed)) tb.Inlines.Add(new Run($" · read {accessed}"));
            return tb;
        }

        private static string FieldLabel(string field) => field switch
        {
            "lambda_W_mK" => "λ",
            "thickness_mm" => "Thickness",
            "density_kg_m3" => "Density",
            "reaction_to_fire_euroclass" => "Reaction to fire",
            _ => field
        };
    }
}
