---
name: delegate-to-free-llm
description: Use when a sub-task is simple, repetitive, or bulk text work that does not need deep reasoning or repo context — e.g. generating test fixtures or sample data, translating UI strings, writing XML doc comments for many members, expanding a DTC/fault-code table, summarizing a long log or forum thread, reformatting/converting data (CSV↔JSON, hex tables), drafting boilerplate. Routes it to the local FreeLLMAPI free-model pool via the `freellmapi` MCP server to save premium tokens.
---

# Delegate simple work to FreeLLMAPI

The project runs a local FreeLLMAPI router (`tools/freellmapi`, http://localhost:3001) that pools free-tier
models. Its MCP server is registered in `.mcp.json` as `freellmapi`.

## When to delegate

Delegate when ALL are true:
- The task is self-contained: everything the model needs fits in the prompt you send.
- Correctness is easy to check (you will review the output before using it).
- It is mechanical or high-volume: same transformation repeated, boilerplate, translation, summarizing, formatting.

Do NOT delegate:
- Architecture, protocol/security logic (UDS, DoIP, KWP2000 framing, seed/key), debugging, code review.
- Anything containing secrets, API keys, customer data, VINs from real customers, or proprietary BMW files.
- Tasks that need tools, file access, or multi-step reasoning across the repo.

## How

1. Call `mcp__freellmapi__ask_freellmapi` with:
   - `prompt`: the complete task including all input data and the exact output format wanted.
   - `system` (optional): role/format constraints, e.g. "Return only valid JSON, no prose."
   - `model` (optional): omit for `auto`; use `auto:<profile>` if a profile (e.g. `auto:coding`) exists.
   - `max_tokens`: set it; free models have tight quotas.
2. Split large batches into chunks (~50 items) and send them as separate calls in parallel.
3. Verify the result (parse JSON, build, run tests, spot-check) before writing it to the repo.
   Free models are weaker — if output is wrong twice, do the task yourself.
4. Mention in your reply which parts came from the free pool.

## If the tool is missing or errors

- Tool not listed: `FREELLMAPI_API_KEY` was not exported when Claude Code started, or MCP is disabled
  in the dashboard (Keys page → Agent compatibility → enable MCP).
- 403 / connection refused: `cd tools/freellmapi && docker compose up -d`, then call `mcp__freellmapi__healthcheck`.
- All providers exhausted (429): call `mcp__freellmapi__quota_outlook`; fall back to doing the task yourself.
