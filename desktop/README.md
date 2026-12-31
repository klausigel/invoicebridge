# InvoiceBridge 1.4.1 von KIG Software Solutions

## Korrekturen · 1.4.1

KIG-Rechnungen mit verkürzter Anschrift und explizitem Leistungsdatum werden unterstützt. Die Übernahme des Entwicklungsprofils bleibt ein separater lokaler Vorgang. WiX übernimmt die Sprachinformation der mitgelieferten Schriftdatei ohne Vorgabe.

## Rechnungseingang · 1.4

Unter „Ansehen & prüfen“ eine oder bis zu 50 Dateien auswählen. Die Anwendung prüft jede Datei einzeln. Ein Lesefehler hält den restlichen Stapel nicht auf. Die Auswahl und Prüfberichte bleiben nur in der aktuellen Ansicht erhalten. „Neuer Vorgang“ leert sie. Ein Abbruch wartet das laufende Dokument ab und verwirft die Ergebnisse.

Die Übersicht summiert positive Zahlbeträge regulärer Rechnungen (Typ 380) je Währung vor Skonto. Gutschriften, ungeprüfte oder fehlerhafte Belege und Konflikte bleiben außerhalb der Auswahl. Beim Wechsel zur Detailansicht und zurück bleiben Sortierung und Auswahl erhalten. Die Einzelansicht bietet Kopieraktionen für eindeutige Zahlungsfelder. Kopierte Werte können im Zwischenablageverlauf des Betriebssystems verbleiben.

Die Dublettenprüfung vergleicht Rechnungsnummer und Lieferantenname oder USt-ID innerhalb des Stapels. Unterschiedliche Konten beim selben Lieferanten sowie abweichende Kontoinhaber oder BIC zur selben IBAN erfordern eine manuelle Prüfung. Für deutsche und niederländische IBAN nutzt die Anwendung zusätzlich die bestehende Format- und Prüfsummenprüfung. Die Anwendung kennt weder frühere Zahlungen noch verifizierte Konten der Lieferanten.

Für vollständig strukturierte EUR-Skontostaffeln wie `#SKONTO#TAGE=7#PROZENT=2.00#` berechnet die Anwendung Kalendertage ab Rechnungsdatum und die mögliche Ersparnis auf den Bruttobetrag oder den expliziten BASISBETRAG. Der Betrag wird auf Cent gerundet. Bei Vorauszahlungen, abweichendem Zahlbetrag, Freitext oder uneindeutigen Staffeln erfolgt keine Berechnung. Die nächste nutzbare Stufe erscheint in der Übersicht, alle Stufen im Detail. Vor einer Zahlung sind die Bedingungen am Original zu prüfen.

Bei Mehrfachauswahl verwendet die Anwendung für die XML-Prüfungen einen gemeinsamen Java-Prozess pro Stapel. Für jede Datei erzeugt sie eine neue Mustang-Prüfinstanz. Rechnungsdaten und Prüfberichte werden nicht für andere Belege wiederverwendet. Bei Abschluss oder Abbruch endet der Prozess. Einzelbelege, PDF-Einbettung, PDF/A und Export behalten den bisherigen Prüfweg.

Der lokale Build kompiliert `InvoiceBatch.java` mit einem über PATH erreichbaren JDK ab 21 und der lokalen Mustang-JAR. Ohne passenden Compiler bleibt beim frischen Build die Einzelprüfung pro Datei verfügbar. Auf dem Zielrechner genügt die mitgelieferte Java-Laufzeit. Für einen optimierten Installer vor dem Paketbau `InvoiceBatch.class` im Publish-Verzeichnis prüfen.

`node scripts/benchmark-inbox.cjs` misst den Weg von der Dateiauswahl bis zur fertigen Übersicht mit 50 unterschiedlichen synthetischen UBL-Rechnungen. Danach werden Belegnummern, Einzelstatus, Summe und die Prüfsumme der angezeigten Protokolle kontrolliert. Für Vergleiche INVOICEBRIDGE_TEST_EXE jeweils auf den zu prüfenden Release-Build setzen und ohne parallele Tests messen. `node scripts/test-xrechnung-suite.cjs <Standardordner> --batch` prüft zusätzlich die Referenzfälle mit Mehrfachauswahl.

