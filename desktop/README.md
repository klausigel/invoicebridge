# InvoiceBridge 1.1.3 von KIG Software Solutions

## Setup.exe für Peter

Für die Installation genügt die einzelne Datei Setup.exe. Sie enthält die geprüfte MSI 1.1.3 mit dem freigegebenen Profil. Vertraulich behandeln. Start im eigenen Windows-Konto unter Windows 11 x64 mit integriertem .NET Framework 4.8 oder höher.

Sind alle drei x64-Laufzeitdateien mindestens auf Stand 14.40, startet der Installer die MSI offline. Andernfalls bietet er den direkten Download der von Microsoft signierten Visual-C++-Laufzeit 14.52.37025.0 an. Erst nach Klick auf „Herunterladen und installieren“ erfolgt der Abruf. Die Laufzeitinstallation kann Administratorrechte verlangen. Bei einer Neustartaufforderung Windows neu starten und danach Setup.exe noch einmal öffnen. Bei einem Abbruch oder einer abweichenden Prüfsumme startet die MSI nicht.

Lokaler Bau mit `python -B scripts/build-setup.py` aus dem Projektverzeichnis. Die Eingabe ist die unveränderte Kunden-MSI unter %LOCALAPPDATA%/KIG/InvoiceBridge-Paketbau/build/Hassfa113. Die Ausgabe landet in einem neuen privaten Unterordner Setup113. Kein Microsoft-Installer wird im Setup gespeichert. Lizenztext und Bootstrapper-Quellcode lassen sich über den Link im Setup-Fenster speichern. Die Quelltexte der Anwendung liegen im installierten Quellarchiv.

Bei jedem neuen Release die produktive MSI erneut prüfen und die Konstanten für Größe und SHA-256 im Launcher anpassen. Für Änderungen der Laufzeit den aktuellen offiziellen x64-Link von https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist verwenden, Microsoft-Signatur und Version prüfen und die unveränderliche Downloadadresse, Größe und Prüfsumme im Launcher aktualisieren. Die äußere EXE ist unsigniert. Die eingebetteten Prüfsummen allein beweisen nicht die Herkunft des Setups.

## Windows-Setup

Das neutrale Paket installiert „InvoiceBridge“ ohne Benutzerprofil. Die Pakete mit „TEST“ im Dateinamen enthalten synthetische Profile. Beide Varianten sind für Windows x64, das aktuelle Konto und den lokalen Standardbrowser vorgesehen.

Im Startmenü „InvoiceBridge - Haßfa TEST“ öffnen. Beim ersten Start legt die Testversion unter %LOCALAPPDATA%\KIG\InvoiceBridge-Hassfa-Test\config ein eigenes Profil an. Abweichende Daten sperren die Verarbeitung. Keine echten Belege verwenden. Der Pilot akzeptiert ausschließlich die synthetische Kopfzeile und Test-Steuernummer. Ziel ist standardmäßig %USERPROFILE%\InvoiceBridge-TEST\Ausgabe. Die Deinstallation belässt Profil und Ausgaben.

Für den lokalen Paketbau mit den vorhandenen Offline-Werkzeugen einen freien Ausgabeordner je Variante verwenden. Beispiel für den Testbuild aus dem Projektverzeichnis

```powershell
dotnet publish desktop/InvoiceBridge.Desktop.csproj -c Release -r win-x64 --self-contained true -p:IncludeLocalInvoiceConfig=false -p:DebugType=None -p:PilotTest=true -o artifacts/Windows113/Pilot113/publish
python scripts/package-desktop.py --pilot-test
```

Für das neutrale Paket PilotTest=false und Neutral113 verwenden und --pilot-test weglassen. WiX 5.0.2 wird in artifacts/Peter09/compiler erwartet. Pakete nur aus einem kontrollierten Arbeitsverzeichnis erstellen. Vor Weitergabe sind fachliche Freigabe, Lizenzprüfung und ein unabhängiger Installationstest erforderlich.

## Getrennte Variante „InvoiceBridge für Haßfa“

