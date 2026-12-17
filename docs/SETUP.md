# Setting up the Saber Plus with Hilt

## 1. Drivers (one time)

| Driver | Why | Get it |
|---|---|---|
| ViGEmBus | Creates the virtual Xbox/DS4 controller that games see | github.com/nefarius/ViGEmBus/releases |
| HidHide | Hides the real Saber Plus from games so inputs don't double up | github.com/nefarius/HidHide/releases (reboot after) |

`bootstrap.ps1 -Drivers` tries to install both with winget. Hilt's **Setup** page shows whether each one is found.

## 2. Pick a controller mode

The Saber Plus can present itself as X-input, D-input, Switch or DS4, over cable, the R10 dongle or Bluetooth.

| Mode | Gyro reaches Hilt? | Back/top buttons | Use it when |
|---|---|---|---|
| **X-input** (default) | No | Through F13–F16 keys (step 3) | You don't need gyro. Most reliable. |
| **Switch** | **Yes, native 6-axis** | Through F13–F16 keys | You want gyro aim |
| **DS4** | Yes (simulated by the controller) | Through F13–F16 keys | Alternative to Switch, adds light colour control |
| D-input | No | Through keys | Hold **X + Home** while powering on. Rarely needed. |

For CoD and other shooters, use the **cable or the R10 dongle** (1000 Hz). Bluetooth runs at 125 Hz.

## 3. Back buttons and extra top buttons → F13–F16

Windows' X-input has no slots for extra buttons, so the controller can't send them as gamepad buttons. The workaround:

1. Open the **Leadjoy PC app** (Microsoft Store) with the controller connected.
2. Set the four extra buttons to keyboard keys:
   - Back left → **F13**
   - Back right → **F14**
   - Top left → **F15**
   - Top right → **F16**
   (No physical keyboard has these keys, so they never clash with anything.)
3. Save the change to the controller's onboard profile.
4. In Hilt, open **Setup → Back & extra buttons**. The defaults already match. If your Leadjoy app version only offers other keys, click **Learn** and press the button on the controller.

Hilt catches those keys, hides them from Windows, and turns them into real buttons (P1, P2, M1, M2) that you can map to anything on the **Buttons** page.

If the Leadjoy app can't assign keys to the back buttons in your firmware version, map them to a controller button there instead, such as A or B. Hilt can still remap that button per game.

## 4. Stop double input

1. Open **Setup** and click **Hide the real controller from games** (this needs HidHide), or add the controller in the HidHide app yourself and allow-list `Hilt.exe`.
2. **Steam:** right-click the game → Properties → Controller → **Disable Steam Input**. Otherwise Steam remaps Hilt's virtual pad a second time.
3. **Battle.net CoD / Warzone:** nothing extra is needed. The game sees one Xbox 360 controller.

## Apply button

Edits wait in the bar at the bottom of the window until you press **Apply** (or Ctrl+S); nothing reaches the controller before that. **Discard** throws the edits away. Tick **Apply instantly** if you'd rather have every change go live as you make it.

## 5. Recommended in-game settings for CoD (BO6 / MW4 / Warzone)

- Set the stick deadzone minimum to **0** for both sticks, and the trigger deadzones to **0**. Hilt handles all deadzones.
- Hilt's CoD preset already gives you:
  - Back L = Jump
  - Back R = Crouch/slide (hold for Ping)
  - Top L = Tactical sprint (L3)
  - Top R = Melee (R3)
  - Instant fire on RT and fast ADS on LT
- Use **Tester** to measure your sticks, then click **Apply suggested deadzones**.

### Warzone

1. Load the **Warzone (Saber Plus)** profile. Its Notes list the matching in-game settings.
2. On the Sticks page, under **Aim assist**, click **Use the Warzone profile for cod.exe**.
3. In game, set: sensitivity 1.60/1.60, ADS 1.00, ADS Focus 0.90, response curve **Dynamic**, ADS transition **Instant**, target aim assist and ADS aim assist **On**, motion sensor **Off**, deadzones left min 0 / max 80, right min 0 / max 99, triggers 0, vibration and trigger effect off.
4. Keep Hilt's right-stick curve **Linear**. The game's Dynamic curve is the only one that should apply, and the aim-assist check warns you if two curves stack.

## 6. Gyro aim quick recipe

1. Put the controller in **Switch mode** and restart Hilt, or replug.
2. Load the **Gyro Aim (mouse)** profile, or set Gyro → Output to *Right stick* in any profile.
3. Put the controller flat on a desk and click **Calibrate now**.
4. The defaults turn gyro on while LT is held (aim down sights). Tune *Stick: full at* (lower = faster) or *Mouse px per degree*.

## 7. In-game quick menu

1. Hold **Home** for about half a second.
2. A small panel appears over the game. Use D-pad up and down to pick a row, and left and right to change it.
3. Release **Home** to close the panel. While it's open, the game receives a neutral controller, so you won't move or shoot by accident.

## 8. Phone remote

1. Turn it on in Setup → Phone remote.
2. On your phone, connected to the same Wi-Fi, open the address shown and enter the PIN.
3. If Windows asks whether to let Hilt through the firewall, allow it on **Private networks**.

The remote can't be reached from outside your home network. After 5 wrong PINs it locks for a minute.

## Troubleshooting

- **Hilt sees the controller but the game doesn't respond:**
  1. Check the Dashboard says *Virtual pad: on*. If it doesn't, install ViGEmBus and restart Hilt.
  2. In Steam, disable Steam Input for the game.
  3. Click **Copy diagnostics** on the Dashboard and paste it to whoever is helping you.

- **"SDL3.dll is missing":** run `bootstrap.ps1`, or use the release zip, which includes it.
- **"Virtual pad unavailable":** ViGEmBus isn't installed.
- **The game shows two controllers or inputs double up:** do step 4.
- **The back buttons do nothing:** check step 3, then watch the Dashboard. Pressing a back button should light up *Back L* or *Back R*.
- **No gyro:** you're in X-input mode. Switch to Switch or DS4 mode.
- **Logs:** crashes are written to `%AppData%\Hilt\crash.log`. Profiles are in `%AppData%\Hilt\profiles`.
