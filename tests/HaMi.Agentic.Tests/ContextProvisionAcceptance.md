# Independent acceptance basis V2 — #79 / #78 V0.1

Normative: #78 7585531383, #79 7585669698 and 7585801587; Coordinator correction requirements 7586505155.
GitHub base b14a8dd6342630796737122d618f3dc4d319fc82, tree 83528c435fd3e697df27953af9282e8fb096f22f.
Use public contract only. The RED declaration deliberately fails closed, not a production algorithm.
Native projection detail for this slice: exact original User message then separate User TextContent with unmodified nonempty text; empty => original only. Whitespace is data, not empty.
On every native model request (also tool follow-up), observe current original and context, unprivileged role, no foreign data. No provider, database or actual model network calls.

| AT | Independent oracle |
|---|---|
| 01/02 | CompositionAndDenial: zero reads/effects/model; explicit denied vs technical failed |
| 03/11 | InvalidGrantAndPreCancellation: missing and foreign grant; cancelled wins, zero effects |
| 04 | ScopeCanary: exact scope identity (even equal-value clone rejected), deny/foreign grant; trusted adapter independent effect gate |
| 05/06 | SuccessfulContext: exact scope/intent references, one actual effect before model, tagged/non-tagged/empty/whitespace, exact native Contents, tool-free |
| 07/08/09 | FailedProvision, ForeignSnapshotRejected: actual attempted acquisition; no model, explicit fail, exception, unrelated OCE, default, missing text, null task, foreign revision |
| 10 | External native spike: exact actual client gate; missing/wrong role/text/pending/throwing projection, zero underlying effect. No public fault-injection hook; production gate review and replay required |
| 12 | CancellationDuringAcquisition, CancellationAtProvisionBoundary: controlled barriers, explicit cancellation, token priority, no downstream initiation |
| 13 | RepeatedMixedRuns: same grant, fresh distinct snapshots across mixed outcomes |
| 14 | ParallelIsolation: fixed first/second intent references and distinct tokens, exact request set and per-run output, deterministic overlapping acquisition, zero downstream effects while pending, isolated failure/cancellation; OracleControls and NativeParallelOracleControl |
| 15/16 | ToolBoundary: malicious embedded instruction remains data; exact native transcript and offering on each request; ExhaustedFollowupBudget: separately consume positive model/function budgets and request another tool, exact request/effect counts and positive two-tool roundtrip incl empty/whitespace/non-tagged context; ExistingBudgetOracleControl |
| 17 | StructuredOutput: native ConfigureOptionsChatClient + ForJsonSchema<Dto>, native ChatResponse<Dto> projection to domain union; empty union fails after actual native request |
| 18 | NoContextPath + all existing source and composition tests |
| closure/core | SnapshotConstructionAndClosedAlternatives, ContextTypesStayOutsideCore; exhaustive native union switch, no public success constructor/setter, no core native reference |

Test fixture is a trusted adapter, not an adversarial in-process sandbox. Foreign revision is rejected in that adapter; plain text is not an authenticated source identity. A native value-type union cannot be returned as ordinary null; default and null snapshot construction are tested. Source identity, integrity and authorization are responsibilities of the trusted host/adapter. The deliberately invalid scope fixture tests the independent effect gate, not a supported authorization policy.

AT10 and projection-to-client cancellation / streaming and service bypass: direct internal fault injection is not exposed by the approved surface. Separate native probes and structural production review required; no false PASS for implementation-specific internal branches. Native A/B follow-up probe observes two actual client requests and one authorized synthetic function effect with unchanged user context and Auto tool mode. This is a transport probe, not proof of the new production guard. Structured output native schema and projection proven without another public signature; configure only response format on trusted client, not authorization or tool options.

RED expectation: acquisition-dependent cases fail due to missing implementation (not fixture timeout or infrastructure); structural and negative no-effect cases may already pass and do not demonstrate completed context gate. Existing 194 tests remain byte-identical and must pass. Preserve this independent test basis for GREEN.

## Coordinator corrections C01–C03 (V2)
- C01 / AT14 / Q04,Q06 / I05: expectations are fixed before execution (first+second, or only first), not inferred from observed request text; exact per-run primary outputs, scope and intent identities, distinct exact cancellation tokens, one acquisition per intent, no model/stream/tool effects while both acquisitions are pending. OracleControls accepts reordered independent successes and rejects duplicates, wrong surviving run and crossed context. NativeParallelOracleControl exercises the same fixed request/output oracle on actual overlapping native agent requests; previous A/B parallel probes remain bounded transport evidence.
- C02 / AT05,06,15 / Q04 / I02,I03: recorder captures each original native content type and ordered payload (exact TextContent, call ID/name/arguments and result ID/value for the permitted tool transcript). Unknown content types are recorded as their actual type and always rejected; no flattening to ChatMessage.Text. Exact role/message/content sequence and absence of privileged Instructions are checked even for empty, whitespace or non-Canary data; only the scripted assistant tool call and corresponding tool result are allowed on a follow-up. OracleControls includes positive native-message fixtures and negative extra content, split text, missing/wrong snapshot, privileged role/instructions and follow-up duplication. NativeProjectionOracleControl verifies the observation against actual native MAF/MEAI initial/follow-up requests for four text variants; transport only, not a production context gate.
- C03 / AT16 / Q06 / I04: ExhaustedFollowupBudget sends a second valid tool request after first effect. (models=3, tools=1) and (models=2, tools=2) must each fail with two actual model requests and one effect, independently exhausting the respective positive budget; (3,2) positive control must complete with three requests and two effects. Exact projection and ToolMode/offer checked on every actual request; no streaming. ExistingBudgetOracleControl validates these expectations on the unchanged native executor without context; it is not GREEN for the new path.

All original 194 tests and both RED production files are byte-identical to V1. Only this traceability document and ContextProvisionAcceptanceTests.cs differ from frozen V1. No public API/test seam changes. AT10, cancellation between projection and client, streaming/service bypass and trusted-adapter provenance remain documented production-review obligations. Neither synthetic oracle controls nor native transport controls establish production context safety. No repeated broad A/B probe.
