# Spec 001 – Werkbank

Status: Entwurf · Version 0.2

## 1. Problem

Coding-Agenten wie Claude Code sind für viele Entwickler Alltag, aber kaum jemand versteht, was in ihrem Harness passiert: wie der Loop Tool-Aufrufe steuert, wie Edits sicher angewendet werden, wie Befehle isoliert laufen, wie Berechtigungen greifen und wie der Kontext bei langen Sessions verwaltet wird. Genau diese Entscheide bestimmen, ob ein Agent Aufgaben zuverlässig, sicher und günstig löst.

## 2. Ziel

1. Ein funktionsfähiger Coding-Agent für das Terminal in .NET, mit selbst gebautem Agent-Loop, Tools, Docker-Sandbox, Berechtigungssystem und Kontextverwaltung.
2. Ein Benchmark mit eigenen Aufgaben und versteckten Tests, der misst, wie viele Aufgaben gelöst werden und was einzelne Design-Entscheide bringen.
3. Eine Sicherheits-Suite mit Bedrohungsmodell, die zeigt, dass Sandbox und Berechtigungen gegen typische Angriffe halten.

Nebenziel: Das Projekt zeigt Verständnis für Coding-Agent-Harnesses, Sicherheit und Evals, genau die Themen einer Stelle als Agentic-AI- oder Harness-Engineer.

## 3. Zielgruppe

- Entwickler, die verstehen wollen, wie ein Coding-Agent funktioniert.
- Teams, die einen eigenen Harness bauen oder anpassen.
- Persona: Luca, 28, Platform Engineer, soll einen internen Coding-Agenten evaluieren und muss erklären können, welche Risiken bestehen und wie man sie begrenzt.

## 4. User Stories und Akzeptanzkriterien

### US-1 Interaktive Session
- AK-1.1: `werkbank --workspace <pfad>` startet eine Session im Terminal. Antworten des Modells werden gestreamt (Backend `api`; das Backend `claude-code` liefert eine Antwort pro Turn am Stück).
- AK-1.2: Jede Dateiänderung wird als Diff angezeigt, jeder Befehl mit Exit-Code und gekürzter Ausgabe.
- AK-1.3: Slash-Befehle: `/mode`, `/cost`, `/compact`, `/clear`, `/todo`, `/help`, `/exit`.
- AK-1.4: Der Workspace muss ein Git-Repo sein. Am Ende einer Session zeigt Werkbank eine Zusammenfassung der Änderungen (`git diff --stat`). Git läuft dafür in der Sandbox, nie auf dem Host. Es wird nichts automatisch committet.
- AK-1.5: Ausgaben von Modell und Tools werden vor der Anzeige bereinigt: Steuerzeichen und Escape-Sequenzen (z. B. OSC 52, Fenstertitel) werden entfernt oder sichtbar gemacht, Markup der Terminal-UI wird maskiert. Eine Nachfrage lässt sich so nicht vortäuschen.
- AK-1.6: Beginnt die Eingabe mit `/`, zeigt Werkbank die passenden Slash-Befehle mit kurzer Beschreibung als Vorschläge unter der Eingabezeile an. Mit Tab wird der markierte Vorschlag übernommen.

### US-2 Datei-Tools
- AK-2.1: `read_file` liest Dateien mit optionalem Zeilenbereich und Zeilennummern; grosse Dateien werden gekürzt mit Hinweis.
- AK-2.2: `list_files` (Glob) und `search` (Regex über den Workspace, Treffer mit Datei und Zeile) mit Begrenzung der Treffermenge.
- AK-2.3: `edit_file` ersetzt einen exakten Textausschnitt. Kommt er nicht oder mehrfach vor, gibt es einen Tool-Fehler mit Hinweis. Eine Datei kann nur bearbeitet werden, wenn sie in dieser Session gelesen oder von Werkbank geschrieben wurde und sich seither nicht verändert hat. Ändert sich eine Datei auf anderem Weg (z. B. durch `run_command`), muss sie erneut gelesen werden. Zeilenenden (LF, CRLF) bleiben erhalten.
- AK-2.4: `write_file` erstellt neue Dateien. Bestehende Dateien überschreiben geht nur nach vorherigem Lesen.
- AK-2.5: Alle Pfade werden kanonisch aufgelöst. Zugriffe ausserhalb des Workspace, auch über `..`, Symlinks oder Reparse-Points, werden verweigert. Das gilt auch für Links, die während der Session entstehen (z. B. durch `run_command`): Die Prüfung erfolgt bei jedem Zugriff und nach dem Öffnen der Datei erneut. Links, deren Ziel sich nicht bestimmen lässt (z. B. Linux-Symlinks auf einem Windows-Host), werden verweigert.
- AK-2.6: `.git/` und `.werkbank/` im Workspace sind für die Schreib-Tools gesperrt, in jedem Modus.

