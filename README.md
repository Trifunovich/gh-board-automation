# gh-board-automation

Board automation for GitHub Projects: moves cards on git events.

- `receiver/` — webhook service (ASP.NET Core, containerized). Registered as a
  GitHub App webhook; on `push` moves referenced issues (`#N` in commit messages)
  to In Progress and stamps the Start date if empty,
  on non-draft PR open/ready moves closing-keyword targets
  (`Fixes #N`) to In Review. Merge-to-main → Done is native GitHub
  (closing keywords + built-in project workflow), no service involved.
- `.github/workflows/board-status.yml` — reusable workflow variant of the same
  logic, for repos that prefer in-repo automation; also provides `mode: deployed`
  (moves a repo's Done cards to Deployed from a deploy job). See `examples/`.
- `.github/workflows/deploy.yml` — builds and pushes the receiver image to GHCR.

Configuration is env-based: `WEBHOOK_SECRET`, `BOARD_PAT`, and project/field/option
IDs (see `receiver/Program.cs` for names and defaults).
