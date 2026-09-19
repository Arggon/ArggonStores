<!-- arggon:generated template="docs/engineering.md" -->
# Engineering standards (ArggonStores-am)

Project-owned review bar and definition of done. Keep this short, enforceable, and current — update it in the same PR that changes the standard.

## Review bar

Operating principle: **code is cheap; good practices and sound software architecture are always important.** Architecture quality is part of "done" on every change — clear module boundaries, small surfaces, tests that travel with behavior, docs that travel with code. Code that is quick to write is never an excuse for structural debt deferred to "refactor later".

A PR is reviewable when:

- [ ] It does one thing (small, focused diff).
- [ ] Tests cover the behavior change (new tests for new behavior, updated tests for changed behavior).
- [ ] Docs affected by the change are updated **in the same PR** (README, `docs/`, ADRs).
- [ ] The work item id from `tasks/` is referenced in the PR.
- [ ] `arggon validate` passes (if the change touches `tasks/` or templates).

A change is acceptable when it satisfies the bar above and a reviewer can answer:

- Would I have written it this way? (clarity, naming, no cleverness without cause)
- Is the failure mode handled (errors, empty states, concurrency)?
- Does it make the next change easier or harder?

**Non-functional bar** (every behavior change):

- Scalability: payloads stay bounded; complexity is declared wherever inputs grow with the data (an O(n²) scan must justify its input ceiling); no unbounded reads or renders.
- Security: untrusted content is parsed defensively; subprocess arguments are arrays, never shell-interpolated; nothing writes outside the repo root; secrets are never committed or logged; new runtime dependencies are justified in the PR.

**Smoke gate (blocks merge):** a change is executed end-to-end before approval, not just unit-tested. CLI behavior changes: probe the changed commands on a fixture and record expected-vs-observed evidence in the review verdict. UI changes: smoke in a real browser (e.g. Playwright CLI) — it renders, matches the data, and one state change round-trips and persists. Docs-only changes are exempt.
## Definition of done

- [ ] Acceptance checklist in the work item body is complete.
- [ ] Tests green locally and in CI (including lint/typecheck gates).
- [ ] Docs updated in the same PR.
- [ ] PR merged with the work item id referenced.
- [ ] `arggon update <id> --status done` (never reopen afterwards).

## Writing standards (language & specs)

- **All planning artifacts (specs, ADRs, explorations, plans, work items) are written in English**, even if the conversation happens in another language.
- **Specs describe product behavior, not implementation detail.** Express requirements as **Given/When/Then** statements; use SHALL for normative behavior.
- **Capability spec contract (ADR-0001):** one file per capability in `docs/specs/` as `spec-<capability>-NNN.md` with frontmatter (`spec_id`, `title`, `status: proposed|implemented|superseded`, `created`) and exactly three body sections: **Purpose** (why: problem, scope, invariants — no placeholders), **Synopsis** (the behavior in one glance, 3–6 normative sentences), **Acceptance criteria** (Given/When/Then scenarios + a per-requirement verification checklist).
- **One requirement, one owner.** A normative statement lives in exactly one spec; other specs cross-reference it by `spec_id` instead of restating it. Cross-capability patterns get their own shared spec. Duplicated requirements are treated as defects (they drift).
- **Error paths are part of the contract.** Every capability spec documents its failure scenarios, verified against the actual implementation — never invented. Gaps between spec and code are filed as tracker items.
- **Gates:** `arggon spec validate` clean on every spec change; `arggon spec analyze` with zero non-orphan findings at wave boundaries (`spec-orphaned` warns are accepted for the shipped-behavior reference corpus until items cite their specs — never gamed with synthetic citations).
- **Design work references `DESIGN.md`** — it is the single source for design tokens, color palette, and component guidelines ("Cart Arc" system: dark theme, grain texture, spring animations, tinted shadows). **Zero hardcoded hex colors** in components — use Tailwind v4 `@theme` custom properties.
- **Work items stay small and individually verifiable**: every task carries a test or verify step with the exact commands to run.

## Testing expectations

- **Unit vs integration split**: `tests/ArggonStores.Api.Tests` is xUnit + WebApplicationFactory with **Testcontainers PostgreSQL** for integration tests (a running Docker daemon is required; the container is skipped in unit-scoped suites). `tests/ArggonStores.Web.Tests` covers Blazor components with **bUnit + Moq**. Unit tests isolate `Application` services from Infrastructure via the repository/service abstractions.
- **E2E is deliberate, never incidental**: `tests/ArggonStores.E2E.Tests` drives the real stack (Playwright against the Aspire test host booting Postgres, API and Blazor WASM; sign-in goes through the API and opens the cash shift so fresh databases work; per-test traces land under `playwright-traces/`). Every test is tagged `[Trait("Category", "E2E")]`: whole-solution `dotnet test` passes `--filter "Category!=E2E"` and the suite is run on its own (`dotnet test tests/ArggonStores.E2E.Tests`), the way CI runs it in its dedicated job — Blazor WASM boot under load is the suite's dominant flake source. It is also the suite most sensitive to concurrent local runs: when several suites run at once, apply the pattern below.
- **What must be covered before merge**: any behavior change in `docs/specs/` terms — new behavior ships with a test that exercises the acceptance scenario; bug fixes ship with a regression test first. CI additionally enforces `dotnet format --verify-no-changes` and the coverage gate configured in `coverlet.runsettings`.
- **Concurrent local test runs**: running several `dotnet test` at once on this machine (e.g. multiple agent worktrees) can make the Web.Tests suite stall or fail transiently. Under heavy CPU oversubscription a test's asynchronous wait may never resume (testhost idle forever) and wall-clock waits (bUnit `WaitFor`, `TestWait`) can miss their timeout; both heal in isolation — load artifacts, not logic bugs (`bug-webtests-parallel-stall-under-load`). For such runs pass `--settings concurrent-local.runsettings` (repo root, opt-in): a stalled run aborts after 5 minutes of inactivity with a hang dump + test sequence under `TestResults/` (10-minute whole-session backstop) instead of hanging forever. It deliberately does not touch parallelism, the default `coverlet.runsettings`, or CI — the captured hang had a single test in flight, so bounding xUnit threads would not prevent it. To analyze a captured stall: `dotnet-stack report -p <testhost-pid>` while hung, `dotnet-dump analyze <dump>` for stacks; switch `HangDumpType` to `Full` first if you need `dumpasync` (async state machines are not recoverable from mini dumps).

## ADRs

Cross-cutting decisions (stack, schema, new top-level package) get an ADR under `docs/adr/`: numbered, `Proposed` in the PR, `Accepted` on merge, superseded instead of rewritten.

---

Generated by `arggon init` 2026 — edit freely; `arggon init` never overwrites existing files.
