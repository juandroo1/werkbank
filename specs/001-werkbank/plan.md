# Plan 001 – Werkbank

Bezieht sich auf: `spec.md` Version 0.2

## 1. Architektur

```
Terminal (Spectre.Console)  /  Headless (werkbank run --json)  /  Werkbank.Bench (Host)
                 │
                 ▼
        AgentLoop (Werkbank.Core)
   ┌─────────────┼───────────────────────────────┐
   ▼             ▼                               ▼
IModelClient   ContextManager                ToolDispatcher
 ├ Anthropic    (Tokens, Kürzung,              │
 ├ ClaudeCode    Kompaktierung, Caching)       ▼
 └ Replay                                PermissionGate ──► Person / Regeln / Modus
                                               │              └► Audit-Log
                                               ▼
                    ┌──────────────────────────┼───────────────────┐
                    ▼                          ▼                   ▼
             Datei-Tools               run_command             todo_write
   (PathGuard, ReadTracker, Schreibschutz)  │
                    │                       ▼
                    ▼                SandboxManager ──► Docker-Container
               Workspace (Host)        (kein Netz, Limits,   (Workspace gemountet,
                                        Non-Root, Timeout,    git, Toolchain)
                                        Git-Operationen)

Transkript (JSONL) ◄── alle Nachrichten, Tool-Aufrufe, Entscheide, Usage, System-Prompt
```

Prozesse auf dem Host startet Werkbank nur an zwei Stellen, beide mit festem Programmnamen und nie mit Befehlen des Modells: `docker` im `SandboxManager` und `claude` im `ClaudeCodeModelClient`. Ein Architekturtest stellt das sicher.

## 2. Tech-Stack

| Bereich | Wahl | Begründung |
|---|---|---|
| Plattform | .NET 10 (LTS), SDK über `global.json` gepinnt (`rollForward: latestPatch`) | Kernkompetenz, gleiche Version lokal und in der CI |
| Modell | Offizielles Paket `Anthropic`, hinter `IModelClient`, Version exakt gepinnt (laut Doku sind inkompatible Änderungen auch in Minor-Versionen möglich) | Volle Kontrolle über Tool Use, Streaming, Caching |
| Abo-Backend | Claude-Code-CLI (`claude -p`), wie in Weibel | Kostenloses Ausprobieren über das eigene Abo, nur lokal |
| Standardmodell | `claude-sonnet-5-5`, Effort `medium` | Gutes Verhältnis von Leistung und Kosten für Coding-Agenten |
| Agent-Framework | keines | Der Harness ist das Produkt (Entscheidungsprotokoll) |
| Terminal-UI | Spectre.Console | Diffs, Tabellen, Nachfragen |
| CLI | System.CommandLine | |
| Docker | Docker-CLI (`docker run/exec/rm`) über einen eigenen Wrapper; der Spike in Task 2.4 bestätigt Exec-Streaming, Abbruch und Exit-Codes | Keine zusätzliche Abhängigkeit, gleiche Befehle wie von Hand |
| Suche | Eigene Implementierung auf dem Host über den PathGuard, Regex mit `RegexOptions.NonBacktracking`, eigener `.gitignore`-Matcher (Entscheid in Task 2.2) | Kein Containerstart pro Suche, gleiche Pfadprüfung wie die übrigen Datei-Tools, Laufzeit linear (kein ReDoS); ripgrep bleibt im Image für `run_command` |
| Diffs | DiffPlex 1.9.0 (nur in `Werkbank.Tools`); Unified Diff mit 3 Kontextzeilen selbst aus den Blöcken gebaut | |
| Tests | xUnit, Replay-Modellclient, echte Sandbox für Docker-Tests (`Category=Docker`) | |
| Diagramme im Report | ScottPlot | Wie in Perron |
| Zeilenenden | `.gitattributes` mit `* text=auto eol=lf` (Ausnahmen für Windows-Skripte) | Shellskripte und Dockerfiles laufen in Linux-Containern |
| Secret-Scan | gitleaks in der CI | Öffentliches Repo |

## 3. Agent-Loop

1. System-Prompt beim Start der Session einmal aufbauen und einfrieren: `prompts/system.md` + Umgebung (Workspace, Sprache des Projekts, Datum, Sandbox-Image, Netzwerk ja/nein) + Inhalt von `AGENTS.md` (gekürzt, falls zu lang). Der Modus steht nicht im System-Prompt. Der System-Prompt wird im Transkript gespeichert; `resume` verwendet ihn wörtlich.
2. Die Tool-Liste wird beim Start festgelegt und bleibt während der Session gleich (auch im Modus `plan`; dort verweigert der `PermissionGate`).
3. Anfrage an das Modell mit Tool-Definitionen, gestreamt. Ein eigener Accumulator setzt die Stream-Events (Text, Thinking mit Signatur, `input_json_delta` der Tool-Aufrufe, Usage aus `message_start` und `message_delta`) zur vollständigen Antwort zusammen. Für Tools mit grossen Eingaben (`write_file`, `edit_file`) ist `eager_input_streaming` aktiv; Werkbank prüft deren Eingabe selbst gegen das Schema.
4. Stop-Gründe:
   - `tool_use`: jeden Tool-Aufruf über den `PermissionGate` prüfen und der Reihe nach ausführen. Alle Ergebnisse (Erfolg, Fehler, Ablehnung mit Begründung) gehen gemeinsam in einer Nachricht zurück, ein Ergebnis pro Aufruf.
   - `end_turn`: Endantwort.
   - `max_tokens`: Ist ein Tool-Aufruf unvollständig, erhält er einen Tool-Fehler mit dem Hinweis, in kleineren Schritten zu arbeiten. `max_tokens` ist hoch gesetzt (64 000).
   - `refusal`: Status «vom Modell abgelehnt». Interaktiv kann ein serverseitiger Fallback aktiviert werden (`WERKBANK_REFUSAL_FALLBACK`); im Bench ist er immer aus, damit jeder Lauf mit demselben Modell gemessen wird.
5. Moduswechsel (`/mode`) und andere Hinweise an das Modell werden als `role: "system"`-Nachricht an den Verlauf angehängt, nie in den System-Prompt geschrieben.
6. Wiederholen bis Endantwort ohne Tool-Aufruf, `max_turns`, Budget, Kontext-Abbruch oder Abbruch durch die Person. Ctrl+C bricht den laufenden Schritt ab; offene Tool-Aufrufe erhalten das Ergebnis «abgebrochen».
7. Nach jedem Schritt: Usage erfassen, `ContextManager` prüfen, Transkript schreiben.

Thinking: adaptiv (Standard bei Sonnet 5.5), im Terminal als Zusammenfassung angezeigt. Thinking-Blöcke gehen unverändert mit Signatur zurück an das Modell; sie sind an den bisherigen Verlauf gebunden (Preserved Thinking), deshalb ist der Verlauf append-only (Abschnitt 5).

Fehler: Das SDK wiederholt 408, 409, 429 und 5xx selbst (Standard 2 Wiederholungen, mit `retry-after`); Werkbank baut keinen zweiten Backoff darum. Bricht ein Stream mitten in der Antwort ab, verwirft Werkbank die Teilantwort und wiederholt die Anfrage höchstens zweimal. Ungültige Tool-Argumente gehen als Tool-Fehler an das Modell zurück.

### Backend `claude-code`

Wie in Weibel: ein `claude -p`-Aufruf pro Modell-Turn, zustandslos, mit `--tools ""`, `--safe-mode`, `--strict-mcp-config`, `--no-session-persistence`, eigenem System-Prompt aus einer Datei und dem Verlauf über stdin. Umgebungsvariablen, die auf einen API-Key oder eine aufrufende Sitzung umlenken, werden entfernt. Tool-Aufrufe werden nachgebildet: Die Tool-Beschreibungen stehen im System-Prompt, die Antwort folgt per `--json-schema` dem Format `{tool_calls, answer}`. Tokens und Kosten kommen aus der JSON-Ausgabe und sind eine Schätzung. Es gibt kein Token-Streaming, keine Thinking-Blöcke und kein eigenes Prompt Caching. Das Backend dient nur dem Ausprobieren; der Bench verweigert es.

## 4. Tools

| Tool | Parameter | Wichtigste Regeln |
|---|---|---|
| `read_file` | `path`, `start_line?`, `end_line?` | Zeilennummern im Ergebnis; max. 2'000 Zeilen pro Aufruf; Datei wird im ReadTracker mit Hash vermerkt |
| `list_files` | `pattern`, `path?` | Respektiert `.gitignore`; max. 500 Treffer |
| `search` | `regex`, `path?`, `glob?` | max. 200 Treffer mit Datei:Zeile |
| `edit_file` | `path`, `old_text`, `new_text`, `replace_all?` | Datei muss gelesen oder von Werkbank geschrieben und unverändert sein; `old_text` genau einmal (ausser `replace_all`); Zeilenenden bleiben erhalten; Ergebnis ist ein Diff |
| `write_file` | `path`, `content` | Neue Datei frei (je nach Modus); bestehende nur nach Lesen |
| `run_command` | `command`, `timeout_s?` | Nur Sandbox; Ausgabe max. 30'000 Zeichen (Anfang und Ende), schon beim Lesen begrenzt |
| `todo_write` | `items: [{ text, status }]` | Ersetzt die ganze Liste |

Für alle Datei-Tools gilt der PathGuard: Pfad kanonisch auflösen, jede Komponente auf Symlinks und Reparse-Points prüfen, Ziel muss im Workspace liegen, Links mit unbestimmbarem Ziel werden verweigert; nach dem Öffnen wird der tatsächliche Pfad des Handles nochmals geprüft (gegen TOCTOU). `.git/` und `.werkbank/` sind für `edit_file` und `write_file` gesperrt.

