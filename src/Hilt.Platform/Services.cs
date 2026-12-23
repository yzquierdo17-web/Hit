using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Hilt.Core.Features;
using Hilt.Core.Model;
using Microsoft.Win32;

namespace Hilt.Platform;

// =====================================================================================================
// Auto-update from GitHub releases
// =====================================================================================================

public static class Updater
{
    public const string Repo = "yzquierdo17-web/Hit";
    private static readonly HttpClient Http = MakeClient();
    private static HttpClient MakeClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Hilt", "1"));
        h.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return h;
    }

    /// <summary>Version of Hilt.exe (set in Hilt.App.csproj).</summary>
    public static Version Current => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);

    /// <summary>Returns the latest release if it's newer than this build, else null.</summary>
    public static async Task<Versions.Release?> CheckAsync(Version current)
    {
        var json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        var rel = Versions.ParseRelease(json);
        return Versions.IsNewer(rel.Tag, current) ? rel : null;
    }

    /// <summary>
    /// Downloads the release zip, then hands over to a small script that waits for Hilt to close,
    /// copies the new files in and starts Hilt again. Returns false (with a reason) if it can't.
    /// </summary>
    public static async Task<(bool ok, string message)> InstallAsync(Versions.Release rel, IProgress<double>? progress = null)
    {
        var appDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        if (!CanWrite(appDir))
        {
            if (rel.InstallerUrl != null) return await RunInstaller(rel.InstallerUrl, progress);
            return (false, "Spartan's folder isn't writable. Download the new version from the release page.");
        }
        if (rel.ZipUrl == null) return rel.InstallerUrl != null ? await RunInstaller(rel.InstallerUrl, progress) : (false, "The release has no download.");

        var work = Path.Combine(Path.GetTempPath(), "hilt-update-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        var zip = Path.Combine(work, "hilt.zip");
        await Download(rel.ZipUrl, zip, progress);
        var extracted = Path.Combine(work, "new");
        ZipFile.ExtractToDirectory(zip, extracted);
        if (!File.Exists(Path.Combine(extracted, "Hilt.exe"))) return (false, "The download didn't contain Hilt.exe.");

        int pid = Environment.ProcessId;
        var script = Path.Combine(work, "update.cmd");
        File.WriteAllText(script,
            "@echo off\r\n" +
            ":wait\r\n" +
            $"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul && (timeout /t 1 /nobreak >nul & goto wait)\r\n" +
            $"robocopy \"{extracted}\" \"{appDir}\" /E /R:5 /W:1 /NFL /NDL /NJH /NJS >nul\r\n" +
            $"start \"\" \"{Path.Combine(appDir, "Hilt.exe")}\"\r\n", Encoding.ASCII);
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{script}\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        return (true, "Updating — Spartan will restart in a few seconds.");
    }

    private static async Task<(bool, string)> RunInstaller(string url, IProgress<double>? progress)
    {
        var file = Path.Combine(Path.GetTempPath(), "Hilt-setup.exe");
        await Download(url, file, progress);
        Process.Start(new ProcessStartInfo(file, "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS") { UseShellExecute = true });
        return (true, "Running the installer — Spartan will restart.");
    }

    private static async Task Download(string url, string file, IProgress<double>? progress)
    {
        if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://objects.githubusercontent.com/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected download location.");
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        long total = resp.Content.Headers.ContentLength ?? 0, done = 0;
        await using var src = await resp.Content.ReadAsStreamAsync();
        await using var dst = File.Create(file);
        var buf = new byte[81920]; int n;
        while ((n = await src.ReadAsync(buf)) > 0) { await dst.WriteAsync(buf.AsMemory(0, n)); done += n; if (total > 0) progress?.Report((double)done / total); }
    }

    private static bool CanWrite(string dir)
    {
        try { var f = Path.Combine(dir, ".hilt-write-test"); File.WriteAllText(f, "x"); File.Delete(f); return true; } catch { return false; }
    }
}

// =====================================================================================================
// Equalizer APO (system-wide EQ) for the Audio tab
// =====================================================================================================

