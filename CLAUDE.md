# CLAUDE.md – Werkbank

## Projekt

Werkbank ist ein Coding-Agent für das Terminal, geschrieben in .NET. Er liest und bearbeitet Code, führt Befehle in einer Docker-Sandbox aus und fragt vor riskanten Aktionen nach. Den Agent-Loop, die Tools, das Berechtigungssystem und die Kontextverwaltung baut das Projekt bewusst selbst, direkt auf dem offiziellen Anthropic C#-SDK und ohne Agent-Framework. Ziel ist zu zeigen, wie ein Coding-Agent-Harness innen funktioniert.

Dazu gehört Werkbank Bench: kleine Repos mit versteckten Tests, an denen gemessen wird, wie viele Aufgaben der Agent löst, wie viel das kostet und welche Design-Entscheide (Edit-Tool, Kontextverwaltung, Planungs-Tool) wie viel bringen. Eine Sicherheits-Suite prüft, dass Sandbox und Berechtigungen halten.

## Arbeitsweise: Spec-driven Development

Die Quelle der Wahrheit liegt in `specs/001-werkbank/`:

- `spec.md` beschreibt das Was und Warum: Anforderungen, Akzeptanzkriterien, Nicht-Ziele.
- `plan.md` beschreibt das Wie: Architektur, Agent-Loop, Tools, Sandbox, Bedrohungsmodell, Bench-Methodik, Entscheidungsprotokoll.
- `tasks.md` enthält die Umsetzungsschritte mit Checkboxen.

Regeln:

1. Vor jeder Aufgabe `spec.md`, `plan.md` und den betroffenen Task in `tasks.md` lesen.
2. Immer nur einen Task bearbeiten. Danach die Checkbox abhaken und in zwei, drei Sätzen zusammenfassen, was gemacht wurde.
3. Wenn eine Anforderung unklar ist oder der Plan nicht aufgeht: anhalten und nachfragen. Nie stillschweigend vom Plan abweichen. Eine Abweichung wird zuerst im Entscheidungsprotokoll von `plan.md` festgehalten und erst danach umgesetzt.
4. Nichts bauen, was nicht in `spec.md` steht. Ideen für später kommen in `spec.md` unter «Offene Fragen».
5. Zu jedem Task gehören Tests, die seine Akzeptanzkriterien prüfen.

## Befehle

Werkbank-CLI und Bench laufen auf dem Host, weil sie selbst Docker-Container (Sandboxes) starten. Alles, was der Agent ausführt, läuft ausschliesslich in der Sandbox. Die Sandbox-Images werden mit Docker Compose gebaut.

```bash
cp .env.example .env                                   # einmalig, Werte eintragen
docker compose --profile sandbox build                 # Sandbox-Images bauen (dotnet, python, node)
dotnet run --project src/Werkbank.Cli -- --workspace ../ein-repo          # interaktiv
dotnet run --project src/Werkbank.Cli -- run --workspace ../ein-repo \
  --task "Fix the failing test in OrderService" --mode auto --max-turns 30 --json
dotnet run --project src/Werkbank.Cli -- doctor        # Docker, Images, Backend prüfen
dotnet run --project src/Werkbank.Bench -- run --suite smoke --dry-run
dotnet run --project src/Werkbank.Bench -- run --suite smoke
dotnet run --project src/Werkbank.Bench -- security --model replay   # Sicherheits-Suite ohne LLM
dotnet run --project src/Werkbank.Bench -- report
```

Modell-Backends (`WERKBANK_LLM_BACKEND`): `claude-code` nutzt das eigene Claude-Abo über die lokal angemeldete Claude-Code-CLI und ist nur zum Ausprobieren auf Sandros Rechner da. `api` nutzt die Anthropic API mit Key und ist Pflicht für Bench, Ablationen und alle Messungen; diese Läufe kosten API-Tokens. Vor einem `full`-Lauf die Kosten mit `--dry-run` schätzen und bei Sandro nachfragen.

Lokale Entwicklung:

```bash
dotnet restore
dotnet build -warnaserror
dotnet test                                            # inkl. Sandbox-Integrationstests (Docker nötig)
dotnet test --filter Category!=Docker                  # ohne Docker
dotnet format --verify-no-changes
dotnet pack src/Werkbank.Cli                           # als dotnet tool
```

## Sicherheitsregeln für die Entwicklung

Dieses Projekt baut ein System, das von einem LLM erzeugte Befehle ausführt. Deshalb gilt beim Entwickeln:

