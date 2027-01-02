# Spartan Controller Pro

<img src="src/Hilt.App/Assets/spartan-256.png" width="96" align="right">

Pro controller tuner for Windows — Leadjoy Saber Plus, DualSense, GameSir and more. (Formerly "Hilt"; the program file and data folders keep that internal name so existing setups, HidHide and updates keep working.)

## New in 2.13
- **Mouse page** (Tools → Mouse) — for playing CoD on mouse & keyboard (native input, nothing converted): Razer Basilisk X HyperSpeed setup tips, sensitivity calculator (cm/360, eDPI, keep-your-feel DPI conversion, recommended sensitivity by play style), 7-round sensitivity finder for the Firing Range, Windows mouse check with one-click fix (acceleration off, pointer speed 6/11), polling-rate test, MW4/Warzone in-game mouse settings, and a button to pause the virtual controller while you use the mouse.

## New in 2.12
- **Spartan Sticky 4** — gyro built around the strongest aim assist for Modern Warfare 4 and Warzone: your thumb leads the tracking (what aim assist locks onto), gyro adds fine corrections capped at 30% of the stick so it can never drag you out of the assist bubble, very fine (300°/s) with no acceleration, stronger tremor removal, 80% vertical, only while aiming (LB). In game: Target + ADS Aim Assist ON, Motion Sensor OFF. Aim page → "Use Spartan Sticky 4".
- New gyro setting: maximum gyro share of the stick.
- In-game guide updated for MW4 (two aim-assist switches; aim-assist type only where the game has it).

## New in 2.11
- **Spartan Curve** in Spartan Sticky 1 and 2 — a custom right-stick curve built for aim assist: near-linear micro range (0.10/0.20) so small tracking always reaches the game, a slightly slowed precision band (0.30/0.41/0.53) where up-close overshoot happens, and a steep top (0.67/0.83/1.00) for full turn speed. It's the only curve: set the in-game Aim response curve to **Linear**.

## New in 2.10
- **Spartan Sticky 2** — everything in Sticky plus gyro aiming tuned to keep aim assist ON: gyro feeds the right stick (never mouse) and adds to your thumb, only while aiming (LB), low sensitivity for micro-corrections (240°/s full), light acceleration, tremor removal, 85% vertical. Aim page → "Use Spartan Sticky 2 (gyro)". Recommended automatically for DualSense / DualShock 4.
- Thumb-rest alert now counts gyro movement as tracking.

## New in 2.9.1
- **Steady fire on every weapon tune** — SMG 0.95, AR 0.92, Long range 0.85, Sniper off; one slider per tune (Aim page → Recoil control). It only makes your own up/down input finer while aiming + firing; it never pulls down for you.
- **Recoil coach** (Trainer) — after a recoil drill it reads whether the kick is winning, you over-pull, or your pull is shaky, and sets steady fire for your active tune with one click. The drill now uses your real tune when you hold LB.

## New in 2.9
- **Long range weapon tune** — for ARs and LMGs at 40 m+: between AR / mid and Sniper, finer small movements. Order is now SMG → AR → Long range → Sniper (1–4 buzzes).
- **Steady fire** (Long range tune) — while you aim and fire, your up/down stick is 15% finer so your own pull-down against recoil is smoother. Adjustable; it only scales your input and never pulls down for you.

## New in 2.8.1
- The mini box now shows your active weapon tune (🔫 SMG / close, AR / mid, Sniper / long) and updates the moment you switch.

## New in 2.8
- **Double-tap Home = next weapon tune** — no menu, no pause in input. Tap = Home, hold = quick menu, as before.
- **Confirm buzzes** — 1 buzz = SMG / close, 2 = AR / mid, 3 = Sniper / long.
- **Tune follows your weapon swap** — tap Y in game and the tune swaps too (pick which tune is your primary and secondary).
- **Movement tune** — snappier strafes and slide cancels: faster start from small pushes, full speed a little before the edge, full-speed diagonals, no stick-bounce reversals.
- **In-game Sticky HUD** — small corner box over the game with the active tune and a live "thumb moving" bar (green = aim assist engaged). Borderless/windowed mode.

