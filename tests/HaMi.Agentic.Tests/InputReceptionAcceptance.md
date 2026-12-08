# Input Reception – independent acceptance basis (#49)

Authority: [V0.2](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/48#issuecomment-7459530178),
[Owner requirements acceptance](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/48#issuecomment-7459553840),
[T01/T02](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/48#issuecomment-7459607336),
[execution authorization](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/49#issuecomment-7459649237).
Base: efd15559685fecbfb46a298ace393359128d8342 (tree bca02bcd6419d1e0ba0ac4f3a6687bdb651bccf1).
Status: independent test candidate for review; not a production implementation.

| Requirement | Evidence |
|---|---|
| IR-P01, Q01, AC01.1-4 | Receive_ReferenceText_PreservesOrdinalText: four exact inputs |
| IR-Q01, I01, AC02.1 | Receive_ExactCharacters_PreservesOrdinalText: three samples, ordinal equality, combining characters, supplementary Unicode, whitespace and line endings |
| IR-Q01, I01, AC02.2 | Receive_EmptyOrWhitespace_IsReceived: three samples |
| IR-P01, Q01, I01 | Receive_MaterializedText_DoesNotApplyValidation: one larger string with embedded NUL, not a length threshold or added requirement |
| IR-P01, Q02, I02, AC03 | Receive_Null_IsMissing: explicit missing alternative; no successful empty result |
| IR-I02, AC08, ADR A06 | Result_BothAlternatives_AreExplicitlyDistinguishable, Result_Payload_RespectsContract; compiler positive and negative probes |
| IR-I01/I03, AC08, ADR A01/A04/A08 | Project and resolved dependency inspection; source review of the eventual implementation for absence of validation, external effects and forbidden dependencies |

## Procedure and scope

With SDK 11.0.100 and MSTest.Sdk 4.5.3, restore offline using the available
MSTest feed and the test lockfile, build Release, then run the test assembly
with --report-trx. In the current isolated guest use invariant globalization
and the existing SDK path. No real model, reader, transport or validation.
The production project contains only the agreed types and deliberately
nonimplemented Receive entry point. All twelve behavior cases must fail at
that stub before development and must pass with the approved implementation.
The two structural tests must remain green. Assertions use ordinal equality,
not reference identity. The sample length is not a new limit.

Compiler check: complete switches explicitly name both alternatives, without
catch-all. In separate temporary consumer source, omit each alternative
independently (CS8509), introduce a third unrelated return alternative
(CS0029), and try to overwrite Text (CS0200). Remove all probes and rebuild.
A separate temporary probe observed that externally constructed default
union values throw SwitchExpressionException on the complete switch; such
values are not a regular outcome and are not an additional acceptance case.
The non-null annotation and read-only property do not promise immunity to
externally fabricated invalid values, consistent with IR-I02.

Final review of the actual Receive implementation must confirm there are no
other side effects or dependencies and no content/length/whitespace checks.
Finite tests alone cannot prove the universal input contract or absence of
all side effects. These are review obligations, not new requirements.
No former tests or project layouts were copied; AC04-07 are not normative.
