# Tasks 001 – Werkbank

Immer nur einen Task gleichzeitig bearbeiten. Ein Task ist erst erledigt, wenn die Definition of Done in `CLAUDE.md` erfüllt ist.

## Phase 0 – Setup

- [x] 0.1 Repo-Grundgerüst: Solution mit den Projekten gemäss CLAUDE.md, `global.json`, `Directory.Build.props` (Nullable, TreatWarningsAsErrors), `Directory.Packages.props`, `.editorconfig`, `.gitattributes` (LF), `.gitignore`, `.env.example` (plan.md, Abschnitt 9), README-Skelett, MIT-Lizenz. Öffentliches GitHub-Repo anlegen, ersten Stand auf `main` pushen (Ausnahme vom Branch-Prinzip, da `main` noch nicht existiert), Branch-Protection für `main` einrichten
- [x] 0.2 Sandbox-Images (`sandbox/dotnet`, `python`, `node`) mit vorinstallierten Paketen für die Bench-Aufgaben und `docker-compose.yml` mit Profil `sandbox`, `.dockerignore`. Befehl `werkbank doctor` (Docker erreichbar, Images vorhanden, Backend bereit: API-Key gesetzt bzw. Claude-Code-CLI vorhanden mit Version)
- [x] 0.3 GitHub Actions: Build, Format, Image-Builds, Tests inkl. der Docker-Tests der Images, Secret-Scan mit gitleaks; Jobs als Pflicht-Checks in der Branch-Protection

## Phase 1 – Kern

- [x] 1.1 `IModelClient` mit Anthropic-Implementierung (Tool Use, Streaming mit eigenem Accumulator, Thinking-Blöcke mit Signatur, `eager_input_streaming`, Usage inkl. Cache, Stop-Gründe `max_tokens` und `refusal`, Retry bei Stream-Abbruch) und Replay-Implementierung; Kostenberechnung pro Modell (AK-5.2, AK-5.6, AK-8.1)
- [x] 1.2 Agent-Loop mit Stop-Bedingungen (`max_turns`, Budget, Abbruch, Ctrl+C mit «abgebrochen»-Ergebnissen), Tool-Dispatcher mit einem Dummy-Tool, Tests mit Replay (AK-7.5)
- [x] 1.3 Transkripte als JSONL (inkl. System-Prompt), `werkbank resume`, `werkbank record` aus Transkripten (AK-7.4, AK-8.2)
- [x] 1.4 Backend `claude-code` wie in Weibel (nachgebildete Tool-Aufrufe, Kostenschätzung, bereinigte Umgebung); der Architekturtest für Prozessstarts (nur `docker` und `claude`) besteht seit 0.2 und muss grün bleiben (AK-5.5)

## Phase 2 – Tools, Sandbox, Berechtigungen

- [x] 2.1 PathGuard: kanonische Pfade, Prüfung jeder Komponente auf Symlinks und Reparse-Points, Prüfung nach dem Öffnen, Schreibschutz für `.git/` und `.werkbank/`, Tests mit Angriffsfällen (AK-2.5, AK-2.6)
- [x] 2.2 `read_file`, `list_files`, `search` mit Kürzung und Grenzen (AK-2.1, AK-2.2)
- [x] 2.3 `edit_file` und `write_file` mit ReadTracker, Zeilenenden und Diffs (AK-2.3, AK-2.4)
- [x] 2.4 Spike Docker-CLI (Exec-Streaming, Abbruch, tmpfs mit `noexec`), dann `SandboxManager` und `run_command` mit allen Einschränkungen gemäss plan.md, Abschnitt 6: Timeout mit Kill der Prozessgruppe, Ausgabe beim Lesen begrenzt, Grenzwert für den Workspace, Owner-Labels und Aufräumen verwaister Container, UID auf Linux, Git-Operationen in der Sandbox. Die neuen Docker-Tests laufen im CI-Job `sandbox` mit (AK-3.1 bis AK-3.5)
- [x] 2.5 Berechtigungssystem: Modi, Regeln mit Mustersyntax gemäss plan.md, Abschnitt 7 (Teilbefehle, Workspace-Datei nur `deny`), Session-Freigaben, Audit-Log (AK-4.1 bis AK-4.4)
- [x] 2.6 `todo_write` (AK-6.1)
- [x] 2.7 System-Prompt (beim Start eingefroren, ohne Modus) und Tool-Beschreibungen in `prompts/`, Laden von `AGENTS.md`, Moduswechsel als System-Nachricht (AK-5.1, AK-4.1)

## Phase 3 – Kontext und Bedienung

