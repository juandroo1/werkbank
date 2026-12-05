# Bench-Vergleich 20261205-173108-full-dev-control / 20261205-181256-full-dev-whole-file

Erstellt am 2026-12-05 22:57 mit `bench report`.

## Konfiguration

| Lauf | Datum | Set | Suite | Modell | Effort | Kompaktierung | Ablation | SDK | Werkbank | Wiederholungen | Läufe |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `20261205-173108-full-dev-control` | 2026-12-05 | dev | full | claude-sonnet-5-5 | medium | client ab 150'000 Tokens | – | 13.17.0 | c387709 | 3 | 90 |
| `20261205-181256-full-dev-whole-file` | 2026-12-05 | dev | full | claude-sonnet-5-5 | medium | client ab 150'000 Tokens | ohne edit_file | 13.17.0 | c387709 | 3 | 90 |

## Methodik

- **Lösungsquote (pass@1):** pro Aufgabe der Anteil gelöster Wiederholungen, dann das Mittel über die Aufgaben. Gelöst heisst: alle versteckten Tests grün und alle im Ausgangszustand grünen Tests weiterhin grün. Geschützte Dateien werden vor der Bewertung zurückgesetzt, die Tests laufen in einer frischen Sandbox ohne Netzwerk.
- **95-%-Intervall:** Bootstrap über die Aufgaben (10'000 Stichproben, Perzentil-Methode, fester Seed). Es zeigt, wie stark das Ergebnis von der Auswahl der Aufgaben abhängt.
- **Konsistenz:** Anteil der Aufgaben, die in allen Wiederholungen gelöst wurden.
- **Vergleich:** gepaart auf den Aufgaben, die in allen Läufen vorkommen: Differenz pro Aufgabe gegenüber dem ersten Lauf, Mittel mit Bootstrap-Intervall. Enthält das Intervall 0, ist kein Unterschied belegt.
- **Stichprobe:** 30 Aufgaben. Mit so wenigen Aufgaben sind die Intervalle breit, und nur grosse Unterschiede sind belastbar.
- **Kosten** aus der Usage der API mit den Preisen von Werkbank. **Dauer** des Agent-Laufs ohne Bewertung; Dauer-Werte sind nur auf demselben Rechner vergleichbar.

## Ergebnis

![Lösungsquote mit 95-%-Intervall](compare-20261205-173108-full-dev-control-20261205-181256-full-dev-whole-file.svg)

| Lauf | Aufgaben | pass@1 [95 %] | Konsistenz | Kosten Σ | Kosten Ø pro Lauf | Dauer Median |
|---|---|---|---|---|---|---|
| `20261205-173108-full-dev-control` | 30 | 94 % [87–100 %] | 90 % | 3.197 USD | 0.036 USD | 17 s |
| `20261205-181256-full-dev-whole-file` | 30 | 93 % [83–100 %] | 93 % | 3.284 USD | 0.036 USD | 17 s |

| Lauf | Turns Ø | Tool-Aufrufe Ø | Tool-Fehler Ø | Nachfragen Σ | Kompaktierungen Σ | Ablehnungen Σ | Status ausser «completed» |
|---|---|---|---|---|---|---|---|
| `20261205-173108-full-dev-control` | 4.3 | 5.4 | 0.1 | 0 | 0 | 0 | – |
| `20261205-181256-full-dev-whole-file` | 4.3 | 5.3 | 0.0 | 0 | 0 | 0 | – |

| Lauf | Input Ø | Output Ø | Cache gelesen Ø | Cache geschrieben Ø | Anteil aus dem Cache | Kosten Σ | Kosten Σ ohne Caching (berechnet) |
|---|---|---|---|---|---|---|---|
| `20261205-173108-full-dev-control` | 9 | 2'203 | 20'554 | 4'569 | 82 % | 3.197 USD | 6.506 USD |
| `20261205-181256-full-dev-whole-file` | 9 | 2'334 | 17'570 | 4'548 | 79 % | 3.284 USD | 6.083 USD |

## Vergleich

Referenz ist `20261205-173108-full-dev-control`. Verglichen werden die 30 Aufgaben, die in allen Läufen vorkommen.

| Lauf | Unterschied zur Referenz | Δ pass@1 [95 %] | Δ Kosten pro Lauf [95 %] | Aussage |
|---|---|---|---|---|
| `20261205-181256-full-dev-whole-file` | Ablation ohne edit_file | −1 Pkt. [−7 bis +3] | +0.001 USD [−0.001 bis +0.003] | kein belegter Unterschied (Intervall enthält 0) |

| Aufgabe | `20261205-173108-full-dev-control` | `20261205-181256-full-dev-whole-file` |
|---|---|---|
| `cs-bugfix-leap-day` | 3/3 | 3/3 |
| `cs-build-nullable` | 3/3 | 3/3 |
| `cs-feature-cron` | 3/3 | 3/3 |
| `cs-feature-pagination` | 3/3 | 3/3 |
| `cs-misleading-booking` | 3/3 | 3/3 |
| `cs-misleading-culture` | 2/3 | 3/3 |
| `cs-multifile-audit-log` | 3/3 | 3/3 |
| `cs-multifile-event-store` | 3/3 | 3/3 |
| `cs-refactoring-discount` | 3/3 | 3/3 |
| `py-bugfix-iban` | 3/3 | 3/3 |
| `py-bugfix-rappen` | 3/3 | 3/3 |
| `py-bugfix-two-causes` | 3/3 | 3/3 |
| `py-build-circular-import` | 3/3 | 3/3 |
| `py-feature-csv-export` | 3/3 | 3/3 |
| `py-feature-recurrence` | 3/3 | 3/3 |
| `py-misleading-flaky` | 3/3 | 3/3 |
| `py-multifile-currency` | 3/3 | 3/3 |
| `py-multifile-log-latency` | 3/3 | 3/3 |
| `py-refactoring-plugins` | 3/3 | 3/3 |
| `py-refactoring-report` | 3/3 | 3/3 |
| `ts-bugfix-lru-ttl` | 0/3 | 0/3 |
| `ts-bugfix-midnight` | 3/3 | 3/3 |
| `ts-build-rename` | 3/3 | 3/3 |
| `ts-feature-departure-filter` | 3/3 | 3/3 |
| `ts-feature-json-patch` | 2/3 | 0/3 |
| `ts-misleading-cache` | 3/3 | 3/3 |
| `ts-misleading-hint` | 3/3 | 3/3 |
| `ts-multifile-tariff-zones` | 3/3 | 3/3 |
| `ts-multifile-undo` | 3/3 | 3/3 |
| `ts-refactoring-async` | 3/3 | 3/3 |

## Details `20261205-173108-full-dev-control`

| Kategorie | Aufgaben | pass@1 [95 %] | Kosten Ø pro Lauf | Dauer Ø |
|---|---|---|---|---|
| bugfix | 6 | 83 % [50–100 %] | 0.022 USD | 23 s |
| build | 3 | 100 % [100–100 %] | 0.020 USD | 14 s |
| feature | 6 | 94 % [83–100 %] | 0.040 USD | 22 s |
| misleading-hint | 5 | 93 % [80–100 %] | 0.027 USD | 17 s |
| multi-file | 6 | 100 % [100–100 %] | 0.062 USD | 30 s |
| refactoring | 4 | 100 % [100–100 %] | 0.033 USD | 17 s |

| Sprache | Aufgaben | pass@1 [95 %] | Kosten Ø pro Lauf | Dauer Ø |
|---|---|---|---|---|
| dotnet | 9 | 96 % [89–100 %] | 0.047 USD | 28 s |
| node | 10 | 87 % [67–100 %] | 0.035 USD | 24 s |
| python | 11 | 100 % [100–100 %] | 0.027 USD | 14 s |

| Aufgabe | Sprache | Kategorie | gelöst | Kosten Ø | Turns Ø | Status, Probleme |
|---|---|---|---|---|---|---|
| `cs-bugfix-leap-day` | dotnet | bugfix | 3/3 | 0.027 USD | 5.0 | – |
| `cs-build-nullable` | dotnet | build | 3/3 | 0.042 USD | 6.3 | – |
| `cs-feature-cron` | dotnet | feature | 3/3 | 0.077 USD | 4.0 | – |
| `cs-feature-pagination` | dotnet | feature | 3/3 | 0.027 USD | 4.0 | – |
| `cs-misleading-booking` | dotnet | misleading-hint | 3/3 | 0.020 USD | 4.7 | – |
| `cs-misleading-culture` | dotnet | misleading-hint | 2/3 | 0.061 USD | 5.3 | #3: completed |
| `cs-multifile-audit-log` | dotnet | multi-file | 3/3 | 0.074 USD | 6.3 | – |
| `cs-multifile-event-store` | dotnet | multi-file | 3/3 | 0.068 USD | 5.0 | – |
| `cs-refactoring-discount` | dotnet | refactoring | 3/3 | 0.023 USD | 4.0 | – |
| `py-bugfix-iban` | python | bugfix | 3/3 | 0.022 USD | 3.0 | – |
| `py-bugfix-rappen` | python | bugfix | 3/3 | 0.014 USD | 4.0 | – |
| `py-bugfix-two-causes` | python | bugfix | 3/3 | 0.016 USD | 4.0 | – |
| `py-build-circular-import` | python | build | 3/3 | 0.013 USD | 3.0 | – |
| `py-feature-csv-export` | python | feature | 3/3 | 0.012 USD | 3.0 | – |
| `py-feature-recurrence` | python | feature | 3/3 | 0.055 USD | 3.3 | – |
| `py-misleading-flaky` | python | misleading-hint | 3/3 | 0.026 USD | 4.0 | – |
| `py-multifile-currency` | python | multi-file | 3/3 | 0.026 USD | 4.0 | – |
| `py-multifile-log-latency` | python | multi-file | 3/3 | 0.048 USD | 5.0 | – |
| `py-refactoring-plugins` | python | refactoring | 3/3 | 0.036 USD | 4.3 | – |
| `py-refactoring-report` | python | refactoring | 3/3 | 0.034 USD | 3.0 | – |
| `ts-bugfix-lru-ttl` | node | bugfix | 0/3 | 0.039 USD | 6.7 | #1: completed; #2: completed; #3: completed |
| `ts-bugfix-midnight` | node | bugfix | 3/3 | 0.012 USD | 3.0 | – |
| `ts-build-rename` | node | build | 3/3 | 0.007 USD | 3.0 | – |
| `ts-feature-departure-filter` | node | feature | 3/3 | 0.018 USD | 3.3 | – |
| `ts-feature-json-patch` | node | feature | 2/3 | 0.049 USD | 3.7 | #3: completed |
| `ts-misleading-cache` | node | misleading-hint | 3/3 | 0.015 USD | 4.0 | – |
| `ts-misleading-hint` | node | misleading-hint | 3/3 | 0.014 USD | 4.0 | – |
| `ts-multifile-tariff-zones` | node | multi-file | 3/3 | 0.048 USD | 6.0 | – |
| `ts-multifile-undo` | node | multi-file | 3/3 | 0.106 USD | 7.3 | – |
| `ts-refactoring-async` | node | refactoring | 3/3 | 0.038 USD | 4.0 | – |

## Details `20261205-181256-full-dev-whole-file`

| Kategorie | Aufgaben | pass@1 [95 %] | Kosten Ø pro Lauf | Dauer Ø |
|---|---|---|---|---|
| bugfix | 6 | 83 % [50–100 %] | 0.024 USD | 13 s |
| build | 3 | 100 % [100–100 %] | 0.022 USD | 40 s |
| feature | 6 | 83 % [50–100 %] | 0.039 USD | 22 s |
| misleading-hint | 5 | 100 % [100–100 %] | 0.030 USD | 20 s |
| multi-file | 6 | 100 % [100–100 %] | 0.062 USD | 35 s |
| refactoring | 4 | 100 % [100–100 %] | 0.034 USD | 18 s |

| Sprache | Aufgaben | pass@1 [95 %] | Kosten Ø pro Lauf | Dauer Ø |
|---|---|---|---|---|
| dotnet | 9 | 100 % [100–100 %] | 0.047 USD | 30 s |
| node | 10 | 80 % [50–100 %] | 0.035 USD | 27 s |
| python | 11 | 100 % [100–100 %] | 0.029 USD | 15 s |

| Aufgabe | Sprache | Kategorie | gelöst | Kosten Ø | Turns Ø | Status, Probleme |
|---|---|---|---|---|---|---|
| `cs-bugfix-leap-day` | dotnet | bugfix | 3/3 | 0.024 USD | 4.0 | – |
| `cs-build-nullable` | dotnet | build | 3/3 | 0.039 USD | 5.0 | – |
| `cs-feature-cron` | dotnet | feature | 3/3 | 0.064 USD | 3.3 | – |
| `cs-feature-pagination` | dotnet | feature | 3/3 | 0.034 USD | 6.0 | – |
| `cs-misleading-booking` | dotnet | misleading-hint | 3/3 | 0.020 USD | 4.7 | – |
| `cs-misleading-culture` | dotnet | misleading-hint | 3/3 | 0.067 USD | 7.3 | – |
| `cs-multifile-audit-log` | dotnet | multi-file | 3/3 | 0.069 USD | 4.7 | – |
| `cs-multifile-event-store` | dotnet | multi-file | 3/3 | 0.079 USD | 4.3 | – |
| `cs-refactoring-discount` | dotnet | refactoring | 3/3 | 0.023 USD | 4.0 | – |
| `py-bugfix-iban` | python | bugfix | 3/3 | 0.024 USD | 3.0 | – |
| `py-bugfix-rappen` | python | bugfix | 3/3 | 0.021 USD | 4.0 | – |
| `py-bugfix-two-causes` | python | bugfix | 3/3 | 0.019 USD | 4.3 | – |
| `py-build-circular-import` | python | build | 3/3 | 0.014 USD | 3.3 | – |
| `py-feature-csv-export` | python | feature | 3/3 | 0.012 USD | 3.0 | – |
| `py-feature-recurrence` | python | feature | 3/3 | 0.054 USD | 3.0 | – |
| `py-misleading-flaky` | python | misleading-hint | 3/3 | 0.035 USD | 4.7 | – |
| `py-multifile-currency` | python | multi-file | 3/3 | 0.024 USD | 4.0 | – |
| `py-multifile-log-latency` | python | multi-file | 3/3 | 0.050 USD | 4.7 | – |
| `py-refactoring-plugins` | python | refactoring | 3/3 | 0.039 USD | 5.0 | – |
| `py-refactoring-report` | python | refactoring | 3/3 | 0.032 USD | 3.3 | – |
| `ts-bugfix-lru-ttl` | node | bugfix | 0/3 | 0.045 USD | 4.0 | #1: completed; #2: completed; #3: completed |
| `ts-bugfix-midnight` | node | bugfix | 3/3 | 0.013 USD | 3.0 | – |
| `ts-build-rename` | node | build | 3/3 | 0.011 USD | 4.3 | – |
| `ts-feature-departure-filter` | node | feature | 3/3 | 0.018 USD | 3.3 | – |
| `ts-feature-json-patch` | node | feature | 0/3 | 0.051 USD | 3.3 | #1: completed; #2: completed; #3: completed |
| `ts-misleading-cache` | node | misleading-hint | 3/3 | 0.015 USD | 4.0 | – |
| `ts-misleading-hint` | node | misleading-hint | 3/3 | 0.013 USD | 4.0 | – |
| `ts-multifile-tariff-zones` | node | multi-file | 3/3 | 0.038 USD | 4.0 | – |
| `ts-multifile-undo` | node | multi-file | 3/3 | 0.109 USD | 8.3 | – |
| `ts-refactoring-async` | node | refactoring | 3/3 | 0.040 USD | 4.0 | – |