Regressionstests mit `node scripts/test-inbox-rules.cjs` und nach dem Release-Build mit `node scripts/test-inbox.cjs` (Playwright und Edge). Optional zwei Hybrid-PDFs als Argumente mitgeben. Mit INBOX_FULL=1 werden zusätzlich 50 synthetische Rechnungen geprüft.

## E-Rechnungen ansehen und prüfen · seit 1.3

Der zweite Arbeitsbereich liest jede Datei über die lokale Desktop-Sitzung, unabhängig von Stammdaten und Ausgabeordner. Die XML-Ansicht unterstützt CII sowie UBL Invoice und CreditNote. PDF/XML bis 10/1 MiB, höchstens eine eindeutige XML-Datei im PDF. Die PDF-Vorschau rendert seitenweise, ohne PDF-Skripte oder externe Links im Browser auszuführen.

Der Prüfstatus steht direkt unter dem Zahlbetrag. „Zum Prüfprotokoll“ öffnet die Details unter der Rechnung. Gleichlautende Hinweise werden einmal mit den zugehörigen Prüfungen gezeigt. Die Einzelstatus und Regelkennungen bleiben erhalten.

Mustang 2.26.0 prüft Struktur und Regeln des erkannten Rechnungsprofils. Bei einem Hybridbeleg werden außerdem die PDF-Einbettung mit Mustang und PDF/A-3b mit veraPDF geprüft. Ergebnisse, Hinweise und technische Ausfälle werden getrennt angezeigt. Keine Echtheitsprüfung, keine automatische Inhaltsgleichheit von Bild und XML, keine KoSIT-Abnahme. Bei fehlenden Werkzeugen gibt es keine positive Prüfung. Der XML-Download verwendet die unveränderten Bytes des Anhangs.

Der optionale GiroCode ist auf technisch bestandene EUR-Rechnungen mit eindeutigem Überweisungskonto (DE/NL), Kontoinhaber, positivem Zahlbetrag und expliziter Zahlungsreferenz beschränkt. Keine Ergänzung aus dem eigenen Profil, keine Änderung der PDF, kein Zahlungsauftrag.

Browserprüfung nach Release-Build mit `node scripts/test-viewer.cjs <Hybrid-PDF-mit-SEPA-Referenz> <weiteres-Hybrid-PDF> [normale-PDF]`. Die synthetische UBL-Rechnung ist im Test enthalten.

## Rechnungserstellung

Die neutrale Anwendung erkennt bei jedem PDF das einseitige BEOSYS-Layout 01 oder die KIG-Vorlage mit einer bepreisten Position und optionalen Beschreibungszeilen (jeweils 19 % Umsatzsteuer). Unbekannte oder mehrdeutige Layouts werden abgewiesen. Die Erkennung wechselt keine Firmendaten. Der CSV-Import ist ausschließlich für BEOSYS vorgesehen.