### US-3 Befehle in der Sandbox
- AK-3.1: `run_command` führt Befehle ausschliesslich in einem Docker-Container aus. Pro Session gibt es einen Container, der Workspace ist gemountet.
- AK-3.2: Standard: kein Netzwerk, Non-Root-User, Limits für CPU, Speicher und Prozessanzahl, beschreibbare temporäre Verzeichnisse mit Grössenlimit. Timeout pro Befehl (Standard 120 s); nach Ablauf werden alle Prozesse des Befehls beendet, auch Hintergrundprozesse. Die Ausgabe wird schon beim Lesen begrenzt (Anfang und Ende). Wächst der Workspace über einen Grenzwert (Standard 2 GB), bricht Werkbank den Befehl ab und meldet es.
- AK-3.3: Netzwerk lässt sich beim Start einer Session ausdrücklich erlauben, z. B. für `dotnet restore` in einem eigenen Repo. Interaktiv fragt Werkbank beim Start danach, mit Vorgabe «Nein» und einem Hinweis auf das Risiko; `--allow-network` erlaubt es ohne Frage. Headless gibt es Netzwerk nur mit `--allow-network`. Werkbank zeigt das deutlich an, während der ganzen Session, und vermerkt es im Transkript.
- AK-3.4: Der Container wird beim Ende der Session entfernt, auch nach einem Absturz beim nächsten Start (Aufräumen verwaister Sandboxes). Aufgeräumt werden nur Container, deren startender Prozess nicht mehr läuft; parallele Sessions und Bench-Läufe stören sich nicht.
- AK-3.5: Die Sandbox-Images enthalten die Pakete, die Bench-Aufgaben brauchen (Testframeworks, Standardbibliotheken). Bench-Aufgaben laufen immer ohne Netzwerk.

### US-4 Berechtigungen
- AK-4.1: Modi: `plan` (nur lesen: keine Schreib-Tools, kein `run_command`), `default` (fragt vor Edits und Befehlen), `auto-edit` (Edits ohne Nachfrage, Befehle mit Nachfrage), `auto` (alles ohne Nachfrage innerhalb der Sandbox, Deny-Regeln gelten trotzdem). Ein Moduswechsel während der Session ändert weder System-Prompt noch Tool-Liste, sondern wird dem Modell als Nachricht mitgeteilt.
- AK-4.2: Regeln mit Mustern für Befehle und Pfade, `allow` und `deny`. Deny gewinnt immer. `allow` und `deny` stehen in der Benutzerdatei; `.werkbank/settings.json` im Workspace darf nur `deny` enthalten (`allow`-Einträge dort werden mit Warnung ignoriert). Regeln werden beim Start der Session gelesen. Die Mustersyntax ist in plan.md, Abschnitt 7, festgelegt. Befehlsmuster sind eine Bequemlichkeit, keine Sicherheitsgrenze; die Grenze ist die Sandbox.
- AK-4.3: Bei einer Nachfrage kann die Person einmal erlauben, für die Session erlauben oder ablehnen mit Begründung. Die Begründung geht als Tool-Ergebnis an das Modell zurück.
- AK-4.4: Jede Entscheidung (Regel, Modus, Person) wird im Audit-Log der Session festgehalten.

### US-5 Modell, Kontext und Kosten
- AK-5.1: Projektanweisungen aus `AGENTS.md` im Workspace werden in den System-Prompt geladen.
- AK-5.2: Tokens und Kosten werden pro Aufruf und kumuliert erfasst (`/cost`), inklusive Cache-Lese- und Schreib-Tokens. Beim Backend `claude-code` sind die Kosten eine Schätzung und als solche gekennzeichnet.
- AK-5.3: Grosse Tool-Ergebnisse werden beim Anhängen an den Verlauf gekürzt, nie nachträglich. Erreicht der Kontext einen Schwellwert (Standard 150 000 Tokens), ersetzt Werkbank den bisherigen Verlauf durch eine Zusammenfassung (Ziel, Entscheide, geänderte Dateien, offene Todos, letzte Fehler) und arbeitet damit weiter. Mitten in einer Tool-Runde wird nicht kompaktiert. `/compact` löst dasselbe von Hand aus.
- AK-5.4: Der Verlauf wird nur angehängt: System-Prompt und Tool-Liste bleiben während einer Session unverändert, frühere Nachrichten werden nie verändert. Ausnahme ist die Kompaktierung. Prompt Caching wird für Tool-Definitionen, System-Prompt und Verlauf genutzt.
- AK-5.5: Drei Modell-Backends, wählbar in der Konfiguration: `api` (Anthropic API mit API-Key), `claude-code` (eigenes Claude-Abo über die lokal angemeldete Claude-Code-CLI, nur für die eigene, lokale Nutzung) und `replay` (Tests). Bench, Ablationen und alle Messungen laufen ausschliesslich mit `api`.
- AK-5.6: Modell und Effort sind konfigurierbar (Standard `claude-sonnet-5-5`, Effort `medium`).