## New in 2.7
- **Sticky learns after every match** — small, capped steps toward your own numbers (deadzone ±0.004, aiming speed ±0.02, ADS curve ±0.03), with Undo on the Aim page.
- **Weapon tunes** — SMG / close, AR / mid and Sniper / long versions of the Sticky aiming curve; switch from the quick menu or weapon-swap follow. Hip-fire is never changed.
- **Thumb-rest alert** — one tiny rumble per aim when your right thumb rests for a second, to train the habit that keeps rotational aim assist on.
- **Zero-deadzone test** — measures stick noise and return-to-centre after flicks, and gives the smallest deadzone that won't drift.
- **Strafe drill** (Trainer) — an ADAD-strafing enemy with stops and slides; scores time on target while aiming, overshoots per reversal and re-acquire time, and tells you which tune to use.

## New in 2.6
- **Spartan Sticky** — a new profile built for an LB-aim / RB-fire, close-to-mid-range player who overshoots up close: tiny deadzone and zero delay keep rotational aim assist on; while aiming, the middle of the stick is tamed so the crosshair stays in the assist bubble, and full push stays 100% for strafing targets. Aim page → "Use Spartan Sticky".
- **Tune to my matches** — reads your recorded matches (tracking, stick pressure, ADS time, smallest movement, and which deadzone gave your best games) and retunes Sticky to you, explaining each change.
- CoD profiles now also switch on automatically for Black Ops 6 on Steam (cod24-cod.exe).

## New in 2.5.4
- **Phone app fixes** — Setup → Phone app has "Allow through Windows Firewall" (one prompt; removes old block rules) and lists every address to type. The PC answers the app's search as soon as the phone remote is turned on (no restart). The app (1.1) tests the connection and says exactly what's wrong: firewall, remote off, or wrong PIN.

## New in 2.5.3
- **Free local AI is more patient** — answers stream in with live progress ("writing… 45 words") and only time out after a long silence, so slower PCs (or a game holding the graphics card) no longer hit "took too long".

## New in 2.5.2
- **Hiding fix** — "Fix: hide the real controller" now hides the part of an X-input controller (Saber in Xbox mode) that HidHide actually lists, and the health check reads newer HidHide versions correctly instead of wrongly saying cloaking is off.

## New in 2.5.1
- **Free Claude.ai** — use your free Claude.ai account with the AI Tuner, no API key: Copy for Claude.ai, paste into claude.ai, then paste Claude's reply back. Every change is shown before it's applied.

## New in 2.5
- **Free AI** — the AI Tuner now runs a free AI model on your own PC through Ollama (ollama.com): no account, no API key, no cost, nothing leaves your PC. It understands anything you type and reads settings screenshots (model: qwen2.5vl:3b, 3.2 GB one-time download). One-click setup in AI Tuner → Free local AI. Claude is now completely optional.

## New in 2.4
- **Automatic releases** — every new version is published on the Releases page with the installer, so Spartan's built-in updater finds it (Setup → Updates).
- **Launch Warzone** (Dashboard, tray, quick menu, phone, voice) — checks the controller, turns the virtual pad on, offers to close other controller apps, fixes hiding, then starts Warzone through Battle.net.
- **Android companion app** (`SpartanRemote.apk`) — finds your PC on Wi-Fi, then: battery, profile switching, AI quick fixes, last match, Launch Warzone, gyro/sniper/aim slowdown toggles.
- **Voice commands** — offline Windows speech recognition, push-to-talk on any button: "sniper mode", "next profile", "battery", "fix floaty", "undo fix", "launch warzone", and more.