Die Kunden-MSI entsteht mit `python -B scripts/package-desktop.py --hassfa`. Das freigegebene Profil und die separat bestätigte Prüfsumme liegen ausschließlich unter %LOCALAPPDATA%/KIG/InvoiceBridge-Paketbau/Peter. Die Freigabe für die Abnahme allein genügt nicht. Das Setup enthält das lesbare Profil und darf nur dem vorgesehenen Empfänger zugänglich sein. Eine vorherige Abnahmefassung bleibt separat installiert.

Die MSI setzt Windows x64 mit Microsoft Visual C++ v14 x64 ab 14.40 voraus. Vor der Installation werden drei Dateien im 64-Bit-Systemverzeichnis geprüft. Der Paketbau lässt die Windows-Laufzeitdateien aus dem Temurin-Verzeichnis aus und kopiert keine VC-Laufzeit nach Ghostscript. Die beiden versionierten Regelarchive unter .tools/redistribution-sources sind vor dem Bau anhand der im Skript hinterlegten Hashwerte zu prüfen. Das Skript vergleicht sie außerdem mit den eingebetteten CII- und UBL-Regeln.

Die Variante verlangt einen separat überprüften sichtbaren Briefkopf. Der Vergleich nutzt das obere Sechstel des gerenderten RGB-Seitenbilds bei 150 dpi. Nur ein einheitlicher geprüfter Ausschnitt eignet sich als Referenz. Bei abweichendem oder leerem Briefkopf wird die Rechnung blockiert. Der Kontoinhaber muss in dieser Version dem Aussteller entsprechen. Vor Weitergabe alle vier Originale und Negativfälle am installierten Produkt prüfen.

`python -B scripts/package-desktop.py --hassfa-internal` erstellt die gemeinsame Paketmechanik mit ausschließlich synthetischen Daten in einem freien Ordner `artifacts/Windows113/HassfaInternal113`. Die Kennzeichnung INTERN TEST, das Installationsverzeichnis, die MSI-Upgrade-ID, das Profil und die Ausgaben sind getrennt. Das interne Muster wird beim Kompilieren über seine Prüfsumme festgelegt. Eine bereits vorhandene abweichende Benutzerkonfiguration blockiert den Export.

Browserprüfung im isolierten internen Testprofil mit installiertem Edge, Node und Playwright

```powershell
$env:INVOICEBRIDGE_TEST_EXE = "$env:LOCALAPPDATA\InvoiceBridge-Hassfa-Intern\InvoiceBridge.Desktop.exe"
node scripts/test-pilot.cjs --internal
```

Der lokale 50er-Test für die ursprüngliche TEST-Installation wird mit `node scripts/test-pilot.cjs --measure50` und dem Pfad zur EXE unter `InvoiceBridge-Hassfa-Test` ausgeführt. Er erzeugt 50 unterschiedliche Nummern im Arbeitsspeicher, prüft die Dateinamen und den Abschlussstatus und entfernt die temporären Testausgaben. Die Zeitmessung schließt die Browserbedienung ein und endet bei der nächsten Statusabfrage im Sekundentakt.

## Interne Abnahme mit Originalen

Das Paket mit dem Zusatz INTERN TEST weist Originale absichtlich ab. Es enthält einen synthetischen Briefkopf und ausschließlich Teststammdaten. Mit dem folgenden lokalen Vergleich werden alle vier Originale im Speicher gerendert. Es werden keine Bilder, Profilwerte oder Prüfsummen ausgegeben.

`python -B scripts/hassfa_acceptance.py C:\temp\InvoiceBridge`

Erst nach Klaus’ fachlicher Bestätigung den exakten Stand des lokalen Profils einschließlich Steuernummer, Kontoinhaber und Kontoverbindung für die Abnahme binden. Dazu den sichtbaren Kopf des ersten Originals und den unabhängig bestätigten Kontoinhaber verwenden. Bei abweichendem Kontoinhaber stoppen. Kein automatischer Rückgriff auf das allgemeine Benutzerprofil. Die privaten Dateien approved.json und freigabe.sha256 gehören ausschließlich unter %LOCALAPPDATA%\KIG\InvoiceBridge-Paketbau\Abnahme. Die Prüfsumme bindet die geprüften Bytes und ersetzt keine fachliche Bestätigung.