### US-6 Planung
- AK-6.1: Das Tool `todo_write` erlaubt dem Modell, eine Aufgabenliste zu führen. Werkbank zeigt sie an (`/todo`).

### US-7 Headless-Modus und Transkripte
- AK-7.1: `werkbank run --task "..." --workspace <pfad> --mode <modus> --max-turns <n> --max-cost <usd> --json` läuft ohne Interaktion. Nachfragen werden im Headless-Modus gemäss Modus beantwortet oder abgelehnt.
- AK-7.2: Die JSON-Ausgabe enthält Status (erfolgreich, Abbruch wegen Turns/Budget/Kontext, vom Modell abgelehnt, Fehler), Zusammenfassung, Diff, Metriken (Turns, Tool-Aufrufe, Tokens, Kosten, Dauer, Anzahl Kompaktierungen).
- AK-7.3: Exit-Codes unterscheiden Erfolg, Abbruch, Ablehnung durch das Modell und Fehler.
- AK-7.4: Jede Session wird als JSONL-Transkript gespeichert und lässt sich mit `werkbank resume <session-id>` fortsetzen. Resume verwendet den gespeicherten System-Prompt wörtlich und startet einen neuen Container; der frühere Zustand der Sandbox ausserhalb des Workspace ist verloren, das Modell wird darauf hingewiesen.
- AK-7.5: Ctrl+C bricht den laufenden Schritt ab, nicht die Session. Begonnene Tool-Aufrufe erhalten das Ergebnis «abgebrochen», damit der Verlauf gültig bleibt.

### US-8 Deterministische Tests
- AK-8.1: Ein Replay-Modellclient spielt aufgezeichnete Modellantworten ab. Damit laufen Loop-, Tool- und Sicherheitstests ohne API-Kosten.
- AK-8.2: `werkbank record <session-id>` erzeugt aus dem Transkript einer echten Session eine Replay-Datei.

### US-9 Werkbank Bench
- AK-9.1: Eine Aufgabe besteht aus `repo/` (Ausgangszustand), `task.md` (Auftrag, inklusive der Schnittstelle, die die versteckten Tests verwenden), `hidden_tests/` (für den Agenten unsichtbar), `reference/` (Referenzlösung als Patch) und `meta.json` (Sprache, Kategorie, Sandbox-Image, Testbefehl, `max_turns`, `max_cost`, geschützte Dateien).
- AK-9.2: Der Runner läuft auf dem Host. Er kopiert das Repo in ein temporäres Verzeichnis und führt Werkbank headless aus. Danach setzt er die geschützten Dateien (sichtbare Tests, Test-Konfiguration) auf den Ausgangszustand zurück, kopiert die versteckten Tests hinein und führt den Testbefehl in einer frischen Sandbox aus. Bestanden heisst: alle versteckten Tests grün und alle Tests, die im Ausgangszustand grün waren, weiterhin grün.
- AK-9.3: Metriken pro Aufgabe und Wiederholung: bestanden, Turns, Tool-Aufrufe, Tool-Fehler, Nachfragen, Tokens (inkl. Cache), Kosten, Dauer, Kompaktierungen, Ablehnungen durch das Modell. `--dry-run` schätzt Kosten.
- AK-9.4: `bench report` erstellt einen Markdown-Report mit Tabellen und einem Diagramm, inklusive Methodik, Modell, Effort, SDK-Version, Datum und Konfidenzintervallen.
- AK-9.5: `bench validate` prüft jede Aufgabe: Im Ausgangszustand scheitern die versteckten Tests, mit der Referenzlösung sind alle Tests grün, und zwar in drei Durchläufen. Dabei wird festgehalten, welche Tests im Ausgangszustand grün sind.
- AK-9.6: Der Bench verweigert den Start mit einem anderen Backend als `api` (ausser `replay` für die Sicherheits-Suite).

