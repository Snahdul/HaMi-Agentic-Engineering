# HaMi Agentic Engineering

**Human-led · Issue-driven · Knowledge-centered Agentic Engineering**

HaMi Agentic Engineering überführt die Methodik von [HaMi AI Engineering](https://github.com/Snahdul/HaMi-AI-Engineering) in eine zunehmend eigenständige, fachübergreifende agentische Auftragsbearbeitung.

Der Mensch formuliert Ziele und verantwortet Entscheidungen und Freigaben. Das System erkennt die Intention, berücksichtigt projektgebundenes Wissen und koordiniert geeignete fachliche Fähigkeiten, Werkzeuge und Ausführungsumgebungen. GitHub-Issues verbinden Anforderungen, Entscheidungen, Arbeitsfortschritt und überprüfbare Ergebnisse.

Softwareentwicklung und pädagogische Wissensvermittlung sind erste vorgesehene Spezialisierungen, keine Grenzen der allgemeinen Plattform. Wir nutzen etablierte Architekturpatterns wie Intent Recognition, Agent Routing und Multi-Agent Orchestration und prüfen vorhandene Lösungen vor Eigenentwicklungen.

## Projektgrundlagen

- [Manifest](MANIFEST.md) – Intention und Prinzipien
- [ADR-0001 – Native Agentenausführung und technologieunabhängiger Ergebnisvertrag](docs/decisions/ADR-0001-agent-execution-and-result-boundary.md) – Architekturgrundlage und überprüfbare Grenzen
- [Roadmap und Arbeitsaufträge](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues)
- [Methodische Grundlage](https://github.com/Snahdul/HaMi-AI-Engineering)
- [Erkenntnistransfer F02 und F03-Bewertungsfragen](docs/knowledge-transfer.md)
- [Historischer Prototyp](https://github.com/Snahdul/HaMi-AI-Engineering-Agent)
- [Technischer Abschlussbericht](https://github.com/Snahdul/HaMi-AI-Engineering-Agent/blob/be057b1f8a7c1a9b66b5a4ffefd2fe7424cf005f/docs/project-conclusion.md)
- [Retrospektive](https://github.com/Snahdul/HaMi-AI-Engineering-Agent/blob/147618bcd24c5e5999dee0c0a61edbcab820faa7/docs/project-retrospective.md)

## Entwicklungsstand

M1: abgenommenes, generisches Fundament (PR #65). M2: dynamische Agent Discovery und Composition aus externen YAML-Definitionen und explizit zugelassenen DLL-Modulen (#70/PR #71). M3: wiederverwendbare Foundation und native .NET-Projektvorlage mit Generic Host und M2-Komposition (#73). #67 dokumentiert den historischen RC.1-Zwischenstand.

[Lokale Paketierung und Projektvorlage](packaging/README.md) – unveröffentlichter RC.2-Kandidat; keine produktive fachliche Anwendung oder öffentliche Paketfreigabe. Revisionsgebundene Abnahmen und Nachweise siehe #73.

## Mitwirkung und Sicherheit

Siehe [CONTRIBUTING.md](CONTRIBUTING.md) und [SECURITY.md](SECURITY.md).

## Lizenzen

Eigenständig veröffentlichter Softwarecode: [MIT](LICENSE). Eigene Dokumentation einschließlich des Manifests: [CC BY 4.0](LICENSE-DOCS.md), soweit nicht anders gekennzeichnet. Rechte Dritter und nicht freigegebene private Inhalte bleiben unberührt.
