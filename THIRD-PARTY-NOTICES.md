# Third-party notices / Fremdsoftware

## Bundled / enthalten

### LibreHardwareMonitorLib 0.9.6
- File: `LibreHardwareMonitorLib.dll` (used only for its PawnIO LPC access, loaded at runtime)
- License: Mozilla Public License 2.0 – https://mozilla.org/MPL/2.0/
- Source code: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor
  (build `0.9.6+70479eda0c94973514bfaa66b3cbd7a9c1af9993`, i.e. commit `70479eda0c94973514bfaa66b3cbd7a9c1af9993`)
- The binary is unmodified and carries the Authenticode signature of its builder (Rémi Mercier, author of
  FanControl and LibreHardwareMonitor contributor). The signature lets it load on systems with Smart App Control.

## Not bundled / nicht enthalten

### PawnIO
- Signed kernel driver required for fan control. Install it from https://pawnio.eu – BaronFan does not ship it.

## Interoperability information / Schnittstellen-Informationen

No code from the following projects is included. They were used as documentation of the Acer WMI
lighting protocol (facts only); BaronFan's implementation is independent:
- acer-lights – https://github.com/Cametendo/acer-lights (GPL-2.0-or-later)
- orion-unchained – https://github.com/s0t0h/orion-unchained (GPL-2.0-or-later)

Effect lists and zone layouts per model correspond to the behaviour of Acer PredatorSense v4.
No Acer files are included.
