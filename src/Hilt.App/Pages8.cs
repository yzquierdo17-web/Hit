using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>v2.3 AI Tuner: describe what feels wrong, get exact setting changes to review and apply.</summary>
public sealed partial class Pages
{
    private bool _useClaude;
    private StackPanel? _aiOut, _explainOut, _shotOut;
    internal static AiPlan? PendingMatchPlan;

    public UIElement AiPage()
    {
        var st = _rt.Settings;
        bool hasKey = ClaudeClient.HasKey(st);
        if (!hasKey) _useClaude = false;
        _aiOut = new StackPanel(); _explainOut = new StackPanel(); _shotOut = new StackPanel();

        var box = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 64, FontSize = 14, Margin = new Thickness(0, 4, 0, 8),
                                Text = "" , ToolTip = "Describe how your aim feels, e.g. \"floaty and I overshoot up close\"" };
        var chips = new WrapPanel();
        foreach (var q in new[] { "My aim feels floaty", "I overshoot targets up close", "I can't track at long range", "My aim feels shaky", "Input feels laggy", "My stick drifts", "Aim assist feels weak" })
            chips.Children.Add(Ui.Btn(q, () => { box.Text = q; Ask(q); }));
        var builtIn = new RadioButton { Content = "Built-in (offline, free)", IsChecked = !_useClaude, Foreground = Ui.Text, Margin = new Thickness(0, 0, 18, 0) };
        var claude = new RadioButton { Content = hasKey ? "Claude (smarter, uses your API key)" : "Claude — add an API key below", IsChecked = _useClaude, IsEnabled = hasKey, Foreground = Ui.Text };
        builtIn.Checked += (_, _) => _useClaude = false; claude.Checked += (_, _) => _useClaude = true;

        void Ask(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var analyzer = _trainer?.Analyzer;
            if (!_useClaude) { ShowPlan(_aiOut!, OfflineTuner.Plan(text, P, analyzer)); return; }
            _aiOut!.Children.Clear(); _aiOut.Children.Add(Ui.Note("Asking Claude…"));
            var prompt = ClaudePrompt.User(text, P, analyzer, ReportStore.Load());
            RunClaude(_aiOut, prompt, null);
        }

        var ask = Ui.Card(Ui.Stack(
            Ui.Note("Tell it what feels off in your own words. It changes only real Spartan settings, within safe limits, and shows every change before anything is applied."),
            box,
            Ui.Row(builtIn, claude),
            Ui.Row(Ui.Btn("Ask", () => Ask(box.Text), primary: true)),
            Ui.Eyebrow("Or pick one"), chips,
            _aiOut), "Ask the AI tuner");