`python -B scripts/package-desktop.py --hassfa-acceptance` prüft die Freigabe, die vier Briefköpfe und Steuernummern und erstellt das eigene Paket außerhalb des Checkouts in einem neuen Ordner unter InvoiceBridge-Paketbau\build\HassfaAbnahme113. Die EXE enthält das lesbare Profil. Nur intern und lokal aufbewahren. Nicht weitergeben.

1. Im frischen Windows-Benutzerkonto die MSI öffnen und „InvoiceBridge für Haßfa - ABNAHME“ über das Startmenü starten. Keine weitere Einrichtung. Icon, Hersteller, Version, Ausgabeziel und Hinweis auf 50 Dateien kontrollieren.
2. Zuerst das Original mit der Endung 102249353 wählen. Vorschau, Daten und validierte Ausgabe in einem leeren lokalen Ordner prüfen.
3. Für den Viererstapel einen zweiten leeren Ordner verwenden. Alle vier Ergebnisse einschließlich XML, PDF/A, Bildvergleich, Kernbeträgen, Porto, Skonto und Unterzeilen prüfen. Originale und Ergebnisse aufbewahren.
4. Eine abweichende Ausstellerzeile bei gleichem Layout und gleicher Steuernummer in einem dritten leeren Ziel testen. Ablehnung am Briefkopf und null Ausgabedateien nachweisen. Nur Status und Anzahl dokumentieren.

## Neutrale Entwicklerfassung

Den lokalen 0.9-Build im Checkout über `desktop\bin\0.9\InvoiceBridge.Desktop.exe` starten. Die EXE öffnet den Standardbrowser auf einer freien lokalen Adresse. Ein API-Schlüssel ist nicht erforderlich. **Beenden** beendet den lokalen Prozess. Nach Schließen des Tabs endet der Prozess nach etwa drei Minuten ohne Kontakt.

## Einstellungen

Oben rechts lässt sich das vorhandene Haßfa-Profil vor der ersten Rechnung bearbeiten. **Ordner speichern** übernimmt einen vorhandenen lokalen Ordner, einen UNC-Pfad (\\Server\Freigabe\Ausgabe) oder ein verbundenes Netzlaufwerk. Bei Netzlaufwerken speichert die Anwendung den Freigabepfad. Sie nutzt die Windows-Anmeldung für die aktuelle und folgende Sitzungen. **Vorgabe einsetzen** trägt den Standardpfad ein. Erst **Ordner speichern** übernimmt die Änderung. Ist der gespeicherte Ordner nicht mehr verfügbar, bleibt der Export gesperrt, bis ein erreichbares Ziel angegeben wurde.

Die Versionsanzeige prüft die Anwesenheit der lokalen Prüfwerkzeuge. Die tatsächliche Validierung läuft bei jedem Export. Der Sitzungsverlauf zeigt die letzten 20 Exportversuche mit Uhrzeit und Stückzahlen. Er enthält keine Rechnungsnummern oder Bankdaten und wird beim Neuladen verworfen.

## Rechnung erstellen

1. Original-PDF ablegen oder auswählen. Unterstützt wird die einseitige Haßfa-Vorlage bis 1 MiB mit 19 % USt.
2. Vorschau, Positionen, Datum und Beträge vergleichen. Unterzeilen und zusätzliche Referenzen lassen sich aufklappen. Skonto bleibt Bestandteil der Zahlungsbedingungen. Bei der Werkstattposition die gedruckte Einheit mit der angezeigten Abrechnungseinheit vergleichen.
3. Das lokale Haßfa-Profil wird bei gleicher Steuernummer automatisch geladen. Unter **Aussteller und Zahlung** zeigt **Gespeicherte Stammdaten anzeigen** die Anschrift und Zahlungsdaten. **Stammdaten ändern** öffnet die vorbelegten Felder für Firma, Anschrift, IBAN und BIC. **Stammdaten speichern** aktualisiert das lokale Profil für die aktuelle und künftige Rechnungen. Die Steuernummer bleibt fest zugeordnet. Bereits exportierte PDFs bleiben unverändert. Firma und Kontoinhaber müssen übereinstimmen. Die IBAN-Prüfsumme bestätigt keine Kontoinhaberschaft. Bei Abweichungen nicht exportieren.
4. **ZUGFeRD-PDF speichern** schreibt die Datei als `<Originalname>-E.pdf` in den eingestellten Ordner. Die Vorgabe ist `%USERPROFILE%\InvoiceBridge\Ausgabe`. **Ordner öffnen** zeigt den Speicherort im Explorer. Über **Ändern** lässt sich der Speicherort auch für kommende Starts ändern. Bei gleicher Steuernummer werden die Ausstellerangaben wiederverwendet. **Neuer Vorgang** leert die Auswahl ohne Dateidialog.

