<p align="center">
  <img src="assets/screenshots/banner.png" alt="BaronFan – fan and RGB control software for Acer Predator Orion desktops" width="860">
</p>

<h1 align="center">BaronFan – Fan & RGB Control for Acer Predator Orion</h1>

<p align="center">
  <b>Free, open-source fan control and RGB lighting software for Acer Predator Orion gaming PCs.</b><br>
  A lightweight, unofficial alternative to the fan and lighting features of PredatorSense.
</p>

<p align="center">
  <a href="https://github.com/BaronLabsDev/BaronFan/releases/latest"><img src="https://img.shields.io/github/v/release/BaronLabsDev/BaronFan?label=Download&color=f5b428&style=for-the-badge" alt="Download BaronFan"></a>
  <a href="https://ko-fi.com/baronlabs"><img src="https://img.shields.io/badge/Ko--fi-Support%20BaronFan-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge" alt="Support BaronFan on Ko-fi"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&style=for-the-badge" alt="Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-blue?style=for-the-badge" alt="GPL-3.0 license"></a>
</p>

<p align="center">
  <a href="https://github.com/BaronLabsDev/BaronFan/releases/latest"><b>⬇ Download</b></a> ·
  <a href="#features">Features</a> ·
  <a href="#supported-models">Supported models</a> ·
  <a href="#installation">Installation</a> ·
  <a href="#faq">FAQ</a> ·
  <a href="#support-the-project">☕ Support</a> ·
  <a href="LIESMICH.md">🇩🇪 Deutsch</a>
</p>

---

## Why BaronFan?

Your **Acer Predator Orion fans are too loud**, ramp up and down all the time, or PredatorSense does not
give you a real **fan curve**? BaronFan lets you control the **CPU fan, front fan and rear fan** of your
Predator Orion directly – quiet when you work, cool when you game – and set the **RGB lighting** of the case,
all in one small app without bloat.

- 🔇 **Quiet PC** – tuned *Quiet*, *Balanced* and *Cool* profiles and a quiet mode that ignores short temperature spikes
- 📈 **Real fan curves** – drag the points with the mouse, or use a fixed speed or BIOS automatic
- 🌈 **RGB lighting** – entire case or individual zones, effects, brightness, live preview
- 🎮 **NVIDIA GPU fan** (experimental) – driver automatic, fixed speed or your own GPU fan curve
- 🛡️ **Safety first** – fans always go back to the BIOS on exit, sleep or crash
- 💸 **Free and open source** – no account, no ads, no telemetry

## Screenshots

<p align="center">
  <img src="assets/screenshots/fan-control.png" alt="BaronFan fan control on an Acer Predator Orion 3000 PO3-655 – CPU, front and rear fan curves with live RPM" width="860"><br>
  <sub>Fan control – CPU, front and rear fan with their own fan curves (live on a Predator Orion 3000 PO3-655)</sub>
</p>
<p align="center">
  <img src="assets/screenshots/monitor.png" alt="BaronFan hardware monitor – CPU and GPU temperature and fan speed history on an Acer Predator Orion" width="860"><br>
  <sub>Monitor – temperatures and fan speeds with history</sub>
</p>
<p align="center">
  <img src="assets/screenshots/gpu-fan-curve.png" alt="BaronFan NVIDIA GPU fan curve on an Acer Predator Orion" width="860"><br>
  <sub>NVIDIA GPU fan curve (experimental)</sub>
</p>
<p align="center">
  <img src="assets/screenshots/lighting.png" alt="BaronFan RGB lighting control for the Acer Predator Orion case – zones, effects and colours" width="860"><br>
  <sub>RGB lighting with live case preview</sub>
</p>

## Features

- **Fan control** – CPU fan, front fan and rear fan: fan curve (drag the points), fixed speed or BIOS automatic.
  Three tuned profiles (*Quiet*, *Balanced*, *Cool*) plus your own. Quiet mode keeps the speed steady instead of
  following every short temperature spike.
- **CPU cooler option** – original Acer cooler or an aftermarket tower cooler, with speed limits per fan.
- **GPU fan (experimental, off by default)** – NVIDIA graphics cards: driver automatic, fixed speed or fan curve.
- **RGB lighting** – entire case or individual zones (CPU fan, front fan, rear fan, light bar): colour, effect,
  brightness, speed, profiles and a live preview.
- **Monitor** – CPU/GPU temperatures and fan speeds (RPM) with history.
- **Device check** – detects the model and its interfaces (read-only) and shows what is supported.
- **English and German**, switchable in the app without a restart.
- Tray mode, autostart, a single self-installing EXE, diagnostics report without personal data.

## Supported models

