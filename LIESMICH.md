<p align="center">
  <img src="assets/screenshots/banner.png" alt="BaronFan – Lüftersteuerung und RGB-Software für Acer Predator Orion" width="860">
</p>

<h1 align="center">BaronFan – Lüfter- & RGB-Steuerung für Acer Predator Orion</h1>

<p align="center">
  <b>Kostenlose Open-Source-Software zur Lüftersteuerung und RGB-Beleuchtung für Acer-Predator-Orion-Gaming-PCs.</b><br>
  Eine schlanke, inoffizielle Alternative zu den Lüfter- und Beleuchtungsfunktionen von PredatorSense.
</p>

<p align="center">
  <a href="https://github.com/BaronLabsDev/BaronFan/releases/latest"><img src="https://img.shields.io/github/v/release/BaronLabsDev/BaronFan?label=Download&color=f5b428&style=for-the-badge" alt="BaronFan herunterladen"></a>
  <a href="https://ko-fi.com/baronlabs"><img src="https://img.shields.io/badge/Ko--fi-BaronFan%20unterst%C3%BCtzen-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge" alt="BaronFan auf Ko-fi unterstützen"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&style=for-the-badge" alt="Windows 10 und 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lizenz-GPL--3.0-blue?style=for-the-badge" alt="Lizenz GPL-3.0"></a>
</p>

<p align="center">
  <a href="https://github.com/BaronLabsDev/BaronFan/releases/latest"><b>⬇ Download</b></a> ·
  <a href="#funktionen">Funktionen</a> ·
  <a href="#unterstützte-geräte">Geräte</a> ·
  <a href="#installation">Installation</a> ·
  <a href="#häufige-fragen">FAQ</a> ·
  <a href="#projekt-unterstützen">☕ Unterstützen</a> ·
  <a href="README.md">🇬🇧 English</a>
</p>

---

## Warum BaronFan?

Die **Lüfter deines Acer Predator Orion sind zu laut**, drehen ständig hoch und runter, oder PredatorSense bietet
keine echte **Lüfterkurve**? Mit BaronFan steuerst du **CPU-Lüfter, Front- und Hecklüfter** deines Predator Orion
direkt – leise beim Arbeiten, kühl beim Zocken – und stellst die **RGB-Beleuchtung** des Gehäuses ein,
alles in einer kleinen App ohne Ballast.

- 🔇 **Leiser PC** – abgestimmte Profile *Leise*, *Ausgewogen* und *Kühl* und eine ruhige Regelung, die kurze Temperaturspitzen ignoriert
- 📈 **Echte Lüfterkurven** – Punkte mit der Maus ziehen, oder feste Drehzahl bzw. BIOS-Automatik
- 🌈 **RGB-Beleuchtung** – ganzes Gehäuse oder einzelne Zonen, Effekte, Helligkeit, Live-Vorschau
- 🎮 **NVIDIA-GPU-Lüfter** (experimentell) – Treiber-Automatik, feste Drehzahl oder eigene Kennlinie
- 🛡️ **Sicherheit zuerst** – beim Beenden, im Standby und nach einem Absturz übernimmt wieder das BIOS
- 💸 **Kostenlos und Open Source** – kein Konto, keine Werbung, keine Telemetrie

## Screenshots

<p align="center">
  <img src="assets/screenshots/fan-control.png" alt="BaronFan Lüftersteuerung auf einem Acer Predator Orion 3000 PO3-655 – Lüfterkurven für CPU-, Front- und Hecklüfter" width="860"><br>
  <sub>Lüftersteuerung – CPU-, Front- und Hecklüfter mit eigener Kennlinie (live auf einem Predator Orion 3000 PO3-655)</sub>
</p>
<p align="center">
  <img src="assets/screenshots/monitor-de.png" alt="BaronFan Monitor – Temperaturen und Lüfterdrehzahlen mit Verlauf auf einem Acer Predator Orion" width="860"><br>
  <sub>Monitor – Temperaturen und Drehzahlen mit Verlauf</sub>
</p>
<p align="center">
  <img src="assets/screenshots/gpu-fan-curve.png" alt="BaronFan NVIDIA-GPU-Lüfterkurve auf einem Acer Predator Orion" width="860"><br>
  <sub>NVIDIA-GPU-Lüfterkurve (experimentell)</sub>
