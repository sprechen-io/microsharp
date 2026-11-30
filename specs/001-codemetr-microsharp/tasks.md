# Aufgaben

- [x] T001 Ausgangsrevision und Codemetr-Messung binden.
- [x] T002 Befunde und Risiken im separaten SharpClaw-Auftrag pruefen.
- [x] T003 Release- und Paketpruefungen entflechten und Paketpfade konsolidieren.
- [x] T004 Testklassen nach Verantwortung teilen und Testfaelle erhalten.
- [x] T005 Kohesive Sitzungszustaende an ihrer Besitzgrenze kapseln.
- [x] T006 Befunde, Duplikation und Tests nachmessen. Uebrige Befunde disponieren.

## Folgeaufgaben

Owner fuer T007 bis T010 ist die Projektwartung von sprechen-io/microsharp.
Die Kennungen beziehen sich auf den Vollbericht in verification.md.

- [ ] T007 / MIC-CM-01 bis 03 (P1). BrowserCaptureController in Besitz der
  Browserquelle, Aktivierung einer Aufnahmesitzung und Publikation des
  Quellzustands zerlegen. Zuerst alle Uebergaenge mit Sperre, Lebenslaufversion
  und Session-ID inventarisieren. Abnahme mit den bestehenden Tests fuer
  veraltete Quellfehler, Abbruch und Chromium. Drei verbleibende Befunde zu
  Instanzfeldern, Typgroesse und Wartbarkeit erneut messen.
- [ ] T008 / MIC-CM-04 bis 05 (P2). BrowserMicrophoneHold mit den Besitzgrenzen
  von T007 abgleichen. Als Erstes die Zusage fuer laufende Starts bei
  fehlgeschlagener Freigabe erhalten und die Stop-Quittung an die
  Graphgeneration binden. Abnahme mit den Besitz- und Wiederanlauftests sowie
  Befunden zu Instanzfeldern und Wartbarkeit.
- [ ] T009 / MIC-CM-06 (P2). MicrophoneSession auf eine kohesive
  Warteschlangenkomponente pruefen. Zuerst Reader- und Writer-Signale sowie
  Backpressure unter derselben Sperre nachverfolgen. Ein Umbau braucht die
  Tests fuer Abbruch und verlustfreie Uebergabe sowie Vorher-Nachher-Werte aus
  dem Queue-Benchmark. Instanzfelder erneut messen.
- [ ] T010 / MIC-CM-07 (P3). Bei der naechsten API-Review den
  Vererbungsbefund von PcmHistoryCursorInvalidException anhand des
  bestehenden Vertrags beurteilen. Verbraucher koennen ArgumentOutOfRangeException
  fangen. Eine Aenderung des Basistyps erfordert einen dokumentierten
  Kompatibilitaetsentscheid. Der aktuelle Vertrag und die Offset-Tests gelten weiter.
