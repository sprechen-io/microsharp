# Verifikation

Vollstaendiger C#-Baum, Codemetr.CSharp.Tool 0.4.1 von NuGet.org, mit
Standardgrenzen und --duplication. Ausgangscommit
e129bc40decadf94946321c2ce66882eb0a95196.

| Messgroesse | Vorher | Nachher |
| --- | ---: | ---: |
| C#-Dateien | 115 | 138 |
| Schwellenbefunde | 20 | 7 |
| Klon-Gruppen | 29 | 24 |
| Duplizierte Zeilen | 365 | 310 |
| Messbare Codezeilen | 9.570 | 9.697 |
| Duplizierter Anteil | 3,81 % | 3,20 % |
| Parserfehler | 0 | 0 |

Der Vergleich nach Quelldatei, Typ, Member und Regel ergibt 13 behobene
Befunde ohne neue oder verschaerfte Befunde. Die zyklomatische Komplexitaet
der Paketpruefung liegt unter dem Grenzwert. CI-Qualifikation, Manifest und
Restore pruefen dieselben Eingaben gegen dieselben Regeln. Der
SHA-512-Test prueft eine passende und eine abweichende Paketidentitaet.
Die OpenAL-Sitzung delegiert das Lesen und Schliessen des Geraets
an dessen gemeinsame Besitzgrenze.

Die unabhaengige Quellpruefung bestaetigte die Paketpruefungsstufen und die
Wertgruppe des letzten Browser-Schreibvorgangs. Die lokale .NET-11-Suite
bestand mit 210 Faellen. Die Auswahl schloss die separat bereitgestellten
virtuellen und gepackten Szenarien aus.

## Sitzungsarchitektur

Ausgangscommit 0a5a21e85576d80df691a2660591c62615834fb5. Die veroeffentlichte
Version Codemetr 0.4.1 analysiert den vollstaendigen C#-Baum mit --duplication.

| Messgroesse | Vorher | Nachher |
| --- | ---: | ---: |
| C#-Dateien | 138 | 149 |
| Schwellenbefunde | 7 | 1 |
| Duplizierte Zeilen | 310 | 310 |
| Messbare Codezeilen | 9.697 | 9.856 |
| Klon-Gruppen | 24 | 24 |
| Parserfehler | 0 | 0 |

Alle sechs offenen Architekturbefunde sind behoben. Der verbleibende
Vererbungsbefund ist gleich geblieben. Der Vollbericht enthaelt keine
neuen oder verschaerften Befunde. Die oeffentliche Ausnahme behaelt
ihren Basistyp.

212 lokale .NET-11-Tests sind bestanden. Die beiden neuen Browser-Tests
fuer einen veralteten Quellfehler und den Wiederholungsversuch nach einem
fehlgeschlagenen Disconnect bestehen auch auf dem Ausgangsstand mit
den neuen Testfaellen. Der Test fuer den Cursor belegt weiterhin den
spezifischen Typ, die Bytepositionen und die Zuweisbarkeit zu
ArgumentOutOfRangeException.

BenchmarkDotNet ShortRun unter .NET 11 auf demselben Linux-Host. Die
Zeitwerte stammen jeweils aus drei Messiterationen und haben weite
Fehlerintervalle.

| Benchmark | Vorher | Nachher | Bytes pro Vorgang |
| --- | ---: | ---: | ---: |
| CopyEnqueueAndRead | 200,5 ns | 200,0 ns | 840 / 840 |
| DropOldestWhenFull | 134,2 ns | 134,9 ns | 704 / 704 |

## Nativer Aufnahmelebenslauf

Der Referenzstand ist `c71d21b9035c1f79d1f2bfcb893490fa73589d14`. NuGet
Codemetr.CSharp.Tool 0.4.1 analysierte alle versionierten C#-Dateien bei
50 Tokens Mindestlaenge. Beide Scans meldeten null Parserfehler und keine
uebersprungenen Dateien. Der bereits disponierte Vererbungsbefund bleibt.

| Umfang | Vorher | Nachher |
| --- | ---: | ---: |
| Repository | 310 / 9.856 (3,15 %) | 249 / 9.868 (2,52 %) |
| MicroSharp.Native | 61 / 712 (8,57 %) | 0 / 697 (0 %) |
| MicroSharp | 0 / 540 (0 %) | 0 / 540 (0 %) |
| MicroSharp.Browser | 0 / 2.653 (0 %) | 0 / 2.653 (0 %) |
| MicroSharp.Browser.Playback | 0 / 181 (0 %) | 0 / 181 (0 %) |
| MicroSharp.Processing | 0 / 345 (0 %) | 0 / 345 (0 %) |

In beiden Implementierungen bestehen dieselben 22 bestehenden nativen
Tests und zwei neue Faelle. Diese decken die PCM-Daten ab, die erst beim
Stopp des OpenAL-Geraets sichtbar werden. Sie muessen nach wiederholtem
Stopp oder Dispose lesbar bleiben. Beide OpenAL-Tests mit der isolierten
virtuellen Linux-Quelle und deren Prozessfreigabe bestehen lokal.