| Device | Fans | Lighting | GPU fan | Monitor |
|---|---|---|---|---|
| Acer Predator Orion 3000 **PO3-655** | ✅ verified | ✅ | 🧪 | ✅ |
| Acer Predator Orion 3000 **PO3-630** | ✅ reported by users | ✅ | 🧪 | ✅ |
| Other Acer Predator Orion (Orion 3000 PO3, Orion 5000 PO5, Orion 7000 PO7, Orion X POX) | 🧪 opt-in | ✅ | 🧪 | ✅ |
| Other PCs | – | – | 🧪 | GPU only |

🧪 = experimental, must be enabled in the app first. On an untested Orion model, BaronFan unlocks fan control
only after a short, careful fan test.
GPU fan control currently works with NVIDIA cards only. AMD and Intel cards are detected but not controlled.

**You own a different Predator Orion model?** Please run the device check and send a report – see
[Help add new models](#help-add-new-models). Every report helps to support more models.

## Requirements

- Windows 10 or 11 (64-bit). .NET Framework 4.8 is already part of Windows.
- Administrator rights (asked once during installation).
- **PawnIO driver** – only for the CPU and case fans. Download from https://pawnio.eu
  or install it with `winget install namazso.PawnIO`. Lighting, monitor and GPU fan work without it.
- **GPU fan:** a current NVIDIA graphics driver.

## Installation

1. Download `BaronFan-…-win-x64.zip` from **[Releases](https://github.com/BaronLabsDev/BaronFan/releases/latest)** and extract it.
2. Start `BaronFan.exe`, choose the language and click **Install**.
3. For fan control install PawnIO (see above) – BaronFan tells you if it is missing.

Uninstall via *Settings › Apps* or `BaronFan.exe --uninstall` (`--purge` also deletes profiles and logs).
Settings, profiles and logs are stored in `C:\ProgramData\BaronFan`.

> **Smart App Control:** If Windows 11 blocks BaronFan, Smart App Control is turned on.
> Turn it off (*Windows Security › App & browser control*) to run this build.

## Safety

- On exit, sleep, sign-out, shutdown or a crash, the fans are handed back to the BIOS and the GPU fan to the graphics driver.
- Temperature limits and a sensor watchdog return all fans to the BIOS immediately.
- The original fan registers are backed up before the first write.
- GPU fan: never below 30 %, 100 % from 85 °C, unsupported graphics cards are never written to.
- Unknown fan chips are never written to.

Use at your own risk.

## FAQ

**How do I make my Acer Predator Orion quieter?**
Install BaronFan, open *Fans* and pick the *Quiet* profile – or drag the fan curve points down. Quiet mode
keeps the fans from spinning up on short load peaks.

**Is BaronFan a PredatorSense alternative?**
For fans and lighting, yes. BaronFan does not replace other PredatorSense features (e.g. overclocking).
You can keep PredatorSense installed, but don't let both control the fans at the same time.

**Can I control the fan speed of my Predator Orion with a fan curve?**
Yes – CPU, front and rear fan each get their own curve, fixed speed or BIOS automatic.

**Can I change the RGB lighting without PredatorSense?**
Yes – entire case or individual zones, with effects, brightness and profiles.

**Does it work on Orion 5000 / Orion 7000?**
Lighting and the monitor should work. Fan control is verified on the PO3-655; other Orion models can unlock it
with a short, careful fan test. Please [report your result](#help-add-new-models).

**Is it free?**
Yes. BaronFan is free and open source (GPL-3.0). If it helps you, you can [support it on Ko-fi](https://ko-fi.com/baronlabs).

## Help add new models

On an untested Predator model BaronFan offers a short, careful fan test.
*Settings › Device detection & compatibility › Report result to BaronLabs* opens a pre-filled GitHub issue
(no user or PC names). You see the text and submit it yourself – nothing is sent automatically.

Bugs and ideas: [open an issue](https://github.com/BaronLabsDev/BaronFan/issues).

## Support the project

BaronFan is free and made in my spare time. Donations pay for test hardware and time for new models.

<a href="https://ko-fi.com/baronlabs"><img src="https://ko-fi.com/img/githubbutton_sm.svg" alt="Support BaronFan on Ko-fi"></a>

Starring ⭐ the repository also helps other Predator Orion owners find BaronFan.

## Build from source

```powershell
.\Build.ps1 -Package
```

Uses only the .NET Framework 4.8 compiler built into Windows. The result is in `build\` and `release\`.

## License

GNU GPL v3.0 – see [LICENSE](LICENSE) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

"BaronFan", "BaronLabs" and the dog logo are trademarks of BaronLabs and are not covered by the GPL;
modified versions must use a different name and logo.
BaronFan is not affiliated with Acer Inc. Acer, Predator, Orion and PredatorSense are trademarks of Acer Inc.