- Werkbank führt nie Befehle des Modells auf dem Host aus. Jeder Codepfad, der einen Befehl startet, geht über den `SandboxManager`. Auch Git läuft nur in der Sandbox. Ein Architekturtest stellt sicher, dass Prozesse auf dem Host nur an zwei Stellen gestartet werden, beide mit festem Programmnamen: `docker` im `SandboxManager` und `claude` im `ClaudeCodeModelClient`.
- Die Sandbox hat standardmässig kein Netzwerk, nur den Workspace gemountet, Ressourcenlimits und einen Non-Root-User. Der Docker-Socket wird nie in einen Container gemountet.
- Dateizugriffe der Tools sind auf den Workspace beschränkt (Pfade kanonisch auflösen, jede Komponente auf Symlinks und Reparse-Points prüfen, nach dem Öffnen erneut prüfen). `.git/` und `.werkbank/` sind für die Schreib-Tools gesperrt.
- Der Verlauf an das Modell ist append-only (plan.md, Abschnitt 5). System-Prompt und Tool-Liste ändern sich während einer Session nicht.
- Tests nutzen den Replay-Modellclient mit festen Antworten. Tests rufen nie die echte API auf.
- Beim Ausprobieren immer Kopien von Repos als Workspace nehmen, nie dieses Repo selbst und nie Repos mit Secrets.
- Änderungen an Sandbox, Berechtigungen oder Pfadprüfung brauchen immer einen Lauf der Sicherheits-Suite.

## Docker

- Services in `docker-compose.yml`:
  - `sandbox-dotnet`, `sandbox-python`, `sandbox-node` (Profil `sandbox`): nur zum Bauen der Sandbox-Images (`werkbank/sandbox-*`). Enthalten Toolchain, git, ripgrep, Non-Root-User `agent` und die vorinstallierten Pakete für die Bench-Aufgaben (Bench läuft offline).
  - Der Bench ist kein Service; er läuft auf dem Host (siehe Befehle).
- Dockerfiles: Multi-Stage-Builds, Ausführung als Non-Root-User, Basis-Images mit fixierter Version.
- Konfiguration nur über `.env`. Keine Secrets in Images, in `docker-compose.yml` oder in Sandboxes. Der API-Key gelangt nie in eine Sandbox.
- `.dockerignore`: `.git`, `bin/`, `obj/`, `bench/results/`, `.env`.
- Neue Abhängigkeit, neue Konfiguration oder neues Image: Dockerfiles, `docker-compose.yml` und `.env.example` im selben Task anpassen.

## Git

- `main` ist jederzeit lauffähig. Nie direkt auf `main` committen, nie force-push auf `main`.
- Vor jedem Task: `git checkout main && git pull`, dann einen Branch `task/<nr>-<kurzname>` anlegen, z. B. `task/2.4-sandbox`.
- Kleine, in sich geschlossene Commits nach Conventional Commits (`feat:`, `fix:`, `test:`, `bench:`, `docs:`, `refactor:`, `chore:`, `ci:`, `security:`). Commit-Messages auf Englisch.
- Vor jedem Commit `git status` und `git diff --staged` prüfen. Nie committen: `.env`, Secrets, `bin/`, `obj/`.
- Bench-Ergebnisse in `bench/results/` werden committet (ohne vollständige Workspaces, nur Diffs, Metriken und Transkripte).
- Das Repo ist öffentlich. Transkripte und Replays vor dem Commit auf persönliche Daten prüfen (lokale Pfade, Inhalte eigener Repos); Sessions an Kopien eigener Repos werden nicht committet.
- Ist der Task fertig (Definition of Done): Branch pushen und mit `gh pr create` einen Pull Request eröffnen. Titel: Task-Nummer und Name. Beschreibung: was umgesetzt wurde, wie es getestet wurde, Bench- oder Sicherheitsergebnis falls relevant, Abweichungen vom Plan.
- Gemergt wird erst nach grüner CI, und zwar von Sandro, nicht von Claude.
- Ist `gh` nicht verfügbar oder schlägt der Push fehl: anhalten und melden, nicht improvisieren.

## Projektstruktur