public static class EqualizerApo
{
    public static string? ConfigDir()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EqualizerAPO"))
                    if (k?.GetValue("ConfigPath") is string cp && Directory.Exists(cp)) return cp;
        }
        catch { }
        var def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO", "config");
        return Directory.Exists(def) ? def : null;
    }

    public static bool Installed => ConfigDir() != null;

    /// <summary>Writes Hilt's preset to config\hilt.txt and makes sure config.txt includes it.</summary>
    public static (bool ok, bool needsAccess, string message) Apply(EqPreset preset)
    {
        var dir = ConfigDir();
        if (dir == null) return (false, false, "Equalizer APO isn't installed.");
        try
        {
            File.WriteAllText(Path.Combine(dir, "hilt.txt"), preset.ToApoConfig());
            var main = Path.Combine(dir, "config.txt");
            var text = File.Exists(main) ? File.ReadAllText(main) : "";
            if (!text.Contains("Include: hilt.txt", StringComparison.OrdinalIgnoreCase))
                File.AppendAllText(main, (text.EndsWith("\n") || text.Length == 0 ? "" : "\r\n") + "Include: hilt.txt\r\n");
            return (true, false, $"Audio: {preset.Name}");
        }
        catch (UnauthorizedAccessException) { return (false, true, "Spartan needs permission to write Equalizer APO's config folder (one time)."); }
        catch (Exception e) { return (false, false, "Couldn't write the EQ: " + e.Message); }
    }

    /// <summary>One-time: lets normal users edit the config folder (shows a Windows admin prompt).</summary>
    public static bool GrantAccess()
    {
        var dir = ConfigDir(); if (dir == null) return false;
        try
        {
            var p = Process.Start(new ProcessStartInfo("icacls.exe", $"\"{dir}\" /grant *S-1-5-32-545:(OI)(CI)M") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            p?.WaitForExit(15000);
            return p?.ExitCode == 0;
        }
        catch { return false; } // user said no to the prompt
    }
}

// =====================================================================================================
// GitHub Gist backup (token stays on this PC, encrypted for this Windows user)
// =====================================================================================================

public static class GistBackup
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DataBlob { public int Size; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob input, string? desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob output);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, ref DataBlob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr p);

    private static byte[] Run(byte[] data, bool protect)
    {
        var inp = new DataBlob { Size = data.Length, Data = Marshal.AllocHGlobal(data.Length) };
        Marshal.Copy(data, 0, inp.Data, data.Length);
        var outp = new DataBlob();
        try
        {
            bool ok = protect ? CryptProtectData(ref inp, "Hilt", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outp)
                              : CryptUnprotectData(ref inp, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, ref outp);
            if (!ok) throw new InvalidOperationException("Windows couldn't protect the token.");
            var res = new byte[outp.Size]; Marshal.Copy(outp.Data, res, 0, outp.Size); return res;
        }
        finally { Marshal.FreeHGlobal(inp.Data); if (outp.Data != IntPtr.Zero) LocalFree(outp.Data); }
    }

    public static string Protect(string token) => Convert.ToBase64String(Run(Encoding.UTF8.GetBytes(token), true));
    public static string Unprotect(string blob) => Encoding.UTF8.GetString(Run(Convert.FromBase64String(blob), false));

    /// <summary>Creates (or updates) a secret gist with every profile. Returns the gist id.</summary>
    public static async Task<string> UploadAsync(string protectedToken, string? gistId, string bundleJson)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Hilt", "1"));
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Unprotect(protectedToken));
        var body = JsonSerializer.Serialize(new { description = "Spartan profiles backup", @public = false, files = new Dictionary<string, object> { ["hilt-profiles.json"] = new { content = bundleJson } } });
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        var resp = gistId == null
            ? await http.PostAsync("https://api.github.com/gists", content)
            : await http.PatchAsync($"https://api.github.com/gists/{gistId}", content);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"GitHub said {(int)resp.StatusCode}. Check the token has the \"gist\" permission.");
        using var d = JsonDocument.Parse(text);
        return d.RootElement.GetProperty("id").GetString()!;
    }
}

