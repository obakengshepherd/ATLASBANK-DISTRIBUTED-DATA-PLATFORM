# Implementation Roadmap

For detailed phase objectives, design decisions to close, deliverables, exclusions, verification criteria, and cross-phase traceability, see [Phase Delivery Plan](roadmap/PHASE-DELIVERY-PLAN.md). The relational design approach is documented in [Data Model Strategy](database/DATA-MODEL-STRATEGY.md).

**Status:** Phase 0 ACCEPTED; Phase 1 ACCEPTED; Phase 2 IN PROGRESS - DESIGN AND SPECIFICATION.

The roadmap is organised around verifiable capability increments. A phase is not complete merely because its files or code have been created; the phase must pass its verification gate and be reviewed.

## Phase 0 — Foundation and domain design

**Objective:** Establish a shared understanding of the business purpose, scope, requirements, domain rules, architecture direction, and acceptance conditions.

Deliverables:

- Project charter.
- Business and functional requirements.
- Conceptual domain model and invariants.
- Architecture proposal and recorded decisions.
- Implementation roadmap.
- Acceptance criteria.

Verification gate:

- Documents agree on project boundaries and domain terminology.
- Open decisions are visible rather than silently assumed.
- Product Owner reviews and accepts the foundation.

**Status:** Accepted. The Product Owner accepted the foundation documentation as the implementation baseline. This acceptance does not automatically approve every proposed technology choice or close the architecture and detailed-design decisions that remain explicitly open.

## Phase 1 — Repository and technical foundation

**Status:** ACCEPTED

**Objective:** Establish a clean, reproducible .NET 10 LTS and PostgreSQL 18 development foundation under the Product Owner-approved technical baseline.

Entry conditions:

- Phase 0 foundation remains accepted.
- ChatGPT has reconciled the existing architecture risk review against the actual repository documents.
- The Product Owner has issued the Engineering Activation & Workflow Directive and approved the Phase 1 technical baseline recorded in docs/DECISIONS.md.
- ChatGPT has prepared one bounded implementation handoff. Claude performs one independent review of that handoff and proceeds with implementation under the same assignment if no blocking issue exists. No separate general review loop is required.

Expected deliverables:

- Approved solution and project structure.
- Runtime and dependency configuration.
- Configuration and secret-handling approach.
- PostgreSQL local development environment, using Docker Compose if justified.
- Database migration approach.
- Basic health/diagnostic endpoint if appropriate.
- Unit and integration test projects.
- Developer setup instructions.

Verification gate:

- A clean checkout can be built using documented commands.
- Automated tests run successfully.
- Database connectivity and migration process are verified.
- No secrets are committed.

**Exit evidence:**

- Six approved application/test projects: Api, Application, Domain, Infrastructure, UnitTests and IntegrationTests.
- .NET 10 solution and dependency configuration.
- PostgreSQL 18.7 local Docker Compose service.
- DbUp technical migration.
- Liveness and database-readiness diagnostics.
- Six unit tests passed.
- Seven integration tests passed.
- Thirteen total tests passed.
- Restore and build succeeded with zero warnings and errors.
- README setup and operating instructions completed.
- Product Owner pre-commit audit completed.
- Product Owner formally accepted Phase 1.
- Accepted commit: `15d48b060c455e49765fd6a2d4bbf993adada953`

## Phase 2 — Transaction ingestion

**Status:** IN PROGRESS — DESIGN AND SPECIFICATION

**Objective:** Receive synthetic source batches and preserve the original records.

Expected deliverables:

- Source-system representation.
- Batch submission contract.
- Raw record capture and provenance.
- Receipt outcomes and basic query capability.
- Synthetic sample data.

Verification gate:

- Valid requests are received and traceable to source and batch.
- Malformed transport input is handled explicitly.
- Original record content can be inspected or retrieved under the defined access rules.

## Phase 3 — Validation and data quality

**Objective:** Apply explicit structural and domain validation and normalise accepted values.

Expected deliverables:

- Validation rule catalogue.
- Normalisation rules.
- Rejection representation and reason codes.
- Unit tests for valid, invalid, and boundary cases.

Verification gate:

- Invalid records are rejected with actionable reasons.
- Valid records are normalised consistently.
- Original input remains traceable.
- Validation is not confused with authorisation.

## Phase 4 — Idempotency and reliable persistence

**Objective:** Prevent unintended duplicate effects and persist accepted records safely.

Expected deliverables:

- Source-scoped transaction identity contract.
- Idempotency decision model.
- Duplicate/repeat and conflict handling.
- Database constraints and transaction boundaries.
- Concurrency tests and failure-path tests.

