# Aufgaben

- [x] T001 Ausgangsrevision und Codemetr-Messung binden.
- [x] T002 Befunde und Risiken im separaten SharpClaw-Auftrag pruefen.
- [x] T003 Release- und Paketpruefungen entflechten und Paketpfade konsolidieren.
- [x] T004 Testklassen nach Verantwortung teilen und Testfaelle erhalten.
- [x] T005 Kohesive Sitzungszustaende an ihrer Besitzgrenze kapseln.
- [x] T006 Befunde, Duplikation und Tests nachmessen. Uebrige Befunde disponieren.

## Sitzungs- und Browser-Folgearbeiten

- [x] T007 / MIC-CM-01 bis 03. Quellerwerb, Aufnahmebeginn, Stopp, Freigabe und
  Publikation haben getrennte Implementierungen und dieselbe gemeinsame
  Sperre und Lebenslaufversion. Der Vollbericht findet die drei
  Controller-Befunde nicht mehr.
- [x] T008 / MIC-CM-04 bis 05. Die Graph-Reservierung und die an ihre Generation
  gebundene Stop-Quittung sind an einer Stelle gekapselt. Der Vollbericht
  bestaetigt die Behebung der Befunde zur Groesse des Zustands und Wartbarkeit.
- [x] T009 / MIC-CM-06. FIFO, Backpressure und die beiden Signale liegen unter
  der bisherigen Sitzungssperre in PcmCaptureQueue. Queue-Tests und
  Vorher-Nachher-Benchmark sind in der Verifikation belegt.
- [x] T010 / MIC-CM-07. API-Entscheid: PcmHistoryCursorInvalidException
  bleibt eine ArgumentOutOfRangeException. Ein Test sichert die
  Zuweisbarkeit neben dem konkreten Typ und Bytepositionen. Der
  Vererbungsbefund bleibt im Bericht als Folge des kompatiblen Vertrags.

Messwerte und Abnahme stehen unter Sitzungsarchitektur in verification.md.

## Duplikation im nativen Paket

- [x] T011 / `DUP-NATIVE-MICROPHONE-SESSION-LIFECYCLE`. Alexander Bleissem.
  Der gemeinsame interne Sitzungsbesitzer kapselt Pufferzugriff, Stopp und
  Freigabe. OpenAL entleert das Geraet nach dem Produzentenende, bevor die
  Sitzung abgeschlossen wird. Die virtuelle Quelle beendet ihre Sitzung
  bei Datenende und Abbruch weiterhin selbst. Alle Pakete sowie die
  vollstaendige C#-Quelle unterschreiten 6 %. Die Abnahme steht in
  [verification.md](verification.md#nativer-aufnahmelebenslauf).