- Die webbasierte Desktop-Oberfläche, Dateisuche, Stapel, Rechnungsmodell und Export sind gemeinsam.
- `Profiles/InvoiceProfile.cs` definiert PDF-Erkennung, Nummernsuche, CSV-Import, Datenabgleich und die zusätzliche Ausstellerprüfung.
- `Profiles/Beosys` enthält die Positions- und Summenregeln, das Spaltenlayout, die Einheiten und den A/B/C-Abgleich.
- `Profiles/Kig` verwendet den gemeinsamen KIG-Leser und XML-Export. Die gespeicherten Firmendaten müssen zum sichtbaren Aussteller und Bankblock passen. Die gedruckte Referenz bleibt erhalten. Unter `Company.Accounts` stehen die Konten desselben Inhabers mit optionaler Bezeichnung und genau einem Standardkonto. Die bisherigen Felder `Iban/Bic` und `SecondIban/SecondBic` werden beim Laden abgebildet und erst beim nächsten Speichern der Firmendaten ersetzt. Alte Versionen können die neue Liste nicht lesen. Die personalisierte Ausgabe behält ihr festes Profil. Die Vorschau zeigt je Beleg die gedruckte, geprüfte Bankverbindung. Mehrere vollständige KIG-Rechnungen in einer PDF werden seitenweise getrennt, bildlich mit dem Original verglichen und zusammen eingelesen. Jede Seite benötigt eine eigene Nummer. Der Stapel ist auf 50 Rechnungen beschränkt. Die lokalen Browserprüfungen verwenden eine temporäre Kopie des Entwicklungsprofils.
- `Profiles/Hassfa` ergänzt das BEOSYS-Format um das freigegebene Firmenprofil und die Bildprüfung des Briefkopfs. Die neutrale Fassung prüft die Steuernummer gegen gespeicherte Firmendaten, hat aber keinen freigegebenen Vergleichsbriefkopf.
- `Profiles/DesktopEdition.cs` begrenzt die verfügbaren Profile beim Bau. Nur die neutrale Fassung erkennt das Layout automatisch. Bei einem Fehler wird kein anderes Profil ausprobiert.

Die KIG-Erkennung prüft Rechnungsnummer, Positionskopf und Summen gemeinsam. Bei dreizeiliger Anschrift darf der Rechnungsblock genau eine Vorlagenzeile höher stehen. Ein eindeutiger Zusatz „; Leistungsdatum: TT.MM.JJJJ“ am Ende der Artikelbeschreibung bleibt im Text und wird als Leistungsdatum im XML geprüft. Ohne den Zusatz wird kein Datum abgeleitet. Unklare Datums- und Zahlungsangaben bleiben gesperrt.

Neue neutrale Stammdaten verwenden den Schlüssel `Company`. Vorhandene neutrale Dateien aus 1.1 mit dem Schlüssel `Hassfa` bleiben lesbar und behalten ihn beim Bearbeiten. Mehrdeutige Einträge sperren die Verarbeitung. Die Kundenfassung verwendet weiterhin ihre eigenen geprüften Daten in einem separaten Profilordner.

## Lokale Übernahme eines KIG-Entwicklungsprofils

Die Installation verwendet unter %LOCALAPPDATA%\KIG den Ordner InvoiceBridge\config. Das Visual-Studio-Profil „Entwicklung“ setzt INVOICEBRIDGE_LAUNCH_MODE=Development und verwendet InvoiceBridge-Dev\config. Die Installation übernimmt keine Entwicklungseinstellungen.

Im Checkout mit PowerShell 7.6 oder neuer und dem neu gebauten neutralen Release prüfen:

    .\scripts\Use-KigProfile.ps1 -ReferencePdf <Pfad-zur-eigenen-KIG-Originalrechnung>

Ohne Schalter erfolgt nur die Prüfung. Sie validiert die hinterlegten Konten und gleicht die Originalrechnung mit dem Entwicklungsprofil ab. Vor einem Wechsel beide Firmen und alle Konten in den Einstellungen fachlich prüfen und alle Instanzen schließen. Nur nach Freigabe den gleichen Aufruf mit -Activate wiederholen. Existiert ein anderes Profil, ist zusätzlich -ArchiveCurrent erforderlich. Das Werkzeug bewahrt den bisherigen Ordner als config-backup-<Kennung> und aktiviert eine unabhängige Kopie der geprüften Firmendaten. Ausgabe- und CSV-Ordner danach neu wählen. Die Sicherung enthält vertrauliche Stammdaten und bleibt lokal. Zur Rückkehr bei geschlossener Anwendung den neuen config-Ordner separat sichern und den ursprünglichen Sicherungsordner wieder in config umbenennen. Keine Ordner zusammenführen.

Die Übernahme ändert keine Programmdateien. Für die neuen Layouts ist der korrigierte Build erforderlich.

## Separates Kunden-Setup