Verification gate:

- Equivalent repeat submissions do not create additional business effects.
- Conflicting identity reuse is detected and preserved.
- Concurrent submissions do not violate invariants.
- Related writes do not leave inconsistent partial state.

## Phase 5 — Processing lifecycle and observability

**Objective:** Make processing history and operational outcomes understandable.

Expected deliverables:

- Processing attempt records.
- Defined lifecycle states and transitions.
- Correlation identifiers and structured logs.
- Useful operational queries or endpoints.
- Explicit retry/failure classification.

Verification gate:

- A record's processing history can be followed.
- Failures can be investigated without relying on unstructured guesswork.
- Technical processing outcomes remain distinct from business outcomes.

## Phase 6 — Reconciliation

**Objective:** Compare platform data against independent synthetic source records or control totals.

Expected deliverables:

- Reconciliation input contract and scope.
- Matching and discrepancy rules.
- Reconciliation run and result representation.
- Matched, unmatched, and discrepant outputs.
- Tests with known expected outcomes.

Verification gate:

- Known matching and discrepancy scenarios produce expected results.
- Each result is traceable to a reconciliation run and its input scope.
- Reconciliation remains distinct from ingestion and persistence.

## Phase 7 — Reporting and analytical outputs

**Objective:** Provide trustworthy summaries and operational/management views.

Expected deliverables:

- Agreed KPI and metric definitions.
- Currency-aware totals.
- Time-period and source filters.
- Processing and reconciliation summaries.
- Documented sample reports or API responses.

Verification gate:

- Totals can be independently checked against source records.
- Different currencies are not silently combined.
- Metric definitions and limitations are clear.

## Phase 8 — Engineering hardening and demonstration

**Objective:** Improve reproducibility, reliability, test coverage, documentation, and presentation.

Expected deliverables:

- End-to-end automated scenarios.
- Repeatable synthetic data generation.
- Failure and recovery demonstrations.
- Performance baseline for an agreed workload.
- Security and configuration review.
- Final setup and demonstration guide.
- Architecture and limitations review.

Verification gate:

- A clean environment can reproduce the documented demonstration.
- Test results are recorded accurately.
- Performance statements are backed by measured evidence.
- Limitations and non-production status are explicit.

## Milestone tracking

| Milestone                            | Status                                 | Evidence / exit condition                                                                                                                                                             |
| ------------------------------------ | -------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Repository inspection                | Complete                               | Existing public repository, main branch, README, and accepted docs inspected; repository was not empty                                                                                |
| Foundation documentation             | Accepted                               | Seven agreed documents committed and reviewed by the Product Owner                                                                                                                    |
| Foundation review                    | Accepted                               | Product Owner accepted the foundation documentation as the implementation baseline                                                                                                    |
| Technical foundation                 | ACCEPTED                               | Six application/test projects, .NET 10, PostgreSQL 18.7, DbUp migration, health diagnostics and 13 passing tests verified; accepted commit `15d48b060c455e49765fd6a2d4bbf993adada953` |
| Transaction ingestion                | IN PROGRESS — DESIGN AND SPECIFICATION | Source, batch, raw-ingestion and provenance design only; implementation not started                                                                                                   |
| Functional implementation phases 2–7 | Not started                            | Phase-specific acceptance gates; Phase 2 design and specification are active                                                                                                          |
| Hardening and demonstration          | Not started                            | Reproducible end-to-end evidence                                                                                                                                                      |

## Working rule

The next phase begins only when its prerequisites and verification gate are satisfied. Phase 1 is authorised under the approved baseline. ChatGPT prepares one complete handoff; Claude performs one independent review and proceeds with implementation under the same handoff if no blocking issue exists. Non-blocking findings are documented. The Product Owner assembles and runs the code locally; ChatGPT performs one return/alignment checkpoint and integrates approved changes into main. Claude does not push, commit to main, or modify ChatGPT-owned documentation. Branches are not used unless explicitly authorised. Material changes still require Product Owner approval.

### Engineering activation workflow — effective 27 November 2026

The Product Owner has superseded the prior separate review-only gate with a single review-and-build assignment workflow. ChatGPT finalises the design and bounded handoff. Claude performs one independent review of that work; non-blocking findings are documented and implementation proceeds within scope. Claude stops only for a genuine blocker or material Product Owner decision. The Product Owner assembles and executes locally; ChatGPT performs one return/alignment checkpoint and integrates approved work. No branch is used unless explicitly authorised. See docs/AI-COLLABORATION.md and docs/AI-HANDOFF.md.