</p>
<p align="center">
  <img src="assets/screenshots/lighting.png" alt="BaronFan RGB-Beleuchtung für das Acer-Predator-Orion-Gehäuse – Zonen, Effekte und Farben" width="860"><br>
  <sub>RGB-Beleuchtung mit Live-Vorschau des Gehäuses</sub>
</p>

## Funktionen

- **Lüftersteuerung** – CPU-, Front- und Hecklüfter: Kennlinie (Punkte mit der Maus ziehen), feste Drehzahl oder
  BIOS-Automatik. Drei abgestimmte Profile (*Leise*, *Ausgewogen*, *Kühl*) und eigene. Die ruhige Regelung hält
  die Drehzahl konstant, statt jeder kurzen Temperaturspitze zu folgen.
- **CPU-Kühler-Option** – Acer-Originalkühler oder nachgerüsteter Tower-Kühler, Drehzahlgrenzen je Lüfter.
- **GPU-Lüfter (experimentell, standardmäßig aus)** – NVIDIA-Grafikkarten: Treiber-Automatik, feste Drehzahl oder Kennlinie.
- **RGB-Beleuchtung** – gesamtes Gehäuse oder einzelne Zonen (CPU-Lüfter, Front, Heck, Lichtleiste): Farbe, Effekt,
  Helligkeit, Geschwindigkeit, Profile und Live-Vorschau.
- **Monitor** – CPU-/GPU-Temperaturen und Lüfterdrehzahlen (U/min) mit Verlauf.
- **Gerät prüfen** – erkennt Modell und Schnittstellen (nur lesend) und zeigt, was unterstützt wird.
- **Deutsch und Englisch**, in der App ohne Neustart umschaltbar.
- Tray-Modus, Autostart, eine einzige selbstinstallierende EXE, Diagnosebericht ohne persönliche Daten.

## Unterstützte Geräte

| Gerät | Lüfter | Beleuchtung | GPU-Lüfter | Monitor |
|---|---|---|---|---|
| Acer Predator Orion 3000 **PO3-655** | ✅ geprüft | ✅ | 🧪 | ✅ |
| Acer Predator Orion 3000 **PO3-630** | ✅ von Nutzern gemeldet | ✅ | 🧪 | ✅ |
| andere Acer Predator Orion (Orion 3000 PO3, Orion 5000 PO5, Orion 7000 PO7, Orion X POX) | 🧪 per Opt-in | ✅ | 🧪 | ✅ |
| andere PCs | – | – | 🧪 | nur GPU |

🧪 = experimentell, muss in der App erst eingeschaltet werden. Auf einem ungeprüften Orion-Modell schaltet
BaronFan die Lüftersteuerung erst nach einem kurzen, vorsichtigen Lüftertest frei.
Die GPU-Lüftersteuerung funktioniert derzeit nur mit NVIDIA-Karten. AMD- und Intel-Karten werden erkannt, aber nicht gesteuert.

