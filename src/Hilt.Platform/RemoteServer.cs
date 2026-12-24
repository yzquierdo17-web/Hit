using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hilt.Core.Model;

namespace Hilt.Platform;

/// <summary>
/// Phone remote: a tiny web page served on your home network. Open the address on your phone,
/// enter the PIN, and you can switch profiles, toggle gyro/turbo/slowdown/output and see battery.
/// LAN only, PIN required for every action, locks out after repeated wrong PINs. No admin rights needed.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    private readonly HiltRuntime _rt;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private int _badPins; private DateTime _lockedUntil = DateTime.MinValue;

    public RemoteServer(HiltRuntime rt) => _rt = rt;
    public int Port => _rt.Settings.RemotePort;
    public string Url => $"http://{LanAddress()}:{Port}";
    public string OverlayUrl => $"http://127.0.0.1:{Port}/overlay";

    public static string LanAddress()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect("8.8.8.8", 9); // no packets are sent; this just picks the interface of the default route (your Wi-Fi/Ethernet)
            return ((IPEndPoint)s.LocalEndPoint!).Address.ToString();
        }
        catch { return "localhost"; }
    }

    /// <summary>Every private IPv4 address of this PC's working network adapters (Wi-Fi/Ethernet first), for the phone.</summary>
    public static List<string> LanAddresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                         .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up
                                  && n.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback
                                  && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                                  && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                                  && !n.Description.Contains("VPN", StringComparison.OrdinalIgnoreCase)))
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && IsLocal(a.Address) && !IPAddress.IsLoopback(a.Address))
                        list.Add(a.Address.ToString());
        }
        catch { }
        var main = LanAddress();
        if (main != "localhost") { list.Remove(main); list.Insert(0, main); }
        return list.Distinct().ToList();
    }

    public void Start()
    {
        _listener = new TcpListener(IPAddress.Any, Port);
        _listener.Start();
        _cts = new CancellationTokenSource();
        _ = AcceptLoop(_cts.Token);
        _ = DiscoveryAsync(_cts.Token);   // always listening; answers only while the phone remote is on
    }

    private async Task AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await _listener!.AcceptTcpClientAsync(ct); } catch { break; }
            if (c.Client.RemoteEndPoint is IPEndPoint ep && !IsLocal(ep.Address)) { c.Dispose(); continue; }
            _ = Handle(c, ct);
        }
    }

    private static bool IsLocal(IPAddress a)
    {
        if (IPAddress.IsLoopback(a)) return true;
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        var b = a.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254));
    }

    private async Task Handle(TcpClient c, CancellationToken ct)
    {
        using var _ = c;
        try
        {
            c.ReceiveTimeout = 5000; c.SendTimeout = 5000;
            var stream = c.GetStream();
            var buf = new byte[8192]; int n = 0;
            using var tcs = CancellationTokenSource.CreateLinkedTokenSource(ct); tcs.CancelAfter(5000);
            while (n < buf.Length)
            {
                int r = await stream.ReadAsync(buf.AsMemory(n), tcs.Token);
                if (r <= 0) break; n += r;
                if (Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n")) break;
            }
            var head = Encoding.ASCII.GetString(buf, 0, n);
            var first = head.Split("\r\n")[0].Split(' ');
            if (first.Length < 2) return;
            string method = first[0], target = first[1];
            var (path, query) = SplitQuery(target);
            string? pinHeader = head.Split("\r\n").FirstOrDefault(l => l.StartsWith("X-Pin:", StringComparison.OrdinalIgnoreCase))?[6..].Trim();

            bool loopback = c.Client.RemoteEndPoint is IPEndPoint rep && IPAddress.IsLoopback(rep.Address.IsIPv4MappedToIPv6 ? rep.Address.MapToIPv4() : rep.Address);
            // Stream overlay: this PC only (OBS browser source), no PIN.
            if (path.StartsWith("/overlay"))
            {
                if (!loopback || !_rt.Settings.OverlayEnabled) { await Send(stream, 404, "text/plain", "not found"); return; }
                if (path == "/overlay") { await Send(stream, 200, "text/html; charset=utf-8", OverlayPage); return; }
                if (path == "/overlay/state") { await Send(stream, 200, "application/json", OverlayState()); return; }
            }
            if (!_rt.Settings.RemoteEnabled) { await Send(stream, 404, "text/plain", "not found"); return; }
            if (method == "GET" && path == "/") { await Send(stream, 200, "text/html; charset=utf-8", Page); return; }
            if (!path.StartsWith("/api/")) { await Send(stream, 404, "text/plain", "not found"); return; }

            if (DateTime.UtcNow < _lockedUntil) { await Send(stream, 429, "application/json", "{\"error\":\"locked\"}"); return; }
            if (!PinOk(pinHeader ?? query.GetValueOrDefault("pin")))
            {
                if (Interlocked.Increment(ref _badPins) >= 5) { _lockedUntil = DateTime.UtcNow.AddMinutes(1); _badPins = 0; }
                await Send(stream, 401, "application/json", "{\"error\":\"pin\"}"); return;
            }
            _badPins = 0;

            if (path == "/api/state") { await Send(stream, 200, "application/json", State()); return; }
            if (path == "/api/do" && method == "POST")
            {
                var msg = Do(query.GetValueOrDefault("action") ?? "", query.GetValueOrDefault("value"));
                await Send(stream, 200, "application/json", JsonSerializer.Serialize(new { ok = true, msg }));
                return;
            }
            await Send(stream, 404, "text/plain", "not found");
        }
        catch { /* client went away */ }
    }

    private bool PinOk(string? pin)
    {
        if (pin == null) return false;
        var a = Encoding.UTF8.GetBytes(pin); var b = Encoding.UTF8.GetBytes(_rt.Settings.RemotePin);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private string State()
    {
        var s = _rt.Snapshot; var b = _rt.Battery; var p = _rt.Active;
        return JsonSerializer.Serialize(new
        {
            profile = s.Profile,
            profiles = _rt.Store.Profiles.Select(x => x.Name).ToArray(),
            connected = s.Connected,
            device = s.Device?.Name, mode = s.Device?.Mode.ToString(),
            battery = b.Percent, batteryState = b.State, connection = b.Connection,
            gyro = p.Gyro.Output != GyroOutput.Off && _rt.Engine.GyroUserEnabled,
            gyroAvailable = s.Device?.HasGyro ?? false,
            turbo = s.TurboOn, output = s.OutputOn, auto = _rt.Settings.AutoSwitchProfiles,
            slowdown = p.AimSlowdown.Enabled, slowdownScale = p.AimSlowdown.Scale,
            sens = p.RightStick.Sensitivity, weapon = _rt.Engine.ActiveWeapon?.Name, inputHz = Math.Round(s.InputHz), game = s.Foreground,
            sniper = _rt.Engine.PrecisionOn, quickFixes = Hilt.Core.Features.OfflineTuner.QuickFixes, match = LastMatch(),
        });
    }

    private static string? _matchCache; private static DateTime _matchAt;
    private static string? LastMatch()
    {
        if (DateTime.UtcNow - _matchAt < TimeSpan.FromSeconds(30)) return _matchCache;
        _matchAt = DateTime.UtcNow;
        try
        {
            var all = Hilt.Core.Features.ReportStore.Load();
            if (all.Count == 0) return _matchCache = null;
            var last = all[^1];
            var coach = Hilt.Core.Features.SessionCoach.Compare(last, all).FirstOrDefault() ?? "";
            return _matchCache = $"{last.Started:MMM d, h:mm tt} · {last.Minutes:0} min · tracking {last.TrackingPercent:0}%. {coach}";
        }
        catch { return _matchCache = null; }
    }

    private string OverlayState()
    {
        var s = _rt.Snapshot;
        string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        return "{" +
            $"\"lx\":{F(s.Output.LeftStick.X)},\"ly\":{F(s.Output.LeftStick.Y)},\"rx\":{F(s.Output.RightStick.X)},\"ry\":{F(s.Output.RightStick.Y)}," +
            $"\"lt\":{F(s.Output.LeftTrigger)},\"rt\":{F(s.Output.RightTrigger)},\"b\":{(uint)s.Raw.Buttons},\"gyro\":{(s.GyroActive ? "true" : "false")}," +
            $"\"sniper\":{(_rt.Engine.PrecisionActive ? "true" : "false")}" + "}";
    }

    private string Do(string action, string? value)
    {
        switch (action)
        {
            case "profile":
                var target = _rt.Store.Profiles.FirstOrDefault(p => p.Name == value);
                if (target == null) return "unknown profile";
                _rt.SelectProfile(target); return "ok";
            case "gyro": _rt.Post(() => _rt.Engine.GyroUserEnabled = !_rt.Engine.GyroUserEnabled); return "ok";
            case "turbo": _rt.Post(() => _rt.Engine.TurboEnabled = !_rt.Engine.TurboEnabled); return "ok";
            case "output": _rt.SetOutputEnabled(!_rt.Settings.OutputEnabled); return "ok";
            case "auto": _rt.Settings.AutoSwitchProfiles = !_rt.Settings.AutoSwitchProfiles; _rt.Dirty = true; return "ok";
            case "slowdown": _rt.Post(() => { _rt.Active.AimSlowdown.Enabled = !_rt.Active.AimSlowdown.Enabled; _rt.Dirty = true; }); return "ok";
            case "sens":
                if (float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
                    _rt.Post(() => { var r = _rt.Active.RightStick; r.Sensitivity = Math.Clamp(r.Sensitivity + d, 0.3f, 2.5f); _rt.Dirty = true; });
                return "ok";
            case "rumble": _rt.TestRumble(); return "ok";
            case "quickfix": return int.TryParse(value, out var fi) ? _rt.ApplyQuickFix(fi) : "pick a fix";
            case "undofix": return _rt.UndoQuickFix();
            case "launch": _rt.RequestLaunch(); return "Running the pre-flight check on your PC…";
            case "command": return HiltRuntime.Commands.Contains(value ?? "") ? _rt.RunCommand(value!) : "unknown command";
            case "weapon": _rt.Post(() => _rt.Engine.StepWeapon(1)); return "ok";
            case "calibrate":
                _rt.Post(() => _rt.Engine.Gyro.BeginCalibration());
                Task.Delay(3000).ContinueWith(_ => _rt.Post(() => { _rt.Engine.Gyro.EndCalibration(); _rt.Active.Gyro.Bias = _rt.Engine.Gyro.Bias; _rt.Dirty = true; }));
                return "Keep the controller still for 3 seconds";
            default: return "unknown action";
        }
    }

    private static (string, Dictionary<string, string>) SplitQuery(string target)
    {
        var q = new Dictionary<string, string>();
        int i = target.IndexOf('?');
        if (i < 0) return (target, q);
        foreach (var part in target[(i + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            q[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1].Replace('+', ' ')) : "";
        }
        return (target[..i], q);
    }

    private static async Task Send(NetworkStream s, int code, string type, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var reason = code switch { 200 => "OK", 401 => "Unauthorized", 404 => "Not Found", 429 => "Too Many Requests", _ => "Error" };
        var header = $"HTTP/1.1 {code} {reason}\r\nContent-Type: {type}\r\nContent-Length: {bytes.Length}\r\nCache-Control: no-store\r\n" +
                     "X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nConnection: close\r\n\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(header));
        await s.WriteAsync(bytes);
    }

    /// <summary>
    /// Lets the Android app find this PC: it broadcasts "SPARTAN_DISCOVER" on UDP port+1 and we answer with our port
    /// and PC name. No PIN is revealed.
    /// </summary>
    private async Task DiscoveryAsync(CancellationToken ct)
    {
        try
        {
            using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, Port + 1));
            var reply = Encoding.UTF8.GetBytes($"SPARTAN|{Port}|{Environment.MachineName}");
            while (!ct.IsCancellationRequested)
            {
                var r = await udp.ReceiveAsync(ct);
                if (_rt.Settings.RemoteEnabled && IsLocal(r.RemoteEndPoint.Address) && Encoding.UTF8.GetString(r.Buffer).Trim() == "SPARTAN_DISCOVER")
                    await udp.SendAsync(reply, r.RemoteEndPoint, ct);
            }
        }
        catch { /* port busy or stopping */ }
    }

    public void Dispose() { _cts?.Cancel(); try { _listener?.Stop(); } catch { } }

    private const string OverlayPage = """
<!doctype html><html><head><meta charset="utf-8"><title>Spartan overlay</title>
<style>html,body{margin:0;background:transparent;overflow:hidden;font-family:Segoe UI,sans-serif}</style></head><body>
<canvas id="c" width="420" height="170"></canvas>
<script>
const c=document.getElementById('c'),x=c.getContext('2d');let s={lx:0,ly:0,rx:0,ry:0,lt:0,rt:0,b:0};const tl=[],tr=[];
const B={A:1,B:2,X:4,Y:8,LB:16,RB:32,P1:1<<15,P2:1<<16,M1:1<<19,M2:1<<20};
function grad(){const g=x.createLinearGradient(0,0,420,170);g.addColorStop(0,'#9B5CFF');g.addColorStop(.55,'#5B8CFF');g.addColorStop(1,'#35D0BA');return g}
function stick(cx,cy,vx,vy,trail){x.beginPath();x.arc(cx,cy,52,0,7);x.fillStyle='rgba(20,18,36,.78)';x.fill();x.lineWidth=2;x.strokeStyle=grad();x.stroke();
 trail.push([vx,vy]);if(trail.length>24)trail.shift();trail.forEach((p,i)=>{x.beginPath();x.arc(cx+p[0]*48,cy-p[1]*48,2+3*i/24,0,7);x.fillStyle=`rgba(155,92,255,${.1+.6*i/24})`;x.fill()});
 x.beginPath();x.arc(cx+vx*48,cy-vy*48,7,0,7);x.fillStyle='#fff';x.fill();x.lineWidth=3;x.strokeStyle='#9B5CFF';x.stroke()}
function bar(px,v,l){x.fillStyle='rgba(20,18,36,.78)';x.fillRect(px,8,90,10);x.fillStyle=grad();x.fillRect(px,8,90*v,10);x.fillStyle='#ccd';x.font='11px Segoe UI';x.fillText(l,px,32)}
function chip(px,py,on,t){x.fillStyle=on?grad():'rgba(20,18,36,.78)';x.beginPath();x.roundRect(px,py,40,22,7);x.fill();x.fillStyle=on?'#fff':'#889';x.font='11px Segoe UI';x.fillText(t,px+8,py+15)}
function draw(){x.clearRect(0,0,420,170);stick(70,100,s.lx,s.ly,tl);stick(350,100,s.rx,s.ry,tr);bar(20,s.lt,'LT');bar(310,s.rt,'RT');
 const names=['A','B','X','Y','LB','RB','P1','P2','M1','M2'];names.forEach((n,i)=>chip(150+(i%3)*42,60+Math.floor(i/3)*26,(s.b&B[n])!=0,n));
 if(s.sniper){x.fillStyle='#35D0BA';x.font='bold 11px Segoe UI';x.fillText('SNIPER',184,165)}requestAnimationFrame(draw)}
async function poll(){try{s=await (await fetch('/overlay/state',{cache:'no-store'})).json()}catch(e){}setTimeout(poll,33)}
poll();draw();
</script></body></html>
""";

    private const string Page = """
<!doctype html><html><head><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover"><meta name="theme-color" content="#0F1015"><title>Spartan remote</title>
<style>
*{box-sizing:border-box}body{background:#0F1015;color:#ECEDF3;font-family:system-ui,-apple-system,Segoe UI,sans-serif;margin:0;padding:16px 16px 32px}
h1{font-size:20px;margin:0}.sub{color:#9497A8;font-size:12px}.dim{color:#9497A8;font-size:13px}
.top{display:flex;align-items:center;gap:10px;margin-bottom:6px}.logo{width:36px;height:36px;border-radius:9px;background:linear-gradient(135deg,#8B5CF6,#4338CA);display:grid;place-items:center;font-weight:700}
.card{background:#16171F;border:1px solid #2A2C38;border-radius:10px;padding:14px;margin:12px 0}
.eye{color:#6B6E80;font-size:11px;font-weight:600;letter-spacing:.06em;text-transform:uppercase;margin-bottom:6px}
button,select,input{font:inherit;color:#ECEDF3;background:#1E2029;border:1px solid #30323F;border-radius:8px;padding:12px;width:100%;margin:4px 0}
button:active{transform:scale(.98)}.row{display:grid;grid-template-columns:1fr 1fr;gap:8px}.on{background:#2C2648;border-color:#8B5CF6}
.primary{background:linear-gradient(90deg,#8B5CF6,#6D62F4);border:0;font-weight:600}.launch{font-size:18px;padding:16px}
.big{font-size:30px;font-weight:600}.good{color:#34D399}.bad{color:#F2607A}.warn{color:#F5B544}
</style></head><body>
<div class="top"><div class="logo">S</div><div><h1>Spartan</h1><div class="sub">Controller Pro · phone remote</div></div></div>
<div id="login" class="card"><div>Enter the PIN shown in Spartan → Setup → Phone remote</div><input id="pin" inputmode="numeric" maxlength="6"><button class="primary" onclick="savePin()">Connect</button><div id="err" class="dim"></div></div>
<div id="app" style="display:none">
 <div class="card"><div class="dim" id="dev">—</div><div class="big" id="bat">—</div><div class="dim" id="game"></div></div>
 <button class="primary launch" onclick="act('launch')">▶  Launch Warzone</button>
 <div class="card"><div class="eye">Profile</div><select id="prof" onchange="act('profile',this.value)"></select></div>
 <div class="card"><div class="eye">AI quick fix</div><select id="fix"></select>
  <div class="row"><button class="primary" onclick="act('quickfix',document.getElementById('fix').value)">Apply</button><button onclick="act('undofix')">Undo</button></div></div>
 <div class="card row">
  <button id="gyro" onclick="act('gyro')">Gyro</button><button id="slowdown" onclick="act('slowdown')">Aim slowdown</button>
  <button id="sniper" onclick="act('command','sniper mode')">Sniper mode</button><button id="output" onclick="act('output')">Send to games</button>
  <button id="weapon" onclick="act('weapon')" style="grid-column:span 2">Weapon</button>
 </div>
 <div class="card"><div class="eye">Last match</div><div id="match" class="dim">—</div></div>
 <div class="card"><div class="dim">Right stick speed: <span id="sens"></span></div>
  <div class="row"><button onclick="act('sens','-0.05')">−</button><button onclick="act('sens','0.05')">+</button></div>
  <div class="row"><button onclick="act('rumble')">Test rumble</button><button onclick="act('calibrate')">Calibrate gyro</button></div>
  <div class="dim" id="msg"></div></div>
</div>
<script>
const qp=new URLSearchParams(location.search).get('pin');if(qp)localStorage.setItem('hiltpin',qp);
let pin=localStorage.getItem('hiltpin')||'';
function savePin(){pin=document.getElementById('pin').value.trim();localStorage.setItem('hiltpin',pin);poll()}
async function api(path,opts){const r=await fetch(path,Object.assign({headers:{'X-Pin':pin}},opts||{}));if(r.status==401){show(false,'Wrong PIN');throw 0}if(r.status==429){show(false,'Too many tries, wait a minute');throw 0}return r.json()}
function show(ok,e){document.getElementById('login').style.display=ok?'none':'block';document.getElementById('app').style.display=ok?'block':'none';document.getElementById('err').textContent=e||''}
function tog(id,v){document.getElementById(id).classList.toggle('on',!!v)}
function fill(id,items,val){const sel=document.getElementById(id);if(sel.options.length!=items.length){sel.innerHTML='';items.forEach((p,i)=>{const o=document.createElement('option');o.textContent=p;o.value=val?i:p;sel.appendChild(o)})}return sel}
async function poll(){if(!pin){show(false);return}try{const s=await api('/api/state');show(true);
 const d=document.getElementById('dev');d.textContent=s.connected?(s.device+' · '+s.mode+' · '+s.inputHz+'/s'):'No controller';d.className=s.connected?'dim':'bad';
 document.getElementById('bat').textContent=s.battery>=0?s.battery+'%':(s.connection||'—');
 document.getElementById('game').textContent=s.game?('In front: '+s.game):'';
 const sel=fill('prof',s.profiles,false);if(document.activeElement!==sel)sel.value=s.profile;
 fill('fix',s.quickFixes||[],true);
 tog('gyro',s.gyro);tog('slowdown',s.slowdown);tog('output',s.output);tog('sniper',s.sniper);
 document.getElementById('match').textContent=s.match||'No matches yet.';
 document.getElementById('sens').textContent=s.sens.toFixed(2);document.getElementById('weapon').textContent='Weapon: '+(s.weapon||'—')}catch(e){}}
async function act(a,v){try{const r=await api('/api/do?action='+encodeURIComponent(a)+(v!==undefined?'&value='+encodeURIComponent(v):''),{method:'POST'});
 document.getElementById('msg').textContent=r.msg&&r.msg!='ok'?r.msg:'';poll()}catch(e){}}
poll();setInterval(poll,1500);
</script></body></html>
""";
}
