using System;
using System.Globalization;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using Hilt.Platform;

namespace Hilt.App;

/// <summary>
/// Offline voice commands (Windows speech recognition). Listens only while the push-to-talk button is held.
/// </summary>
public sealed class VoiceControl : IDisposable
{
    private readonly HiltRuntime _rt;
    private readonly Action<string> _notify;
    private SpeechRecognitionEngine? _rec;
    private SpeechSynthesizer? _tts;
    private bool _listening;
    public string Status { get; private set; } = "Off";
    public bool Ready => _rec != null;

    public VoiceControl(HiltRuntime rt, Action<string> notify) { _rt = rt; _notify = notify; }

    public bool Start()
    {
        if (_rec != null) return true;
        try
        {
            var all = SpeechRecognitionEngine.InstalledRecognizers();
            var info = all.FirstOrDefault(r => r.Culture.Name == "en-US") ?? all.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en") ?? all.FirstOrDefault();
            if (info == null) { Status = "No speech recognizer installed. Windows Settings → Time & language → Speech → add English (United States)."; return false; }
            var rec = new SpeechRecognitionEngine(info);
            var gb = new GrammarBuilder(new Choices(HiltRuntime.Commands)) { Culture = info.Culture };
            rec.LoadGrammar(new Grammar(gb));
            rec.SetInputToDefaultAudioDevice();
            rec.SpeechRecognized += OnRecognized;
            _rec = rec;
            try { _tts = new SpeechSynthesizer(); _tts.SetOutputToDefaultAudioDevice(); _tts.Rate = 1; } catch { _tts = null; }
            Status = $"Ready ({info.Culture.Name}). Hold your push-to-talk button and speak.";
            return true;
        }
        catch (Exception e) { Status = "Voice couldn't start: " + e.Message + " (check a microphone is connected)."; _rec = null; return false; }
    }

    public void Listen(bool on)
    {
        if (_rec == null) return;
        try
        {
            if (on && !_listening) { _rec.RecognizeAsync(RecognizeMode.Multiple); _listening = true; _notify("Voice: listening…"); }
            else if (!on && _listening) { _rec.RecognizeAsyncStop(); _listening = false; }
        }
        catch { _listening = false; }
    }

    private void OnRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        if (e.Result.Confidence < 0.55f) { _notify($"Voice: didn't catch that ({e.Result.Text}?)"); return; }
        var reply = _rt.RunCommand(e.Result.Text);
        _notify($"Voice: \"{e.Result.Text}\" — {reply}");
        if (_rt.Settings.VoiceSpeakReplies && _tts != null)
            try { _tts.SpeakAsyncCancelAll(); _tts.SpeakAsync(reply.Length > 80 ? reply[..80] : reply); } catch { }
    }

    public void Dispose()
    {
        try { _rec?.RecognizeAsyncCancel(); } catch { }
        _rec?.Dispose(); _tts?.Dispose(); _rec = null; _tts = null; Status = "Off";
    }
}
