# BmwDiagnostics

Goal: a modern, cross-platform alternative to BMW's ISTA+/ISTA-P/INPA/E-Sys tooling.
Research and recommended stack (.NET 10 + Avalonia, clean-room protocol core): `docs/research/bmw-diagnostic-tools.md`.

## Hard rules
- **No git commands.** Don't run any `git` command (commit, add, stash, checkout, reset, branch, push, and even read-only ones like status, diff and log) until the user explicitly asks for that specific git action. Leave changes uncommitted in the working tree. When work is done, list the changed files instead of committing them. This also applies to subagents and OpenHands.
- Clean-room only. Never add BMW-owned files (SGBD .prg/.grp, PSdZData, ISTA databases, CAFD/NCD) to the repo, and never implement token/signature circumvention (FSC, secure coding, ECU certificates).
- Do not use BMW logos, the roundel, or "BMW"/"ISTA" in product branding. The `docs/design/reference/reference-*.DESIGN.md` files are inspiration only.

## UI work
- UI work: load the `drivecheck-design` skill first and follow `docs/design/DESIGN.md`.
- `replica-design` is for cloning other apps; do not use it for this app's own design.

## Tooling in this repo
- **Free model pool (FreeLLMAPI)**: `tools/freellmapi` (Docker, http://localhost:3001). Use the `delegate-to-free-llm` skill for simple, repetitive, self-contained text work. Keep protocol and security logic with the main model.
- **OpenHands**: `tools/openhands/run.sh` runs autonomous agents for bulk chores on the free pool. Review every change it makes.
- **REA MCP** (`rea` in `.mcp.json`): reverse-engineering analysis. Use it only for interoperability research on software we are licensed to use. Record findings as behaviour descriptions, never as copied code or data.
- **Skills in `.claude/skills`**:
  - `replica-*`: product recon → architecture → design → build → test → diff → entrepreneur → brand → launch → deploy. Outputs go to `replica/`.
  - From addyosmani/agent-skills: `spec-driven-development`, `api-and-interface-design`, `security-and-hardening`, `observability-and-instrumentation`, `documentation-and-adrs`.
  - Superpowers stays the process layer (brainstorming, planning, TDD, debugging, review).
