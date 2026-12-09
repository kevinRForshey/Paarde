#!/usr/bin/env bash
# One-time setup for a clone: use the repo's commit-msg hook and commit template.
# Undo with: git config --unset core.hooksPath && git config --unset commit.template
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
git config core.hooksPath scripts/hooks
git config commit.template .gitmessage
echo "Installed: commit-msg hook (scripts/hooks) and commit template (.gitmessage)."
