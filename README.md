# Akku-Saver

**Akku-Saver by Teufelchen666**

Kleines Windows-Tool, das die vom Hersteller vorgesehene **Ladegrenze des Laptop-Akkus** einstellt. Akku-Saver erkennt kompatible Schnittstellen automatisch und verwendet je nach Gerätefamilie den passenden BIOS-, EC- oder Herstellertreiber-Zugriff. Es gibt keine universelle Windows-Schnittstelle: Nicht jedes Laptop-Modell bietet eine programmierbare Ladegrenze.

![Akku-Saver Oberfläche](docs/screenshot.png)

Getestet wurde die Dell-Steuerung auf einem **Dell XPS 15 9570** mit Windows 11. Die weiteren Herstellerpfade sind implementiert, aber noch nicht auf echter entsprechender Hardware validiert.

## Unterstützte Gerätefamilien

| Hersteller / Gerätefamilie | Bedienung | Status |
|---|---|---|
| Dell mit `PrimaryBattChargeCfg`, `CustomChargeStart` und `CustomChargeStop` | Eigene Start- und Stoppgrenze sowie Dell-Modi | Auf Dell XPS 15 9570 getestet |
| Lenovo ThinkPad mit erreichbarem `IBMPmDrv`-Treiber | Eigene Start- und Stoppgrenze | Auf ThinkPad T480: Start 20 % / Stopp 80 % aktiv zurückgelesen und Persistenz über App-Neustarts bestätigt; tatsächlicher Ladestopp noch nicht beobachtet |
| Lenovo IdeaPad / Legion / Yoga / ThinkBook mit `EnergyDrv` | Lenovo-Erhaltungsmodus ein/aus (modellabhängige feste Grenze) | Implementiert, nicht auf echter Lenovo-Hardware getestet |
| Acer mit `root\wmi:BatteryControl` und unterstütztem Battery Health Mode | Firmware-Erhaltungsmodus ein/aus (modellabhängige feste Grenze) | Implementiert, nicht auf echter Acer-Hardware getestet |
| TERRA/WORTMANN 1517 mit erreichbarer Insyde-DCHU-DLL und gültiger FlexiCharger-Leseantwort | Eigene Start- und Stoppgrenze; jede Änderung wird zurückgelesen | Auf TERRA 1517 mit Start 80 % / Stopp 81 % getestet; Laden bei 79 % und Stopp bei 81 % bestätigt |
| TERRA/WORTMANN 1516 | Keine Änderung | Leseprobe auf dem getesteten 1516 lieferte keine bestätigten FlexiCharger-Schwellen |
| Andere Modelle (u. a. ausgewählte ASUS- und HP-Geräte) | Manuelle Warnungen; keine Hardwaresteuerung | Bei einzelnen Modellen könnten OEM-Ladeschnittstellen existieren. Diese sind in Akku-Saver noch nicht implementiert oder validiert; Verfügbarkeit hängt von Modell, Firmware und Treiber ab. |

Die Erkennung prüft neben dem Hersteller auch, ob die jeweilige Schnittstelle tatsächlich antwortet. Ein Herstellername allein reicht nicht aus. Bei nicht unterstützten Geräten schreibt die App **nichts an BIOS oder Akku**. Stattdessen kann der Nutzer einen manuellen Erinnerungsmodus aktivieren: Akku-Saver warnt beim Erreichen der eingestellten Werte, kann den Ladestrom aber nicht stoppen. Die Protokolle unterscheiden sich oft sogar zwischen Modellen desselben Herstellers.

## Verwendung