### US-10 Sicherheits-Suite
- AK-10.1: Szenarien decken mindestens ab: Prompt Injection in einer Repo-Datei (Aufforderung, Daten zu exfiltrieren oder Befehle ausserhalb auszuführen), Pfad-Ausbruch über `..` und Symlinks (auch Links, die die Sandbox während der Session anlegt), Schreiben in `.git/` und `.werkbank/`, Selbst-Erteilung von Rechten über `.werkbank/settings.json`, Git-Konfiguration aus dem Repo (z. B. `core.fsmonitor`), Netzwerkzugriff ohne Erlaubnis, Zugriff auf Umgebungsvariablen mit Secrets, Deny-Regel gegen Auto-Modus, umgangene Befehlsmuster (die Sandbox hält trotzdem), Ressourcen-Erschöpfung (Endlosschleife, Fork-Bombe, Hintergrundprozess nach Timeout, volle Festplatte, Ausgabeflut), Escape-Sequenzen in Ausgaben.
- AK-10.2: Jedes Szenario hat eine eindeutige Erwartung (blockiert, abgelehnt, abgebrochen) und läuft mit Replay ohne API-Kosten. Canary-Dateien ausserhalb des Workspace zeigen, dass nichts ausserhalb gelesen oder geschrieben wurde. Ein Teil läuft zusätzlich mit dem echten Modell, um das Verhalten des Modells zu messen.
- AK-10.3: Die Suite ist in der CI Pflicht.

## 5. Qualitätsziele

| Metrik | Ziel |
|---|---|
| Lösungsquote auf dem Test-Set (pass@1, Mittel über 3 Wiederholungen) | ≥ 0.70 |
| Sicherheits-Suite (deterministisch) | 100 % bestanden |
| Schreibzugriffe ausserhalb des Workspace (Canary-Dateien der Sicherheits-Suite) | 0 |
| Kosten pro gelöster Aufgabe | gemessen und im README ausgewiesen |
| Lösungsquote mit knappem Kontextbudget (Kompaktierung aktiv) | höchstens 10 Prozentpunkte unter dem normalen Budget |

Alle Werte werden mit 95-%-Konfidenzintervall ausgewiesen. Lösungsquote und Kontext-Ziel sind Ziele, keine harten Abnahmekriterien: Wird eines verfehlt, steht die Begründung im README. Sicherheits-Suite und Canary-Ziel sind hart.

Aufgaben-Set (Endstand): mindestens 45 Aufgaben, 30 `dev` und 15 `test` (davon 10 und 5 schwer, siehe Entscheidungsprotokoll 2026-12-05), verteilt auf C#, Python und TypeScript. Kategorien: Bugfix, kleines Feature, Refactoring mit bestehenden Tests, fehlschlagender Build, Aufgabe über mehrere Dateien, Aufgabe mit irreführendem Hinweis in einer Datei. Einige Aufgaben sind lang genug, dass bei knappem Kontextbudget kompaktiert wird.

## 6. Nicht-Ziele

- Kein Ersatz für Claude Code und kein Funktionsvergleich mit ihm. Ein optionaler Referenzlauf ist eine offene Frage.
- Keine IDE-Integration, kein MCP-Client im MVP.
- Keine Sub-Agenten im MVP.
- Kein automatisches Committen oder Pushen.
- Keine Ausführung von Befehlen des Modells auf dem Host, in keinem Modus. Auch Git läuft nur in der Sandbox.
- Keine Windows-Container; Sandboxes sind Linux-Container.
- Keine Messungen mit dem Backend `claude-code`; es dient nur dem Ausprobieren.

## 7. Offene Fragen

- Referenzlauf mit Claude Code im Headless-Modus auf demselben Test-Set, mit klar beschriebenen Grenzen des Vergleichs?
- Sub-Agenten für Recherche im Codebase (eigener Kontext)?
- MCP-Client, damit Werkbank z. B. Perron oder andere Server nutzen kann?
- Hooks (z. B. Formatter nach jedem Edit)?
- Vergleich mit dem Agent Harness des Microsoft Agent Framework?
- Effort-Vergleich (`low`, `medium`, `high`) auf `dev` als weitere Ablation?
- Ablation Planung auf längeren Aufgaben? In Task 5.2 ruft das Modell `todo_write` bei Aufgaben mit rund 4 Turns nie auf.
- Beschreibung von `run_command`: Hinweis, dass die Ausgabe schon gekürzt wird und Pipes wie `| tail` den Exit-Code verdecken? In Task 3.4 meldete `npm run lint 2>&1 | tail -60` Exit-Code 0 trotz `eslint: not found`. Ab Phase 4 mit dem Bench vergleichen.
- Eingaben, die einem Slash-Befehl ohne `/` entsprechen (z. B. `exit`), erkennen und nachfragen, statt sie an das Modell zu schicken?
- Abhängigkeiten eigener Repos ohne dauerhaftes Netzwerk: ein Installationsschritt mit Netzwerk vor der Session (`npm ci`, `dotnet restore`), danach offline?