Die ausgelieferte Haßfa-Fassung 1.1.3 wird auf `release/1.1` gewartet. Die 1.4 auf `main` hat keine freigegebene Kunden-MSI. Bis zur separaten Abnahme bleibt die Bindung in `Setup.cs` leer und der Launcher-Bau gesperrt.


Nach Freigabe enthält die einzelne Datei Setup.exe die geprüfte Kunden-MSI mit dem freigegebenen Profil. Vertraulich behandeln. Start im eigenen Windows-Konto unter Windows 11 x64 mit integriertem .NET Framework 4.8 oder höher.

Sind alle drei x64-Laufzeitdateien mindestens auf Stand 14.40, startet der Installer die MSI offline. Andernfalls bietet er den direkten Download der von Microsoft signierten Visual-C++-Laufzeit 14.52.37025.0 an. Erst nach Klick auf „Herunterladen und installieren“ erfolgt der Abruf. Die Laufzeitinstallation kann Administratorrechte verlangen. Bei einer Neustartaufforderung Windows neu starten und danach Setup.exe noch einmal öffnen. Bei einem Abbruch oder einer abweichenden Prüfsumme startet die MSI nicht.

Lokaler Bau mit `python -B scripts/build-setup.py` aus dem Projektverzeichnis. Die Eingabe ist die unveränderte Kunden-MSI unter %LOCALAPPDATA%/KIG/InvoiceBridge-Paketbau/build/Hassfa141. Die Ausgabe landet in einem neuen privaten Unterordner Setup141. Kein Microsoft-Installer wird im Setup gespeichert. Lizenztext und Bootstrapper-Quellcode lassen sich über den Link im Setup-Fenster speichern. Die Quelltexte der Anwendung liegen im installierten Quellarchiv.

Bei jedem neuen Release die produktive MSI erneut prüfen und die Konstanten für Größe und SHA-256 im Launcher anpassen. Für Änderungen der Laufzeit den aktuellen offiziellen x64-Link von https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist verwenden, Microsoft-Signatur und Version prüfen und die unveränderliche Downloadadresse, Größe und Prüfsumme im Launcher aktualisieren. Die äußere EXE ist unsigniert. Die eingebetteten Prüfsummen allein beweisen nicht die Herkunft des Setups.

## Windows-Setup

Das neutrale Paket installiert „InvoiceBridge“ ohne Benutzerprofil. Die Pakete mit „TEST“ im Dateinamen enthalten synthetische Profile. Beide Varianten sind für Windows x64, das aktuelle Konto und den lokalen Standardbrowser vorgesehen.

Im Startmenü „InvoiceBridge - Haßfa TEST“ öffnen. Beim ersten Start legt die Testversion unter %LOCALAPPDATA%\KIG\InvoiceBridge-Hassfa-Test\config ein eigenes Profil an. Abweichende Daten sperren die Verarbeitung. Keine echten Belege verwenden. Der Pilot akzeptiert ausschließlich die synthetische Kopfzeile und Test-Steuernummer. Ziel ist standardmäßig %USERPROFILE%\InvoiceBridge-TEST\Ausgabe. Die Deinstallation belässt Profil und Ausgaben.

Für den lokalen Paketbau mit den vorhandenen Offline-Werkzeugen einen freien Ausgabeordner je Variante verwenden. Beispiel für den Testbuild aus dem Projektverzeichnis

```powershell
dotnet publish desktop/InvoiceBridge.Desktop.csproj -c Release -r win-x64 --self-contained true -p:IncludeLocalInvoiceConfig=false -p:DebugType=None -p:PilotTest=true -o artifacts/Windows141/Pilot141/publish
python scripts/package-desktop.py --pilot-test
```

Für das neutrale Paket PilotTest=false und Neutral141 verwenden und --pilot-test weglassen. WiX 5.0.2 wird in artifacts/Peter09/compiler erwartet. Pakete nur aus einem kontrollierten Arbeitsverzeichnis erstellen. Vor Weitergabe sind fachliche Freigabe, Lizenzprüfung und ein unabhängiger Installationstest erforderlich.

