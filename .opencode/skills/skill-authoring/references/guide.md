# Skill eval and maintenance checklist

Detail behind `../SKILL.md`. Adapted from upstream `dotnet/skills`
authoring skills (create-skill, create-skill-test, improve-skill-quality)
to this repo's `.opencode/skills/<id>/SKILL.md` path and verify script.

## Inventory before writing

- List `.opencode/skills/` and read the `AGENTS.md` Skills index: one row
  per skill, `Use when ...` text. The index is also verify check f.
- Inventory covers three kinds of thing and they must not be conflated:
  skills (`SKILL.md`), custom agents (separate artifact kind, not used for
  project skills here), and eval specs (`eval.yaml`, upstream harness kind).
- Compare sibling descriptions for trigger overlap. Partition on the real
  discriminator (symptom, artifact, error code, user phrase), and mirror
  `DO NOT USE FOR` exclusions in both siblings.

## Description routing rules

- The description is the only text the runtime sees when deciding whether
  to load the skill. Body quality cannot rescue a description that never
  activates, and a description that over-activates hijacks sibling work.
- Shape: action verb plus scope, literal `Use when`, the user's own quoted
  words (symptoms, artifact names, error codes, quoted requests), then the
  not-for boundary. Third person. Single line, double-quoted in frontmatter.
- Upstream budget: 1,024 characters, no XML tags. Local verify floor is 40
  characters plus a case-insensitive `use when`; the authoring rules in
  `../SKILL.md` are stricter than both.
- Name rules: lowercase, digits, hyphens; 1-64 characters; regex
  `^[a-z0-9]+(-[a-z0-9]+)*$`; frontmatter `name` equals the directory.
- Templates show only `name` plus `description`, but the shipped upstream
  majority also adds `license: MIT`, and one skill adds `compatibility:`
  where a version floor is load-bearing. Copy the majority pattern only
  when the extra field earns its place locally.

## Body shape and progressive disclosure

- Upstream guidance: keep `SKILL.md` under 500 lines and split into
  `references/`, `scripts/`, `assets/` loaded on demand. Shipped upstream
  exceptions exist (501, 506, 665 lines), so 500 is guidance there.
- Local rule in this repo: 150 lines target, 200 hard fail in
  `.opencode/skills/verify-skills.sh`, `references/guide.md` at most 400 lines and
  linked from `SKILL.md` with a path relative to the skill directory.
- Write for delta over baseline: scored against the same model with no
  skill loaded, so encode this repo's decisions, traps, and commands —
  not API reference prose the model already knows.
- Prefer `when A, do B, never C, verify D` tables over lists of plausible
  alternatives. End sections with the exact command that proves the claim.

## Eval contract (when an eval harness is used)

- Ship `eval.yaml` in the same change as the skill; a skill without an
  eval has no evidence it beats baseline. Upstream schema is Vally:
  `stimuli:` / `graders:` / `defaults:` — older `scenarios:`/`assertions:`
  and top-level `config:` no longer load.
- Power: at least 5 distinct stimuli, budget 7-8 or more. One tie at
  exactly 5 leaves 4 discordant votes and cannot pass; increasing `runs`
  never clears the distinct-stimulus floor.
- Graders: deterministic first — golden workspace passes, a realistic
  mutation fails, complete-state check confirms no fixture file was
  skipped. Grader kinds include output/file contains, run-command, and
  exit-success.
- Rubric items are outcome-shaped (what result was reached), never
  technique or vocabulary, and never reward merely using the skill.
  Prompts must not name the skill or quote its vocabulary.
- Dormancy: tag off-target stimuli with `expect_activation: "false"`
  alone; never combine it with `constraints.reject_skills`, which hides
  whether the skill hijacks the request. Dormancy stimuli do not vote.
- Fixtures must be git-tracked: verify with `git ls-files`, not by looking
  at the worktree; `.gitignore` has silently swallowed committed fixtures.

## Classify before editing (improve-skill-quality order)

1. Fixture — does the setup behave as assumed and is it tracked?
2. Harness — did every trial run unmatched-free at production settings?
3. Reliability — do verdicts survive reruns at normal concurrency?
4. Power — are there enough distinct stimuli to pass at all?
5. Design — are prompts, graders, or rubric items measuring the wrong thing?
6. Content — only now rewrite body rules.
7. Routing — only now rewrite the description triggers.
8. Cost — activation and token cost justified by the delta?

Quote a losing trial and its judge reason before any content edit.
Confirm zero errored or unmatched trials before reading a verdict as
measured. A serial-only or enlarged-timeout local pass is not evidence.

## Recorded conflicts to re-check, not repeat blindly

- Defect-class count: upstream prose says 22 structural defect classes
  (repo `AGENTS.md`, `create-skill-test`, `improve-skill-quality`), while
  `eng/eval-quality/README.md` says the gate has 23 failing checks. Treat
  23 as current for the checker; re-verify before quoting either.
- Line rule: upstream under-500 guidance has shipped exceptions at 501,
  506, and 665 lines. Local 150/200 governs this repo regardless.
- Frontmatter minimum vs shipped corpus: templates show `name` plus
  `description` only; most shipped skills also carry `license: MIT`.
  Record which pattern a new local skill follows and why.

## Maintenance procedure

1. Re-read the local files the skill names (`path:line` anchors drift).
2. Re-verify every pinned SHA before citing it; a copied SHA from a
   dossier is a claim, not evidence, until checked.
3. Change routing (description) and body in separate trials when an eval
   exists, so the verdict attributes the delta to one cause.
4. Update the `AGENTS.md` index row in the same change as any skill add,
   rename, or trigger rewrite.
5. Run `bash .opencode/skills/verify-skills.sh` and the manual checks in
   `../SKILL.md`; paste both outputs in the PR.
6. Break one thing on purpose (rename, broken link, remove index row) and
   confirm the script fails, then revert — a gate never seen to fail is
   not yet a gate.
