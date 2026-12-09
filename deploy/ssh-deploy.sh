#!/usr/bin/env bash
# Forced command of the m29deploy SSH key. Deploys exactly the commit the publish workflow sends in SSH_ORIGINAL_COMMAND.
set -euo pipefail

fail() {
  echo "ssh-deploy: $*" >&2
  exit 1
}

main() {
  local sha="${SSH_ORIGINAL_COMMAND:-}"
  [[ "$sha" =~ ^[0-9a-f]{40}$ ]] || fail "expected a full 40-character commit SHA"

  cd "$(dirname "$0")/.."

  # auto-deploy.sh inherits this lock on fd 9, so no other deploy can run between the checkout and the restart.
  exec 9>/tmp/m29erp-deploy.lock
  flock -n 9 || fail "another deploy is running"

  git fetch --quiet origin main
  git cat-file -e "$sha^{commit}" 2>/dev/null || fail "$sha is not a known commit"
  git merge-base --is-ancestor "$sha" origin/main || fail "$sha is not on main"
  [ -z "$(git status --porcelain --untracked-files=no)" ] || fail "local changes in $(pwd), deploy stopped"

  git checkout --quiet --detach "$sha"
  echo "ssh-deploy: checked out $sha"
  # A fresh process, because bash reads a script while running it and the checkout may have changed it.
  M29_TAG="$sha" exec ./deploy/auto-deploy.sh
}

main; exit