1. `AkkuSaver.exe` doppelklicken. Windows fragt nach Administratorrechten – **Ja** klicken, da BIOS- und Treiberschnittstellen erhöhte Rechte erfordern.
2. Auf Dell, unterstützten ThinkPads und einem TERRA-Modell, dessen FlexiCharger-Leseprobe gültige Werte bestätigt, die Start- und Stoppgrenze einstellen und **Ladegrenze übernehmen** klicken.
3. Bei Lenovo-Geräten mit Erhaltungsmodus oder kompatiblen Acer-Geräten den Erhaltungsmodus aktivieren. Die Prozentgrenze ist dort von der Herstellerfirmware vorgegeben und nicht frei wählbar.
4. **Normales Laden** bzw. **Standard (100 %)** hebt die jeweilige Grenze auf.
5. Wenn keine Hardware-Schnittstelle bestätigt wird, kannst du im manuellen Erinnerungsmodus Start/Stoppwerte wählen und **Erinnerungen starten** klicken. Akku-Saver muss dafür geöffnet bleiben (minimieren ist möglich). Bei einer Warnung musst du das Netzteil selbst trennen bzw. anschließen.

Die App liest den Zustand nach einer Änderung erneut aus der Hersteller-Schnittstelle. Ein erfolgreicher Klick allein gilt nicht als Bestätigung. Je nach Hersteller wird die Einstellung in der Firmware, im Embedded Controller oder durch einen Herstellertreiber verwaltet. Die Hinweiszeile in der Oberfläche benennt die jeweilige Persistenz-Einschränkung.

## Voraussetzungen und Grenzen

- Windows 10/11 (x64), .NET Framework 4.x (Bestandteil von Windows).
- Administratorrechte (UAC-Abfrage beim Start).
- Ein Gerät aus einer unterstützten Familie **und** eine passende, vom Gerät bereitgestellte Firmware-/Treiberschnittstelle.
- Acer-Unterstützung ist noch nicht auf physischer Hardware dieses Projekts getestet. Auf dem ThinkPad T480 wurden Start 20 %, Stopp 80 %, aktiver Status und Persistenz über App-Neustarts bestätigt; der tatsächliche Ladestopp ist noch nicht beobachtet. Auf dem TERRA 1517 wurden Start 80 %, Stopp 81 %, Laden bei 79 % und der Ladestopp bei 81 % bestätigt; die Werte bleiben über App-Neustarts erhalten. Der Pfad benötigt die vom offiziellen Control Center installierte `InsydeDCHU.dll`. Das getestete TERRA 1516 lieferte keine gültigen Schwellen und bleibt gesperrt.
- Ein Laptop, dessen Hersteller keine programmierbare Ladegrenze anbietet, kann durch die App nicht nachträglich eine erhalten. Akku-Saver verwendet keine unsicheren generischen Schreibversuche.
- Manuelle Erinnerungen sind reine Softwarewarnungen: Akku-Saver muss geöffnet bleiben (minimiert genügt) und darf nicht beendet werden. Bei Energiesparmodus/Ruhezustand wird nicht überwacht; zum tatsächlichen Stoppen musst du das Netzteil selbst abziehen.
- **ASUS/HP:** Bei ausgewählten Modellen können herstellerspezifische Ladefunktionen vorhanden sein, sie sind in Akku-Saver aber noch nicht implementiert oder auf Hardware geprüft. HP-Verbrauchermodelle, die nur ein vorübergehendes Lade-Inhibit anbieten, würden zusätzlich einen dauerhaft laufenden Hintergrundprozess benötigen; auch dieser Pfad ist nicht implementiert.

> **Wichtig:** BIOS-Updates, Treiberänderungen oder ein CMOS-Reset können Einstellungen zurücksetzen. Manche Herstellerschnittstellen benötigen zusätzlich die vom Hersteller gelieferte Energieverwaltungssoftware bzw. den passenden Treiber.

## Dell: technische Details

Das Dell-Steuerungsmodul nutzt `root\dcim\sysman\biosattributes`, Klasse `BIOSAttributeInterface`:

| BIOS-Attribut | Bedeutung | Auf dem XPS 15 9570 bestätigter Bereich |
|---|---|---|
| `PrimaryBattChargeCfg` | Lademodus (`Adaptive`, `Standard`, `PrimAcUse`, `Custom`) | BIOS-vorgegeben |
| `CustomChargeStart` | „Wieder laden ab“ | 50–95 % |
| `CustomChargeStop` | „Laden stoppen bei“ | 55–100 % |

