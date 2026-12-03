Lies `CLAUDE.md` sowie `specs/001-werkbank/spec.md`, `plan.md` und `tasks.md`.

Bearbeite den Task $ARGUMENTS. Ist nichts angegeben, nimm den ersten offenen Task in `tasks.md`.

1. `git checkout main && git pull`, dann Branch `task/<nr>-<kurzname>` anlegen (Ausnahme: Task 0.1 direkt auf `main`, siehe tasks.md).
2. Fasse zusammen, was der Task verlangt und welche Akzeptanzkriterien aus `spec.md` betroffen sind. Nenne ausdrücklich, ob der Task die Sicherheitsregeln aus `CLAUDE.md` berührt.
3. Prüfe bei neuen SDK-Funktionen (Anthropic-SDK, Docker-Anbindung) die aktuelle Doku, bevor du Code schreibst.
4. Schlage einen kurzen Umsetzungsplan vor (Dateien, Tests inkl. Fehlerfälle, Prompt- oder Tool-Texte im Wortlaut, Änderungen an Docker oder `.env.example`, offene Punkte) und warte auf meine Bestätigung.
5. Setze den Task um, inklusive Tests (Replay-Modell, nie die echte API in Tests).
6. Führe `dotnet build -warnaserror`, `dotnet format --verify-no-changes` und `dotnet test` aus und behebe Fehler.
7. Prüfe die Umgebung: `docker compose --profile sandbox build`, `werkbank doctor`. Berührt der Task Sandbox, Berechtigungen, Pfadprüfung oder Tools und existiert die Sicherheits-Suite schon: `bench security --model replay` ausführen.
8. Betrifft der Task Prompts, Tools, Kontextverwaltung oder den Loop und existiert `bench run` schon: Schätze die Kosten mit `--dry-run`, führe dann `bench run --suite smoke` aus und zeige die Veränderung. Bei `full` vorher bei mir nachfragen.
9. Hake den Task in `tasks.md` ab, aktualisiere README und `.env.example` falls nötig, ergänze bei Abweichungen das Entscheidungsprotokoll in `plan.md`.
10. Committe in sinnvollen Schritten (Conventional Commits, Englisch), pushe den Branch und eröffne mit `gh pr create` einen Pull Request gemäss `CLAUDE.md`. Nicht mergen.