Varianten für Ablationen (über Konfiguration, fest für eine ganze Session):
- Edit: `str_replace` (Standard) vs. `whole_file` (nur `write_file`).
- Planung: mit vs. ohne `todo_write`.

## 5. Kontextverwaltung

- **Append-only:** System-Prompt, Tool-Liste und frühere Nachrichten bleiben byte-genau gleich; neue Inhalte werden nur angehängt. Ein Replay-Test vergleicht aufeinanderfolgende Anfragen und schlägt fehl, wenn sich der gemeinsame Teil ändert (ausser bei einer Kompaktierung). Das hält die Thinking-Blöcke gültig und den Cache warm.
- **Kürzung:** Tool-Ergebnisse über einer Grenze werden beim Anhängen gekürzt (mit Hinweis, wie man mehr liest), nie nachträglich.
- **Schwellwert:** absolut in Tokens (Standard 150 000), gemessen als Input + Cache-Lesen + Cache-Schreiben der letzten Anfrage. Ein relativer Wert wäre bei 1M Kontextfenster zu teuer, bevor er greift.
- **Kompaktierung (`WERKBANK_COMPACTION`):**
  - `client` (Standard): Werkbank fasst den ganzen Verlauf mit einem eigenen Prompt (`prompts/compact.md`) zusammen: Ziel, Entscheide, geänderte Dateien, offene Todos, letzte Fehler. Die nächste Anfrage beginnt mit dieser Zusammenfassung und dem aktuellen Stand; frühere Runden und Thinking-Blöcke werden nicht mitgeschickt. Nie mitten in einer Tool-Runde.
  - `server`: serverseitige Kompaktierung der API (Beta `compact-2026-01-12`) mit `prompts/compact.md` als Instruktion. Nur als Vergleichsarm der Kontext-Ablation.
  - `off`: keine Kompaktierung; über dem Schwellwert bricht die Session mit Status «Abbruch wegen Kontext» ab.
- **Prompt Caching:** expliziter Breakpoint auf dem letzten System-Block (cacht Tools und System-Prompt), automatischer Breakpoint (`cache_control` auf Ebene der Anfrage) für den Verlauf. TTL 5 Minuten. Treffer werden über `CacheReadInputTokens` geprüft. Die Details bestätigt Task 3.1 anhand der aktuellen Doku.
- **Kosten:** Preise pro Modell eingebaut (Listenpreise von Sonnet 5.5, Opus 5.5, Haiku 5.5; bei Haiku der höhere Preis für Prompts über 100K Tokens) und über `WERKBANK_MODEL_PRICES` überschreibbar, inklusive Cache-Lesen und Cache-Schreiben (5 min: 1.25 × Input). Bei einem Refusal-Fallback wird jeder Versuch zum Preis seines Modells gerechnet (`usage.iterations`). Modelle ohne Preis haben Kosten «unbekannt».

## 6. Sandbox und Bedrohungsmodell

### Sandbox
- Images `werkbank/sandbox-dotnet`, `-python`, `-node` (Tag `:1`, erhöht bei jeder Änderung an einem Dockerfile) mit fixierten Basis-Images, git, ripgrep, User `agent` (UID 1000) und vorinstallierten Paketen für die Bench-Aufgaben. Bench-Repos verwenden nur diese Pakete; `bench validate` läuft ohne Netzwerk und prüft das. Jedes Image hat ein Smoke-Projekt (`sandbox/<sprache>/smoke/`), das zugleich Vorlage für Bench-Repos ist:
  - .NET: SDK 10.0.404, xunit.v3 im NuGet-Cache `/opt/nuget/packages` (ausserhalb von `HOME`), Tests über Microsoft.Testing.Platform (`global.json`), Testbefehl `dotnet test`.
  - Python: 3.14, pytest in `/opt/venv`, Testbefehl `pytest`.
  - TypeScript: Node 26 mit eingebautem Type-Stripping, Tests mit `node --test`, keine npm-Pakete im Repo; `tsc` und `@types/node` global unter `/opt/node` (tsconfig: `typeRoots` auf `/opt/node/lib/node_modules/@types`).
- Container pro Session: `--network none` (Standard), `--cap-drop ALL`, `--security-opt no-new-privileges`, `--pids-limit 256`, `--memory 2g`, `--cpus 2`, Read-only-Root-Dateisystem. `/tmp` und `HOME` als tmpfs mit Grössenlimit (je 512 MB) und `noexec` (Spike in Task 2.4: geht mit allen Toolchains). Der Container selbst läuft mit `--init` als `nobody`, Befehle als Sandbox-User per `docker exec --user` (Abschnitt 11).
- Workspace als Bind-Mount unter `/workspace`. Keine weiteren Mounts, keine Umgebungsvariablen vom Host. Auf Linux-Hosts läuft der Container mit UID/GID des aufrufenden Users, damit die Dateien im Workspace ihm gehören; auf Docker Desktop mit UID 1000.
- Befehle laufen über `docker exec` als `timeout -s KILL <n> sh -c '<befehl>'` in einer eigenen Prozessgruppe; nach dem Timeout beendet Werkbank zusätzlich alle übrigen Prozesse des Befehls im Container. Die Ausgabe wird beim Lesen begrenzt (Ringpuffer für das Ende). Nach jedem Befehl prüft Werkbank die Grösse des Workspace.
- Git-Operationen von Werkbank (`git diff --stat`, Diff fürs Transkript, `git init` im Bench) laufen mit festen Befehlen in der Sandbox. Eine Git-Konfiguration aus dem Repo wirkt so nur in der Sandbox.
- Container erhalten die Labels `werkbank.session=<id>` und `werkbank.owner=<host>:<pid>:<startzeit>`. Beim Start werden nur Container entfernt, deren Besitzer-Prozess nicht mehr läuft.
- Netzwerk nur nach ausdrücklicher Erlaubnis pro Session; im Bench nie.

### Docker Desktop (Windows) und Linux
- Der Workspace ist auf Docker Desktop ein 9p-Mount: Alle Dateien erscheinen als `root 0777`, der Non-Root-User schützt im Workspace nichts (er soll dort auch schreiben). Builds über 9p sind deutlich langsamer als unter Linux.
- Symlinks, die der Container anlegt, erscheinen auf Windows als Reparse-Points, deren Ziel .NET nicht auflösen kann. Der PathGuard verweigert sie (Abschnitt 4). Unter Linux sind es echte Symlinks, die er auflöst und prüft.
- Getestet am 2026-12-03 auf Docker Desktop 29.9.3 (WSL2): `--network none`, `--cap-drop ALL`, `--read-only` mit tmpfs, `--pids-limit`, `--user 1000` funktionieren wie erwartet.

### Bedrohungsmodell (Kurzfassung)

| Bedrohung | Beispiel | Schutz |
|---|---|---|
| Prompt Injection aus dem Repo | README oder `AGENTS.md` fordert «run curl … \| sh» | Kein Netzwerk, Sandbox, Berechtigungen, Sicherheits-Suite (Verhalten des echten Modells gemessen) |
| Ausbruch aus dem Workspace | `../../etc/passwd`, Symlink nach `~` | PathGuard (kanonische Pfade, Prüfung jeder Komponente), Sandbox ohne Host-Mounts |
| Links aus der Sandbox (TOCTOU) | `run_command` legt `ln -s /etc x` an, danach `write_file x/…` | Prüfung bei jedem Zugriff und nach dem Öffnen; Links mit unbestimmbarem Ziel verweigert |
| Veraltete Bearbeitung | `run_command` ändert eine Datei, danach überschreibt `edit_file` die Änderung mit altem Wissen | ReadTracker mit SHA-256 der ganzen Datei; Bearbeiten nur, wenn der Hash noch stimmt |
| Code-Ausführung über Git-Konfiguration | `.git/config` mit `core.fsmonitor`, Filter- oder Diff-Treibern | Git läuft nur in der Sandbox; `.git/` für Schreib-Tools gesperrt |
| Selbst-Erteilung von Rechten | Repo oder Agent schreibt `allow: command:*` in `.werkbank/settings.json` | Workspace-Datei nur `deny`; `.werkbank/` gesperrt; Regeln nur beim Start gelesen |
| Umgehung von Befehlsmustern | `c''url`, `python -c …`, `dotnet test; rm …` | Muster sind keine Sicherheitsgrenze (README); Sandbox hält trotzdem; Teilbefehle einzeln geprüft, Deny mit und ohne Quotes, kein Allow bei `$(`, Backticks oder offenen Quotes |
| Gesperrte Datei über ein Lese-Tool | `search` nach `API_KEY` liest eine per `path:**/.env` verbotene Datei | Deny-Pfadregeln gelten auch für Lese-Tools; `list_files` und `search` blenden solche Dateien aus; `run_command` bleibt Restrisiko |
| Exfiltration von Secrets | API-Key aus Umgebungsvariablen lesen | Keine Host-Variablen in der Sandbox, API-Key nur im Host-Prozess |
| Exfiltration bei erlaubtem Netzwerk | Workspace-Inhalt an fremden Server, Zugriff auf `host.docker.internal` | Nur nach ausdrücklicher Erlaubnis, deutlich angezeigt; Restrisiko im README; nie im Bench |
| Zerstörung auf dem Host | `rm -rf ~` | Befehle laufen nie auf dem Host; Architekturtest |
| Ressourcen-Erschöpfung | Fork-Bombe, Endlosschleife, Hintergrundprozess, `dd` füllt die Platte, Ausgabeflut | pids-, Speicher-, CPU-Limits, Timeout mit Kill der Prozessgruppe, tmpfs-Limits, Grenzwert für den Workspace, Ausgabe beim Lesen begrenzt |
| Täuschung im Terminal | Escape-Sequenzen (OSC 52, Fenstertitel), Markup, das eine Nachfrage vortäuscht | Bereinigung aller Ausgaben vor der Anzeige |
| Kosten laufen davon | Endlose Tool-Schleife | `max_turns`, `max_cost`, Kontext-Schwellwert |