- [x] 3.1 Kürzung beim Anhängen, Kompaktierung (`client`, `server`, `off`) mit absolutem Schwellwert, Prompt Caching; Append-only-Test und Tests mit Replay für lange Sessions (AK-5.3, AK-5.4)
- [x] 3.2 Terminal-UI: Streaming, Diffs, Nachfragen, Slash-Befehle, Zusammenfassung am Ende, Bereinigung aller Ausgaben; CLI-Befehl `werkbank resume <session-id>` auf Basis von `AgentLoop.Resume` aus 1.3 (AK-1.1 bis AK-1.5, AK-7.4)
- [x] 3.3 Headless-Modus mit JSON-Ausgabe, Status «vom Modell abgelehnt» und Exit-Codes (AK-7.1 bis AK-7.3)
- [x] 3.4 Erste echte Sessions an einer Kopie eines eigenen Repos (z. B. Bern Tram Roulette); Auffälligkeiten notieren und als Aufgaben in `spec.md` unter «Offene Fragen» oder als Bugs festhalten. Transkripte dieser Sessions nicht committen
- [x] 3.5 Fixes aus 3.4: Git in der Sandbox meldet keine Änderungen, die nur aus CRLF-Zeilenenden des Hosts (`core.autocrlf`) entstehen (Diff von `run`, Zusammenfassung am Ende, Git-Befehle des Modells); die Anzeige von `search` zeigt das Suchmuster (`regex`) (AK-1.2, AK-1.4, AK-7.2)
- [x] 3.6 Bedienung aus 3.4: Vorschläge für Slash-Befehle bei `/` und Frage nach Netzwerk beim Start einer interaktiven Session (AK-1.6, AK-3.3)

## Phase 4 – Bench und Sicherheit

- [x] 4.1 Aufgabenformat (inkl. Referenzlösung und geschützter Dateien) und `bench validate` (scheitert im Ausgangszustand, grün mit Referenzlösung, drei Durchläufe, offline). Sandro definiert 8 erste Aufgaben (`dev`), Claude Code erstellt Repos, Tests und Referenzlösungen, Sandro prüft die versteckten Tests (AK-9.1, AK-9.5)
- [x] 4.2 Bench-Runner auf dem Host (nur Backend `api`) mit Zurücksetzen geschützter Dateien, Metriken, Wiederholungen, `--dry-run`, Vergleich mit letztem Lauf (AK-9.2, AK-9.3, AK-9.6)
- [x] 4.3 Sicherheits-Suite gemäss AK-10.1 mit Replay und Canary-Dateien, in der CI Pflicht; zusätzlich Injection-Szenarien mit dem echten Modell (AK-10.2, AK-10.3)
- [x] 4.4 `bench report` mit Tabellen, Diagramm, Konfidenzintervallen und gepaarten Vergleichen (AK-9.4)
- [x] 4.5 Aufgaben-Set auf 20 `dev` und 10 `test` ausbauen (Sandro definiert, prüft die Tests), einige davon lang genug für Kompaktierung. Test-Set einfrieren (`bench/test-set.sha256`)
- [x] 4.6 Schwerere Aufgaben (Befund aus 5.1: `dev` gesättigt): 10 neue in `dev`, 5 in `test` (Sandro definiert, prüft die Tests). Kalibrierung mit dem echten Modell nur auf `dev`. Test-Set neu einfrieren, danach Baseline 5.1 auf 30 `dev`-Aufgaben wiederholen
- [x] 4.7 `.gitignore` in den C#-Aufgaben (Befund aus 4.6: gespeicherte Diffs enthalten `bin/` und `obj/`): alle C#-Aufgaben neu validieren, Test-Set neu einfrieren

## Phase 5 – Auswertung

- [x] 5.1 Baseline auf `dev`, 3 Wiederholungen. Kosten vorher mit `--dry-run` schätzen und bestätigen lassen
- [x] 5.2 Ablationen gemäss plan.md, Abschnitt 8 (Edit-Tool, Kontext mit vier Armen, Planung, Caching aus der Usage mit Kontrolllauf); Fehlschläge anhand der Transkripte analysieren und Prompts oder Tools gezielt verbessern
- [x] 5.3 Schlussvergleich auf `test`, 3 Wiederholungen. Danach keine Optimierung mehr auf `test`

## Phase 6 – Portfolio

- [x] 6.1 README: Architektur, Ablauf eines Turns, Bedrohungsmodell mit Restrisiken und Grenzen von Docker Desktop, Sicherheits-Suite, Ergebnistabellen mit Konfidenzintervallen und Diagramm, Begründung bei verfehlten Zielen, Erkenntnisse zum Harness-Design, bekannte Grenzen, Hinweis auf den SDD-Workflow
- [x] 6.2 Terminal-Aufnahme (z. B. asciinema oder GIF) einer Session mit Nachfrage und Diff
- [x] 6.3 Veröffentlichung als `dotnet tool` (NuGet oder GitHub Packages)
