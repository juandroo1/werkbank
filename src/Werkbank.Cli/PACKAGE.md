# Werkbank

Coding-Agent für das Terminal, geschrieben in .NET. Werkbank liest und bearbeitet Code, führt Befehle in einer Docker-Sandbox aus und fragt vor riskanten Aktionen nach. Agent-Loop, Tools, Berechtigungen und Kontextverwaltung sind selbst gebaut, direkt auf dem offiziellen Anthropic C#-SDK.

Architektur, Sicherheit, Messungen und Bedienung: https://github.com/juandroo1/werkbank

## Installation

GitHub Packages verlangt auch für öffentliche Pakete ein Token mit `read:packages`:

```bash
gh auth refresh -s read:packages
dotnet nuget add source https://nuget.pkg.github.com/juandroo1/index.json --name werkbank \
  --username <github-user> --password "$(gh auth token)" --store-password-in-clear-text
dotnet tool install -g Werkbank
```

Die Sandbox-Images entstehen aus den Dockerfiles im Repo:

```bash
git clone https://github.com/juandroo1/werkbank && cd werkbank
docker compose --profile sandbox build
```

Konfiguration in `~/.werkbank/.env` (Vorlage: `.env.example` im Repo), dann:

```bash
werkbank doctor                          # Docker, Images und Backend prüfen
werkbank --workspace ../kopie-eines-repos
```

Voraussetzungen: .NET 10 SDK, Docker, ein Anthropic-API-Key oder die angemeldete Claude-Code-CLI. Als Workspace immer eine Kopie nehmen, nie ein Repo mit Secrets.
