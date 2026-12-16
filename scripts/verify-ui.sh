#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(git rev-parse --show-toplevel)"
cd "$REPO_ROOT"

OUT_DIR="${REPO_ROOT}/artifacts/screenshots"
mkdir -p "$OUT_DIR"

echo "Rendering MainWindow via Avalonia.Skia headless test..."
SHARPGRID_SCREENSHOT_DIR="$OUT_DIR" \
  dotnet test tests/SharpGrid.Desktop.Tests/SharpGrid.Desktop.Tests.csproj \
  -c Release \
  --filter "FullyQualifiedName~VisualVerificationTests"

PNG_PATH="${OUT_DIR}/main-window-results.png"
if [[ ! -s "$PNG_PATH" ]]; then
  echo "error: expected screenshot missing or empty at ${PNG_PATH}" >&2
  exit 1
fi

ls -lh "$PNG_PATH"
echo "To attach this visual proof to a PR:"
echo "  gh pr comment <PR_NUMBER> --body \"UI visual verification\" --attach ${PNG_PATH}"
