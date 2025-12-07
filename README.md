# Balatro Save Transfer

This pared-down version of **balatro-mobile-maker** focuses solely on moving save files between your Steam install of *Balatro* (Windows) and the unofficial Android build (`com.unofficial.balatro`). No APK/IPA building or patching remains—just save syncing.

## Requirements
- Windows host with Balatro installed (Steam save folder is read from `%AppData%\Balatro`).
- Android device with USB debugging enabled and the Android build of Balatro installed.
- `platform-tools` (ADB). The tool can download and extract them automatically.

## Usage
1. Run `balatro-mobile-maker` (add `--verbose` for extra logging).
2. Choose a direction:
   - Steam → Android: push your PC saves onto the device.
   - Android → Steam: pull device saves back to the PC (you can auto-backup the current PC saves first).
3. When prompted, approve USB debugging on the device.

## Notes
- The tool cleans up downloaded platform tools if you choose that option at runtime.
- If a transfer fails, rerun with `--verbose` to see full ADB output.