## Getrennte Variante „InvoiceBridge für Haßfa“

Die Kunden-MSI entsteht mit `python -B scripts/package-desktop.py --hassfa`. Das freigegebene Profil und die separat bestätigte Prüfsumme liegen ausschließlich unter %LOCALAPPDATA%/KIG/InvoiceBridge-Paketbau/Peter. Die Freigabe für die Abnahme allein genügt nicht. Das Setup enthält das lesbare Profil und darf nur dem vorgesehenen Empfänger zugänglich sein. Eine vorherige Abnahmefassung bleibt separat installiert.

Die MSI setzt Windows x64 mit Microsoft Visual C++ v14 x64 ab 14.40 voraus. Vor der Installation werden drei Dateien im 64-Bit-Systemverzeichnis geprüft. Der Paketbau lässt die Windows-Laufzeitdateien aus dem Temurin-Verzeichnis aus und kopiert keine VC-Laufzeit nach Ghostscript. Die beiden versionierten Regelarchive unter .tools/redistribution-sources sind vor dem Bau anhand der im Skript hinterlegten Hashwerte zu prüfen. Das Skript vergleicht sie außerdem mit den eingebetteten CII- und UBL-Regeln.

Die Variante verlangt einen separat überprüften sichtbaren Briefkopf. Der Vergleich nutzt das obere Sechstel des gerenderten RGB-Seitenbilds bei 150 dpi. Nur ein einheitlicher geprüfter Ausschnitt eignet sich als Referenz. Bei abweichendem oder leerem Briefkopf wird die Rechnung blockiert. Der Kontoinhaber muss in dieser Version dem Aussteller entsprechen. Vor Weitergabe alle vier Originale und Negativfälle am installierten Produkt prüfen.

`python -B scripts/package-desktop.py --hassfa-internal` erstellt die gemeinsame Paketmechanik mit ausschließlich synthetischen Daten in einem freien Ordner `artifacts/Windows141/HassfaInternal141`. Die Kennzeichnung INTERN TEST, das Installationsverzeichnis, die MSI-Upgrade-ID, das Profil und die Ausgaben sind getrennt. Das interne Muster wird beim Kompilieren über seine Prüfsumme festgelegt. Eine bereits vorhandene abweichende Benutzerkonfiguration blockiert den Export.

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

`python -B scripts/package-desktop.py --hassfa-acceptance` prüft die Freigabe, die vier Briefköpfe und Steuernummern und erstellt das eigene Paket außerhalb des Checkouts in einem neuen Ordner unter InvoiceBridge-Paketbau\build\HassfaAbnahme141. Die EXE enthält das lesbare Profil. Nur intern und lokal aufbewahren. Nicht weitergeben.

1. Im frischen Windows-Benutzerkonto die MSI öffnen und „InvoiceBridge für Haßfa - ABNAHME“ über das Startmenü starten. Keine weitere Einrichtung. Icon, Hersteller, Version, Ausgabeziel und Hinweis auf 50 Dateien kontrollieren.
2. Zuerst das Original mit der Endung 102249353 wählen. Vorschau, Daten und validierte Ausgabe in einem leeren lokalen Ordner prüfen.
3. Für den Viererstapel einen zweiten leeren Ordner verwenden. Alle vier Ergebnisse einschließlich XML, PDF/A, Bildvergleich, Kernbeträgen, Porto, Skonto und Unterzeilen prüfen. Originale und Ergebnisse aufbewahren.
4. Eine abweichende Ausstellerzeile bei gleichem Layout und gleicher Steuernummer in einem dritten leeren Ziel testen. Ablehnung am Briefkopf und null Ausgabedateien nachweisen. Nur Status und Anzahl dokumentieren.

## Startprofile in Visual Studio

Das Projekt **InvoiceBridge.Desktop** als Startprojekt auswählen. Bei einer offenen Debug-Sitzung zuerst **Beenden** in der Anwendung anklicken. Danach neben dem grünen Startknopf das gewünschte Profil wählen.