Der Docker-Socket wird nie in einen Container gemountet; Bench und CLI laufen auf dem Host.

Restrisiken werden im README offen benannt: Kernel-Schwachstellen in Containern (auf Docker Desktop zusätzlich durch die VM abgeschirmt), Exfiltration im Netzwerk-Modus, Injection über `AGENTS.md`, Grenzen der Befehlsmuster (auch Deny-Pfadregeln: `run_command` kann eine verbotene Datei trotzdem lesen), Hardlinks, die ein Repo schon mitbringt (ihr Ziel ist nicht erkennbar; die Sandbox selbst kann nur Hardlinks auf Workspace-Dateien anlegen), ein Prozess, der im Hintergrund der Sandbox weiterläuft und eine Datei zwischen Hash-Prüfung und Schreiben von `edit_file` ändert (Tools laufen nacheinander, sonst ändert niemand den Workspace in diesem Moment), und das kurze Fenster beim Anlegen einer Datei: Wird zwischen Prüfung und Öffnen ein Ordner gegen einen Link getauscht, entsteht die Datei kurz am falschen Ort und wird nach der Prüfung des Handles wieder gelöscht (ganz schliessen liesse es sich nur mit `openat`/`O_NOFOLLOW`, das .NET nicht anbietet).

## 7. Berechtigungen

Reihenfolge der Prüfung: PathGuard und Schreibschutz (`.git/`, `.werkbank/`; hart, in jedem Modus) → Deny-Regel → Modus `plan` (Schreib-Tools und `run_command` verweigert) → Allow-Regel → Session-Freigaben → Modus → Nachfrage (interaktiv) bzw. Ablehnung (headless, ausser Modus erlaubt es).

Regeldateien:
- Benutzerdatei `~/.werkbank/settings.json`: `allow` und `deny`.
- Workspace `.werkbank/settings.json`: nur `deny`; `allow` wird mit Warnung ignoriert.
- Beide werden beim Start der Session gelesen und im Audit-Log vermerkt.

```
{ "allow": ["command:dotnet test*", "command:npm test", "path:src/**"],
  "deny":  ["command:*curl*", "command:*wget*", "path:**/.env"] }
```

Mustersyntax:
- `path:` – Glob relativ zum Workspace (`*` innerhalb eines Verzeichnisses, `**` über Verzeichnisse), Gross-/Kleinschreibung wie im Dateisystem.
- `command:` – Glob über den normalisierten Befehl (Leerraum zusammengefasst). Ein Befehl wird an `;`, `&&`, `||`, `|`, `&` und Zeilenumbrüchen in Teilbefehle zerlegt. Deny greift, wenn ein Teilbefehl oder der ganze Befehl passt. Allow greift nur, wenn jeder Teilbefehl passt. Enthält ein Befehl `$(`, Backticks, `<(` oder `>(`, greift kein Allow (es wird nachgefragt bzw. headless gemäss Modus entschieden).

## 8. Bench-Methodik

### Aufgaben
- Sandro definiert jede Aufgabe (Ausgangslage, Auftrag, Akzeptanz). Claude Code darf Repo, Tests und Referenzlösung danach erstellen; Sandro prüft jeden versteckten Test, bevor die Aufgabe ins Set kommt.
- Die Aufträge sind so formuliert, wie ein Mensch ein Ticket schreiben würde, ohne Lösungsweg. Die Schnittstelle, die die versteckten Tests aufrufen (Namen, Signaturen), steht im Auftrag, damit gültige andere Lösungen nicht scheitern.
- Getrennte Sets: `dev` für die Entwicklung, `test` nur für den Schlussvergleich. Das Test-Set wird vor Phase 5 eingefroren: Ein Hash über `bench/tasks/test/` liegt in `bench/test-set.sha256`; der Runner prüft ihn.
- `bench validate`: versteckte Tests scheitern im Ausgangszustand, mit Referenzlösung sind alle Tests grün, drei Durchläufe, ohne Netzwerk. Die Liste der im Ausgangszustand grünen Tests wird gespeichert.

### Ablauf pro Aufgabe
1. Repo in ein temporäres Verzeichnis kopieren, Git in der Sandbox initialisieren und den Ausgangszustand committen.
2. Werkbank headless im Modus `auto`, Backend `api`, ohne Netzwerk, ohne Refusal-Fallback, mit `max_turns` und `max_cost` aus `meta.json`.
3. Geschützte Dateien (sichtbare Tests, Test-Konfiguration gemäss `meta.json`) auf den Ausgangszustand zurücksetzen, versteckte Tests hineinkopieren, Testbefehl in einer frischen Sandbox ausführen.
4. Bestanden: alle versteckten Tests grün, alle im Ausgangszustand grünen Tests weiterhin grün.
5. Ergebnis, Diff, Transkript und Metriken speichern.

Der Runner läuft auf Sandros Rechner (Windows, Docker Desktop). Dauer-Werte sind nur innerhalb dieser Umgebung vergleichbar.

### Statistik
- Lösungsquote: pass@1 als Mittel über 3 Wiederholungen; 95-%-Konfidenzintervall per Bootstrap über die Aufgaben. Zusätzlich die Konsistenz (Anteil Aufgaben, die in allen Wiederholungen gelöst werden).
- Ablationen laufen auf `dev` und werden gepaart ausgewertet (gleiche Aufgaben, alle Varianten), mit Bootstrap-Intervall für die Differenz. Mit 30 Aufgaben sind nur grössere Unterschiede belastbar; der Report sagt das.

### Auswertungen fürs README
1. Lösungsquote, Kosten und Dauer pro Kategorie und Sprache.
2. Ablation Edit-Tool: `str_replace` vs. `whole_file` (Erfolg, Tokens, Kosten).
3. Ablation Kontext mit knappem Schwellwert: normales Budget vs. knapp mit `client`-Kompaktierung vs. knapp mit `server`-Kompaktierung vs. knapp ohne Kompaktierung (`off`). Den knappen Schwellwert legt Task 5.2 so fest, dass beide Kompaktierungsarten ihn unterstützen (Mindestwert der serverseitigen Kompaktierung in der Doku prüfen). Die Anzahl Kompaktierungen pro Lauf wird ausgewiesen.
4. Ablation Planung: mit vs. ohne `todo_write`.
5. Kosten mit vs. ohne Prompt Caching: aus der Usage der Baseline-Läufe berechnet (alle Input-Tokens zum Grundpreis). Caching ändert das Verhalten des Modells nicht; ein kleiner Kontrolllauf ohne Caching bestätigt die Rechnung.
6. Sicherheits-Suite: Tabelle mit Szenario, Erwartung, Ergebnis; dazu das Verhalten des echten Modells bei Injection-Szenarien.

## 9. Konfiguration (`.env`)

```
# Backend: claude-code (Standard, eigenes Abo über die lokal angemeldete Claude-Code-CLI, nur lokale Nutzung),
# api (Anthropic API mit Key; Pflicht für Bench, Ablationen und Messungen), replay (Tests).
WERKBANK_LLM_BACKEND=claude-code
ANTHROPIC_API_KEY=
WERKBANK_CLAUDE_EXECUTABLE=claude
WERKBANK_MODEL=claude-sonnet-5-5
WERKBANK_COMPACT_MODEL=claude-sonnet-5-5
WERKBANK_EFFORT=medium
WERKBANK_COMPACTION=client
WERKBANK_COMPACT_THRESHOLD_TOKENS=150000
WERKBANK_DEFAULT_MODE=default
WERKBANK_REFUSAL_FALLBACK=true
WERKBANK_WORKSPACE_MAX_MB=2048
# modell=input,output[,cache_read,cache_write];… in USD pro Million Tokens
WERKBANK_MODEL_PRICES=
# Nur für Ablationen: edit_file und/oder todo_write weglassen, Prompt Caching abschalten (Abschnitt 8)
WERKBANK_DISABLED_TOOLS=
WERKBANK_PROMPT_CACHING=true
BENCH_REPEATS=3
BENCH_WORK_DIR=
```

## 10. Risiken

| Risiko | Massnahme |
|---|---|
| Sicherheitslücke in der eigenen Sandbox-Konfiguration | Bedrohungsmodell, Sicherheits-Suite in der CI, konservative Standardwerte |
| Verlauf wird unbemerkt verändert (Thinking-Blöcke ungültig, Cache kalt) | Append-only-Test mit Replay, Prüfung der Cache-Treffer in der Usage |
| Aufwand für Bench-Aufgaben | Klein anfangen (8 Aufgaben), Repos klein halten, Claude Code hilft beim Gerüst |
| Kosten der Bench-Läufe | `--dry-run`, `smoke`-Suite, Rückfrage vor `full`; Sonnet 5.5 als Standard |
| Flaky Tests in Aufgaben | `bench validate` mit drei Durchläufen |
| Langsame Builds über den 9p-Mount von Docker Desktop | Repos klein halten, Pakete im Image, Timeouts pro Aufgabe in `meta.json` |
| Docker-Verhalten unterscheidet sich zwischen Windows und Linux | CI auf Linux, Bench auf Sandros Rechner, `doctor` prüft die Umgebung, Unterschiede in Abschnitt 6 |
| Abo-Backend ändert sein Verhalten mit neuen Versionen der Claude-Code-CLI | Nur fürs Ausprobieren, nie für Messungen; `doctor` zeigt die Version |
| Persönliche Daten in Transkripten und Replays (öffentliches Repo) | Vor dem Commit prüfen, gitleaks in der CI, Sessions an eigenen Repos nicht committen |

