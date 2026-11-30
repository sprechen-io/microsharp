# MicroSharp-Metrikbefunde

## Nutzerszenarien

- Die Paketpruefung bindet denselben CI-Lauf und dieselbe Paketkohorte an das Manifest.
- Die Lebenszyklen und Fehlervertraege der Aufnahmesitzungen bleiben kompatibel.
- Testgruppen decken weiterhin alle bestehenden Szenarien ab.

## Abnahme

Vollstaendige Codemetr-Messung mit identischen Optionen vor und nach der Umsetzung.
Die Produktions- und Testprojekte bleiben bei .NET 11. Paket- und CLI-Tests sowie
die Browser- und nativen Tests qualifizieren die Aenderung.

## Duplikation der Pakete

Jedes produktive C#-Paket und das gesamte Repository unterschreiten 6 %
duplizierte Quellzeilen. Die Repository-Messung erfasst alle versionierten
C#-Dateien einschliesslich Tests, Beispiele und Benchmarks. Beide Messungen
verwenden die veroeffentlichte Version 0.4.1 mit mindestens 50 Tokens pro
Klon. Die Paketwerte zaehlen die Zeilen der Paketprojekte aus der
Repository-Messung. Der Nachweis verwendet den exakten Vergleich
`100 * Duplikatzeilen < 6 * auswertbare Zeilen`.
