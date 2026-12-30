# InvoiceBridge – Versionsfahrplan

InvoiceBridge soll den Rechnungseingang und -ausgang lokal auf dem Windows-PC unterstützen. Ab 1.5.0 beschreibt dieser Fahrplan Vorschläge. Umfang, Reihenfolge und Termine sind offen.

## 1.3.0 – E-Rechnungen ansehen und prüfen · umgesetzt

- ZUGFeRD und XRechnung einzeln öffnen und strukturierte Rechnungsdaten lesen.
- PDF-Vorschau, XML-Download und lokale Prüfung mit getrennten Hinweisen und Fehlern.
- Optionaler GiroCode bei eindeutigen Zahlungsdaten und bestandener Prüfung.

Die [Desktop-Dokumentation](desktop/README.md) beschreibt den Funktionsumfang und die Prüfgrenzen. Der unabhängige KoSIT-Vergleich gehört zu den Entwicklungstests.

## 1.4.0 – Rechnungseingang und Zahlungsübersicht · in Erprobung

- Mehrere E-Rechnungen gemeinsam öffnen und nach Lieferant, Rechnungsnummer, Betrag und Fälligkeit überblicken.
- Ausgewählte Beträge je Währung summieren. Skontofristen und mögliche Ersparnis anzeigen, sofern die Angaben eindeutig sind.
- Auf mögliche Dubletten im Stapel und widersprüchliche Zahlungsinformationen hinweisen.
- Bei Hybridrechnungen Original-PDF und strukturierte Daten nebeneinander anzeigen. Einzelne Zahlungsdaten kopierbar machen.

## 1.5.0 – SEPA-XML und Banking4

- Einzel- und Sammelüberweisungen als SEPA-XML (`pain.001`) vorbereiten.
- Auftraggeberkonto und Ausführungsdatum wählen und Skonto berücksichtigen.
- Empfänger, Kontoverbindung, Betrag und Verwendungszweck vor dem Export zur Prüfung anzeigen.
- Die Übergabe an Banking4 über SUPA technisch prüfen und bei Eignung umsetzen. Die Zahlungsfreigabe bleibt im Bankingprogramm.

## 1.6.0 – Lokales Rechnungsarchiv

- Eingangs- und Ausgangsrechnungen mit SQLite lokal verwalten.
- Belege suchen, filtern und ihren Bearbeitungsstatus verfolgen.

## 1.7.0 – Ordnerüberwachung und Automatisierung

- Ausgewählte Ordner auf neue Rechnungen überwachen.
- Neue Belege automatisch zur Prüfung bereitstellen und bereits verarbeitete Dateien erkennen.

## 2.0.0 – Allgemein vermarktbare Produktversion

Ziel ist eine Version, die weitere Unternehmen eigenständig einrichten und nutzen können. Die Überschrift soll ohne feste Profilnamen auskommen. Hinweise zu unterstützten Formaten gehören direkt an die Dateiauswahl. Der konkrete Funktionsumfang und die Kriterien für die Freigabe sind noch festzulegen.
