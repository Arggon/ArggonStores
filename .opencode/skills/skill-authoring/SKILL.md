---
name: skill-authoring
description: "Use when a contributor asks to 'add a skill', create or edit a project skill, or fix skill routing, frontmatter, size, sources, or verification in this repo. Do not use for product features with no skill change."
---

# Skill authoring — this repo

Verified discovery path in this repo: `.opencode/skills/<id>/SKILL.md` (OpenCode project skills; not `.agents/skills/`, not `.github/agents/`). A skill is a router plus a decision table, not a prose dump. Eval and maintenance detail: [references/guide.md](references/guide.md)

**Forbidden source pointers (hard fail): never write `docs/research/` or `.agents/skills/` anywhere in an authored skill — not as a link, a path, an example, or a substring inside a pinned URL. Do not copy this skill's own `## Sources` URLs verbatim (four of them contain `.agents/skills/`). Pin citations inline as full URLs, choosing pinned URLs whose paths contain neither forbidden substring; cite local evidence as a verified `path:line`, never as a pointer to a research dossier.**

## Add a skill, step by step

1. Inventory first: list `.opencode/skills/`, read the `AGENTS.md` Skills index and the nearest sibling skill. Do not duplicate a sibling's trigger ownership; partition on the real discriminator and mirror exclusions in both descriptions when siblings touch.
2. Name: frontmatter `name` must equal the directory name exactly. Kebab case, 1-64 characters, matching `^[a-z0-9]+(-[a-z0-9]+)*$` — lowercase letters, digits, single hyphens; no leading, trailing, or consecutive hyphens.
3. Description: single line, double-quoted, third person, routing-first — the runtime sees only this text when deciding whether to load the skill. Include the literal `Use when`, carry the user's own words as quoted triggers (for example "add a skill"), say what it does and what it is not for. Upstream budget is 1,024 characters; stay well under it. A vague description (`helps with skills`) never activates correctly and never stays dormant correctly.
4. Body: target at most 150 lines, hard fail at 200 (verify script). Include a when/do/never/verify decision table, a before/after anti-pattern pair, a verify checklist with exact commands, and `## Sources`. Upstream guidance says under 500 lines, but shipped upstream skills reach 501, 506, and 665 lines; the local 150/200 rule wins here.
5. Sources: end with `## Sources` holding at least 6 pinned URLs (full 40-character commit SHA in the path) whose paths contain neither forbidden substring named above (`docs/research/` or `.agents/skills/` — the latter also inside a `github.com` URL). No rule without a source: every load-bearing rule traces to a pinned source cited inline or a verified local `path:line`. Re-verify SHAs and local files before asserting; delete rules whose evidence you cannot check.
6. Progressive disclosure: `SKILL.md` is the always-loaded core. Move detail to `references/guide.md` (at most 400 lines), linked with a path relative to the skill directory such as `[references/guide.md](references/guide.md)`. Reference bundled files relative to the skill directory, never by workspace-root absolute path.
7. No comments in generated code: skeleton and example snippets carry no shell `#` comments and no HTML comments. Encode constraints as checks, types, or tests, not prose comments.
8. Index in the same change: add one row for the new skill to the `AGENTS.md` Skills index table in the same change that adds the skill. An unlisted skill fails `.opencode/skills/verify-skills.sh` and is undiscoverable.

### Worked skeleton (skeleton — not a real skill)

```markdown
---
name: example-skill
description: "Use when the user says \"example trigger\" for <task> in <paths>. Do not use for <sibling task>."
---
# <Title> — ArggonStores
One-paragraph purpose and verified local anchors (path:line).
| When A | Do B | Never C | Verify D |
|---|---|---|---|
| <symptom> | <action> | <anti-pattern> | <exact command> |
## Anti-patterns (before / after)
<short before snippet> then <short after snippet>, both without comments.
## Verify
<exact commands a reviewer can rerun>
## Sources
- https://github.com/<owner>/<repo>/blob/<40-char-sha>/<path>
```

## Test it

```bash
bash .opencode/skills/verify-skills.sh
```

The script (delivered alongside these skills) checks, per skill directory:

| Check | What it enforces |
|---|---|
| a | `SKILL.md` exists in `.opencode/skills/<id>/` |
| b | Frontmatter `name` equals the directory name |
| c | `description` present, at least 40 characters, contains `use when` (case-insensitive) |
| d | `SKILL.md` at most 200 lines |
| e | Every relative markdown link in `SKILL.md` resolves to an existing file |
| f | Skill name appears in `AGENTS.md` |
| g | Prints `PASS/FAIL` per skill plus summary; exits non-zero on any failure or no skills found |

The script is a floor, not the whole contract: it does not check the name regex, double-quoted single-line description, quoted triggers, the 150-line target, at least 6 pinned URLs, or the 400-line reference limit. Check those by hand:

```bash
wc -l .opencode/skills/<id>/SKILL.md .opencode/skills/<id>/references/guide.md
rg -n "Use when" .opencode/skills/<id>/SKILL.md
rg -c "https://github.com/.*/blob/[0-9a-f]{40}/" .opencode/skills/<id>/SKILL.md
```

## Maintain and improve (eval mindset)

Classify before editing prose: fixture, harness, reliability, power, design, content, routing, then cost — rewriting body text after a fixture-broken or underpowered verdict hides the real defect. Eval contract (upstream `create-skill-test`, detail in [references/guide.md](references/guide.md)): ship `eval.yaml` in the same change where the harness exists; at least 5 distinct stimuli, budget 7-8+ because one tie at 5 is fatal and `runs` never clears the floor; deterministic golden-accepts/mutation-rejects graders first; outcome-shaped rubric items (never reward merely using the skill); dormancy via `expect_activation: "false"` alone, never combined with `reject_skills`; fixtures verified with `git ls-files`, not the worktree. Recorded conflict, not resolved: upstream prose says the eval gate blocks 22 defect classes (`AGENTS.md`, `create-skill-test`, `improve-skill-quality`), while `eng/eval-quality/README.md` says 23 failing checks — treat 23 as current for the checker, re-verify before quoting either. Description edits are routing edits: pair them with a dormancy check and mirror exclusions in siblings. Re-verify SHAs and local `path:line` anchors before citing; update the `AGENTS.md` index row in the same change as any add, rename, or trigger rewrite.

## Anti-patterns

| Anti-pattern | Do instead |
|---|---|
| Vague description with no user words or triggers | Third-person `Use when` line carrying quoted user phrases |
| Frontmatter `name` differs from the directory | Rename one of them; the pair must match exactly |
| Prose dump over 200 lines | Decision tables in `SKILL.md`; detail in `references/guide.md` (at most 400 lines) |
| Broken relative link to a reference file | Create the file or remove the link; check e must pass |
| Skill missing from the `AGENTS.md` index | Add the index row in the same change |
| Rule with no pinned source or local anchor | Add the source or delete the rule |
| Skill placed under `.agents/skills/` or `.github/agents/` | Place it at `.opencode/skills/<id>/SKILL.md` |
| Source pointer to `docs/research/`, or a pinned URL containing `.agents/skills/` (even copied from this skill's own Sources) | Pin the citation inline avoiding both substrings, or cite a verified local `path:line` |
| Comment inside a generated snippet explaining the example | Let the before/after shape carry the constraint |

## Sources

- https://opencode.ai/docs/skills
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/CONTRIBUTING.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill/SKILL.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/create-skill-test/SKILL.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/improve-skill-quality/SKILL.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/.agents/skills/improve-skill-quality/references/writing-for-baseline-delta.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/eng/eval-quality/README.md
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/AGENTS.md
