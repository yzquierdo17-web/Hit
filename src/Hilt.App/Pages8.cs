using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;
using System.Net.Http;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>v2.3 AI Tuner: describe what feels wrong, get exact setting changes to review and apply.</summary>
public sealed partial class Pages
{
    /// <summary>"builtin", "local" (free, Ollama) or "claude".</summary>
    private string Mode => _rt.Settings.AiMode is "builtin" or "claude" ? _rt.Settings.AiMode : "local";
    private StackPanel? _aiOut, _explainOut, _shotOut;
    internal static AiPlan? PendingMatchPlan;

    public UIElement AiPage()
    {
        var st = _rt.Settings;
        bool hasKey = ClaudeClient.HasKey(st);
        if (Mode == "claude" && !hasKey) st.AiMode = "local";
        _aiOut = new StackPanel(); _explainOut = new StackPanel(); _shotOut = new StackPanel();

        var box = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 64, FontSize = 14, Margin = new Thickness(0, 4, 0, 8),
                                Text = "" , ToolTip = "Describe how your aim feels, e.g. \"floaty and I overshoot up close\"" };
        var chips = new WrapPanel();
        foreach (var q in new[] { "My aim feels floaty", "I overshoot targets up close", "I can't track at long range", "My aim feels shaky", "Input feels laggy", "My stick drifts", "Aim assist feels weak" })
            chips.Children.Add(Ui.Btn(q, () => { box.Text = q; Ask(q); }));
        var local = new RadioButton { Content = "Free local AI (smart, offline)", IsChecked = Mode == "local", Foreground = Ui.Text, Margin = new Thickness(0, 0, 18, 0) };
        var builtIn = new RadioButton { Content = "Built-in (instant)", IsChecked = Mode == "builtin", Foreground = Ui.Text, Margin = new Thickness(0, 0, 18, 0) };
        var claude = new RadioButton { Content = hasKey ? "Claude (your API key)" : "Claude (optional, needs a key)", IsChecked = Mode == "claude", IsEnabled = hasKey, Foreground = Ui.Text };
        void SetMode(string m) { st.AiMode = m; _win.MarkSettingsChanged(); }
        local.Checked += (_, _) => SetMode("local"); builtIn.Checked += (_, _) => SetMode("builtin"); claude.Checked += (_, _) => SetMode("claude");

        void Ask(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var analyzer = _trainer?.Analyzer;
            if (Mode == "builtin") { ShowPlan(_aiOut!, OfflineTuner.Plan(text, P, analyzer)); return; }
            var prompt = ClaudePrompt.User(text, P, analyzer, ReportStore.Load());
            RunAi(_aiOut!, prompt, null, fallbackText: text);
        }