- **InvoiceBridge – Entwicklung** ist der erste Eintrag. Stammdaten, PDF-Quellordner und Ausgabeordner liegen dauerhaft unter `%LOCALAPPDATA%\KIG\InvoiceBridge-Dev\config`. Das voreingestellte Exportziel ist `%USERPROFILE%\InvoiceBridge-Dev\Ausgabe`.
- **InvoiceBridge – Erstinstallation** erzeugt pro Prozess einen neuen leeren Einstellungsordner unter Windows-Temp. **Beenden** entfernt die drei Konfigurationsdateien. Ein erzwungener Abbruch im Debugger kann Dateien zurücklassen. Beim nächsten Start werden sie ignoriert. Für Tests nur Beispieldaten verwenden. Die exportierten Rechnungen bleiben erhalten. Standardziel ist `%USERPROFILE%\InvoiceBridge-Dev\Erstinstallation\Ausgabe`.

Beide Modi werden im Fenstertitel und über dem Formular angezeigt. Ohne Startprofil (direkter EXE-Start oder `dotnet run --no-launch-profile`) gilt weiterhin das neutrale Windows-Profil `InvoiceBridge`. Personalisierte Pakete und Pilotpakete ignorieren die Entwicklungsmodi. Das HTTP-Projekt hat eigene Starteinstellungen.

Nach einem Release-Build prüft `node scripts/test-launch-profiles.cjs` die beiden Profile über das .NET CLI und Edge. Der Test benötigt Playwright.

## Neutrale Entwicklerfassung

Den lokalen Release-Build im Checkout über `desktop\bin\Release\net10.0-windows\InvoiceBridge.Desktop.exe` starten. Die EXE öffnet den Standardbrowser auf einer freien lokalen Adresse. Ein API-Schlüssel ist nicht erforderlich. **Beenden** beendet den lokalen Prozess. Nach Schließen des Tabs endet der Prozess nach etwa drei Minuten ohne Kontakt.

## Einstellungen

Oben rechts lässt sich die eigene Firma vor der ersten Rechnung einrichten. **Ordner speichern** übernimmt einen vorhandenen lokalen Ordner, einen UNC-Pfad (\\Server\Freigabe\Ausgabe) oder ein verbundenes Netzlaufwerk. Bei Netzlaufwerken speichert die Anwendung den Freigabepfad. Sie nutzt die Windows-Anmeldung für die aktuelle und folgende Sitzungen. **Vorgabe einsetzen** trägt den Standardpfad ein. Erst **Ordner speichern** übernimmt die Änderung. Ist der gespeicherte Ordner nicht mehr verfügbar, bleibt der Export gesperrt, bis ein erreichbares Ziel angegeben wurde.

Die Versionsanzeige prüft die Anwesenheit der lokalen Prüfwerkzeuge. Die tatsächliche Validierung läuft bei jedem Export. Der Sitzungsverlauf zeigt die letzten 20 Exportversuche mit Uhrzeit und Stückzahlen. Er enthält keine Rechnungsnummern oder Bankdaten und wird beim Neuladen verworfen.

## Rechnung erstellen

