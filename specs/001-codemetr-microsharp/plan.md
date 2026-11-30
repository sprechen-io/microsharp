# Umsetzungsplan

Basis ist MicroSharp main bei e129bc40decadf94946321c2ce66882eb0a95196.
Codemetr.CSharp.Tool 0.4.1 von NuGet.org meldet 20 Befunde und 365
duplizierte Zeilen in 115 C#-Dateien.

Die administrativen CLI-Befehle behalten Argumente und Fehlertexte. Getrennte
Verantwortungen fuer CI-Zulassung, Manifest, Paketkohorte und Cache-Pruefung
machen die Release-Logik nachvollziehbar. Gemeinsam genutzte Paketpfade haben
eine einzige Quelle. Die Testgruppen folgen den Verantwortungen der Bibliothek.
