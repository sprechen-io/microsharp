# Umsetzungsplan

Basis ist MicroSharp main bei e129bc40decadf94946321c2ce66882eb0a95196.
Codemetr.CSharp.Tool 0.4.1 von NuGet.org meldet 20 Befunde und 365
duplizierte Zeilen in 115 C#-Dateien.

Die administrativen CLI-Befehle behalten Argumente und Fehlertexte. Getrennte
Verantwortungen fuer CI-Zulassung, Manifest, Paketkohorte und Cache-Pruefung
machen die Release-Logik nachvollziehbar. Gemeinsam genutzte Paketpfade haben
eine einzige Quelle. Die Testgruppen folgen den Verantwortungen der Bibliothek.

## Sitzungsarchitektur

Die Folgearbeiten T007 bis T010 gehen von 0a5a21e85576d80df691a2660591c62615834fb5 aus.

- Der oeffentliche Controller delegiert Erwerb, Start, Stopp, Freigabe und
  Anwendung des Quellzustands. Eine gemeinsame Sperre bindet Sitzungs-ID,
  Reservierung und Lebenslaufversion. Nach jedem asynchronen Teil wartet der
  bisherige Besitzer auf dieselbe Quittung oder prueft seine Generation.
- BrowserMicrophoneHold behaelt die Freigabe der Quelle. BrowserCaptureGraph
  verwaltet Reservierung, Publikation und Stop-Quittung der Aufnahme.
- MicrophoneSession beherrscht das Sitzungsende und die Zulassung genau eines
  Lesers. PcmCaptureQueue besitzt FIFO, Verlustzaehlung, Kopfreihenfolge
  und die Wecksignale unter derselben Sperre.

## Nativer Aufnahmelebenslauf

T011 geht von `c71d21b9035c1f79d1f2bfcb893490fa73589d14` aus. Der
Repository-Scan erfasst 310 von 9.856 duplizierten Zeilen. 61 von 712
Paketzeilen entfallen auf den gemeinsamen nativen Sitzungslebenslauf.
Der Quellvergleich belegt zwei Klone mit 99 und 79 Tokens in den OpenAL-
und virtuellen Aufnahmesitzungen.

Eine gemeinsame interne Implementierung uebernimmt den identischen
Lebenslauf. Die beiden Produzenten behalten ihre Datenquellen und das
bisherige Abschlussverhalten. Bei OpenAL bleiben Abschluss und Entleeren
an derselben Stelle relativ zum Produzenten und zur gemeinsamen Sitzung.
Die Verifikation bindet den Quellvergleich, die nativen Sitzungs- und
Geraetetests und beide Duplikationsgrenzen an dieselbe Revision.