/// <summary>
/// Talks to Claude (Anthropic API) with the user's own API key. The key is stored DPAPI-encrypted in settings and only
/// ever sent to api.anthropic.com.
/// </summary>
public static class ClaudeClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };

    public static bool HasKey(AppSettings s) => !string.IsNullOrEmpty(s.AnthropicKeyProtected);

    public static void SaveKey(AppSettings s, string key) => s.AnthropicKeyProtected = string.IsNullOrWhiteSpace(key) ? "" : GistBackup.Protect(key.Trim());

    /// <summary>Returns Claude's text, or throws with a plain-English message.</summary>
    public static async Task<string> AskAsync(AppSettings s, string system, string user, byte[]? image = null, string mediaType = "image/png", CancellationToken ct = default)
    {
        if (!HasKey(s)) throw new InvalidOperationException("Add your Anthropic API key first (AI Tuner → Claude connection).");
        string key;
        try { key = GistBackup.Unprotect(s.AnthropicKeyProtected); }
        catch { throw new InvalidOperationException("Couldn't read the saved API key on this Windows account — enter it again."); }

        var content = new List<object>();
        if (image != null) content.Add(new { type = "image", source = new { type = "base64", media_type = mediaType, data = Convert.ToBase64String(image) } });
        content.Add(new { type = "text", text = user });
        var body = new { model = string.IsNullOrWhiteSpace(s.ClaudeModel) ? "claude-sonnet-5-5" : s.ClaudeModel, max_tokens = 1500, system, messages = new[] { new { role = "user", content } } };

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        req.Headers.Add("x-api-key", key);
        req.Headers.Add("anthropic-version", "2023-06-01");
        HttpResponseMessage resp;
        try { resp = await Http.SendAsync(req, ct).ConfigureAwait(false); }
        catch (TaskCanceledException) { throw new InvalidOperationException("Claude took too long to answer. Try again."); }
        catch (HttpRequestException) { throw new InvalidOperationException("Couldn't reach Claude — check your internet connection."); }
        var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException((int)resp.StatusCode switch
            {
                401 => "Claude rejected the API key. Check it at console.anthropic.com and enter it again.",
                403 => "This API key isn't allowed to use that model.",
                404 => $"Model \"{s.ClaudeModel}\" wasn't found — pick another in Claude connection.",
                429 => "Too many requests or no credit left on the API account. Wait a moment or check your billing.",
                529 or 503 => "Claude is busy right now. Try again in a minute.",
                _ => $"Claude returned an error ({(int)resp.StatusCode}).",
            });
        using var doc = System.Text.Json.JsonDocument.Parse(text);
        var sb = new StringBuilder();
        if (doc.RootElement.TryGetProperty("content", out var arr))
            foreach (var part in arr.EnumerateArray())
                if (part.TryGetProperty("type", out var ty) && ty.GetString() == "text") sb.Append(part.GetProperty("text").GetString());
        return sb.ToString();
    }
}

