# Reading the Saber Plus at the HID level (advanced)

Hilt works with whatever the controller sends. The settings stored on the controller itself (onboard profiles, RGB, polling rate, stick resolution, firmware) use Leadjoy's own private USB protocol. Only the official app speaks that protocol, and Leadjoy hasn't published it.

The **HID lab** page is a starting point if you want to dig in:

1. **List interfaces.** With the controller on cable or the R10 dongle, open HID lab → Refresh. Leadjoy devices are sorted to the top.
   - The gamepad interface uses usage page `0001`, usage `05`.
   - Vendor interfaces use usage page `FF00` or higher. These are where configuration traffic goes.
2. **Record input reports.** Select the gamepad interface → Capture 10 s, moving one control at a time. This shows which bytes are which stick, trigger and button in each mode. Logs are saved to `%AppData%\Hilt\hid-logs`.
3. **Read feature reports.** This only reads (GET_FEATURE). Some devices report their version or settings this way.
4. **See what the official app sends.** Install USBPcap and Wireshark, start a capture on the controller's USB bus, then change one setting at a time in the Leadjoy app (for example, RGB colour red → blue). The difference between captures shows the command format.

**Comparing captures (Hilt 1.1):** HID lab → Compare two captures lists every byte position that differs between capture A and capture B. Change one thing between the two captures so the difference points at that one thing.

If you send me matching pairs of captures, I can work out the command format. Each pair should be a USBPcap/Wireshark capture of the Leadjoy app changing one setting, plus a Hilt capture of the same moment. Once the format is known, Hilt can change RGB, polling rate and onboard profiles itself.

Hilt never writes to the controller. If you decode the protocol, keep in mind that sending malformed config packets to any controller can soft-brick it until it's re-flashed with the official updater. Test one change at a time.
