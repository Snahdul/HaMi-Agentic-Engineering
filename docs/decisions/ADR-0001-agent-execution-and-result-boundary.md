# ADR-0001 – Native Agentenausführung und technologieunabhängiger Ergebnisvertrag

- **Status:** Architekturentscheidung durch Owner am 06.12.2026 bestätigt; Dokumentationsintegration per Review und separater Mergefreigabe ausstehend.
- **Datum:** 2026-12-06
- **Verantwortung:** HaMi Agentic Engineering; konkrete technische Ausgestaltung in nachgelagerten Requirements-, Test- und Development-Aufträgen.
- **Autorität:** [Manifest](../../MANIFEST.md), [Roadmap #1](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/1), [Owner-Entscheidung #43](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/43#issuecomment-7457871679).
- **Wissensgrundlage:** [K20 – Technologiegrenzen und generische Agentenergebnisverträge](https://github.com/Snahdul/HaMi-AI-Engineering/blob/73d5e06142ae280018c6e508f40ef9c7cd338b3f/docs/knowledge/K20-agent-execution-result-contracts.md) (revisionsgebundener Dokumentationskandidat, noch nicht in main); [Pattern-Recherche #43](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/43#issuecomment-7457828606).

## Kontext und Entscheidungsbedarf

Das Projekt soll fachübergreifende Agentenaufträge auf Grundlage stabiler eigener Verträge bearbeiten. Wir wollen vorhandene Technologien nutzen, aber nicht unsere zentralen Verantwortlichkeiten und Ergebnissemantik von einer konkreten Agentenbibliothek oder Modellplattform bestimmen lassen. Ein späterer Provider-/Frameworkwechsel soll durch die Integrationsgrenze ermöglicht werden; er ist derzeit kein Implementierungsauftrag.

Am Vergleichsausgangsstand developer `8484fe081cbc9296c417a743d982d994b5736df5` (Tree `1483e734e9ff0c8ac6db326acda08597a3f7bc99`, [PR #41](https://github.com/Snahdul/HaMi-Agentic-Engineering/pull/41)) ist der allgemeine Ausführungspfad noch an native AIAgent-Instanzen gebunden. AgentExecution verwirft von der bisherigen Text-Slice abweichende Nachrichtenstrukturen und reduziert die Antwort auf AgentExecutionCompleted(string Text). AgentSelected und die offered/authorized-Schnittstellen von AgentRouting, AgenticApplication und AgenticProcessing beziehen native Agenteninstanzen ein. Dies sind konkrete Berührungspunkte der neuen Architekturgrenze, keine bereits festgelegte Refactoring-Liste.

Die [native Roundtrip-Probe #38](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/38) belegt bei MAF/MEAI einen erfolgreichen Ablauf mit FunctionCallContent, FunctionResultContent und abschließendem Text. [#44](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/44#issuecomment-7457075748) belegt die Beobachtbarkeit eines tatsächlichen nativen Funktionsaufrufs mittels durchreichendem Test-Decorator. Beide Proben sind technische Teil-Evidenz, nicht Abnahme der Gesamtanwendung oder realer Modellqualität. Die historischen Text-only-Annahmen aus #32 sind gemäß [Owner-Klarstellung](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/43#issuecomment-7457603071) keine normative Grundlage mehr. Historische Nachweise werden nicht umgedeutet; ihre Gültigkeit ist gegen die neuen Verträge zu bewerten.

## Entscheidung

Wir verbinden Ports and Adapters, Dependency Inversion, Anti-Corruption Layer/Message Translator, begrenztes Canonical Data Model, geschlossene ResultSets, Composition Root und Design by Contract. Die ausführliche allgemeine Begründung und Quellen stehen in K20. Strategische Grenzen werden festgelegt, konkrete Fähigkeiten und Datenstrukturen nur nach tatsächlichem Bedarf realisiert.

| ID | Verbindliche Architektur-Invariante |
| --- | --- |
| A01 | HaMi besitzt die aufgabenunabhängigen Aufruf- und Ergebnisverträge. Die Integrationsimplementierung erfüllt diese Verträge; der Kern wird nicht durch native Frameworktypen definiert. |
| A02 | Der reine Agentenlauf und seine native Ergebnisgewinnung sind technologiespezifisch gekapselt. MAF/MEAI werden für die aktuelle Realisierung nativ genutzt. |
| A03 | Kein Nachbau bestehender Frameworkfähigkeiten oder vollständige Spiegelung nativer Objekte. Nur die für den HaMi-Vertrag erforderliche Übersetzung an der Grenze. |
| A04 | Das zentral auswertbare HaMi-ResultSet ist unabhängig von Modell, Modellprovider und Agentenframework. Kein AIAgent, AgentResponse, ChatMessage, AIFunction, native Session oder als object/dynamic getarntes natives Objekt im öffentlichen zentralen Vertrag. Keine Pflicht zu einem universellen neutralen Transcript. |
| A05 | Technischer Aufrufausgang, eigentlicher Primary Output und nachweisrelevante Execution Evidence sind semantisch unterscheidbar. Fachliche Interpretation und unabhängige Abnahme sind separate Verantwortlichkeiten; technische Rückgabe bedeutet keine fachliche Erfüllung. |
| A06 | Ergebnisalternativen sind geschlossen und vollständig ausgewertet. Kein null oder selbst ausgelöste Exception als reguläres Statussignal. Relevante unbekannte/fehlende/nicht überführbare Daten dürfen nicht stillschweigend in Erfolg umgedeutet werden. |
| A07 | Routing erteilt keine Ausführungsberechtigung. Ausführung erfolgt nur innerhalb des zuvor ausdrücklich autorisierten konkreten Auftragsumfangs; tatsächliche Tool-Wirkungen werden an der verantwortlichen Grenze kontrolliert. |
| A08 | Evolutionary Architecture und YAGNI: stabile Abhängigkeitsrichtung und überprüfbare Verantwortlichkeiten, keine spekulativen Adapter, Registry, Runtime, Orchestrierung oder zusätzlichen Abstraktionsschichten. |

Die IDs referenzieren diese Architekturentscheidung, nicht zusätzliche fachliche Referenzfälle für #43. Sie können bei Bedarf in konkreten Prüfverträgen referenziert werden.

### Logische Struktur

```mermaid
flowchart TD
    Core["HaMi-Kern: Auftragssteuerung und zentrale Ergebnisauswertung"]
    Port["HaMi-Aufruf- und Ergebnisvertrag"]
    Adapter["MAF-Integration: nativer Lauf und Ergebnisüberführung"]
    MAF["Native MAF / MEAI"]
    Provider["Konkreter Modellprovider"]
    Interpret["Auftragsspezifische Interpretation"]
    Verify["Unabhängige Verifikation / Abnahme"]
    Core --> Port
    Adapter --> Port
    Adapter --> MAF
    MAF --> Provider
    Core --> Interpret
    Interpret --> Verify
```

Die Pfeile zeigen logische Abhängigkeiten, nicht den zeitlichen Ablauf. Die Integration hängt vom HaMi-Port und von MAF/MEAI ab; der Kern kennt nur den eigenen Vertrag. Der Laufzeitaufruf geht über den Port zur Integration, die Ergebnisüberführung zurück zum Kern. Die Composition Root stellt die konkrete Integration, Agenten und Provider bereit und kontrolliert deren Herkunft und Lebensdauer. Die Struktur legt keine Anzahl von Assemblies, Interfaces oder konkreten Klassen fest.

### Ergebnissemantik

| Aspekt | Semantik | Verantwortung |
| --- | --- | --- |
| Execution Outcome | Wie ist der technische Aufruf bzw. die Überführung in den vereinbarten Ergebnisvertrag ausgegangen? | HaMi-Vertrag, native Umsetzung an der Integration |
| Primary Output | Was wurde dem Aufrufer als interpretierbares Ergebnis geliefert? | Gewinnung/Überführung durch Integration, haMi-eigene vereinbarte Nutzdaten |
| Execution Evidence | Was ist tatsächlich beobachtet worden, mit welcher Herkunft und welchem Bezug zum Lauf? | Zuständige Ausführungs-/Beobachtungsgrenze und unabhängige Verifikation |
| Fachliches Ergebnis | Was bedeutet das Ergebnis für den konkreten Auftrag; sind dessen Postconditions erfüllt? | Auftragsspezifische HaMi-Verarbeitung und fachliche Abnahme |

Ein technisch zurückgegebenes Ergebnis kann fachlich unzureichend sein oder eine Rückfrage enthalten. Modellbehauptungen und native Call-Nachrichten allein beweisen keine tatsächliche externe Wirkung. Nachträgliche Ergebniskontrolle ersetzt nicht präventive Autorisierung. Abbruch garantiert keine Rücknahme. Mehrere interne Modellanfragen können zu einem einzigen nativen Agentenlauf gehören. Keine feste Anzahl von Nachrichten, globalen Tool-Aufrufen oder Fachzuständen aus einem einzelnen Referenzfall ableiten.

### Make – Integrate – Defer

- Make: minimale HaMi-Verträge und ResultSets, Fachinterpretation, notwendige Ergebnisüberführung und überprüfbare Autorisierungs-/Ergebniseigenschaften.
- Integrate: MAF-Agentenlauf, native MAF/MEAI-Inhalte, Tool Calling, IChatClient, DI und kompatible Structured Outputs innerhalb der Integration. Modellwechsel ist nicht Frameworkwechsel; konkrete Providerkompatibilität muss geprüft werden.
- Defer: alternative Frameworkimplementierungen, vollständige neutrale Kopien nativer Typen, universelle Nachrichtenschemas, Streaming-/Session-/Workflow-Infrastruktur, A2A-Transport, zusätzliche Speicher- oder Dienstarchitektur auf Vorrat.

### Betrachtete Alternativen

Direkte MAF-Typen als zentrale Ergebnisverträge vermeiden anfänglich Übersetzungsarbeit, koppeln aber den Kern an fremde Semantik und erschweren dessen unabhängige Evolution. Eine umfassende neutrale Kopie der Framework-API würde voraussichtlich hohen Pflegeaufwand und ein zweites Framework erzeugen. Der schlanke Port mit nativer Integration und bedarfsbezogener Überführung erhöht die Verantwortung für semantisch korrekte Abbildung und Contract Tests, ermöglicht aber die angestrebte klare Grenze. Ein tatsächlicher Frameworkwechsel ist nicht nachgewiesen; keine Austauschbarkeitsgarantie ohne kompatible Fähigkeiten und erneute Vertragsprüfung.

## Anwendung im Prototyp: offene Verträge und Prüfbarkeit

Die Entscheidung ist das Fundament, keine Freigabe eines technischen Lösungsentwurfs. Vor Codeänderungen sind im Requirements-Auftrag die konkreten PRE/POST/INV-Bedingungen zu klären:

- autorisierte, unverändert weitergegebene Eingabe und stabile Identität der tatsächlich ausgewählten/autorisierten Agentenfähigkeit an der neuen Grenze; kein Recht aus der Agenten-ID oder dem Routing ableiten;
- minimaler technologieunabhängiger Aufrufvertrag und technische Ergebnisunion einschließlich zurückgegebenem Ergebnis, fehlender Autorisierung, Fehler und Abbruch; konkrete Einordnung fehlender, unvollständiger, unbekannter bzw. nicht überführbarer nativer Ergebnisse;
- tatsächlich benötigte Primary-Output-Repräsentation (Typisierung, etwa T, versus andere geeignete Repräsentation) und deren Lebensdauer; keine Festlegung auf Text-only oder auf universelles JSON;
- erforderliche Abschlussinformationen und davon getrennte Evidenz für relevante Wirkungen; nicht zwangsläufig sämtliche Logs im ResultSet;
- native Ausführung, Fehler-/Abbruchsemantik und Structured Outputs gegen die eingebundenen Versionen MAF 1.28.0/MEAI 10.11.0 prüfen, soweit konkret benötigt; keine Ableitung einer Laufzeitgarantie aus aktueller API-Dokumentation.

### Prüfziele für nachgelagerte Verantwortlichkeiten

| Bezug | Zu prüfende Eigenschaft |
| --- | --- |
| A01–A04 | Zentraler Vertrag und zentrale Auswertung ohne native Framework-/Provider-Typen oder getarnte native Abhängigkeiten; Abhängigkeitsrichtung zum Port, native Integration ohne Spiegel-Framework. |
| A05–A06 | Vollständige technische ResultSet-Auswertung, korrekt überführte benötigte Ergebnisse, fachliche Interpretation und Evidenz unabhängig; keine falsche Erfolgsklassifikation bei fehlender/ungeeigneter Antwort. |
| A07 | Auswahl und Autorisierung getrennt; tatsächliche Ausführungs-/Tool-Wirkung innerhalb des autorisierten Umfangs, Fehler/Abbruch ohne unzulässige weitere Ausführung. |
| A08 | Minimaler Diff zur Erfüllung der freigegebenen Verträge; keine zusätzliche Architektur ohne begründeten Bedarf. |
| #43/REQ-01–04 | Unveränderte vier fachliche Fälle: tatsächlicher Wetterfunktionsaufruf und Ergebnisverwendung für Trier; Knowledge bei angebotener Weather-Fähigkeit ohne Wetteraufruf; Ortsnachfrage ohne Aufruf. |

Konkrete Akzeptanztests, Architecture Fitness Functions und RED/GREEN-Prüfbasis werden erst durch die zuständige Test-Verantwortlichkeit nach Detailvertragsfreigabe bestimmt. Das bestehende Testjournal #44 referenziert 165/165 reguläre Tests am isolierten Kandidaten, 18 Modellfälle nicht ausgeführt; die Nachweise wurden für dieses ADR nicht erneut ausgeführt oder lokal verifiziert. Keine pauschale Pflicht zur Beibehaltung historischer Text-only-Tests, keine pauschale Schwächung sonstiger weiterhin gültiger Verträge. Alte und neue Prüfansprüche auf autoritative Anforderungen zurückführen; tatsächliche native Tool-Wirkung mit der bereits freigegebenen Beobachtungsgrenze prüfen, technische Prüfung von semantischer Modellabnahme trennen.

## Umsetzung und Integration

1. Requirements: Detailvertrag und Auswirkungen auf bestehendes Routing/Ausführung/Processing/Komposition gemeinsam festlegen; #32 nicht als normative Grundlage.
2. Coordinator: Widersprüche in #43/#44/#38 sowie Abhängigkeiten #31/#36, aktiven Feature-Scope #10 und reproduzierbare Vergleichsbedingungen prüfen. Wenn eine vorgelagerte Fundamentkorrektur statt eines einheitlichen isolierten Vergleichsauftrags notwendig ist, gemeinsam entscheiden. Keine stillschweigende Veränderung der festgelegten Vergleichsbasis.
3. Test: Gültigkeit bestehender Prüfnachweise bewerten, unabhängige revisionsgebundene Prüfbasis für den freigegebenen Vertrag erarbeiten, gezieltes RED soweit sinnvoll und Review/Freigabe.
4. Development: ausdrücklich autorisierter isolierter Kandidat, native kleinste Implementierung, Outside-in TDD und risikogerechte Regression. Keine eigenmächtige Erweiterung der fachlichen Anforderungen.
5. Unabhängige Prüfung und Owner-Abnahme vor Integration. #43 bleibt Vergleichsauftrag; keine vorzeitige Feature-Integration in developer/main.

Dieses ADR wird als eigenständige Dokumentationsänderung auf Basis von main zur Überprüfung vorgelegt; keine Änderung an Produktiv-/Testquellen, Manifest, Paketen, CI oder Branch-Regeln. Eine spätere autorisierte Übernahme nach main erfordert die Synchronisation nach #10 und explizite Neubewertung der Vergleichsrevision. Bis dahin bleibt developer `8484fe081cbc9296c417a743d982d994b5736df5` unverändert. Die Architekturentscheidung erteilt keine Entwicklungs-, Modelllauf-, Kosten-, Codepublikations- oder Mergefreigabe.