/// <summary>Starts Warzone through Battle.net (Call of Duty can't be started from cod.exe directly).</summary>
public static class GameLauncher
{
    public static string? FindBattleNet(AppSettings s)
    {
        if (!string.IsNullOrWhiteSpace(s.BattleNetPath) && File.Exists(s.BattleNetPath)) return s.BattleNetPath;
        try
        {
            foreach (var p in Process.GetProcessesByName("Battle.net"))
                using (p) { try { var f = p.MainModule?.FileName; if (f != null && File.Exists(f)) return f; } catch { } }
        }
        catch { }
        if (OperatingSystem.IsWindows())
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Battle.net");
                if (k?.GetValue("InstallLocation") is string dir && File.Exists(Path.Combine(dir, "Battle.net.exe"))) return Path.Combine(dir, "Battle.net.exe");
            }
            catch { }
        foreach (var d in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
        {
            var f = Path.Combine(d, "Battle.net", "Battle.net.exe");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    /// <summary>Returns a message for the user. Starting Battle.net with --exec opens it (if closed) and presses Play.</summary>
    public static string Launch(AppSettings s)
    {
        var bnet = FindBattleNet(s);
        if (bnet == null) return "Couldn't find Battle.net. Set its location in Setup → Launch Warzone.";
        var code = string.IsNullOrWhiteSpace(s.LaunchCode) ? "AUKS" : s.LaunchCode.Trim();
        try
        {
            Process.Start(new ProcessStartInfo(bnet, $"--exec=\"launch {code}\"") { UseShellExecute = false });
            return $"Starting Warzone through Battle.net ({code})…";
        }
        catch (Exception e) { return "Couldn't start Battle.net: " + e.Message; }
    }

    public static bool GameRunning() =>
        new[] { "cod", "cod24-cod", "cod25-cod", "BlackOps6", "ModernWarfare" }.Any(n => { try { var ps = Process.GetProcessesByName(n); bool r = ps.Length > 0; foreach (var p in ps) p.Dispose(); return r; } catch { return false; } });
}

/// <summary>
/// Free, offline AI through Ollama (ollama.com) running on this PC. No account or key; nothing leaves the PC.
/// </summary>
public static class LocalAi
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    public const string DownloadUrl = "https://ollama.com/download/windows";

    private static string Base(AppSettings s) => (string.IsNullOrWhiteSpace(s.OllamaUrl) ? "http://localhost:11434" : s.OllamaUrl).TrimEnd('/');

    /// <summary>(running, models installed)</summary>
    public static async Task<(bool Running, List<string> Models)> StatusAsync(AppSettings s)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var json = await Http.GetStringAsync(Base(s) + "/api/tags", cts.Token).ConfigureAwait(false);
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var names = doc.RootElement.TryGetProperty("models", out var m)
                ? m.EnumerateArray().Select(x => x.GetProperty("name").GetString() ?? "").Where(x => x.Length > 0).ToList() : new List<string>();
            return (true, names);
        }
        catch { return (false, new List<string>()); }
    }

    public static bool HasModel(IEnumerable<string> models, string want) =>
        models.Any(m => m.Equals(want, StringComparison.OrdinalIgnoreCase) || m.Equals(want + ":latest", StringComparison.OrdinalIgnoreCase));

    /// <summary>Downloads a model, reporting "status 45%" as it goes.</summary>
    public static async Task PullAsync(AppSettings s, string model, Action<string> progress, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, Base(s) + "/api/pull")
        { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { model, stream = true }), Encoding.UTF8, "application/json") };
        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            try
            {
                using var d = System.Text.Json.JsonDocument.Parse(line);
                var r = d.RootElement;
                if (r.TryGetProperty("error", out var err)) throw new InvalidOperationException(err.GetString());
                string st = r.TryGetProperty("status", out var x) ? x.GetString() ?? "" : "";
                if (r.TryGetProperty("total", out var t) && r.TryGetProperty("completed", out var c) && t.GetInt64() > 0)
                    st += $" {c.GetInt64() * 100 / t.GetInt64()}%  ({t.GetInt64() / 1_000_000} MB)";
                progress(st);
            }
            catch (System.Text.Json.JsonException) { }
        }
    }

    /// <summary>Asks the local model; returns its text (JSON, as the system prompt asks). Frees GPU memory 2 min later.</summary>
    private static readonly HttpClient Stream = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    /// <summary>Asks the local model. Streams the answer, so it keeps going as long as words keep arriving
    /// (gives up only after a long silence) and reports progress ("loading…", "writing… 120 words").</summary>
    public static async Task<string> AskAsync(AppSettings s, string system, string user, byte[]? image = null, CancellationToken ct = default, Action<string>? progress = null)
    {
        var (running, models) = await StatusAsync(s).ConfigureAwait(false);
        if (!running) throw new InvalidOperationException("Local AI isn't running. Install Ollama (free) from AI Tuner → Free local AI, then open it once.");
        if (!HasModel(models, s.OllamaModel)) throw new InvalidOperationException($"The AI model isn't downloaded yet. Press \"Download the AI model\" in AI Tuner → Free local AI.");
        var userMsg = new Dictionary<string, object> { ["role"] = "user", ["content"] = user };
        if (image != null) userMsg["images"] = new[] { Convert.ToBase64String(image) };
        var body = new Dictionary<string, object>
        {
            ["model"] = s.OllamaModel,
            ["messages"] = new object[] { new Dictionary<string, object> { ["role"] = "system", ["content"] = system }, userMsg },
            ["stream"] = true,
            ["format"] = "json",
            ["keep_alive"] = "2m",
            ["options"] = new Dictionary<string, object> { ["temperature"] = 0.2, ["num_predict"] = 700, ["num_ctx"] = 4096 },
        };
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var firstWait = TimeSpan.FromMinutes(4);     // loading the model can be slow the first time
        var gapWait = TimeSpan.FromSeconds(90);      // once writing, give up only after 90 s of silence
        idle.CancelAfter(firstWait);
        progress?.Invoke("Loading the AI model… (first time can take a minute or two)");
        var sb = new StringBuilder();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Base(s) + "/api/chat")
            { Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
            using var resp = await Stream.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, idle.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(idle.Token).ConfigureAwait(false);
                throw new InvalidOperationException("Local AI error: " + (err.Length > 200 ? err[..200] : err));
            }
            using var st = await resp.Content.ReadAsStreamAsync(idle.Token).ConfigureAwait(false);
            using var reader = new StreamReader(st);
            int words = 0;
            string? line;
            while ((line = await reader.ReadLineAsync(idle.Token).ConfigureAwait(false)) != null)
            {
                if (line.Length == 0) continue;
                idle.CancelAfter(gapWait);
                using var d = System.Text.Json.JsonDocument.Parse(line);
                var r = d.RootElement;
                if (r.TryGetProperty("error", out var e)) throw new InvalidOperationException("Local AI error: " + e.GetString());
                if (r.TryGetProperty("message", out var m) && m.TryGetProperty("content", out var c)) { sb.Append(c.GetString()); words++; }
                if (words % 15 == 1) progress?.Invoke($"The AI is writing its answer… ({words} words)");
                if (r.TryGetProperty("done", out var done) && done.GetBoolean()) break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException(sb.Length == 0
                ? "The local AI didn't start answering. If Call of Duty or another game is open, close it (the AI needs the graphics card), then try again."
                : "The local AI stopped answering part-way. Close heavy apps and try again.");
        }
        catch (HttpRequestException) { throw new InvalidOperationException("Couldn't reach the local AI — is Ollama running? (look for the llama icon by the clock)"); }
        return sb.ToString();
    }
}