        var ask = Ui.Card(Ui.Stack(
            Ui.Note("Tell it what feels off in your own words. It changes only real Spartan settings, within safe limits, and shows every change before anything is applied."),
            box,
            Ui.Row(local, builtIn, claude),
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
            Ui.Btn("Ask the AI: what would you change?", () =>
            {
                RunAi(_explainOut!, ClaudePrompt.User("Explain briefly what my current settings do for Warzone and suggest at most 3 improvements.", P, _trainer?.Analyzer, ReportStore.Load()), null);
            })),
            _explainOut), "Explain my settings");

        var shot = Ui.Card(Ui.Stack(
            Ui.Note("Got a screenshot of a pro player's (or your own) Warzone controller settings? Copy it and paste here, or pick the image file. The AI reads it, lists the in-game values, and sets up Spartan to match (free local AI or Claude)."),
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
            Ui.Note("Completely optional — the free local AI does everything. If you'd rather use Claude, get a key at console.anthropic.com (pay-as-you-go, about a cent a question). Spartan stores it encrypted on this PC and sends it only to Anthropic."),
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
            Ui.Note("In game: hold Home for the quick menu → \"AI quick fix\" (choose with ◀ ▶), then \"AI fix\" ▶ to apply or ◀ to undo — no alt-tabbing.")), "Options · Claude (optional)");

        return Scroll(Ui.Stack(Ui.H1("AI Tuner"), ask, ClaudeWebCard(), LocalAiCard(), explain, shot, conn));
    }

    private void ImportShot(byte[] img, string media)
    {
        _shotOut!.Children.Clear();

        var prompt = ClaudePrompt.User("This is a screenshot of Call of Duty: Warzone controller settings. List every setting you can read in \"ingame\". " +
                                       "Then set Spartan's settings so the combination feels like those settings while leaving the in-game values as the player should copy them " +
                                       "(e.g. in-game stick min should become Spartan's deadzone only if you tell the player to set in-game min to 0). Explain briefly.", P, null, null);
        RunAi(_shotOut, prompt, (img, media));
    }

    /// <summary>Asks the smart AI (free local model, or Claude when chosen). Built-in mode uses the local model for these too.</summary>
    private async void RunAi(StackPanel output, string prompt, (byte[] Img, string Media)? image, string? fallbackText = null)
    {
        var st = _rt.Settings;
        bool claude = Mode == "claude" && ClaudeClient.HasKey(st);
        output.Children.Clear();
        output.Children.Add(Ui.Note(claude ? "Asking Claude…" : image != null ? "The local AI is reading the screenshot… (first time can take a minute)" : "The local AI is thinking… (first time can take ~20 s while it loads)"));
        try
        {
            var text = claude
                ? await ClaudeClient.AskAsync(st, ClaudePrompt.System, prompt, image?.Img, image?.Media ?? "image/png")
                : await LocalAi.AskAsync(st, ClaudePrompt.System, prompt, image?.Img, default,
                    m => output.Dispatcher.InvokeAsync(() => { if (output.Children.Count == 1 && output.Children[0] is TextBlock tb) tb.Text = m; }));
            var (plan, ingame) = ClaudePrompt.Parse(text, P);
            ShowPlan(output, plan with { Source = claude ? "Claude" : $"Free local AI ({st.OllamaModel})" }, ingame);
        }
        catch (Exception e)
        {
            output.Children.Clear();
            output.Children.Add(new TextBlock { Text = "✖ " + e.Message, Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap });
            if (fallbackText != null)
            {
                output.Children.Add(Ui.Note("Here's the built-in assistant's answer meanwhile:"));
                var inner = new StackPanel(); output.Children.Add(inner);
                ShowPlan(inner, OfflineTuner.Plan(fallbackText, P, _trainer?.Analyzer));
            }
        }
    }

    /// <summary>Use a free Claude.ai account by copy and paste: no API key needed.</summary>
    private UIElement ClaudeWebCard()
    {
        var q = Ui.Input("", _ => { }, 900, multiline: true, app: true); q.MinHeight = 50;
        var reply = Ui.Input("", _ => { }, 900, multiline: true, app: true); reply.MinHeight = 90;
        var outp = new StackPanel();
        return Ui.Card(Ui.Stack(
            Ui.Note("Works with the free Claude.ai account. 1) Type what feels off. 2) Press Copy for Claude.ai: it copies your question plus your current settings and opens claude.ai. Paste it there (Ctrl+V). You can attach a settings screenshot in Claude.ai too. 3) Copy Claude's whole reply and press Paste reply. Spartan shows every change before applying."),
            q,
            Ui.Row(
                Ui.Btn("1 · Copy for Claude.ai", () =>
                {
                    var question = q.Text.Trim().Length > 0 ? q.Text.Trim() : "Look at my settings and suggest at most 3 improvements for Warzone.";
                    var text = ClaudePrompt.System + "\n\n---\n\n" + ClaudePrompt.User(question, P, _trainer?.Analyzer, ReportStore.Load())
                             + "\n\nReply with ONLY the JSON object described above, in one code block.";
                    try { Clipboard.SetText(text); } catch { }
                    try { Process.Start(new ProcessStartInfo("https://claude.ai/new") { UseShellExecute = true }); } catch { }
                    _win.Notify("Copied: paste it into Claude.ai with Ctrl+V");
                }, primary: true),
                Ui.Btn("2 · Paste Claude's reply", () =>
                {
                    var text = reply.Text.Trim().Length > 0 ? reply.Text : (Clipboard.ContainsText() ? Clipboard.GetText() : "");
                    outp.Children.Clear();
                    if (text.Trim().Length == 0) { outp.Children.Add(Ui.Note("Copy Claude's reply first (the copy button under its answer).")); return; }
                    try { var (plan, ingame) = ClaudePrompt.Parse(text, P); ShowPlan(outp, plan with { Source = "Claude.ai (free)" }, ingame); }
                    catch (Exception e) { outp.Children.Add(new TextBlock { Text = "✖ Couldn't read that reply: " + e.Message + " Ask Claude to \"reply with only the JSON\" and try again.", Foreground = Ui.Bad, TextWrapping = TextWrapping.Wrap }); }
                })),
            Ui.Note("Or paste the reply here first:"), reply, outp), "Free Claude.ai (copy & paste)");
    }

    /// <summary>Free local AI setup: install Ollama, download the model, check it works.</summary>
    private UIElement LocalAiCard()
    {
        var st = _rt.Settings;
        var status = new TextBlock { Foreground = Ui.Text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Text = "Checking…" };
        var progress = Ui.Note("");
        async void Check()
        {
            var (running, models) = await LocalAi.StatusAsync(st);
            try { status.Dispatcher.Invoke(() => {
            status.Text = !running ? "✖ Not installed or not running — step 1 below."
                : LocalAi.HasModel(models, st.OllamaModel) ? $"✔ Ready — free local AI ({st.OllamaModel}) is set up."
                : $"! Ollama is running, but the AI model isn't downloaded yet — step 2.";
            status.Foreground = !running ? Ui.Bad : LocalAi.HasModel(models, st.OllamaModel) ? Ui.Good : Ui.Warn;
            }); } catch { /* window closed */ }
        }
        Check();
        bool pulling = false;
        return Ui.Card(Ui.Stack(
            Ui.Note("Free forever: the AI runs on your own PC with Ollama (free app). No account, no key, nothing leaves your PC. It understands anything you type and reads settings screenshots."),
            status,
            Ui.Row(
                Ui.Btn("1 · Get Ollama (free)", () => { try { Process.Start(new ProcessStartInfo(LocalAi.DownloadUrl) { UseShellExecute = true }); } catch { } }),
                Ui.Btn("2 · Download the AI model", async () =>
                {
                    if (pulling) return; pulling = true;
                    string done;
                    try { await LocalAi.PullAsync(st, st.OllamaModel, m => progress.Dispatcher.InvokeAsync(() => progress.Text = m)); done = "✔ Downloaded."; }
                    catch (Exception e) { done = "✖ " + (e is HttpRequestException ? "Ollama isn't running — install it (step 1) and open it, then try again." : e.Message); }
                    try { progress.Dispatcher.Invoke(() => progress.Text = done); } catch { }
                    finally { pulling = false; Check(); }
                }, primary: true),
                Ui.Btn("Check again", Check)),
            progress,
            Ui.Labeled("Model", Ui.Input(st.OllamaModel, v => { st.OllamaModel = v.Trim(); _win.MarkSettingsChanged(); Check(); }, 220, app: true)),
            Ui.Note("qwen2.5vl:3b is a 3.2 GB one-time download and needs about 4 GB of memory. It unloads itself 2 minutes after each question, so it doesn't take graphics memory from Warzone. Ask it between matches; in-game quick fixes use the instant built-in assistant.")), "Free local AI");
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
        body.Children.Add(Ui.Btn("Ask the AI about my last match", () =>
            {
                RunAi(outp, ClaudePrompt.User("Look at my last match compared with the others and suggest at most 2 changes.", P, _trainer?.Analyzer, reports), null);
            }));
        return Ui.Card(body, "AI suggestion for your last match");
    }
}