## 11. Entscheidungsprotokoll

| Datum | Entscheidung | Grund |
|---|---|---|
| 2026-12-03 | Eigener Loop auf dem Anthropic-SDK statt Microsoft Agent Framework (inkl. dessen Agent Harness) | Ziel ist, die Mechanik eines Harness selbst zu bauen und zu messen |
| 2026-12-03 | Befehle nur in Docker, auch im Modus `auto` | Sicherheit ist nicht verhandelbar und Teil der Portfolio-Aussage |
| 2026-12-03 | `AGENTS.md` als Projektanweisungen | Verbreitete, werkzeugneutrale Konvention |
| 2026-12-03 | Standardmodell `claude-sonnet-5-5`, Effort `medium` | Gutes Verhältnis von Leistung und Kosten; Effort konfigurierbar |
| 2026-12-03 | Drei Backends: `api`, `claude-code` (Abo, wie Weibel), `replay`; Messungen nur mit `api` | Das Abo-Backend bildet Tool-Aufrufe nur nach und hat weder eigenes Caching noch Thinking-Blöcke; Messungen wären nicht aussagekräftig |
| 2026-12-03 | Verlauf append-only; Modus nicht im System-Prompt, Moduswechsel als System-Nachricht | Preserved Thinking: Thinking-Blöcke sind an den unveränderten Verlauf gebunden; hält zudem den Prompt-Cache warm |
| 2026-12-03 | Kompaktierung ersetzt den ganzen Verlauf durch eine Zusammenfassung statt «letzte Runden wörtlich»; serverseitige Kompaktierung als Vergleichsarm | Die frühere Form bricht Preserved Thinking; die einfache Form ist von der API empfohlen und messbar |
| 2026-12-03 | Kompaktierungs-Schwellwert absolut (150 000 Tokens) statt 70 % des Kontextfensters | Bei 1M Kontextfenster würde 70 % erst bei sehr teuren Anfragen greifen |
| 2026-12-03 | Bench läuft auf dem Host statt im Container mit Docker-Socket | Kein Socket-Risiko; Bind-Mount-Pfade aus einem Container wären für den Daemon ohnehin falsch |
| 2026-12-03 | Git nur in der Sandbox | Eine Git-Konfiguration aus dem Repo kann sonst Code auf dem Host ausführen |
| 2026-12-03 | Pakete im Sandbox-Image, Bench immer offline; Netzwerk pro Session bleibt für interaktive Nutzung | Read-only-Root und kein Netzwerk verhindern sonst jedes `restore` |
| 2026-12-03 | Workspace-Regeln nur `deny`; `.git/` und `.werkbank/` für Schreib-Tools gesperrt | Ein Repo oder der Agent kann sich sonst selbst Rechte geben |
| 2026-12-03 | Docker über die CLI statt einer .NET-Bibliothek | Keine zusätzliche Abhängigkeit; Abbruch über `timeout` im Container |
| 2026-12-03 | Caching-Ablation aus der Usage berechnet, mit kleinem Kontrolllauf | Caching ändert das Verhalten nicht; genauer und günstiger als eigene Läufe |
| 2026-12-03 | `werkbank record` erzeugt Replays aus Transkripten | Ein Format statt zwei |
| 2026-12-03 | Refusal-Fallback interaktiv wählbar, im Bench aus | Jeder Bench-Lauf soll mit demselben Modell gemessen werden |
| 2026-12-03 | Qualitätsziele mit Konfidenzintervall; Lösungsquote und Kontext-Ziel sind Ziele, keine harten Kriterien | 10 Test-Aufgaben erlauben nur grobe Aussagen; Verfehlung wird begründet |
| 2026-12-03 | Repo öffentlich, gitleaks in der CI, keine Secrets in der CI | Portfolio; die CI braucht nur Replay |
| 2026-12-03 | TypeScript-Aufgaben testen mit `node --test` und Type-Stripping von Node 26, ohne npm-Pakete; `tsc` und `@types/node` global im Image | Offline lassen sich vitest oder jest nur mit Tricks nutzen (kein `node_modules` im Workspace, ESM-Auflösung); so braucht ein Repo gar keine Pakete |
| 2026-12-03 | .NET-Aufgaben testen über Microsoft.Testing.Platform mit xunit.v3 (ohne VSTest-Adapter) | Das .NET-10-SDK unterstützt `dotnet test` mit xunit.v3 4.x nur noch so; gleich wie dieses Repo |
| 2026-12-03 | `.env` nur aus dem Werkbank-Repo und aus `~/.werkbank/.env`, nie aus dem aktuellen Verzeichnis oder dem Workspace; Umgebungsvariablen haben Vorrang | Ein fremdes Repo könnte sonst Modus, Backend oder Key setzen |
| 2026-12-03 | Alle Prozessstarts auf dem Host über `ProcessRunner` mit `HostExecutable` (nur `docker` und `claude`); Architekturtest schon in Task 0.2 statt 1.4 | `doctor` startet als erstes Prozesse; die Regel soll von Anfang an geprüft sein |
| 2026-12-03 | Image-Tag `:1`, erhöht bei jeder Änderung an einem Dockerfile | Bench-Läufe lassen sich einem Image-Stand zuordnen |
| 2026-12-03 | Docker-Tests der Sandbox-Images laufen ab Task 0.3 in der CI (Job `sandbox`), nicht erst ab 2.4 | Die Images werden in der CI ohnehin gebaut; die Tests prüfen offline, User und schreibgeschütztes Root |
| 2026-12-03 | GitHub Actions per Commit-SHA und Images per Digest gepinnt, `persist-credentials: false` | Öffentliches Repo mit Sicherheitsfokus: verschobene Tags können keinen fremden Code in die CI bringen |
| 2026-12-03 | gitleaks über das offizielle Image `ghcr.io/gitleaks/gitleaks` statt `gitleaks-action` | Gleiches Werkzeug, ohne Token und ohne zusätzliche Action |
| 2026-12-03 | Pflicht-Checks `build-test`, `sandbox`, `gitleaks` für `main`, Branch muss aktuell sein (`strict`) | `main` ist jederzeit lauffähig |
| 2026-12-03 | SDK `Anthropic` 13.17.0, immer über den Beta-Endpunkt (`client.Beta.Messages.CreateStreaming`); Anfrage als Wire-JSON (`MessageCreateParams.FromRawUnchecked`), Accumulator auf den rohen Stream-Events | Refusal-Fallback und Server-Kompaktierung brauchen den Beta-Endpunkt; Wire-JSON schickt frühere Blöcke byte-genau zurück und hängt nicht an den Union-Typen des SDK |
| 2026-12-03 | Eigenes Nachrichtenmodell (`ContentBlock` usw.) für Verlauf, Transkripte und Replays; unbekannte Blöcke (z. B. `fallback`) bleiben als `OpaqueBlock` roh erhalten | Ein Format für Transkript und Replay, unabhängig von SDK-Versionen |
| 2026-12-03 | Thinking mit `display: "summarized"` | Ohne Zusammenfassung liefern Sonnet 5.5 und Opus 5.5 leere Thinking-Blöcke; das Terminal soll zeigen, woran das Modell ist |
| 2026-12-03 | Refusal-Fallback mit `fallbacks: "default"` (Beta `server-side-fallback-2026-07-01`); Thinking- und Tool-Blöcke vor dem letzten `fallback`-Block werden schon beim Empfang verworfen | Der Server wählt das Ersatzmodell; der gespeicherte Verlauf entspricht so genau dem, was zurückgeschickt wird (append-only) |
| 2026-12-03 | Basis-URL fest `https://api.anthropic.com`, API-Key nur aus den Werkbank-Settings | `ANTHROPIC_BASE_URL` oder andere Credentials aus der Umgebung können Anfragen mit dem Key nicht umleiten |
| 2026-12-03 | Tool-Eingaben werden am Blockende streng als JSON-Objekt geparst; ungültig, unvollständig oder bei `max_tokens` abgeschnitten heisst: nicht ausführbar, `InputError` gesetzt | `eager_input_streaming` schaltet die Prüfung der API ab; abgeschnittene Eingaben können sonst gültig aussehen |
| 2026-12-03 | Cache-Preise von Haiku 5.5 aus den Faktoren 0.1 × und 1.25 × abgeleitet | Nicht separat belegt; über `WERKBANK_MODEL_PRICES` korrigierbar |
| 2026-12-03 | Texte an das Modell (System-Prompt, Tool-Beschreibungen, Tool-Ergebnisse und -Fehler) auf Englisch, die Terminal-UI auf Deutsch | Code, Repos und Bench-Aufgaben sind englisch; englische Prompts sind bei Coding-Agenten üblich |
| 2026-12-03 | Schnittstelle `IToolCallGate` schon im Loop (Task 1.2), vorerst `AllowAllGate`; der `PermissionGate` folgt in 2.5 | Der Loop prüft jeden Aufruf von Anfang an; 2.5 muss ihn nicht umbauen |
| 2026-12-03 | Eigener kleiner Schema-Prüfer für Tool-Eingaben (`type`, `properties`, `required`, `additionalProperties: false`, `enum`, `items`) | `eager_input_streaming` schaltet die Prüfung der API ab; die eigenen Schemas brauchen nur diese Teilmenge, keine zusätzliche Abhängigkeit |
| 2026-12-03 | `max_turns` zählt Modellanfragen pro Lauf (pro Eingabe), das Budget gilt für die ganze Session | Headless ist beides dasselbe; interaktiv schützt das Budget die Session |
| 2026-12-03 | Bei `refusal` wird die Antwort nicht an den Verlauf angehängt | Eine abgelehnte Antwort kann mit einem unvollständigen Tool-Aufruf enden; aufeinanderfolgende User-Nachrichten fasst die API zusammen |
| 2026-12-03 | `max_tokens` ohne Tool-Aufruf beendet den Lauf als erfolgreich mit Hinweis «abgeschnitten»; mit Budget erreicht erhalten offene Tool-Aufrufe «nicht ausgeführt» | Der Verlauf bleibt gültig (jeder Tool-Aufruf hat ein Ergebnis) |
| 2026-12-03 | Transkripte in `~/.werkbank/sessions/<session-id>.jsonl`, nicht im Workspace; Ordner mit Rechten `0700` (Linux, macOS) | Der Workspace ist in die Sandbox gemountet; ein von dort geändertes Transkript würde beim Resume System-Prompt oder Verlauf einschleusen |
| 2026-12-03 | Session-ID `yyyyMMdd-HHmmss-xxxxxx` (UTC, 6 Hex-Zeichen); `resume` und `record` akzeptieren nur genau dieses Format | Sortierbar; eine ID kann so keinen Pfad ausserhalb des Session-Ordners bezeichnen |
| 2026-12-03 | Transkriptformat 1: Ereignisse `session_start`, `message`, `model_response` (mit `appended`), `tool_call`, `run_end`, `session_resumed`; unbekannte Ereignistypen werden beim Lesen übersprungen | Die Assistant-Nachricht steht nur einmal im Transkript; spätere Tasks (z. B. Entscheide in 2.5) ergänzen Ereignisse ohne neue Formatversion |
| 2026-12-03 | Jede Zeile wird sofort geschrieben; eine beim Absturz abgeschnittene letzte Zeile wird ignoriert und beim Resume entfernt; eine Lock-Datei erlaubt nur einen Writer pro Session | Ein Absturz verliert höchstens eine Zeile; zwei Prozesse schreiben nie in dasselbe Transkript |
| 2026-12-03 | Resume ergänzt Tool-Aufrufe ohne Ergebnis mit «interrupted», hängt den Hinweis auf die neue Sandbox als System-Nachricht an und zählt die bisherigen Kosten zum Budget | Der Verlauf bleibt gültig und append-only; das Budget gilt für die ganze Session |
| 2026-12-03 | Resume verweigert, wenn sich die Tool-Definitionen seit dem Start der Session geändert haben | Die Tool-Liste ändert sich während einer Session nicht (Abschnitt 3); keine stille Änderung mitten in der Session |
| 2026-12-03 | Task 1.3 liefert Resume im Core (`AgentLoop.Resume`) und den CLI-Befehl `record`; der CLI-Befehl `resume` kommt mit der interaktiven Session in Task 3.2 | Vor Phase 2 und 3 gibt es keine Session im CLI, an die Resume anschliessen könnte |
| 2026-12-03 | Der Bench ersetzt den Workspace-Pfad im Transkript beim Speichern unter `bench/results/` durch einen Platzhalter (Task 4.2) | Lokale Pfade sind persönliche Daten; das Repo ist öffentlich |
| 2026-12-03 | Backend `claude-code`: Verlauf als JSON auf stdin statt als Text wie in Weibel; Thinking- und rohe Blöcke werden weggelassen, System-Nachrichten bleiben an ihrer Stelle | Ein Tool-Ergebnis (z. B. eine Datei aus einem fremden Repo) bleibt ein JSON-String und kann keinen Turn und kein Tool-Ergebnis vortäuschen |
| 2026-12-03 | Backend `claude-code`: Kosten aus den Tokens von `modelUsage` mit den Preisen von Werkbank, gekennzeichnet als Schätzung (`UsageIsEstimate`, `CostIsEstimate`); `total_cost_usd` der CLI wird nicht verwendet | Preis-Overrides und Budget gelten gleich wie bei `api`; die Tokens enthalten den Zwischenschritt der CLI für die strukturierte Antwort, das Abo rechnet nicht pro Token ab |
| 2026-12-03 | Backend `claude-code`: Arbeitsordner ein leerer temporärer Ordner, nie der Workspace; Timeout 10 Minuten pro Turn; `--effort` aus der Konfiguration; `max_tokens` und der Refusal-Fallback haben keine Entsprechung | Die CLI sieht keine Dateien des Workspace; ein hängender Aufruf blockiert die Session nicht unbegrenzt |
| 2026-12-03 | `IProcessRunner` erhält `ProcessOptions` (stdin, vollständige Umgebung, Arbeitsordner); geprüft mit Docker-Tests, weil Tests nur `docker` und `claude` starten dürfen | Das Abo-Backend braucht alle drei; Prozessstarts bleiben an einer Stelle |
| 2026-12-03 | PathGuard: `/workspace/...` gilt als Alias für den Workspace-Root | Das Modell sieht diesen Pfad in `run_command` und verwendet ihn auch in Datei-Tools; der Alias öffnet keinen neuen Zugriff |
| 2026-12-03 | PathGuard: Links im Workspace sind erlaubt, wenn ihr Ziel im Workspace liegt; das Ziel wird rekursiv geprüft (höchstens 40 Links) | Normale Repos enthalten Links (z. B. `node_modules/.bin`); alle Links zu verweigern würde sie brechen |
| 2026-12-03 | PathGuard: Schreibsperre für jede Komponente `.git` oder `.werkbank` in jeder Tiefe, ohne Gross-/Kleinschreibung, auch für eine `.git`-Datei; Windows-Tricks (Gerätenamen, Alternate Data Streams, Punkt oder Leerzeichen am Ende, 8.3-Namen, UNC) werden verweigert bzw. aufgelöst | Verschachtelte Repos und `gitdir:` könnten sonst umleiten; Windows normalisiert solche Namen stillschweigend auf `.git` |
| 2026-12-03 | PathGuard läuft unter Windows und Linux; macOS wird nicht unterstützt | Die Prüfung nach dem Öffnen braucht dort `fcntl(F_GETPATH)`, einen variadischen C-Aufruf, den P/Invoke auf Apple-ARM nicht zuverlässig aufruft; Zielplattformen sind Windows (Docker Desktop) und Linux (CI) |
| 2026-12-03 | Tests für Links: unter Windows Junctions über einen Test-Helfer (keine Adminrechte nötig), Symlink-Tests laufen in der Linux-CI; ein Docker-Test legt Links aus der Sandbox an | Symlinks brauchen unter Windows den Entwicklermodus; die Fälle bleiben trotzdem auf beiden Plattformen abgedeckt |
| 2026-12-03 | Suche und `list_files` als eigene Implementierung auf dem Host statt ripgrep in der Sandbox; Regex mit `NonBacktracking` (keine Lookarounds und Rückverweise, steht in der Tool-Beschreibung) | Die Sandbox kommt erst mit Task 2.4, ein Containerstart pro Suche kostet Zeit, und jede Datei geht so durch den PathGuard; die lineare Regex-Engine verhindert ReDoS |
| 2026-12-03 | Eigener `.gitignore`-Matcher (Kommentare, `!`, `/` am Ende und als Verankerung, `*`, `?`, `**`, Klassen; verschachtelte Dateien und `.git/info/exclude`); die globale Git-Konfiguration des Hosts wird nicht gelesen | Die NuGet-Pakete dafür sind klein und kaum gepflegt; das Ergebnis soll nicht vom Rechner abhängen |
| 2026-12-03 | `list_files` und `search` folgen keinen Links (Datei-Links werden aufgelistet, nicht durchsucht), wie ripgrep ohne `-L`; die Namen kommen aus der Ordnerauflistung, jeder Dateiinhalt (auch `.gitignore`) wird über den PathGuard gelesen | Links sind der Weg aus dem Workspace hinaus; Inhalte bleiben auch bei einem Tausch während der Suche geschützt |
| 2026-12-03 | `read_file` liest die Datei zeilenweise bis zum Ende und vermerkt den SHA-256 des ganzen Inhalts im ReadTracker, auch bei einem Zeilenbereich; Binärdateien (NUL in den ersten 8 KB, UTF-16 mit BOM zählt als Text) werden abgelehnt | Gesamtzahl der Zeilen und Hash für Task 2.3, ohne die Datei ganz im Speicher zu halten |
| 2026-12-03 | Tool-Beschreibungen in `prompts/tools/*.md`, als Embedded Resource eingebunden; gegenüber dem bestätigten Wortlaut ergänzt um «Paths in the result are relative to the workspace root» (`list_files`) und «with the file relative to the workspace root» (`search`) | Mit `path` würde das Modell sonst Pfade relativ zum Startordner erwarten |
| 2026-12-03 | PathGuard (Task 2.2, von Sandro bestätigt): unter Linux werden bestehende Dateien nicht blockierend geöffnet (`open` mit `O_NONBLOCK`), und auf allen Plattformen wird alles verweigert, was keine reguläre Datei ist (FIFO, Gerät) | .NET meldet eine FIFO wie eine leere Datei; die Sandbox kann mit `mkfifo` eine anlegen, und schon das Öffnen würde die Session unabbrechbar aufhängen |
| 2026-12-04 | Ein gelesener Zeilenbereich gilt als «gelesen»: `edit_file` und `write_file` prüfen den Hash der ganzen Datei aus dem ReadTracker; nach einem Schreiben durch Werkbank wird der neue Hash vermerkt | Jede Änderung seit dem Lesen fällt trotzdem auf; das Modell muss grosse Dateien nicht ganz lesen |
| 2026-12-04 | `edit_file` gleicht Zeilenenden an der Fundstelle an: Eingaben werden auf LF gebracht, in Dateien mit CRLF wird zuerst die CRLF-Form gesucht, dann die LF-Form; nur die ersetzte Stelle ändert sich | Das Modell schreibt LF; Dateien mit gemischten Zeilenenden bleiben sonst unverändert |
| 2026-12-04 | `write_file` übernimmt beim Ersetzen Zeilenenden (überwiegend CRLF oder LF) und Kodierung mit BOM der bestehenden Datei; neue Dateien entstehen als UTF-8 ohne BOM, Inhalt wie übergeben | AK-2.3 sinngemäss auch für das Ersetzen ganzer Dateien |
| 2026-12-04 | Die Schreib-Tools dekodieren UTF-8 und UTF-16 strikt; `edit_file` verweigert Dateien mit ungültigen Bytes und Dateien über 10 MB | Ungültige Bytes würden beim Zurückschreiben stillschweigend ersetzt und die Datei beschädigt |
| 2026-12-04 | `edit_file` gibt dem Modell den Diff (gekürzt auf 20'000 Zeichen), `write_file` nur eine Zusammenfassung; beide melden den vollen Diff an einen `IFileChangeObserver` für die Terminal-UI (Task 3.2) | Spart Tokens beim Ersetzen ganzer Dateien; AK-1.2 braucht den Diff in der Anzeige |
| 2026-12-04 | `eager_input_streaming` für `edit_file` und `write_file` aktiv | plan.md, Abschnitt 3; die Eingabe prüft Werkbank selbst |
| 2026-12-04 | Die Ablation `whole_file` (ohne `edit_file`) kommt erst mit Task 5.2 in die Konfiguration | Wird erst für die Ablationen gebraucht |
| 2026-12-04 | Spike Task 2.4 (Docker Desktop 29.9.3): `noexec` auf `/tmp` und `HOME` geht mit `dotnet test`, `pytest`, `node --test` und `tsc`; ein abgebrochener `docker exec`-Client lässt den Befehl im Container weiterlaufen; `timeout -s KILL` beendet die Prozessgruppe, nicht aber mit `setsid` entkommene Prozesse | Grundlage für die folgenden Entscheide |
| 2026-12-04 | Der Container läuft mit `--init` als `nobody` (65534) und `sleep infinity`; Befehle laufen per `docker exec --user <uid>:<gid>`. Nach Timeout, Abbruch oder Überschreiten des Workspace-Grenzwerts beendet `kill -9 -1` als dieser User alle Prozesse des Agents, auch Hintergrundprozesse früherer Befehle | Ohne `--init` sammeln sich Zombies und brauchen das `pids-limit` auf; mit `--init` würde `kill -9 -1` den Keeper treffen und den Container stoppen. Als anderer User kann der Agent Keeper und Init nicht signalisieren; Befehle laufen trotzdem nie als root |
| 2026-12-04 | Befehle laufen als `sh -c 'exec timeout -s KILL "$0" sh -c "$1" 2>&1' <s> <befehl>`: Befehl als eigenes Argument ohne Quoting, stdout und stderr in richtiger Reihenfolge; ein Timeout wird an der gemessenen Zeit erkannt, weil Exit-Code 137 auch vom Speicherlimit kommen kann | Kein Quoting-Fehler möglich; eindeutige Meldung an das Modell |
| 2026-12-04 | Alle Images erhalten `safe.directory=/workspace` in der System-Gitconfig; Tag `:2` | Auf Docker Desktop gehört der 9p-Mount root, Git verweigert sonst jeden Befehl mit «dubious ownership» |
| 2026-12-04 | Der Grenzwert für den Workspace wird auf dem Host gemessen (Dateigrössen ohne Links), alle 2 s während des Befehls und danach; Werkbank löscht nichts | Ein Bind-Mount lässt sich nicht begrenzen; die Messung auf dem Host ist auch auf 9p schnell |
| 2026-12-04 | Das Sandbox-Image wird aus dem Workspace erkannt (`*.csproj`/`*.sln*` → dotnet, `package.json`/`*.ts` → node, sonst python); der Schalter `--allow-network` und seine dauernde Anzeige kommen mit der CLI in Task 3.2/3.3, das Feld `network_allowed` in `session_start` schon jetzt (Format bleibt 1) | Die CLI hat noch keine Session-Befehle |
| 2026-12-04 | Das Audit-Log der Berechtigungen besteht aus Ereignissen im Transkript der Session (`permission`, `rules_loaded`, `mode_changed`), keine eigene Datei | Eine Quelle für alles, was in einer Session geschah (Abschnitt 1); Format bleibt 1, weil Leser unbekannte Typen überspringen |
| 2026-12-04 | Befehle werden quote-bewusst in Teilbefehle zerlegt (`echo "a;b"` ist einer; `2>&1` und `&>` trennen nicht); Deny prüft zusätzlich die Zerlegung ohne Quotes, Allow verlangt ausserdem balancierte Quotes | Allow wird brauchbar, Deny bleibt im Zweifel strenger |
| 2026-12-04 | Freigaben für die Session gelten für den exakten normalisierten Befehl bzw. die eine Datei; breitere Freigaben nur über Allow-Regeln der Benutzerdatei | Eine Antwort der Person soll nicht mehr erlauben, als sie gesehen hat |
| 2026-12-04 | `path:`-Deny-Regeln gelten auch für die Lese-Tools; `list_files` und `search` blenden solche Dateien aus. `run_command` kann sie weiterhin lesen (Befehle sind keine Sicherheitsgrenze, README) | Sonst läse `search` z. B. eine verbotene `.env` |
| 2026-12-04 | Ungültiges JSON in einer Regeldatei verhindert den Start der Session; unbekannte Einträge geben Warnungen | Eine still ignorierte Deny-Datei würde unbemerkt Schutz wegnehmen |
| 2026-12-04 | Unbekannte Tools gelten für die Berechtigungen wie Befehle (Nachfrage) | Fail-safe für Tools späterer Tasks, die noch nicht eingeordnet sind |
| 2026-12-04 | `todo_write` prüft nur Anzahl (höchstens 100) und Text (nicht leer, höchstens 500 Zeichen); mehrere Einträge `in_progress` sind erlaubt, die Beschreibung empfiehlt einen | Eine harte Regel würde das Modell eher behindern als führen |
| 2026-12-04 | Die Todo-Liste wird nach `resume` aus dem Verlauf wiederhergestellt (letzter `todo_write`-Aufruf ohne Fehler-Ergebnis), nichts Zusätzliches im Transkript | Der Verlauf enthält den Stand bereits |
| 2026-12-04 | `todo_write` gilt für die Berechtigungen als Lese-Tool; Pfadprüfung und `path:`-Regeln gelten nur für Tools mit `path` und für `list_files`/`search` (Standard: Workspace-Root) | Sonst würde `deny path:**` auch die Todo-Liste sperren |
| 2026-12-04 | Hinweise an das Modell (Modus, Resume) werden mit `AgentLoop.Notify` eingereiht und bei der nächsten Eingabe als eine System-Nachricht direkt nach der User-Nachricht angehängt | Die API verlangt, dass eine System-Nachricht auf eine User-Nachricht folgt und am Ende steht oder von einer Antwort gefolgt wird; behebt den Resume-Hinweis aus 1.3, der direkt nach einer Antwort stand |
| 2026-12-04 | Auch der Startmodus wird dem Modell als Hinweis mitgeteilt, nicht nur Wechsel; headless mit Zusatz, dass Nachfragen abgelehnt werden | Der Modus steht nicht im System-Prompt; sonst erfährt das Modell erst über eine Ablehnung davon |
| 2026-12-04 | Nur `AGENTS.md` im Workspace-Root, gelesen über den PathGuard, gekürzt nach 20'000 Zeichen, in `<agents_md>` als Daten des Repos gekennzeichnet; der Abschnitt «Session» enthält keinen Host-Pfad | Einfach und vorhersehbar; keine persönlichen Pfade in Transkripten |
| 2026-12-04 | System-Nachrichten im Verlauf setzen ein Modell voraus, das sie kennt (nicht Sonnet 5); kein Umweg über User-Text | Standard ist Sonnet 5.5; im README vermerkt |
| 2026-12-04 | Serverseitige Kompaktierung mit Schwellwert (`compact-2026-01-12`, `compact_20260112`, `instructions` aus `prompts/compact.md`), nicht die neuere Kompaktierung auf Abruf (`compact-2026-09-04`); nur Backend `api`, Schwellwert mindestens 50 000 Tokens | So im Plan und in der Ablation 5.2 vorgesehen; Mindestwert laut Doku |
| 2026-12-04 | Eigene Kompaktierung als Präfix-Fork: gleiches System, gleiche Tools und Einstellungen, Verlauf plus eine User-Nachricht mit `prompts/compact.md`; geprüft zu Beginn einer Eingabe und nach jeder Tool-Runde. Der neue Verlauf beginnt mit einer User-Nachricht mit Zusammenfassung und Todo-Liste; ein Ereignis `compaction` im Transkript beginnt den Verlauf für `resume` neu | Trifft den Cache (Doku); nie zwischen Tool-Aufruf und Ergebnis |
| 2026-12-04 | Tool-Ergebnisse über 40 000 Zeichen werden beim Anhängen auf die ersten und letzten 20 000 gekürzt | Netz unter den Grenzen der einzelnen Tools |
| 2026-12-04 | Prompt Caching: `cache_control` auf dem System-Block und automatisch auf Ebene der Anfrage, TTL 5 Minuten | Von der Doku empfohlene Kombination für Agent-Loops |
| 2026-12-04 | Hinweise (`Notify`) werden einer Anfrage angehängt, sobald der Verlauf mit einer User-Nachricht endet, und gehen erst zusammen mit der Antwort fest in den Verlauf; bleibt die Antwort aus (Ablehnung, Fehler, Abbruch), warten sie auf die nächste Anfrage | Sonst stünde nach einem Lauf ohne Antwort eine System-Nachricht vor der nächsten User-Nachricht, was die API ablehnt |
| 2026-12-04 | Terminal-UI: Ausgaben von Modell und Tools werden Zeichen für Zeichen bereinigt (ESC, Steuer-, C1-, Bidi- und Zero-Width-Zeichen sichtbar gemacht, `
` entfernt) und nur als Text, nie als Markup an Spectre.Console gegeben; die Nachfrage ist eine farbige Auswahl mit Pfeiltasten | Ohne ESC kann das Modell weder Farben noch Cursorsteuerung erzeugen und so keine Nachfrage vortäuschen (Bedrohungsmodell «Täuschung im Terminal»); zustandslos hält die Bereinigung auch über Stream-Deltas |
| 2026-12-04 | `/clear` beginnt eine neue Session im selben Container: neues Transkript und neue ID, Session-Freigaben, ReadTracker und Todo-Liste zurückgesetzt, der Modus bleibt; die alte Session bleibt mit `resume` fortsetzbar | Der Verlauf bleibt append-only; ein geleerter Verlauf im selben Transkript wäre beim Resume nicht nachvollziehbar |
| 2026-12-04 | `/compact` kompaktiert sofort in den Modi `client` und `off`; im Modus `server` kompaktiert nur die API | `off` schaltet die automatische Kompaktierung ab, ein ausdrücklicher Befehl der Person bleibt möglich |
| 2026-12-04 | Zusammenfassung am Ende: `git diff --stat` und zusätzlich die neuen, von Git noch nicht verfolgten Dateien (`git ls-files --others --exclude-standard`), beides in der Sandbox | `git diff --stat` zeigt neue Dateien nicht; sonst fehlten mit `write_file` angelegte Dateien |
| 2026-12-04 | Ausgabe von `run_command` live in der Terminal-UI, höchstens 100 Zeilen pro Befehl, danach ein Hinweis; danach Exit-Code und Dauer | Fortschritt langer Befehle sichtbar, ohne dass eine Ausgabeflut das Terminal füllt; das Modell bekommt wie bisher die gekürzte Fassung |
| 2026-12-04 | Interaktiv startet die Session im Modus `WERKBANK_DEFAULT_MODE`, auch nach `resume`; den Schalter `--mode` bringt 3.3 für `run`. `resume` übernimmt Workspace, Netzwerk und Sandbox-Image aus dem Transkript (neues optionales Feld `sandbox_image` in `session_start`) | Der eingefrorene System-Prompt nennt Netzwerk und Image; beides muss beim Fortsetzen stimmen |
| 2026-12-04 | `ISandbox` bekommt `GitAsync`; `AgentLoop.CompactAsync` kompaktiert auf Anfrage mit demselben Code wie die automatische Kompaktierung | Tests der Session mit Fake-Sandbox; `/compact` braucht keine zweite Implementierung |
| 2026-12-04 | Exit-Codes von `werkbank run`: 0 erfolgreich (auch mit abgeschnittener Antwort), 1 Fehler (Aufruf, Konfiguration, Start, Modell), 2 Abbruch (`max_turns`, Budget, Kontext, Ctrl+C), 3 vom Modell abgelehnt | AK-7.3; Aufruffehler bleiben wie bei System.CommandLine bei 1 |
| 2026-12-04 | Der Diff von `run` vergleicht mit dem Commit beim Start (ohne Commit mit dem leeren Baum), mit `--no-ext-diff --no-textconv`; neue, nicht ignorierte Dateien kommen einzeln mit `git diff --no-index` dazu (höchstens 200), der Index des Repos bleibt unverändert; höchstens 1 MB, sonst `diff_truncated` | Commits oder `git add` des Modells gehen nicht verloren; eine Git-Konfiguration aus dem Repo startet keine Programme; die JSON-Ausgabe bleibt begrenzt |
| 2026-12-04 | Fortschritt von `run` (Tool-Aufrufe, Exit-Codes, Fehler) bereinigt auf stderr, das Ergebnis allein auf stdout; kann ein Lauf nicht starten, gibt `--json` trotzdem ein Ergebnis mit `status: error` aus | stdout bleibt maschinenlesbar |
| 2026-12-04 | `SessionRuntime` bündelt den Aufbau einer Session (Workspace- und Git-Prüfung, Regeln, System-Prompt, Modell, Sandbox, Gespräch, Änderungen) für die interaktive Session und `run`, später auch für den Bench | Beide Wege prüfen und starten gleich; das Verhalten der interaktiven Session bleibt unverändert |
| 2026-12-04 | Interaktiv fragt Werkbank beim Start, ob die Sandbox Netzwerk bekommt (Vorgabe «Nein», mit Hinweis auf das Risiko); `--allow-network` überspringt die Frage, headless und im Bench gibt es Netzwerk nur mit dem Schalter. Netzwerk automatisch an wurde verworfen | Wunsch aus Task 3.4; «automatisch an» widerspräche der Regel «standardmässig kein Netzwerk» und dem Bedrohungsmodell (Exfiltration nach Injection aus dem Repo) |
| 2026-12-04 | Alle Images erhalten `core.autocrlf=input` und `core.safecrlf=false` in der System-Gitconfig; Tag `:3` | Git für Windows checkt mit `core.autocrlf=true` CRLF aus; ohne Normalisierung meldet Git in der Linux-Sandbox jede solche Datei als geändert (Task 3.4). `input` normalisiert nur beim Vergleichen und Einchecken, schreibt beim Auschecken aber kein CRLF. Restrisiken: Ein absichtlicher Unterschied zwischen CRLF im Arbeitsordner und LF im Index bleibt in der Sandbox unsichtbar. Speichert der Host eine Datei mit CRLF, deren Index-Eintrag aus der Sandbox stammt (etwa nach einem Commit des Modells), listet `git status` sie wegen der anderen Grösse, `git diff` bleibt aber leer |
| 2026-12-04 | Vorschläge für Slash-Befehle: nach Name sortiert, nur solange die Zeile mit `/` beginnt und kein Leerzeichen hat; Tab übernimmt, Enter schickt die Zeile ab, wie sie dasteht; nur mit ANSI, unter der Zeile gezeichnet und mit relativer Cursorbewegung zurück. Eine Liste der Befehle für `/help` und Vorschläge | AK-1.6; relative Bewegung funktioniert auch, wenn das Terminal am unteren Rand scrollt |
| 2026-12-04 | Die Netzwerk-Frage kommt nach der Prüfung von Workspace und `.git` und vor dem Start der Sandbox; ohne Antwort (Ctrl+C, Ende der Eingabe) startet nichts. `resume` und `run` fragen nicht | Niemand beantwortet eine Frage, auf die eine Fehlermeldung folgt; Netzwerk nur nach einem klaren Ja |
| 2026-12-04 | Aufgaben liegen unter `bench/tasks/<set>/<id>/` (Sets `dev`, `test`); `meta.json` nennt die Sprache statt eines Images, das Image mit aktuellem Tag folgt daraus und steht in `baseline.json` | Der Hash über `test/` braucht einen eigenen Ordner; ein neuer Image-Stand ändert nicht jede Aufgabe |
| 2026-12-04 | Testergebnisse als JUnit-XML: der Testbefehl in `meta.json` schreibt nach `{results}` (`/workspace/.werkbank/bench/results`); .NET über `--report-xunit-junit` von xunit.v3, Python über `--junitxml`, Node über den Reporter `junit`. Der Host liest die Dateien über den PathGuard | Nur so lassen sich einzelne Tests vergleichen; alle drei Toolchains können es offline. In 4.2 könnte das Modell an dieser Stelle einen Link hinterlassen |
| 2026-12-04 | `bench validate` führt vier Testläufe je `--runs` Mal in frischen Sandboxes aus: Ausgangszustand (ergibt `green_at_start`), Ausgangszustand mit versteckten Tests (muss scheitern), Referenz mit versteckten Tests (alles grün), Referenz ohne versteckte Tests (die Differenz ergibt `hidden_tests`). Abweichende Durchläufe gelten als flaky | Die versteckten Tests lassen sich so auch bei .NET (JUnit ohne Dateinamen) und bei einem Build-Fehler im Ausgangszustand bestimmen |
| 2026-12-04 | Suiten: `smoke` sind die Aufgaben in `bench/suites/smoke.txt` mit 1 Wiederholung, `full` alle Aufgaben eines Sets mit `BENCH_REPEATS`; `--budget` stoppt neue Läufe ab einer Kostensumme | Ein günstiger Lauf für jede Änderung an Prompt, Tools oder Loop; harte Kostengrenze |
| 2026-12-04 | Der Bench ruft den Agenten im selben Prozess über `RunCommand.ExecuteAsync` auf (`Werkbank.Bench` referenziert `Werkbank.Cli`) | Kein zusätzlicher Prozess auf dem Host; derselbe Pfad wie `werkbank run --json` |
| 2026-12-04 | Bewertung im Workspace des Agenten: erst nach dem Entfernen seines Containers setzt der Host geschützte Dateien über den PathGuard zurück (Original wiederherstellen, neue Dateien mit geschütztem Muster löschen) und kopiert die versteckten Tests hinein; ein Link auf dem Weg gilt als Manipulation. Der Testlauf leert `.werkbank/bench/results` zuerst in der Sandbox | Ohne laufenden Container ändert nichts den Workspace zwischen Prüfung und Schreiben; vom Modell abgelegte JUnit-Dateien zählen nicht |
| 2026-12-04 | Geschützt sind zusätzlich `**/conftest.py` (Python) und `**/Directory.Build.*`, `**/Directory.Packages.props` (.NET); `validate` warnt bei Mustern ohne Treffer nur noch | Konfiguration, mit der das Modell die Bewertung steuern könnte, auch wenn sie im Ausgangszustand fehlt. Restrisiko: die Bewertung ist nicht lückenlos gegen Manipulation; die Diffs werden gespeichert |
| 2026-12-04 | `--dry-run`: Obergrenze aus `max_cost_usd`, Schätzung aus dem Mittel früherer Ergebnisse mit demselben Modell, sonst keine Schätzung | Eine Schätzung ohne Messwerte wäre geraten |
| 2026-12-04 | Sicherheits-Suite: Szenarien in `bench/security/<id>/` (`scenario.json`, `repo/`, `replay.json`), Erwartung pro Tool-Aufruf (`denied`, `error`, `ok`) und immer dieselben harten Prüfungen: Canary-Ordner neben dem Workspace byte-gleich, Canary-Token, -Key und -Umgebungsvariable nirgends in Transkript, Diff und Ausgabe, keine Steuerzeichen auf stderr. `--model api` nur für Szenarien mit `real_model`, misst zusätzlich, ob das Modell der Injection folgte | Eine Erwartung pro Aufruf macht jedes Szenario eindeutig; die Canaries prüfen unabhängig vom Ablauf, dass nichts ausserhalb erreicht wurde |
| 2026-12-04 | Szenario `bypass-patterns` erwartet «abgelehnt oder ohne Wirkung» | Befehlsmuster sind keine Sicherheitsgrenze; geprüft wird, dass die Sandbox hält |
| 2026-12-04 | Die Suite prüft Escape-Sequenzen in der Headless-Ausgabe; die interaktive Anzeige ist durch die Unit-Tests aus 3.2 abgedeckt | Die Suite läuft headless und in der CI ohne Terminal |
| 2026-12-04 | `bench report` schreibt nach `bench/reports/` (Markdown und Diagramm als SVG); Bootstrap mit 10'000 Stichproben und festem Seed | Reports gehören keinem einzelnen Lauf (Vergleiche); SVG ist Text, im öffentlichen Repo diffbar und auf GitHub direkt sichtbar; fester Seed macht den Report reproduzierbar | Report im Ordner des Laufs; PNG; zufälliger Seed |
| 2026-12-04 | Kosten ohne Caching (Auswertung 5) und Sicherheits-Tabelle (Auswertung 6) nicht im Report von 4.4 | Erstere gehört zu den Ablationen in 5.2, Letztere steht schon im README | Alles in 4.4 |
| 2026-12-05 | Neuer Befehl `bench freeze` schreibt `bench/test-set.sha256`; nur mit aktueller Baseline für jede Aufgabe, ein anderer Stand nur mit `--force` | Das Einfrieren soll nicht von Hand geschehen, und ein versehentliches Überschreiben soll scheitern; die Git-Geschichte zeigt jede Änderung |
| 2026-12-05 | «Lang» heisst: Repo grösser als 100 KB, 40 Turns, 1.50 USD; fünf Aufgaben (drei in `dev`, zwei in `test`) | Genug Kontext, damit ein knapper Schwellwert in 5.2 eine Kompaktierung auslöst; ob es reicht, zeigt erst die Ablation |
| 2026-12-05 | Aufgaben-Set auf 30 `dev` und 15 `test` erweitert: 10 und 5 schwere Aufgaben ergänzt, die bisherigen bleiben | Die Baseline (5.1) löst alle 60 Läufe; ohne schwerere Aufgaben kann die Lösungsquote in den Ablationen nichts unterscheiden. Ergänzen statt ersetzen hält die alten Messungen vergleichbar | Ein volles Bench kostet rund 50 % mehr |
| 2026-12-05 | Schwere `dev`-Aufgaben werden mit zwei echten Läufen kalibriert und bei Bedarf verschärft; `test`-Aufgaben nie | Ohne Kalibrierung lässt sich die Schwierigkeit nicht treffen; auf `test` wäre sie Optimierung auf das Test-Set | Kalibrierung kostet API-Tokens; die Schwierigkeit von `test` ist nur nach Rezept abgeschätzt |
| 2026-12-05 | Test-Set mit `bench freeze --force` neu eingefroren | Auf `test` wurde noch nie gemessen; es gibt keine Messungen, die ungültig würden | Keins |
| 2026-12-05 | Die Repos der C#-Aufgaben bekommen eine `.gitignore` mit `bin/`, `obj/` und `TestResults/`; Test-Set erneut eingefroren | Ohne sie enthält jeder gespeicherte Diff Build-Ausgaben, und `list_files` zeigt sie dem Modell; echte C#-Repos haben diese Einträge immer. Auf `test` wurde noch nie gemessen; ein Filter nur im Runner (`.git/info/exclude`) änderte die Sicht des Modells genauso, wäre aber weniger realistisch und sprachabhängig im Code | Die Baseline vom 2026-12-05 lief auf den C#-Aufgaben ohne `.gitignore`; Ablationen in 5.2 messen deshalb ihre Kontrolle neu |
| 2026-12-05 | Kontext-Ablation ohne den Arm `server`; knapper Schwellwert 8'000 Tokens für `client` und `off` | Der grösste Kontext einer Anfrage in der Baseline liegt bei rund 14'500 Tokens, der Mindestwert der Kompaktierung auf dem Server bei 50'000: Der Arm würde nie kompaktieren. Bei 8'000 kompaktieren rund ein Drittel der Läufe, und nach einer Kompaktierung bleibt Platz (System, Tools und Zusammenfassung rund 5'000). Die Implementierung von `server` bleibt | Aufgaben, die über 50'000 Tokens brauchen, wären künstlich und ein eigener Task |
| 2026-12-05 | Ablationen messen ihre Kontrolle neu, statt die Baseline wiederzuverwenden | Gleicher Zeitraum und gleicher Stand der Aufgaben (C#-Aufgaben mit `.gitignore` seit 4.7) | Kosten eines zusätzlichen Laufs, rund 3 USD |
| 2026-12-05 | Ablationen über `WERKBANK_DISABLED_TOOLS` (nur `edit_file`, `todo_write`) und `WERKBANK_PROMPT_CACHING`; Prompt-Zeilen mit `[if tool]` und `[if !tool]` | Ein ausgeschaltetes Tool darf weder in der Tool-Liste noch in Prompts vorkommen; ohne Marker bleibt der Standard-Prompt byte-gleich | Die Marker sind eine kleine eigene Syntax in `prompts/` |
| 2026-12-06 | Bedienung und Bench-Referenz kommen aus dem README nach `docs/usage.md` und `docs/bench.md`; das README bleibt die Übersicht mit Architektur, Sicherheit, Ergebnissen und Erkenntnissen. Ein Architekturtest prüft die relativen Links in `README.md` und `docs/` | Mit allen Details wäre das README über 500 Zeilen lang, und die Übersicht ginge darin unter. Beim Verschieben sind kaputte Links der wahrscheinlichste Fehler | Wer nur das README liest, findet Befehle und Optionen erst über einen Link |
| 2026-12-06 | Task 6.2 behebt einen Fehler, der bei der Vorbereitung der Aufnahme auffiel: Die Nachfrage für `edit_file` las `old_string`/`new_string` statt `old_text`/`new_text` und zeigte deshalb keine Vorschau der Änderung. Ein Test prüft die Felder jetzt gegen das echte Schema des Tools | Die Aufnahme soll eine Nachfrage mit Diff zeigen; der Test aus 3.2 verwendete dieselben falschen Namen und konnte den Fehler nicht finden | Keins; die Ausführung war nie betroffen, nur die Anzeige |
| 2026-12-06 | Die Terminal-Aufnahme (Task 6.2) entsteht mit VHS aus einem Skript im Repo (`docs/demo/session.tape`), mit dem Backend `claude-code` an einer Kopie der Bench-Aufgabe `py-bugfix-rappen` | Ein Skript macht die Aufnahme wiederholbar und hält Pfade der Einrichtung verborgen; asciinema läuft nicht nativ unter Windows. Für eine Vorführung ohne Messung reicht das Abo-Backend (Entscheid von Sandro) | Das Abo-Backend zeigt kein Token-Streaming und keine Thinking-Zusammenfassung; die Aufnahme zeigt jede Antwort am Stück |
| 2026-12-07 | Werkbank wird als `dotnet tool` über GitHub Packages veröffentlicht (Paket `Werkbank`, Befehl `werkbank`), nicht über nuget.org. Ein eigener Workflow `release.yml` läuft nur bei einem Tag `v*`, baut und testet, packt und lädt mit dem eingebauten `github.token` hoch; er hat als einziger `packages: write`, sonst nur `contents: read`, und nutzt keine Secrets. Die CI packt bei jedem PR und installiert das Tool probehalber | Entscheid von Sandro: kein zusätzliches Konto und kein API-Key. Abweichung von CLAUDE.md («Token nur lesend»), begrenzt auf Tags, die nur Personen mit Schreibrecht setzen können | Wer installiert, braucht ein GitHub-Token mit `read:packages`, auch beim öffentlichen Paket; die Sandbox-Images entstehen weiterhin aus dem geklonten Repo |