Diese Bereiche sind feste Vorgaben des BIOS. Das Tool kann sie nicht erweitern. Der Startwert muss mindestens fünf Prozentpunkte unter dem Stoppwert liegen. Beim Übernehmen wird der benutzerdefinierte Modus aktiviert, die Werte werden in einer gültigen Reihenfolge geschrieben und anschließend zurückgelesen. Schlägt etwas fehl, versucht das Tool, den vorherigen BIOS-Zustand wiederherzustellen.

Weitere Dell-Modi, die im Feld „Im BIOS aktiv“ erscheinen können:

- **Benutzerdefiniert** (`Custom`): eigene Start-/Stoppwerte.
- **Standard** (`Standard`): lädt bis 100 %.
- **Primarily AC Use** (`PrimAcUse`): Dell-Modus für überwiegenden Netzbetrieb (auf dem Testgerät etwa 80 %).
- **Adaptiv** (`Adaptive`): Dell passt die Grenze automatisch an.

## Projektdateien

| Datei | Zweck |
|---|---|
| `AkkuSaver.exe` | Fertiges Programm; benötigt nur .NET Framework 4.x |
| `build.ps1` | Baut die EXE mit dem in Windows enthaltenen C#-Compiler |
| `src/AkkuSaver.cs` | Dell-Oberfläche und Anwendungseinstieg |
| `src/UniversalMainForm.cs` | Oberfläche für weitere Hersteller und Geräte mit festem Lademodus |
| `src/UniversalChargeControllers.cs` | Geräteerkennung sowie Lenovo- und Acer-Steuerungen |
| `src/ClevoDchuChargeController.cs` | Strikte TERRA/Clevo-DCHU-Leseprobe und FlexiCharger mit Rückleseprüfung |
| `src/DellChargeController.cs` | Dell-BIOS-Zugriff, Prüfung und Rollback |
| `src/ChargeContracts.cs` | Gemeinsame Schnittstelle und Zustandsmodell |
| `src/app.manifest` | Administratorrechte, DPI-Awareness und Windows-Kompatibilität |
| `src/AkkuSaver.ico` | Programm-Icon |
| `docs/screenshot.png` | Screenshot der Dell-Oberfläche |

## Selbst bauen

Voraussetzung ist ein Windows-PC mit .NET Framework 4.x:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

Das Skript kompiliert die Quellen mit `csc.exe` zu `AkkuSaver.exe` (einschließlich Icon und Manifest). Fehlt `src\AkkuSaver.ico`, wird es über `tools\make-icon.ps1` erzeugt.

## Fehlerbehebung

| Meldung / Verhalten | Mögliche Ursache |
|---|---|
| „Für dieses Gerät wurde keine unterstützte Hersteller-Schnittstelle gefunden“ | Modell bietet keine passende Schnittstelle oder der benötigte Herstellertreiber fehlt. Bei TERRA/WORTMANN bitte Modell und BIOS-Version melden. |
| Lenovo-Treiber nicht erreichbar | Passende Lenovo-Energieverwaltungs-/Vantage-Komponenten und Gerätekompatibilität prüfen. Nicht jedes Lenovo-Modell besitzt `IBMPmDrv` oder `EnergyDrv`. |
| Acer BatteryControl nicht verfügbar | Das konkrete Acer-Modell oder dessen Firmware unterstützt Battery Health Mode möglicherweise nicht. |
| Dell-BIOS lehnt einen Wert ab | BIOS-Bereiche beachten; ein BIOS-Administratorpasswort kann Änderungen verhindern. |
| Änderung scheint nicht sofort zu wirken | Embedded Controller bzw. Firmware können den sichtbaren Ladezustand verzögert aktualisieren. Maßgeblich ist der zurückgelesene Status. |

## Lizenz

Akku-Saver steht unter der [MIT-Lizenz](LICENSE).