```
src/
  Werkbank.Core/        Agent-Loop, Modellclients (Anthropic, Claude Code, Replay), Kontext, Kosten, Transkripte
  Werkbank.Tools/       Datei-Tools, Suche, Edit, Todo, Pfadprüfung
  Werkbank.Sandbox/     SandboxManager, Docker-Anbindung, run_command
  Werkbank.Permissions/ Modi, Regeln, Freigaben, Audit-Log
  Werkbank.Cli/         Terminal-UI, Slash-Befehle, Headless-Modus, doctor
  Werkbank.Bench/       Task-Runner, versteckte Tests, Sicherheits-Suite, Report
prompts/                System-Prompt und Tool-Beschreibungen
docs/                   Bedienung (usage.md) und Bench im Detail (bench.md); das README ist die Übersicht
sandbox/<sprache>/      Dockerfile und smoke/ (Smoke-Projekt, Vorlage für Bench-Repos)
tests/
  Werkbank.*.Tests/
  Shared/               gemeinsame Test-Hilfen (z. B. FakeProcessRunner)
  replays/              aufgezeichnete Modellantworten für deterministische Tests
bench/
  tasks/<set>/<id>/     repo/, task.md, hidden_tests/, reference/, meta.json, baseline.json (Sets dev, test)
  security/             Angriffsszenarien
  results/
  reports/              Markdown-Reports und Diagramme von `bench report`
specs/001-werkbank/
global.json
.gitattributes
Directory.Build.props
Directory.Packages.props
docker-compose.yml
.github/workflows/ci.yml
```

## Code-Konventionen

- .NET 10, C# mit `Nullable` aktiviert und `TreatWarningsAsErrors`. Paketversionen zentral in `Directory.Packages.props`.
- Modellaufrufe nur über das Interface `IModelClient` (Implementierungen: Anthropic, Claude Code, Replay). Das offizielle Paket `Anthropic` wird nur in der Anthropic-Implementierung verwendet, Version exakt gepinnt. Vor dem Einsatz einer SDK-Funktion (Tool Use, Streaming, Prompt Caching, Kompaktierung) die aktuelle Doku prüfen, nicht aus dem Gedächtnis raten.
- Standardmodell `claude-sonnet-5-5`. Thinking-Blöcke gehen unverändert mit Signatur an das Modell zurück.
- Kein Agent-Framework (kein Microsoft Agent Framework, kein Semantic Kernel): Der Harness ist das Produkt.
- Tool-Beschreibungen und System-Prompt liegen in `prompts/`. Jede Änderung braucht einen Bench-Lauf zum Vergleich (ab Phase 4).
- Jedes Tool hat einen Test mit Replay für den Erfolgsfall und mindestens einen Fehlerfall.
- Logging über `ILogger`. Transkripte (JSONL) enthalten alles, Logs keine Dateiinhalte.

## CI (GitHub Actions)

Bei jedem Push und Pull Request:

1. `dotnet build -warnaserror`, `dotnet format --verify-no-changes`, `dotnet test` ohne Docker-Tests (Job `build-test`).
2. `docker compose --profile sandbox build`, danach die Tests mit `Category=Docker` in `tests/Werkbank.Sandbox.Tests` (Job `sandbox`).
3. Sicherheits-Suite mit Replay-Modell: `bench security --model replay` (ab Task 4.3).
4. Secret-Scan mit gitleaks über die ganze Git-Geschichte, mit dem offiziellen Image statt der Action (Job `gitleaks`).

Der Job `build-test` packt zudem das `dotnet tool` und installiert es probehalber.

Die Jobs sind in der Branch-Protection von `main` als Pflicht-Checks eingetragen; ein umbenannter Job muss dort nachgeführt werden. Actions sind per Commit-SHA gepinnt, Images per Digest. Bench-Läufe mit dem echten Modell laufen nicht in der CI. Die CI braucht keine Secrets; kein `pull_request_target`, keine Self-hosted Runner, Token nur lesend.

Ausnahme Release (`.github/workflows/release.yml`): Läuft nur bei einem Tag `v*`, baut, testet und lädt das `dotnet tool` mit dem eingebauten `github.token` nach GitHub Packages hoch. Nur dieser Workflow hat `packages: write`; Secrets braucht auch er nicht. Tags setzt Sandro oder Claude nach Rückfrage.

## Definition of Done

- Build ohne Warnungen, `dotnet format` sauber, Tests grün (inkl. Docker-Tests).
- Akzeptanzkriterien des Tasks erfüllt.
- Sandbox-Images bauen, `werkbank doctor` läuft.
- Bei Änderungen an Sandbox, Berechtigungen, Pfadprüfung oder Tools: Sicherheits-Suite grün.
- Bei Änderungen an Prompts, Tools, Kontextverwaltung oder Loop (ab Phase 4): `bench run --suite smoke` ausgeführt, Ergebnis in der PR-Beschreibung.
- `README.md` und `.env.example` sind aktuell.
- `tasks.md` abgehakt, Abweichungen im Entscheidungsprotokoll.
- Branch gepusht, Pull Request eröffnet, CI grün.
