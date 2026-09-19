<!-- arggon:generated template="docs/convention.md" -->
# Convention (ArggonStores-am)

Work in this repo is tracked as Markdown work items under `tasks/`, managed by [`arggon`](https://github.com/Arggon/ArggonManager). Humans and agents follow the same rules. This file is **project-owned**: it describes how ArggonStores-am applies the arggon convention. (The full v0 spec lives in the ArggonManager repository; this template is the adopter-local summary.)

## Folder layout

```text
tasks/
  .convention.yml                 # tree version + branch_patterns
  <initiative-id>/
    <initiative-id>.md            # REQUIRED index
    <epic-id>/
      <epic-id>.md                # REQUIRED index
      <story-id>/
        <story-id>.md             # REQUIRED index
        task-<inner-slug>.md
        bug-<inner-slug>.md
```

Project-local conventions:

- **Initiatives in use**: `arggon-adoption` (governance migration: ArggonManager
  adoption, spec migration, issue import). Imported GitHub issues land under
  `story-imported-issues` (created on first import, inside the first epic).
- **Branches**: `arggon branch <id>` derives from `branch_patterns` in
  `tasks/.convention.yml` (`feat/{id}` for tasks/stories, `fix/{id}` for bugs).
  Human contributors may keep the legacy `{devName}/issue-<N>-<slug>` shape —
  the work item id and the referenced issue number must be identifiable either way.
- **Labels**: imported items keep their GitHub labels normalized to kebab-case
  (`blazor`, `enhancement`, `refactor`, `priority-low`, `ux`, `api`, …). New
  labels follow the same kebab-case vocabulary; area labels (`blazor`, `api`,
  `ux`) describe the surface, priority labels (`priority-low|medium|high`) the
  urgency.
- **GitHub issues**: issues on `Arggon/ArggonStores-am` are imported with
  `arggon import-issues --repo Arggon/ArggonStores-am` (idempotent; imported
  ids are `task-issue-<N>` / `bug-issue-<N>` and carry an `issue:` field).
  Agents never open or comment GitHub issues — verdicts and findings go on the
  item via `arggon comment`.

## Frontmatter schema

Every work item is a Markdown file with YAML frontmatter:

| Field           | Required | Notes                                          |
| --------------- | -------- | ---------------------------------------------- |
| `type`          | yes      | `initiative` \| `epic` \| `story` \| `task` \| `bug` |
| `status`        | yes      | `todo` \| `in_progress` \| `blocked` \| `done` \| `cancelled` |
| `id`            | yes      | Filename stem, globally unique under `tasks/`  |
| `title`         | yes      | Human-readable summary                         |
| `parent`        | yes*     | Container id; tasks/bugs live only under a story |
| `labels`        | no       | Kebab-case list                                |
| `priority`      | no       | `p0` \| `p1` \| `p2` \| `p3` (v4)             |
| `created`       | yes      | `YYYY-MM-DD`                                   |
| `updated`       | yes      | `YYYY-MM-DD`                                   |
| `assignee`      | no       | Required when `status: in_progress` (claimable types) |
| `blocked_reason`| no       | Required when `status: blocked`                |

<!-- Document any project-local conventions here: label vocabulary, initiative ids in use,
     which stories are active. Do not invent frontmatter keys outside the convention. -->

## Status rules

- Claim = claimable type + `assignee` + `status: in_progress`. Never steal a claim.
- `todo` → `done` directly is not allowed: claim first, then complete.
- Agents never reopen `done`/`cancelled`; file a follow-up with `arggon create`.

## Priority (v4)

Every item type carries an optional judgment priority — set it at filing time and
`arggon next` ranks suggestions by it:

```yaml
priority: p1
```

- Values: `p0` (drop everything) | `p1` | `p2` | `p3`. Omit = unprioritized.
- `arggon create <type> <title> --priority p1` / `arggon update <id> --priority p2`.
- `arggon list --filter "status:todo priority:none"` finds unprioritized work.
- Legacy `pN` labels migrate into the field: `arggon priority migrate`.


## Namespaced extensions

`tasks/.convention.yml` supports `x-*` namespaced extension keys (older tools ignore them). The generated file documents each one-line; the full normative reference is [`docs/convention.md`](https://github.com/Arggon/ArggonManager) in the ArggonManager repository:

| Extension      | What it does | Where |
| -------------- | ------------ | ----- |
| `x-views`      | Saved list/board views: a mapping of `name: "<predicate expression>"` using the filter predicate language (`arggon list --filter`) | ArggonManager `docs/convention.md` § Saved views |
| `x-playbooks`  | Playbook staleness options for `arggon playbook status` (`max-age-days`) | ArggonManager `docs/convention.md` § Technology playbooks |
| `x-tracker`    | Tracker hygiene options: `auto-commit`, `allow-steal` | ArggonManager `docs/convention.md` § Tracker hygiene |
| `x-import`     | `arggon import-issues` options, e.g. `label-types` (GitHub label → work-item type mapping) | ArggonManager `docs/convention.md` § Import type mapping |
| `x-github`     | GitHub issue round-trip: with `issue-roundtrip: true` (default OFF), flipping an item with an `issue:` field to done closes the linked GitHub issue | ArggonManager `docs/convention.md` § Issue round-trip |
| `x-worktree`   | Worktree bootstrap for `arggon start --worktree`: `post-start` / `post-start-shell` commands | ArggonManager `docs/convention.md` § Worktree bootstrap |
| `x-generated`  | Checksum/provenance state for arggon-generated docs (drives `arggon doctor` modified/stale reporting) | ArggonManager `docs/convention.md` § Generated-doc provenance |

**Active in this repo**: `x-github.issue-roundtrip: true` — when an imported
item (it has an `issue:` field) reaches `done`, the linked GitHub issue on
`Arggon/ArggonStores-am` is closed automatically. Import type mapping uses the
built-in default (`bug` label → bug item, every other label → task).

## Validation

`arggon validate` checks the tree — run it before every commit (see [`AGENTS.md`](../AGENTS.md); CI gates build/tests/format and does not run `arggon validate`).

---

Generated by `arggon init` 2026 — edit freely; `arggon init` never overwrites existing files.
