#!/usr/bin/env bash
# Start OpenHands (Agent Canvas) in Docker, wired to the local FreeLLMAPI router
# so autonomous agents run bulk/repetitive coding jobs on free models.
#
#   export FREELLMAPI_API_KEY=freellmapi-...   # unified key from http://localhost:3001 (Keys page)
#   tools/openhands/run.sh
#   open http://localhost:8000/canvas
#
# Only this repo is mounted (at /projects/BmwDiagnostics); the agent cannot see the rest of $HOME.
set -euo pipefail

: "${FREELLMAPI_API_KEY:?Set FREELLMAPI_API_KEY to your FreeLLMAPI unified key}"
REPO_DIR="$(cd "$(dirname "$0")/../.." && pwd)"
OPENHANDS_IMAGE="${OPENHANDS_IMAGE:-ghcr.io/openhands/agent-canvas:1.43.0}"
# auto = FreeLLMAPI picks the best free model; use auto:<profile> for a named chain (e.g. auto:coding).
OPENHANDS_MODEL="${OPENHANDS_MODEL:-openai/auto}"

exec docker run -it --rm \
  --name openhands \
  -p 127.0.0.1:8000:8000 \
  --add-host host.docker.internal:host-gateway \
  -e AGENT_CANVAS_ALLOW_LAN_SESSION_KEY=true \
  -e OH_LLM__MODEL="$OPENHANDS_MODEL" \
  -e OH_LLM__BASE_URL="http://host.docker.internal:3001/v1" \
  -e OH_LLM__API_KEY="$FREELLMAPI_API_KEY" \
  -v openhands-state:/home/openhands/.openhands \
  -v "$REPO_DIR:/projects/BmwDiagnostics" \
  "$OPENHANDS_IMAGE"