        var explain = Ui.Card(Ui.Stack(
            Ui.Note($"What the profile you're editing (\"{P.Name}\") actually does, in plain English."),
            Ui.Row(Ui.Btn("Explain my settings", () =>
            {
                _explainOut!.Children.Clear();
                foreach (var line in SettingsExplainer.Explain(P, st)) _explainOut.Children.Add(new TextBlock { Text = "•  " + line, Foreground = Ui.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
            }, primary: true),
            Ui.Btn("Ask Claude: what would you change?", () =>
            {
                if (!ClaudeClient.HasKey(st)) { _explainOut!.Children.Clear(); _explainOut.Children.Add(Ui.Note("Add an API key in Claude connection first.")); return; }
                _explainOut!.Children.Clear(); _explainOut.Children.Add(Ui.Note("Asking Claude…"));
                RunClaude(_explainOut, ClaudePrompt.User("Explain briefly what my current settings do for Warzone and suggest at most 3 improvements.", P, _trainer?.Analyzer, ReportStore.Load()), null);
            })),
            _explainOut), "Explain my settings");

        var shot = Ui.Card(Ui.Stack(
            Ui.Note("Got a screenshot of a pro player's (or your own) Warzone controller settings? Copy it and paste here, or pick the image file. Claude reads it, lists the in-game values, and sets up Spartan to match. Needs an API key."),
            Ui.Row(
                Ui.Btn("Paste screenshot", () =>
                {
                    try
                    {
                        if (!Clipboard.ContainsImage()) { _shotOut!.Children.Clear(); _shotOut.Children.Add(Ui.Note("There's no image on the clipboard — copy the screenshot first (Win+Shift+S).")); return; }
                        var img = Clipboard.GetImage();
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(img));
                        using var ms = new MemoryStream(); enc.Save(ms);
                        ImportShot(ms.ToArray(), "image/png");
                    }
                    catch (Exception e) { _shotOut!.Children.Clear(); _shotOut.Children.Add(Ui.Note("Couldn't read the clipboard image: " + e.Message)); }
                }, primary: true),
                Ui.Btn("Choose image…", () =>
                {
                    var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.webp" };
                    if (dlg.ShowDialog() != true) return;
                    var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                    ImportShot(File.ReadAllBytes(dlg.FileName), ext is ".jpg" or ".jpeg" ? "image/jpeg" : ext == ".webp" ? "image/webp" : "image/png");
                })),
            _shotOut), "Import settings from a screenshot");

        var keyBox = new PasswordBox { Width = 360, Padding = new Thickness(8, 5, 8, 5), Background = Ui.Panel2, Foreground = Ui.Text, BorderBrush = Ui.Line };
        var keyStatus = Ui.Note(hasKey ? "✔ A key is saved (encrypted for this Windows account)." : "No key saved — Claude mode is off. The built-in assistant still works.");
        var models = new[] { "claude-sonnet-5-5", "claude-opus-5-5", "claude-haiku-5-5" }.ToList();
        if (!models.Contains(st.ClaudeModel)) models.Insert(0, st.ClaudeModel);
        var conn = Ui.Card(Ui.Stack(
            Ui.Note("Optional. Get a key at console.anthropic.com (API keys). It's pay-as-you-go: a tuning question costs about a cent. Spartan stores it encrypted on this PC and sends it only to Anthropic."),
            Ui.Labeled("API key", keyBox),
            Ui.Row(
                Ui.Btn("Save key", () => { ClaudeClient.SaveKey(st, keyBox.Password); keyBox.Clear(); _win.MarkSettingsChanged(); _win.Notify(ClaudeClient.HasKey(st) ? "Claude key saved" : "Key removed"); _win.Rebuild(); }, primary: true),
                Ui.Btn("Remove key", () => { st.AnthropicKeyProtected = ""; _win.MarkSettingsChanged(); _win.Rebuild(); }),
                Ui.Btn("Test", async () =>
                {
                    keyStatus.Text = "Testing…";
                    try { var r = await ClaudeClient.AskAsync(st, "Reply with the single word OK.", "ping"); keyStatus.Text = "✔ Connected to Claude (" + st.ClaudeModel + ")."; }
                    catch (Exception e) { keyStatus.Text = "✖ " + e.Message; }
                })),
            keyStatus,
            Ui.Labeled("Model", Ui.Combo(models, models.IndexOf(st.ClaudeModel), i => { st.ClaudeModel = models[i]; _win.MarkSettingsChanged(); }, 260)),
            Ui.Check("After each match, suggest one change from your stats", () => st.AiAfterMatch, v => { st.AiAfterMatch = v; _win.MarkSettingsChanged(); }, app: true),
            Ui.Note("In game: hold Home for the quick menu → \"AI quick fix\" (choose with ◀ ▶), then \"AI fix\" ▶ to apply or ◀ to undo — no alt-tabbing.")), "Claude connection & options");

        return Scroll(Ui.Stack(Ui.H1("AI Tuner"), ask, explain, shot, conn));
    }

    private void ImportShot(byte[] img, string media)
    {
        _shotOut!.Children.Clear();
        if (!ClaudeClient.HasKey(_rt.Settings)) { _shotOut.Children.Add(Ui.Note("Reading screenshots needs Claude — add an API key in Claude connection.")); return; }
        _shotOut.Children.Add(Ui.Note("Claude is reading the screenshot…"));
        var prompt = ClaudePrompt.User("This is a screenshot of Call of Duty: Warzone controller settings. List every setting you can read in \"ingame\". " +
                                       "Then set Spartan's settings so the combination feels like those settings while leaving the in-game values as the player should copy them " +
                                       "(e.g. in-game stick min should become Spartan's deadzone only if you tell the player to set in-game min to 0). Explain briefly.", P, null, null);
        RunClaude(_shotOut, prompt, (img, media));
    }