## New in 2.3 — AI Tuner
- **Ask in plain English** ("my aim feels floaty and I overshoot up close") and get exact setting changes to review, tick and apply. Built-in offline assistant always works; **Claude mode** (your own Anthropic API key, stored encrypted) understands anything and explains its choices.
- The AI can only change real Spartan settings, within safe limits; it never adds anti-recoil or anything that breaks game rules.
- **After each match** it suggests one change from your stats (Reports page), or ask Claude about the match.
- **In game**: quick menu → "AI quick fix" (floaty, overshoot, can't track at range, shaky, laggy, drift) with one-press apply/undo.
- **Explain my settings** in plain English.
- **Import from a screenshot**: paste a Warzone settings screenshot; Claude lists the in-game values and sets Spartan to match.

## New in 2.2
- **Profile per controller** — plug in the Saber or the DualSense and Spartan switches to that controller's own profile (and its own calibration). Making a profile active remembers it for the connected controller.
- **Follows a new controller** — switches to a controller as soon as it's plugged in or paired.
- **New-controller setup wizard** (Tools → Controller setup) — pick its profile, calibrate, hide it from games, done.
- **DualSense extras** — touchpad swipes (left/right/up/down) and left/right-half clicks are bindable buttons; the mic button is mappable; the light bar can show battery (green/yellow/red).
- **Controller health** (Tools → Controller health) — tracks stick drift, buttons that double-fire, triggers that stop short and stick reach over time.
- Fix: Spartan's own virtual DualShock 4 is never read back as a real controller.

## New in 2.1.2
- **Taskbar button is back**: the main window always gets its own taskbar button with the Spartan icon, and pinning it works (shortcuts and window share one app id).

## New in 2.1.1
- **Profiles stay put**: a profile you make active stays active when you switch windows or start a game (📌). Use "Switch profiles by game instead" on the Profiles page for automatic switching.
- Installer refreshes Windows' icon cache so shortcuts and taskbar pins show the new icon.

## New in 2.1
- **New name and icon**: Spartan Controller Pro, with its own helmet icon on the window, taskbar, tray, desktop/Start shortcuts and installer.


Hilt is a Windows app that sits between your Saber Plus and your games. It reads the controller (wired, R10 2.4 GHz dongle, or Bluetooth, in any of its modes), runs everything through a 1000 Hz engine, and hands games a clean virtual Xbox 360 or DualShock 4 controller plus keyboard and mouse output where you want it.

The official Leadjoy app still handles firmware updates and the profiles stored on the controller. Hilt works on top of whatever the controller sends, so the two don't conflict.

## What it does

**Buttons**
- Remap every button, including the 2 back buttons, the 2 extra top shoulder buttons, C, and the LT/RT "clicks"
- Each button can send a controller button or combo, keyboard keys or combos, mouse buttons, the mouse wheel, a macro, a layer shift, or a Hilt action (next/previous profile, gyro on/off, gyro calibrate, turbo on/off, overlay)
- Separate tap, hold and double-tap actions on every button, plus turbo (1–30 Hz) and toggle
- 3 shift layers that you can hold or toggle
- Gyro gestures as buttons: flick the controller up, down, left or right

**Sticks** (built for the JS13 Pro TMR sticks)
- Inner, outer and anti-deadzone, in 4 deadzone shapes
- Curves: linear, exponential, dynamic, aggressive, precise, or a custom 8-point curve, with a live curve preview
- Circle or square gate, sensitivity, invert, swap, and 8-way snapping
- Anti-shake (One-Euro filter), an RC low-pass filter, and a snap-back guard
- Any stick can output as a stick, WASD, arrow keys, mouse or D-pad
- Calibration wizard that measures centre drift and range

**Triggers**
- Deadzone and hair trigger ("full at"), curves, and an adjustable click point
- Instant mode (0 or 100%) and rapid trigger, which re-fires without a full release

**Gyro** (Switch or DS4 mode)
- Gyro to right stick, left stick or mouse
- Active always, while held, toggled, or ratchet (off while held)
- Player, world or local space, plus tightening, smoothing, acceleration and an anti-deadzone
- Manual and automatic bias calibration
- Flick stick

**Macros**
- A plain-text step language (`tap B 40`, `wait 90`, `key F 30`, `stick R 0.5 -1 120` …)
- Run once, repeat while held, or toggle

**Profiles**
- Presets: Default, Call of Duty (BO6 / MW4 / Warzone), Delta Force, Gyro Aim, Racing, and Desktop mouse
- Switches profile automatically based on the game in front (`cod.exe`, wildcards allowed)
- Import and export profiles as JSON, and duplicate them
- Rumble passthrough with per-motor strength, and DS4-mode light colour

**Tools**
- Live controller view showing raw input next to processed output
- Stick circularity and drift tests with suggested deadzones, trigger range test, button press and switch-bounce (double-click fault) detector
- Input rate meter (about 1000/s wired or 2.4G, about 125/s on Bluetooth), battery and connection type
- Tray icon, a click-through overlay, start with Windows, and a low-battery warning
- HidHide one-click "hide the real controller" (stops double input)
- HID lab: lists the controller's HID interfaces and records raw reports, read-only (see `docs/PROTOCOL.md`)

## New in 1.7
- **Professional redesign** — calmer dark palette with one accent colour, grouped sidebar (Overview · Aim · Controller · Tools), a live status footer, and a responsive card grid so every page lines up at any window size.
- **Aim LB · fire RB** is the default layout for every profile.

## New in 2.0
- **Recoil trainer** — practise the pull-down yourself against kick patterns modelled on AR, SMG, LMG, battle rifle and marksman classes (Trainer page). Hilt never moves your aim in game.
- **Weapon-swap follow** — a tap of Y flips between your primary and secondary weapon presets, matching Warzone's swap (Sticks → Per-weapon sensitivity).
- **Your aim analysis** — the drills measure steadiness, overshoot, time to target and tracking lag, then suggest exact curve/speed/smoothing changes with one-click apply.
- **Input delay budget** — every millisecond between your thumb and the game, which ones Hilt adds, and one click to cut them (Pro Tuner → 5).
- **Session coach** — after each match, compares it with your best matches and names the settings that were different.

## New in 1.9 — Pro Tuner
- **Auto-calibrate** — measures both sticks (rest offset, noise, reach in every direction, per-axis length, circularity) and sets centre, the lowest safe deadzone, range and per-axis gain. Worn sticks get full turn speed back.
- **Curve editor** — drag 8 points to shape your right-stick curve, with your thumb drawn live on it; a separate **aiming curve** used only while LB is held.
- **A/B blind tuner** — 6 tracking rounds that secretly alternate your current profile with another (or your unapplied changes) and tell you, with a consistency check, which one you actually aim better with.
- **Warzone settings matcher** — the in-game values that pair with your Hilt profile (deadzones, curve, ADS multiplier, trigger flip…), flags settings that fight Hilt, and copies a checklist.
- Not included on purpose: anti-recoil, jitter/aim-assist exploits and anything that aims for you — they get accounts banned.

## New in 1.8
- **Auto-repair & background checks** — every 30 s Hilt checks that games can't see your real controller and that no other controller app has started, and warns you over the game. If a Windows/driver update un-hid your controller, Hilt fixes it at startup (one Windows prompt, never mid-match).
- **Settings search** (Ctrl+F) — find any setting by name or meaning and jump straight to it; every important slider has a plain-English explanation on hover.
- **Mini status widget** (Ctrl+Alt+M) — small always-on-top bar: connection, profile, battery, engine Hz, pad on/off. Clicking it never takes focus from the game.
- **Progress on the Reports page** — this week vs last week, a trend chart with a 5-session average, and per-profile averages for tracking, aim time, ADS length and shots per minute.
- Removed the Macros tab.

## New in 1.7.1
- **DualSense ready**: the one-click "hide the real controller" fix and the health check now cover DualSense / DualSense Edge (USB and Bluetooth), DualShock 4 and Switch Pro pads, not only X-input. Hilt's own virtual pads are never hidden.

## New in 1.6
- **Health check** on the Dashboard: drivers, controller reading, output loopback, hiding, conflicting controller apps and engine rate, each with its fix.
- **Self-test on every build** — GitHub opens every page of the real app before a build can ship.
- Errors never pop up over your game.

## New in 1.5

- **Per-weapon sensitivity:** AR, SMG, LMG, Marksman, Sniper and Shotgun presets, each with its own right-stick speed and curve. Switch them from the quick menu, with Ctrl+Alt+W, from a button or from the phone remote.
- **Haptic shot feedback:** a short buzz every time you fire, repeating at your weapon's fire rate while RT is held
- **Community profiles:** a gallery page (`docs/index.html`, served by GitHub Pages) plus browse and import inside Hilt, and a share flow that copies your code and opens the gallery file

## New in 1.4

- **Auto-update:** Hilt checks GitHub releases daily. Install from Setup → Updates and it restarts itself.
- **Installer** (`Hilt-setup.exe`): no admin needed, adds Start menu and desktop shortcuts, can start with Windows, and links to the ViGEmBus and HidHide downloads if they're missing
- **Aim trainer:** 30-second tracking and flick drills that use your real stick processing
- **Match reports:** automatic per-session stats (tracking while aiming, ADS count and length, shots), a trend chart and coaching tips
- **Sniper mode:** slower stick with a finer curve. Toggle it from the quick menu, with Ctrl+Alt+P, or from a button.
- **Drift watch:** learns where your sticks rest and warns you before drift reaches your deadzone
- **Hotkeys:** Ctrl+Alt+PgUp/PgDn switches profile. G, P, T, O, H and E toggle gyro, sniper mode, turbo, output, the window and the session.
- **Stream overlay:** an OBS browser source showing your inputs live with a transparent background
- **Backups:** automatic zip backups (point them at OneDrive for cloud), plus optional GitHub Gist backup with the token encrypted by Windows
- **Audio tab:** footstep EQ presets through Equalizer APO, switching automatically with each profile

## New in 1.3

- **New look:** dark design with violet-to-cyan saber accents, a sidebar with icons, toggle switches, glowing buttons, rounded menus, slim scrollbars, a dark title bar, glowing stick trails and status pills on the Dashboard
- **Aim page:**
  - one-click **competitive setup**, built for maximum aim assist and tracking
  - an aim-assist score ring
  - a live **tracking signal** showing how much of your aiming time the right stick is giving the game tracking input
  - a settings check
  - the full in-game settings list, with a copy button
- **"Competitive — Max aim assist" profile:**
  - 2% right-stick deadzone (TMR)
  - Linear curve in Hilt (the game's Dynamic curve does the shaping)
  - no smoothing delay
  - instant fire at 4% travel
  - full ADS at 40% LT travel
  - jump and crouch on the back buttons
- Tracking meter and aim-assist score in the core library, with tests

## New in 1.2

- **Apply button:** edits wait until you press Apply or Ctrl+S. Discard throws them away, and an optional "Apply instantly" mode sends every change straight to the controller. Undo now steps back through your Applies.
- **Aim-assist check (Sticks page):** flags anything in a profile that weakens CoD's aim assist or adds delay, including big right-stick deadzones, stacked curves, heavy smoothing, mouse gyro and flick stick. A "Tune for aim assist" button fixes them in one click.
- **Warzone (Saber Plus) profile**, plus one-click assignment to `cod.exe`
- New built-in presets now appear automatically after an update

## New in 1.1

- **Setup wizard** on first launch: checks drivers, controller mode and back buttons, and hides the real controller
- **Aim slowdown:** slower right stick while LT is held, blended smoothly
- **Stick ramp-up:** speed builds over a set time after the stick leaves centre
- **In-game quick menu:** hold Home and use the D-pad to change profile, gyro, slowdown, sensitivity, turbo, rumble or output, then release Home to close
- **Phone remote:** open a web page on your phone (same Wi-Fi, PIN protected) to switch profiles, toggle features, adjust sensitivity and check battery
- **Undo, "revert to when opened" and "what changed?"** for profile edits
- **Share codes** (`HILT1:…`) for trading profiles
- **Latency readout and back-button source check:** the Tester shows whether Windows sees the back buttons directly in the current mode
- **Record and compare:** record real stick movement and replay it through two profiles, shown side by side on a graph
- **More presets:** CoD + Gyro (aim-assist friendly), GameSir G7 SE, DualSense. Any controller SDL supports works, including DualSense gyro, touchpad and light bar, so Hilt covers what Controller Pro did
- **HID lab capture comparison**, a step toward decoding the Leadjoy onboard-settings protocol

## Quick start

1. Install **ViGEmBus**, which provides the virtual controller, and **HidHide**, which stops double input. Both are free and made by Nefarius.
2. Get Hilt one of two ways:
   - **From GitHub:** push this repo. The Actions workflow builds `Hilt-win-x64.zip`, and pushing a `v1.0.0` tag also makes a Release.
   - **On your PC:** in PowerShell, from the repo folder, run `Set-ExecutionPolicy -Scope Process Bypass; .\bootstrap.ps1 -Drivers -Run`
3. Follow **docs/SETUP.md**. It covers the controller mode, back-button keys in the Leadjoy app, HidHide, and Steam Input.

## Project layout

```
src/Hilt.Core       engine: sticks, triggers, gyro, mapping, macros, profiles, diagnostics (cross-platform, tested)
src/Hilt.Platform   Windows layer: SDL3 input, paddle-key hook, SendInput, HID probe, HidHide, runtime loop
src/Hilt.App        WPF app (code-only UI), ViGEm virtual pads, tray, overlay
src/Hilt.Tests      dependency-free test runner (dotnet run --project src/Hilt.Tests)
```

Requirements: Windows 10/11 x64. The build is self-contained, so you don't need to install .NET to run it.
