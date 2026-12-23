package com.spartan.remote;

import android.app.Activity;
import android.content.Context;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.graphics.Typeface;
import android.net.wifi.WifiManager;
import android.os.Bundle;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.SocketTimeoutException;
import java.nio.charset.StandardCharsets;
import java.util.LinkedHashMap;
import java.util.Map;

/**
 * Spartan Controller Pro companion: finds the PC on Wi-Fi, remembers it, and shows the Spartan remote full-screen.
 */
public class MainActivity extends Activity {
    private static final int DISCOVERY_PORT = 47801;
    private static final int BG = Color.rgb(15, 16, 21), PANEL = Color.rgb(22, 23, 31), TEXT = Color.rgb(236, 237, 243), DIM = Color.rgb(148, 151, 168), ACCENT = Color.rgb(139, 92, 246);

    private SharedPreferences prefs;
    private WebView web;
    private LinearLayout found;
    private TextView status;
    private EditText address, pin;

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().setStatusBarColor(BG);
        getWindow().setNavigationBarColor(BG);
        prefs = getSharedPreferences("spartan", MODE_PRIVATE);
        if (prefs.getString("url", null) != null && prefs.getString("pin", null) != null) showRemote();
        else showSetup();
    }

    // ------------------------------------------------------------------ remote (the page Spartan serves)
    private void showRemote() {
        web = new WebView(this);
        web.setBackgroundColor(BG);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        web.setWebViewClient(new WebViewClient() {
            @Override public void onReceivedError(WebView v, int code, String desc, String url) {
                v.loadData("<body style='background:#0F1015;color:#ECEDF3;font-family:sans-serif;padding:24px'><h2>Can't reach your PC</h2>"
                        + "<p>Is Spartan running, with Setup → Phone remote turned on, and is your phone on the same Wi-Fi?</p>"
                        + "<p>Press Back to change the PC.</p></body>", "text/html", "utf-8");
            }
        });
        web.loadUrl(prefs.getString("url", "") + "/?pin=" + prefs.getString("pin", ""));
        setContentView(web);
    }

    @Override
    public void onBackPressed() {
        if (web != null) {
            if (web.canGoBack()) { web.goBack(); return; }
            web = null;
            showSetup();
            return;
        }
        super.onBackPressed();
    }

    // ------------------------------------------------------------------ setup: find the PC, enter the PIN
    private TextView label(String t, int size, int color, boolean bold) {
        TextView v = new TextView(this);
        v.setText(t); v.setTextSize(size); v.setTextColor(color);
        if (bold) v.setTypeface(Typeface.DEFAULT_BOLD);
        v.setPadding(0, dp(6), 0, dp(6));
        return v;
    }

    private Button button(String t, boolean primary) {
        Button bt = new Button(this);
        bt.setText(t); bt.setAllCaps(false); bt.setTextColor(TEXT);
        bt.setBackgroundColor(primary ? ACCENT : PANEL);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(52));
        lp.topMargin = dp(8);
        bt.setLayoutParams(lp);
        return bt;
    }

    private EditText field(String hint, String value, int type) {
        EditText e = new EditText(this);
        e.setHint(hint); e.setText(value); e.setInputType(type);
        e.setTextColor(TEXT); e.setHintTextColor(DIM); e.setBackgroundColor(PANEL);
        e.setPadding(dp(12), dp(12), dp(12), dp(12));
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        lp.topMargin = dp(6);
        e.setLayoutParams(lp);
        return e;
    }

    private void showSetup() {
        LinearLayout col = new LinearLayout(this);
        col.setOrientation(LinearLayout.VERTICAL);
        col.setPadding(dp(20), dp(28), dp(20), dp(28));
        col.setBackgroundColor(BG);

        col.addView(label("Spartan", 28, TEXT, true));
        col.addView(label("Controller Pro · phone remote", 14, DIM, false));
        col.addView(label("1 · Find your PC", 16, TEXT, true));
        col.addView(label("Spartan must be running with Setup → Phone remote turned on, and your phone on the same Wi-Fi.", 13, DIM, false));
        Button search = button("Search Wi-Fi for Spartan", true);
        col.addView(search);
        status = label("", 13, DIM, false);
        col.addView(status);
        found = new LinearLayout(this); found.setOrientation(LinearLayout.VERTICAL);
        col.addView(found);
        address = field("Or type the address, e.g. 192.168.1.20:47800", stripScheme(prefs.getString("url", "")), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        col.addView(address);
        col.addView(label("2 · PIN", 16, TEXT, true));
        col.addView(label("Shown in Spartan → Setup → Phone app.", 13, DIM, false));
        pin = field("6-digit PIN", prefs.getString("pin", ""), InputType.TYPE_CLASS_NUMBER);
        col.addView(pin);
        Button connect = button("Connect", true);
        col.addView(connect);

        search.setOnClickListener(v -> discover());
        connect.setOnClickListener(v -> {
            String a = address.getText().toString().trim();
            String p = pin.getText().toString().trim();
            if (a.isEmpty()) { status.setText("Search for your PC or type its address."); return; }
            if (p.length() < 4) { status.setText("Enter the PIN from Spartan."); return; }
            if (!a.contains(":")) a = a + ":47800";
            prefs.edit().putString("url", "http://" + stripScheme(a)).putString("pin", p).apply();
            showRemote();
        });

        ScrollView sv = new ScrollView(this);
        sv.setBackgroundColor(BG);
        sv.addView(col);
        setContentView(sv);
        if (address.getText().length() == 0) discover();
    }

    private static String stripScheme(String u) { return u == null ? "" : u.replace("http://", "").replace("https://", ""); }

    /** Broadcasts "SPARTAN_DISCOVER" on the Wi-Fi; every Spartan PC answers "SPARTAN|port|name". */
    private void discover() {
        status.setText("Searching…");
        found.removeAllViews();
        new Thread(() -> {
            Map<String, String> pcs = new LinkedHashMap<>();
            WifiManager wifi = (WifiManager) getApplicationContext().getSystemService(Context.WIFI_SERVICE);
            WifiManager.MulticastLock lock = wifi != null ? wifi.createMulticastLock("spartan") : null;
            try {
                if (lock != null) lock.acquire();
                DatagramSocket sock = new DatagramSocket();
                sock.setBroadcast(true);
                sock.setSoTimeout(700);
                byte[] msg = "SPARTAN_DISCOVER".getBytes(StandardCharsets.UTF_8);
                for (int round = 0; round < 3; round++) {
                    sock.send(new DatagramPacket(msg, msg.length, InetAddress.getByName("255.255.255.255"), DISCOVERY_PORT));
                    long until = System.currentTimeMillis() + 700;
                    while (System.currentTimeMillis() < until) {
                        try {
                            byte[] buf = new byte[256];
                            DatagramPacket p = new DatagramPacket(buf, buf.length);
                            sock.receive(p);
                            String[] parts = new String(p.getData(), 0, p.getLength(), StandardCharsets.UTF_8).trim().split("\\|");
                            if (parts.length >= 3 && parts[0].equals("SPARTAN"))
                                pcs.put(p.getAddress().getHostAddress() + ":" + parts[1], parts[2]);
                        } catch (SocketTimeoutException e) { break; }
                    }
                }
                sock.close();
            } catch (Exception e) {
                runOnUiThread(() -> status.setText("Search failed: " + e.getMessage()));
            } finally {
                if (lock != null && lock.isHeld()) lock.release();
            }
            runOnUiThread(() -> showFound(pcs));
        }).start();
    }

    private void showFound(Map<String, String> pcs) {
        found.removeAllViews();
        if (pcs.isEmpty()) {
            status.setText("No PC found. Check Spartan → Setup → Phone remote is on, the phone is on the same Wi-Fi, and Windows Firewall allowed Spartan. You can also type the address shown in Spartan.");
            return;
        }
        status.setText(pcs.size() == 1 ? "Found your PC — tap it, then enter the PIN." : "Found " + pcs.size() + " PCs — tap yours.");
        for (Map.Entry<String, String> e : pcs.entrySet()) {
            Button b = button("🖥  " + e.getValue() + "   (" + e.getKey() + ")", false);
            b.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
            b.setOnClickListener(v -> { address.setText(e.getKey()); pin.requestFocus(); });
            found.addView(b);
        }
        if (pcs.size() == 1) address.setText(pcs.keySet().iterator().next());
    }

    private int dp(int v) { return (int) (v * getResources().getDisplayMetrics().density + 0.5f); }
}
