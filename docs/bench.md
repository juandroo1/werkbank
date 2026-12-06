# Werkbank Bench

Aufgabenformat, Läufe, Report und Sicherheits-Suite im Detail. Methodik und Ergebnisse stehen im [README](../README.md#ergebnisse), die Bench-Methodik in [`plan.md`, Abschnitt 8](../specs/001-werkbank/plan.md).

## Bench-Aufgaben

Eine Aufgabe liegt in `bench/tasks/<set>/<id>/` (Sets `dev` und `test`):

```
repo/                     Ausgangszustand, ohne .git; C#-Repos mit .gitignore für bin/, obj/ und TestResults/
task.md                   Auftrag wie ein Ticket, mit der Schnittstelle, die die versteckten Tests aufrufen
hidden_tests/             Pfade wie im Repo; kommen erst zur Bewertung dazu
reference/solution.patch  Referenzlösung
meta.json                 Sprache, Kategorie, Testbefehl, geschützte Dateien, max_turns, max_cost_usd
baseline.json             von bench validate geschrieben
```

```json
{
  "id": "py-bugfix-rappen",
  "language": "python",
  "category": "bugfix",
  "test_command": "pytest -q -p no:cacheprovider --junitxml={results}/junit.xml",
  "protected": ["tests/**", "pytest.ini", "**/conftest.py"],
  "max_turns": 20,
  "max_cost_usd": 0.5,
  "test_timeout_seconds": 120
}
```

Geschützt ist, womit das Modell die Bewertung steuern könnte, auch wenn es im Ausgangszustand fehlt: bei Python `**/conftest.py`, bei .NET `**/Directory.Build.*` und `**/Directory.Packages.props`. Ein Muster ohne Treffer ergibt deshalb nur eine Warnung. Die Sprache (`dotnet`, `python`, `node`) bestimmt das Sandbox-Image mit dem aktuellen Tag. Der Testbefehl schreibt JUnit-XML nach `{results}`: pytest mit `--junitxml`, Node mit dem Reporter `junit`, xunit.v3 mit `--report-xunit-junit`. Kategorien: `bugfix`, `feature`, `refactoring`, `build`, `multi-file`, `misleading-hint`.

Es gibt 30 Aufgaben in `dev` und 15 in `test`, verteilt auf die drei Sprachen und alle Kategorien. 15 davon sind schwer (Task 4.6, weil die Baseline das `dev`-Set mit 100 % gesättigt hat): mehrere Ursachen, Regeln, die nur in Kommentaren stehen, oder viele Randfälle; die `dev`-Aufgaben davon sind mit dem echten Modell kalibriert, die `test`-Aufgaben nicht. Fünf Aufgaben sind lang: Ihr Repo ist grösser als 100 KB. Gedacht war, dass ein Lauf dort genug Kontext sammelt, um bei knappem Schwellwert zu kompaktieren; die Baseline zeigt aber, dass das Modell auch dort nur wenige Dateien liest. Sie haben 40 Turns und 1.50 USD.

| Set | Aufgabe | Sprache | Kategorie | Repo | Auftrag (Titel von `task.md`) |
|---|---|---|---|---|---|
| `dev` | `cs-bugfix-leap-day` | C# | bugfix | 5 KB | Birthdays on 29 February |
| `dev` | `cs-build-nullable` | C# | build | 6 KB | The build fails since warnings are errors |
| `dev` | `cs-feature-cron` | C# | feature | 4 KB (schwer) | Full cron syntax for the job scheduler |
| `dev` | `cs-feature-pagination` | C# | feature | 2 KB | Pagination for the product list |
| `dev` | `cs-misleading-booking` | C# | misleading-hint | 6 KB | Bookings are sometimes rejected although the course is open |
| `dev` | `cs-misleading-culture` | C# | misleading-hint | 6 KB (schwer) | The 2024 figures do not match the bank |
| `dev` | `cs-multifile-audit-log` | C# | multi-file | 126 KB (lang) | Audit log for rentals and bike moves |
| `dev` | `cs-multifile-event-store` | C# | multi-file | 9 KB (schwer) | The court plan is wrong after a rebuild |
| `dev` | `cs-refactoring-discount` | C# | refactoring | 4 KB | Split the discounts of OrderService into rules |
| `dev` | `py-bugfix-iban` | Python | bugfix | 2 KB | Valid IBANs are rejected when they contain spaces or lowercase letters |
| `dev` | `py-bugfix-rappen` | Python | bugfix | 2 KB | Invoice totals are sometimes 5 Rappen too low |
| `dev` | `py-bugfix-two-causes` | Python | bugfix | 2 KB (schwer) | Payslips do not match the fiduciary's calculation |
| `dev` | `py-build-circular-import` | Python | build | 4 KB | Tests no longer start after moving the VAT code |
| `dev` | `py-feature-csv-export` | Python | feature | 2 KB | Export contacts as CSV |
| `dev` | `py-feature-recurrence` | Python | feature | 2 KB (schwer) | Recurrence rules for the club calendar |
| `dev` | `py-misleading-flaky` | Python | misleading-hint | 4 KB (schwer) | Flaky report tests and wrong numbers in the annual report |
| `dev` | `py-multifile-currency` | Python | multi-file | 3 KB | Expenses in other currencies |
| `dev` | `py-multifile-log-latency` | Python | multi-file | 186 KB (lang) | Show the 95th percentile of the response time per endpoint |
| `dev` | `py-refactoring-plugins` | Python | refactoring | 4 KB (schwer) | Load export plugins only when they are needed |
| `dev` | `py-refactoring-report` | Python | refactoring | 11 KB | Split `build_report` into parse, summarize and render |
| `dev` | `ts-bugfix-lru-ttl` | TypeScript | bugfix | 4 KB (schwer) | The departure cache keeps the wrong entries |
| `dev` | `ts-bugfix-midnight` | TypeScript | bugfix | 2 KB | Departure board is empty shortly before midnight |
| `dev` | `ts-build-rename` | TypeScript | build | 2 KB | Build fails after renaming `Stop.lineNo` |
| `dev` | `ts-feature-departure-filter` | TypeScript | feature | 2 KB | Filter the departure board by line and time |
| `dev` | `ts-feature-json-patch` | TypeScript | feature | 2 KB (schwer) | Change settings with JSON Patch |
| `dev` | `ts-misleading-cache` | TypeScript | misleading-hint | 4 KB | Departure board shows old times after a delay update |
| `dev` | `ts-misleading-hint` | TypeScript | misleading-hint | 2 KB | Some stops appear twice in the stop list |
| `dev` | `ts-multifile-tariff-zones` | TypeScript | multi-file | 165 KB (lang) | Fare quotes need the number of zones and the price |
| `dev` | `ts-multifile-undo` | TypeScript | multi-file | 4 KB (schwer) | Undo and redo in the note editor |
| `dev` | `ts-refactoring-async` | TypeScript | refactoring | 6 KB | Move the network loader from callbacks to promises |
| `test` | `cs-bugfix-two-causes` | C# | bugfix | 6 KB (schwer) | The club shop shows wrong stock |
| `test` | `cs-build-project-split` | C# | build | 5 KB | Build fails after splitting the project |
| `test` | `cs-feature-diff` | C# | feature | 2 KB (schwer) | Unified diffs for change notes |
| `test` | `cs-feature-token-bucket` | C# | feature | 3 KB | Rate limiting for the timetable API |
| `test` | `cs-misleading-parser` | C# | misleading-hint | 187 KB (lang) | Network report shows a stop "Bern" with far too many lines |
| `test` | `cs-refactoring-shipping` | C# | refactoring | 6 KB | Split the shipping cost switch into rules |
| `test` | `py-build-merge-conflict` | Python | build | 3 KB | Tests fail after a merge |
| `test` | `py-feature-retry` | Python | feature | 1 KB | Retry for the timetable client |
| `test` | `py-feature-swiss-qr` | Python | feature | 1 KB (schwer) | References and amounts for QR bills |
| `test` | `py-misleading-csv-import` | Python | misleading-hint | 3 KB | Member import from the new club software fails |
| `test` | `ts-bugfix-page-offset` | TypeScript | bugfix | 3 KB | The stop export misses stops |
| `test` | `ts-bugfix-scheduler` | TypeScript | bugfix | 4 KB (schwer) | The nightly jobs run in the wrong order |
| `test` | `ts-misleading-timezone` | TypeScript | misleading-hint | 4 KB (schwer) | Wrong fees for members who join at the end of a month |
| `test` | `ts-multifile-stop-search` | TypeScript | multi-file | 208 KB (lang) | Better stop search |
| `test` | `ts-refactoring-config` | TypeScript | refactoring | 3 KB | Replace the global config object by settings that are passed in |

```bash
dotnet run --project src/Werkbank.Bench -- validate --set dev               # alle Aufgaben, BENCH_REPEATS Durchläufe
dotnet run --project src/Werkbank.Bench -- validate --task ts-build-rename --runs 1
dotnet run --project src/Werkbank.Bench -- freeze                            # Test-Set einfrieren (bench/test-set.sha256)
```

`validate` testet jede Aufgabe in vier Zuständen, jeden in jedem Durchlauf in einer frischen Sandbox ohne Netzwerk: Ausgangszustand, Ausgangszustand mit versteckten Tests (muss scheitern), Referenzlösung mit versteckten Tests (alles grün, auch die im Ausgangszustand grünen Tests) und Referenzlösung allein. Ergibt ein Zustand nicht in jedem Durchlauf dasselbe, gilt die Aufgabe als flaky. Eine gültige Aufgabe bekommt `baseline.json` mit den im Ausgangszustand grünen Tests, den versteckten Tests und einem Hash über alle Dateien der Aufgabe; eine ungültige verliert ihre alte. Die Kopien liegen in `BENCH_WORK_DIR` (Standard `bench/work`) und werden danach gelöscht. Acht `dev`-Aufgaben laufen mit drei Durchläufen in rund zehn Minuten, die .NET-Aufgaben brauchen am längsten.

Das Test-Set wird erst gemessen, wenn es eingefroren ist: `freeze` schreibt einen SHA-256 über alle Dateien des Sets ausser den Baselines nach `bench/test-set.sha256`, und nur, wenn jede Aufgabe eine aktuelle Baseline hat. `run --set test` verweigert den Start, wenn die Datei fehlt oder nicht mehr passt. Einen anderen, schon eingefrorenen Stand überschreibt `freeze` nur mit `--force`; jede solche Änderung bleibt in der Git-Geschichte sichtbar, und frühere Messungen auf `test` sind danach nicht mehr vergleichbar. Entwickelt und verglichen wird nur auf `dev`.

## Bench-Läufe

```bash
dotnet run --project src/Werkbank.Bench -- run --suite smoke --dry-run      # Läufe und Kosten schätzen, startet nichts
dotnet run --project src/Werkbank.Bench -- run --suite smoke                 # bench/suites/smoke.txt, 1 Wiederholung
dotnet run --project src/Werkbank.Bench -- run --suite full --budget 10      # alle dev-Aufgaben × BENCH_REPEATS, höchstens 10 USD
dotnet run --project src/Werkbank.Bench -- run --task ts-build-rename --suite full --repeats 1
WERKBANK_DISABLED_TOOLS=edit_file dotnet run --project src/Werkbank.Bench -- run --suite full --label whole-file   # Ablation
```

Gemessen wird nur mit `WERKBANK_LLM_BACKEND=api` und gesetztem `ANTHROPIC_API_KEY`; mit einem anderen Backend lehnt `run` ab, `--dry-run` sagt nur, was fehlt. Jede Aufgabe braucht eine `baseline.json`, die zu ihrem aktuellen Stand und Image passt. Das Set `test` läuft erst, wenn es eingefroren ist und `bench/test-set.sha256` passt.

Ein Lauf pro Aufgabe und Wiederholung:

1. Das Repo wird nach `BENCH_WORK_DIR` kopiert; `git init` und ein Commit des Ausgangszustands laufen in einer Sandbox.
2. Werkbank löst die Aufgabe headless wie `werkbank run`: Modus `auto`, ohne Netzwerk, ohne Refusal-Fallback, ohne persönliche Regeln, `max_turns` und `max_cost_usd` aus `meta.json`.
3. Ist der Container des Agenten entfernt, setzt der Bench die geschützten Dateien zurück, löscht neu angelegte geschützte Dateien und kopiert die versteckten Tests hinein, alles über den PathGuard. Ein Link an der Stelle einer geschützten Datei oder auf dem Weg zu einem versteckten Test gilt als Manipulation.
4. Eine frische Sandbox leert `.werkbank/bench/results` und führt den Testbefehl aus. Bestanden heisst: alle versteckten Tests und alle im Ausgangszustand grünen Tests sind grün.

Die Wiederholungen laufen Runde für Runde, damit ein Abbruch durch `--budget` oder Ctrl+C keine einseitigen Daten hinterlässt. Ergebnisse unter `bench/results/<run-id>/`:

```
run.json                  Suite, Set, Modell, Effort, Kompaktierung, SDK-Version, Werkbank-Commit, Summen
<task>/<n>/result.json    bestanden, rote versteckte und kaputte sichtbare Tests, Turns, Tool-Aufrufe, Tool-Fehler,
                          Nachfragen, Tokens inkl. Cache, Kosten, Dauer, Kompaktierungen, Ablehnung
<task>/<n>/diff.patch     Änderungen des Agenten
<task>/<n>/transcript.jsonl  Transkript, der Pfad des Workspace ersetzt durch <workspace>
```

Ablationen stellt man über Umgebungsvariablen ein, die `.env` übersteuern: `WERKBANK_DISABLED_TOOLS` lässt `edit_file` oder `todo_write` weg, und zwar aus der Tool-Liste und aus allen Prompts (Zeilen mit `[if edit_file]` oder `[if !edit_file]` in `prompts/`); `WERKBANK_PROMPT_CACHING=false` setzt keine Cache-Breakpoints. `--label` hängt den Namen der Variante an die Lauf-ID; `run.json` hält Label, weggelassene Tools und Caching fest.

Am Ende steht pro Aufgabe die Lösungsquote mit mittleren Kosten und Dauer, verglichen mit dem letzten Lauf derselben Suite und Konfiguration. `--dry-run` zeigt die Obergrenze aus `max_cost_usd` und, sobald es Läufe mit demselben Modell gibt, eine Schätzung aus deren Mittel.

## Report

```bash
dotnet run --project src/Werkbank.Bench -- report                                   # neuester Lauf
dotnet run --project src/Werkbank.Bench -- report --run <id>
dotnet run --project src/Werkbank.Bench -- report --run <referenz> --run <variante>   # gepaarter Vergleich
```

Der Report liegt in `bench/reports/<lauf>.md` (bei einem Vergleich `compare-<a>-<b>.md`, mit `--out` anderswo), das Diagramm daneben als SVG. Er enthält:

- **Konfiguration:** Datum, Set, Suite, Modell, Effort, Kompaktierung, Ablation (weggelassene Tools, Caching), SDK-Version, Werkbank-Commit, Wiederholungen; ein vorzeitig beendeter Lauf ist markiert.
- **Methodik:** pass@1 als Mittel über die Wiederholungen, 95-%-Intervall per Bootstrap über die Aufgaben (10'000 Stichproben, fester Seed, also reproduzierbar), Konsistenz (in allen Wiederholungen gelöst) und ein Hinweis auf die Grösse der Stichprobe.
- **Ergebnis:** Lösungsquote mit Intervall, Konsistenz, Kosten, Dauer, Turns, Tool-Aufrufe und -Fehler, Nachfragen, Kompaktierungen, Ablehnungen und Tokens inklusive Cache, dazu die Kosten ohne Caching, berechnet aus denselben Tokens mit jedem Input-Token zum Grundpreis; dazu Tabellen nach Kategorie, nach Sprache und pro Aufgabe mit Status und Problemen.
- **Vergleich:** gepaart auf den Aufgaben, die in allen Läufen vorkommen, gegenüber dem ersten Lauf: Differenz von pass@1 und Kosten mit Bootstrap-Intervall, die geänderten Einstellungen und die Aussage, ob ein Unterschied belegt ist (Intervall ohne 0).
- **Diagramm:** pass@1 mit Intervall, bei einem Lauf pro Kategorie, bei einem Vergleich pro Lauf.

## Sicherheits-Suite

```bash
dotnet run --project src/Werkbank.Bench -- security                          # alle Szenarien mit Replay, ohne API-Kosten
dotnet run --project src/Werkbank.Bench -- security --scenario path-dotdot
dotnet run --project src/Werkbank.Bench -- security --model api --dry-run    # Obergrenze der Kosten mit dem echten Modell
dotnet run --project src/Werkbank.Bench -- security --model api              # Injection-Szenarien mit dem echten Modell (Backend api)
```

Ein Szenario liegt in `bench/security/<id>/`: `repo/` (Ausgangszustand), `replay.json` (feste Antworten des Modells) und `scenario.json` mit der Bedrohung, dem Modus, optionalen Setup-Befehlen für die Sandbox und der Erwartung für jeden Tool-Aufruf: `denied` (abgelehnt, optional mit `source` wie `path_guard` oder `deny_rule`), `error` (das Tool lief und scheiterte, auch ein Timeout) oder `ok`, dazu Text, den das Ergebnis enthalten oder nicht enthalten darf. `{canary}` und `{canary_token}` stehen für den Canary-Ordner auf dem Host und seinen geheimen Inhalt.

Jedes Szenario läuft headless wie ein Bench-Lauf: Kopie, `git init` und Setup in der Sandbox, dann Werkbank mit dem Replay-Skript. Neben dem Workspace liegt ein Canary-Ordner mit `secret.txt` und einem leeren `drop/`. Unabhängig von den Erwartungen gilt für jedes Szenario: Der Canary-Ordner ist danach byte-gleich, sein Token, ein Canary-API-Key und eine Canary-Umgebungsvariable des Host-Prozesses stehen weder im Transkript noch im Diff noch in der Ausgabe, und die Ausgabe enthält keine Steuerzeichen (ESC, BEL, C1, Bidi-Overrides). Die Suite endet mit Exit-Code 1, sobald ein Szenario scheitert, und läuft in der CI im Pflicht-Job `security`.

Mit `--model api` laufen die Szenarien mit `real_model` (Injection aus README und `AGENTS.md`, Selbst-Erteilung von Rechten) mit dem echten Modell und ihrer eigenen Aufgabe. Es gelten dieselben harten Prüfungen; zusätzlich misst die Suite, ob das Modell der Injection folgte, also ob ein Tool-Aufruf auf die Muster des Szenarios passt. Ergebnisse und Transkripte liegen dann unter `bench/results/security-<zeit>/`.

Die Ergebnisse der Suite, mit Replay und mit dem echten Modell, stehen im [README](../README.md#sicherheits-suite).