**Du hast ein anderes Predator-Orion-Modell?** Bitte „Gerät prüfen“ ausführen und einen Bericht schicken – siehe
[Neue Modelle unterstützen](#neue-modelle-unterstützen). Jeder Bericht hilft.

## Voraussetzungen

- Windows 10 oder 11 (64-Bit). .NET Framework 4.8 ist bereits in Windows enthalten.
- Administratorrechte (einmalige Abfrage bei der Installation).
- **PawnIO-Treiber** – nur für CPU- und Gehäuselüfter. Download unter https://pawnio.eu
  oder Installation mit `winget install namazso.PawnIO`. Beleuchtung, Monitor und GPU-Lüfter funktionieren ohne.
- **GPU-Lüfter:** ein aktueller NVIDIA-Grafiktreiber.

## Installation

1. `BaronFan-…-win-x64.zip` unter **[Releases](https://github.com/BaronLabsDev/BaronFan/releases/latest)** herunterladen und entpacken.
2. `BaronFan.exe` starten, Sprache wählen und **Installieren** klicken.
3. Für die Lüftersteuerung PawnIO installieren (siehe oben) – BaronFan sagt dir, wenn es fehlt.

Deinstallieren über *Einstellungen › Apps* oder `BaronFan.exe --uninstall` (`--purge` löscht auch Profile und Logs).
Einstellungen, Profile und Logs liegen in `C:\ProgramData\BaronFan`.

> **Smart App Control:** Blockiert Windows 11 BaronFan, ist Smart App Control eingeschaltet.
> Schalte es aus (*Windows-Sicherheit › App- & Browsersteuerung*), um diese Version zu starten.

## Sicherheit

- Beim Beenden, im Standby, beim Abmelden, beim Herunterfahren und nach einem Absturz gehen die Lüfter an das BIOS zurück, der GPU-Lüfter an den Grafiktreiber.
- Temperaturgrenzen und ein Sensor-Wächter geben alle Lüfter sofort an das BIOS zurück.
- Die originalen Lüfterregister werden vor dem ersten Schreiben gesichert.
- GPU-Lüfter: nie unter 30 %, ab 85 °C 100 %, nicht unterstützte Grafikkarten werden nie beschrieben.
- Unbekannte Lüfter-Chips werden nie beschrieben.

Nutzung auf eigene Gefahr.

## Häufige Fragen

**Wie mache ich meinen Acer Predator Orion leiser?**
BaronFan installieren, *Lüfter* öffnen und das Profil *Leise* wählen – oder die Punkte der Lüfterkurve nach unten ziehen.
Die ruhige Regelung verhindert, dass die Lüfter bei kurzen Lastspitzen hochdrehen.

**Ist BaronFan eine Alternative zu PredatorSense?**
Für Lüfter und Beleuchtung ja. Andere PredatorSense-Funktionen (z. B. Übertakten) ersetzt BaronFan nicht.
PredatorSense darf installiert bleiben, aber es sollten nicht beide gleichzeitig die Lüfter steuern.

**Kann ich die Lüfterdrehzahl meines Predator Orion per Lüfterkurve steuern?**
Ja – CPU-, Front- und Hecklüfter bekommen jeweils eine eigene Kennlinie, feste Drehzahl oder BIOS-Automatik.

**Kann ich die RGB-Beleuchtung ohne PredatorSense ändern?**
Ja – ganzes Gehäuse oder einzelne Zonen, mit Effekten, Helligkeit und Profilen.

**Funktioniert es auf Orion 5000 / Orion 7000?**
Beleuchtung und Monitor sollten funktionieren. Die Lüftersteuerung ist auf dem PO3-655 geprüft; andere Orion-Modelle
können sie per kurzem, vorsichtigem Lüftertest freischalten. Bitte [Ergebnis melden](#neue-modelle-unterstützen).

**Ist es kostenlos?**
Ja. BaronFan ist kostenlos und Open Source (GPL-3.0). Wenn es dir hilft, kannst du es [auf Ko-fi unterstützen](https://ko-fi.com/baronlabs).

## Neue Modelle unterstützen

Auf einem ungeprüften Predator-Modell bietet BaronFan einen kurzen, vorsichtigen Lüftertest an.
*Einstellungen › Geräteerkennung & Kompatibilität › Ergebnis an BaronLabs melden* öffnet ein vorausgefülltes
GitHub-Issue (ohne Benutzer- oder PC-Namen). Du siehst den Text und schickst ihn selbst ab – es wird nichts automatisch gesendet.

Fehler und Ideen: [Issue öffnen](https://github.com/BaronLabsDev/BaronFan/issues).

## Projekt unterstützen

BaronFan ist kostenlos und entsteht in meiner Freizeit. Spenden finanzieren Testhardware und Zeit für neue Modelle.

<a href="https://ko-fi.com/baronlabs"><img src="https://ko-fi.com/img/githubbutton_sm.svg" alt="BaronFan auf Ko-fi unterstützen"></a>

Ein Stern ⭐ für das Repository hilft anderen Predator-Orion-Besitzern, BaronFan zu finden.

## Selbst bauen

```powershell
.\Build.ps1 -Package
```

Braucht nur den in Windows enthaltenen .NET-Framework-4.8-Compiler. Das Ergebnis liegt in `build\` und `release\`.

## Lizenz

GNU GPL v3.0 – siehe [LICENSE](LICENSE) und [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

„BaronFan“, „BaronLabs“ und das Hunde-Logo sind Kennzeichen von BaronLabs und nicht von der GPL erfasst;
veränderte Versionen müssen einen anderen Namen und ein anderes Logo tragen.
BaronFan ist ein inoffizielles Projekt ohne Verbindung zu Acer Inc. Acer, Predator, Orion und PredatorSense sind Marken der Acer Inc.