Der Export wartet auf CII-Schema, EN 16931, Hybridprüfung, PDF/A-3b, XML-Rückvergleich und Bildvergleich. Vorhandene Dateien bleiben erhalten. Kein GiroCode. Die visuelle Prüfung verwendet den Vergleich der gesamten Seite mit 150 dpi und 0,5 % Pixeltoleranz. Kontrolliert wird außerdem die Lesbarkeit der Rechnungsnummer als Text. PDF/A-3b garantiert keine vollständige Unicode-Abbildung.

## Positionshinweis und Regressionstest

„Alternativ:“ als eigene Zeile am linken Rand direkt nach dem Lieferschein gehört zur unmittelbar folgenden ersten Position. Der Hinweis erscheint in der Vorschau und in der XML-Positionsbeschreibung. Die Artikelbezeichnung für den CSV-Abgleich bleibt unverändert. Unbekannte, doppelte oder verwaiste Hinweise sperren den Export.

Für den lokalen Test mit sieben CSV-Belegen kann INVOICEBRIDGE_TEST_CSV den Pfad zur separaten CSV enthalten. Mit INVOICEBRIDGE_TEST_ALTERNATIVE auf eine einpositionige Original-PDF mit diesem Hinweis prüft der Test zuerst deren Vorschau und Export. Originale und Stammdaten bleiben außerhalb des Projekts.

## CSV und PDF zusammen prüfen

Der PDF-Import für einzelne Originale und Stapel bleibt unabhängig von der CSV. Für die automatische Suche im Startbildschirm einen lokalen Ordner, eine Freigabe wie \\Server\Rechnungen oder ein Netzlaufwerk wählen. Die Suche braucht nur Leserechte. Netzlaufwerke werden als UNC-Pfad gespeichert. Die Verbindung wird erst bei Ordnerwahl und CSV-Import geprüft. Bei einer unvollständigen Suche wegen Zugriffsfehlern werden keine Treffer übernommen. Die Datei source.json neben output.json enthält ausschließlich diesen Pfad. Jede Suche liest die Rechnungsköpfe neu ein, einschließlich Unterordnern, ohne Verknüpfungen, bis zu 5.000 PDFs. Kein dauerhafter Rechnungsindex.

Erwartet wird ein UTF-8-Export mit Komma, zehn Feldern und je Rechnung einem A/I-Kopf, B-Positionen und einer C-Summenzeile. Doppelte Nummern, mehrere passende Originale und inhaltliche Konflikte sperren die jeweilige Rechnung. Maßgeblich für die Ausgabe ist das überprüfte PDF. Die CSV enthält Versandkosten im Netto und kann bei einer zweizeiligen Bestellung nur die erste Zeile enthalten. Bei einer halben Cent-Differenz der Positionssteuer sind beide Rundungsrichtungen zulässig. Die Gesamtsummen müssen exakt übereinstimmen.

Bei mehreren Lieferscheinen stehen die Referenzen und Leistungsdaten im Positionstext und als Rechnungsnotizen. Das späteste Leistungsdatum ist das Abschlussdatum. Ohne Lieferantennummer wird die verifizierte Steuernummer zusätzlich als Verkäuferkennung verwendet. Steuerbefreiungen sind gesperrt.

Lokaler Test mit sieben PDF-Originalen und einer CSV im selben Ordner über node scripts/test-csv.cjs <Ordner>. INVOICEBRIDGE_EXEMPT_SUFFIX lokal auf das eindeutige Dateinamenende des steuerbefreiten Belegs ohne Erweiterung setzen. Keine Echtdaten einchecken.