    private async void RunClaude(StackPanel output, string prompt, (byte[] Img, string Media)? image)
    {
        try
        {
            var text = await ClaudeClient.AskAsync(_rt.Settings, ClaudePrompt.System, prompt, image?.Img, image?.Media ?? "image/png");
            var (plan, ingame) = ClaudePrompt.Parse(text, P);
            ShowPlan(output, plan, ingame);
        }
        catch (Exception e)
        {
            output.Children.Clear();
            output.Children.Add(new TextBlock { Text = "✖ " + e.Message, Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap });
            output.Children.Add(Ui.Btn("Use the built-in assistant instead", () => { _useClaude = false; _win.Rebuild(); }));
        }
    }

    /// <summary>Shows a plan: the answer, tips, in-game values, and each change with a tick box, then Apply / Undo.</summary>
    internal void ShowPlan(StackPanel output, AiPlan plan, List<(string Setting, string Value)>? ingame = null)
    {
        output.Children.Clear();
        output.Children.Add(new TextBlock { Text = plan.Reply, Foreground = Ui.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6) });
        if (ingame is { Count: > 0 })
        {
            output.Children.Add(Ui.Eyebrow("Set these in Warzone"));
            foreach (var (k, v) in ingame) output.Children.Add(new TextBlock { Text = $"{k}:  {v}", Foreground = Ui.Accent2, Margin = new Thickness(0, 1, 0, 1) });
        }
        var picks = new List<(CheckBox Box, AiChange Change)>();
        if (plan.Changes.Count > 0)
        {
            output.Children.Add(Ui.Eyebrow($"Changes to \"{P.Name}\""));
            foreach (var c in plan.Changes)
            {
                var cb = new CheckBox { IsChecked = true, Foreground = Ui.Text, Margin = new Thickness(0, 3, 0, 3),
                    Content = new TextBlock { TextWrapping = TextWrapping.Wrap, Text = $"{c.Label}:  {c.FromText}  →  {c.ToText}" + (c.Why.Length > 0 ? $"   — {c.Why}" : "") } };
                picks.Add((cb, c)); output.Children.Add(cb);
            }
            List<AiChange> Selected() => picks.Where(x => x.Box.IsChecked == true).Select(x => x.Change).ToList();
            output.Children.Add(Ui.Row(
                Ui.Btn("Apply selected", () =>
                {
                    var sel = Selected(); if (sel.Count == 0) return;
                    plan.Apply(P, sel); Ui.Changed?.Invoke();
                    _win.Notify($"AI tuner: {sel.Count} change(s) applied to your edit" + (_rt.Settings.LiveApply ? "" : " — press Apply to keep"));
                }, primary: true),
                Ui.Btn("Undo these", () =>
                {
                    foreach (var c in Selected()) SettingCatalog.Find(c.Id)?.Set(P, c.From);
                    Ui.Changed?.Invoke(); _win.Notify("AI tuner changes undone");
                })));
        }
        foreach (var t in plan.Tips) output.Children.Add(new TextBlock { Text = "💡 " + t, Foreground = Ui.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        output.Children.Add(Ui.Note($"Answer from: {plan.Source}. Tip: try it in the Trainer or a match, then come back and say how it feels."));
    }

    /// <summary>Reports page: the AI's suggestion for your last match (built-in, or Claude on request).</summary>
    private UIElement AiMatchCard(List<MatchReport> reports)
    {
        if (reports.Count == 0) return new Border();
        var outp = new StackPanel();
        var plan = PendingMatchPlan ?? OfflineTuner.AfterMatch(reports[^1], reports, P);
        if (plan != null) ShowPlan(outp, plan);
        else outp.Children.Add(Ui.Note("Nothing stands out from your last match — your settings look right for how you played."));
        var body = Ui.Stack(outp);
        if (ClaudeClient.HasKey(_rt.Settings))
            body.Children.Add(Ui.Btn("Ask Claude about my last match", () =>
            {
                outp.Children.Clear(); outp.Children.Add(Ui.Note("Asking Claude…"));
                RunClaude(outp, ClaudePrompt.User("Look at my last match compared with the others and suggest at most 2 changes.", P, _trainer?.Analyzer, reports), null);
            }));
        return Ui.Card(body, "AI suggestion for your last match");
    }
}
