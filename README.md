# gh-board-automation

Board automation for GitHub Projects: moves cards on git events.

- `receiver/` — webhook service (ASP.NET Core, containerized). Registered as a
  GitHub App webhook; on `push` moves the issues a commit declares (below)
  to In Progress and stamps the Start date if empty,
  on non-draft PR open/ready moves closing-keyword targets
  (`Fixes #N`) to In Review. Merge-to-main → Done is native GitHub
  (closing keywords + built-in project workflow), no service involved.
- `.github/workflows/board-status.yml` — reusable workflow variant of the same
  logic, for repos that prefer in-repo automation; also provides `mode: deployed`
  (moves a repo's Done cards to Deployed from a deploy job). See `examples/`.
- `.github/workflows/deploy.yml` — tests, then builds and pushes the receiver image to GHCR.
- `tests/` — unit tests of the commit-message rule; `test.yml` runs them on PRs.

## Which `#N` in a commit starts a card

Only numbers the commit declares as its own work, in the pushing repo
(`receiver/TicketRefs.cs`):

| form | example |
|---|---|
| `(#N)` or `(#N, #M)` anywhere in the subject line | `fix: bound the retry (#12)`, `feat(#12): add the retry` |
| `#N` (or `#N #M`) ending the subject line | `fix: bound the retry #12` |
| `Fixes` / `Closes` / `Resolves` / `Refs #N` anywhere | `Refs #12, #14` |

The repo's own name may precede the number (`this-repo#12`). Everything else is a
citation and moves nothing: another repo's number (`other-repo#12`, `owner/other-repo#12`,
and the bare numbers chained to it: `other-repo#12, #14`), a group holding anything but
numbers (`(other-repo #12)`, `(#12 phase 2)`), ranges and slash lists (`#12-#14`,
`#12/#13`), and `#N` in body prose.

Configuration is env-based: `WEBHOOK_SECRET`, `BOARD_PAT`, and project/field/option
IDs (see `receiver/Program.cs` for names and defaults).
