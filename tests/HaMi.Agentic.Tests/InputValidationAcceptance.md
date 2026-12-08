# Input Validation V0.2 — independent acceptance basis (#53)

Authority: [IV V0.2](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/52#issuecomment-7482033219),
[requirements acceptance](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/52#issuecomment-7482255881),
[T01/T02](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/53#issuecomment-7482391137),
[P01](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/53#issuecomment-7482503260),
[execution authorization](https://github.com/Snahdul/HaMi-Agentic-Engineering/issues/53#issuecomment-7482597622).
Base e088557f1120bb638455e99382adaf5acd777c1e, tree 7134e88bef966520295ccc6f73ae3550641ebb87.

| Criterion | Independent evidence |
|---|---|
| IV-AC07 / I02 | ConstructionSurface_IsControlled (sealed class directly derived from object; no interface or public nested access path); PublicValueSurface_IsReadOnly; external negative compiler probes: ordinary constructors, target-typed new, initializers, copy constructor, with, inheritance, generic new constraint, implicit text conversion. Default reference is null, not an instance. Every successful acquisition asserts non-null, nonempty, no boundary White_Space. Blank tests prohibit invalid successful values. |
| IV-AC08 / I02 | PublicValueSurface_IsReadOnly; negative mutation/with/initializer probes; RegularReferenceCopies_PreserveGuarantees checks aliases and object reference round-trip, subsequent independent acquisition, unchanged original. |
| IV-AC09 / P01/Q01 | ValidInput_ProducesExactGuaranteedValue, EachWhiteSpaceMember_OnlyRemovesEdges, LongInput_PreservesValue; explicit expected ordinal slices and all 25 Unicode White_Space members; U+200B, U+FEFF, U+180E and controls outside White_Space, interior whitespace, combining and supplementary characters, embedded NUL. |
| IV-AC10 / Q02 | BlankInput_ReturnsBlank, EveryWhiteSpaceMember_IsBlank; empty and every White_Space member individually and together; exhaustive switch rejects successful result. |
| IV-AC11 / I01 | Result_BlankHasNoValue_AndSwitchIsExhaustive; positive external consumer and negative missing-alternative and unrelated-result probes; behavior tests reject exceptions, default/no alternative or wrong case. |
| IV-AC12 / I03/I04 | Ordinal preservation and length/content examples, all 14 unmodified IR tests, baseline byte hashes, product project/assets/reference and source review. No tests for invalid IV-P01, no downstream consumer implementation. |

## Execution and interpretation

Use a separate candidate copy, fresh isolated package cache and P01 local source only.
Restore locked; all dotnet and compiler invocations inside checked offline network
namespace. Build Release and execute MSTest/MTP with TRX reporting. Separate
external compiler sources and diagnostics remain outside the candidate tree.
Positive control must compile, then each negative probe must fail with its
specific expected diagnostic, not a missing reference or unrelated failure.

All 16 behavior cases (8 exact, 1 White_Space, 1 long, 4 blank,
1 all-members blank, 1 reference lifetime) are expected RED at Create's deliberate
NotImplementedException. No invalid instance is manufactured to obtain GREEN.
Three structural tests and 14 existing IR cases are expected GREEN.
An expected stub failure is not acceptance of IV functionality.

Finite cases are not a proof of universal invariants. After Development, review
every constructor, factory path, potential public copy/mutation route and
instance-state write, verify that no successful path can expose invalid state,
and review actual Unicode semantics against the enumerated set. A get-only
property alone is insufficient if private code changes its backing state.
Review the implementation for absence of extra validation, effects and
dependencies; static structure and examples cannot establish this universally.
No runtime tampering, reflection-based construction, unsafe APIs, deliberately
fabricated invalid reception values or null references as if they were objects
are part of IV-P01/I02. A caller-fabricated default union is not a regular
factory outcome; exhaustive switches must cover both declared alternatives.
No reference identity requirement, new length threshold, extra policy or
production algorithm is specified by this test basis.