## Stapel verarbeiten

Mehrere PDFs gemeinsam auswählen oder ablegen. Pro Stapel sind bis zu 50 Dateien mit je maximal 1 MiB möglich. Die Nummer öffnet die Originalvorschau und die erkannten Daten. Gültige Rechnungen sind vorausgewählt. Bei Unklarheiten das Häkchen entfernen.

**Auswahl konvertieren** startet die Prüfung für bis zu zwei Rechnungen gleichzeitig. Jeder Beleg erhält ein eigenes Ergebnis. Identische Kopien werden übersprungen. Unterschiedliche Dateien mit gleicher Rechnungsnummer bleiben gesperrt. Vorhandene Zieldateien bleiben unverändert. Nach einem Fehler lassen sich die übrigen Ergebnisse weiterhin nutzen. Bei Verbindungsabbruch zuerst den Zielordner prüfen, da begonnene Exporte noch fertig werden können.

**Fehlerbericht anzeigen** listet betroffene Dateien und Gründe in der Oberfläche auf. **Nur Fehler wiederholen** startet ausschließlich fehlgeschlagene Exporte. Erfolgreiche, ausgeschlossene und nicht lesbare Dateien bleiben ausgenommen. Bei Namenskonflikten zuerst den Zielordner ändern. Der Fehlerbericht wird nicht auf der Festplatte gespeichert.

Unterstützt werden die Einheiten `Stck` und `ea` bei einer einzelnen Abrechnungseinheit. Mehrseitige Belege, Gutschriften, Stornorechnungen, gesonderte Rabatte und abweichende Steuersätze werden nicht unterstützt. Skonto bleibt als Zahlungsbedingung erhalten.

## Entwicklung

```powershell
dotnet build desktop\InvoiceBridge.Desktop.csproj -c Release -p:IncludeLocalInvoiceConfig=false
node scripts/test-hassfa-browser.cjs --negative
node scripts/test-hassfa-browser.cjs <Originalordner> --preset
node scripts/test-hassfa-browser.cjs <Originalordner> --preset --batch
```

Die Browsertests benötigen Edge und das Node-Modul Playwright. Der Negativtest erzeugt 50 synthetische PDFs in zehn Fehlergruppen. Für die Haßfa-Tests einen Ordner mit genau den vier Originalen verwenden. Für --batch die vier Rechnungsnummern lokal als INVOICEBRIDGE_TEST_NUMBERS setzen, durch Kommas getrennt. Zuerst den Beleg mit einer Position angeben, danach zwei mit jeweils zwei Positionen und zuletzt den mit zwei Positionen, Porto und Skonto. INVOICEBRIDGE_TEST_EXE ist optional für eine eigenständig lauffähige Installation. Profiländerungen und Exporte erfolgen dabei in temporären Testordnern.

Der lokale Start verwendet die .NET-10-Runtimes für Windows Desktop und ASP.NET Core sowie die Werkzeuge aus `.tools` im Checkout. Der Ausgabeordner allein ist keine portable Installation. Das Projekt nutzt die Stile und die Dateiauswahl von InvoiceBridge.Http. Der separate lokale Prozess lauscht ausschließlich auf 127.0.0.1. Die Mandantenanmeldung des regulären HTTP-Projekts bleibt bestehen.

Der Standardordner steht in `output.json` neben der Profilkonfiguration. Die lokalen Stammdaten stehen im Klartext unter `%LOCALAPPDATA%\KIG\InvoiceBridge\config\appsettings.json` im Objekt `Hassfa` mit `Name`, `Street`, `Zip`, `City`, `TaxId`, `Iban` und `Bic`. Diese Datei gehört weder ins Repository noch in die Auslieferung. Die Anwendung liest sie bei der Belegauswahl und kontrolliert sie vor dem Export. Abweichende Steuernummern und ungültige Profile sperren den Export. Fehlt die Datei, bleibt die manuelle Sitzungseingabe möglich. Temporäre Arbeitsdateien werden regulär auch im Fehlerfall entfernt. Nach einem Prozessabbruch können Dateien im Windows-Temp-Ordner verbleiben.