1. Original-PDF ablegen oder auswählen. Unterstützt wird das einseitige BEOSYS-Layout 01 bis 1 MiB mit 19 % USt.
2. Vorschau, Positionen, Datum und Beträge vergleichen. Unterzeilen und zusätzliche Referenzen lassen sich aufklappen. Skonto bleibt Bestandteil der Zahlungsbedingungen. Bei der Werkstattposition die gedruckte Einheit mit der angezeigten Abrechnungseinheit vergleichen.
3. Das lokale Firmenprofil wird bei gleicher Steuernummer automatisch geladen. Unter **Aussteller und Zahlung** zeigt **Gespeicherte Stammdaten anzeigen** die Anschrift und Zahlungsdaten. **Stammdaten ändern** öffnet die vorbelegten Felder für Firma, Anschrift, IBAN und BIC. **Stammdaten speichern** aktualisiert das lokale Profil für die aktuelle und künftige Rechnungen. Die Steuernummer bleibt fest zugeordnet. Bereits exportierte PDFs bleiben unverändert. Firma und Kontoinhaber müssen übereinstimmen. Die IBAN-Prüfsumme bestätigt keine Kontoinhaberschaft. Bei Abweichungen nicht exportieren.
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
pwsh -File scripts/test-neutral-profile.ps1
node scripts/test-hassfa-browser.cjs --negative
node scripts/test-hassfa-browser.cjs <Originalordner> --preset
node scripts/test-hassfa-browser.cjs <Originalordner> --preset --batch
```

Die Browsertests benötigen Edge und das Node-Modul Playwright. Der Negativtest erzeugt 50 synthetische PDFs in zehn Fehlergruppen. Für die Haßfa-Tests einen Ordner mit genau den vier Originalen verwenden. Für --batch die vier Rechnungsnummern lokal als INVOICEBRIDGE_TEST_NUMBERS setzen, durch Kommas getrennt. Zuerst den Beleg mit einer Position angeben, danach zwei mit jeweils zwei Positionen und zuletzt den mit zwei Positionen, Porto und Skonto. INVOICEBRIDGE_TEST_EXE ist optional für eine eigenständig lauffähige Installation. Profiländerungen und Exporte erfolgen dabei in temporären Testordnern.

Der lokale Start verwendet die .NET-10-Runtimes für Windows Desktop und ASP.NET Core sowie die Werkzeuge aus `.tools` im Checkout. Der Ausgabeordner allein ist keine portable Installation. Das Projekt nutzt die Stile und die Dateiauswahl von InvoiceBridge.Http. Der separate lokale Prozess lauscht ausschließlich auf 127.0.0.1. Die Mandantenanmeldung des regulären HTTP-Projekts bleibt bestehen.

Der Standardordner steht in `output.json` neben der Profilkonfiguration. Die lokalen Stammdaten stehen im Klartext unter `%LOCALAPPDATA%\KIG\InvoiceBridge\config\appsettings.json` bei neuen neutralen Profilen im Objekt `Company` mit `Name`, `Street`, `Zip`, `City`, `TaxId`, `Iban` und `Bic`. Diese Datei gehört weder ins Repository noch in die Auslieferung. Die Anwendung liest sie bei der Belegauswahl und kontrolliert sie vor dem Export. Abweichende Steuernummern und ungültige Profile sperren den Export. Fehlt die Datei, bleibt die manuelle Sitzungseingabe möglich. Temporäre Arbeitsdateien werden regulär auch im Fehlerfall entfernt. Nach einem Prozessabbruch können Dateien im Windows-Temp-Ordner verbleiben.


### KIG im lokalen Entwicklungsprofil testen

Nach dem Release-Build mit Playwright und Edge aus dem Projektverzeichnis ausführen. Originale außerhalb des Projekts lassen.

- `node scripts/test-kig-desktop.cjs <Original-PDF>` prüft Einzelbeleg, fehlende Stammdaten und unbekannte oder mehrdeutige Vorlagen.
- `node scripts/test-kig-batch.cjs <Sammel-PDF> <Einzel-PDF-mit-zweitem-Konto> <weitere-Einzel-PDFs...>` erwartet zwei verschiedene vollständige Rechnungen in der ersten Datei, insgesamt beide Konten und eindeutige Rechnungsnummern. Prüft die Aufteilung, die Kontenanzeige, den validierten Stapel und die Ablehnung nach Entfernen des zweiten Kontos in der Testkopie.

- `node scripts/test-setup-accounts.cjs <KIG-Einzelbeleg> <BEOSYS-Einzelbeleg>` prüft das Einrichten mit beiden Vorlagen, Abbrechen, doppelte IBAN, drei Konten, Standardwechsel, Entfernen und Export. Für die manuelle Ergänzung des grafischen Briefkopfs verwendet der Test die lokal bestätigten Angaben aus dem neutralen Bestandsprofil. Änderungen und Ausgaben bleiben auf temporäre Testordner beschränkt.
