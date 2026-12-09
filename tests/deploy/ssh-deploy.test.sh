#!/usr/bin/env bash
# Runs deploy/ssh-deploy.sh against a throwaway git repo with a stub auto-deploy.sh. Needs Linux (flock, /proc).
set -euo pipefail

wrapper="$(cd "$(dirname "$0")/../.." && pwd)/deploy/ssh-deploy.sh"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failures=0

git_in() { git -C "$1" -c user.name=test -c user.email=test@example.invalid "${@:2}"; }

git init -q --bare -b main "$work/origin.git"
git clone -q "$work/origin.git" "$work/seed" 2>/dev/null
mkdir "$work/seed/deploy"
cp "$wrapper" "$work/seed/deploy/ssh-deploy.sh"
cat > "$work/seed/deploy/auto-deploy.sh" <<'EOF'
#!/usr/bin/env bash
echo "stub deployed tag=$M29_TAG head=$(git -C "$(dirname "$0")/.." rev-parse HEAD)"
EOF
chmod +x "$work/seed/deploy/"*.sh
git_in "$work/seed" add -A
git_in "$work/seed" commit -qm first
on_main_old="$(git_in "$work/seed" rev-parse HEAD)"
git_in "$work/seed" commit -qm second --allow-empty
on_main_new="$(git_in "$work/seed" rev-parse HEAD)"
git_in "$work/seed" push -q origin main
git_in "$work/seed" checkout -qb side
git_in "$work/seed" commit -qm side --allow-empty
off_main="$(git_in "$work/seed" rev-parse HEAD)"
git_in "$work/seed" push -q origin side

git clone -q "$work/origin.git" "$work/vps"
deploy="$work/vps/deploy/ssh-deploy.sh"

run() {
  (cd "$work" && SSH_ORIGINAL_COMMAND="$1" "$deploy" 2>&1)
}

expect_deploy() {
  local sha="$1" output
  if output="$(run "$sha")" && [[ "$output" == *"stub deployed tag=$sha head=$sha"* ]]; then
    echo "ok: deploys $sha"
  else
    echo "FAIL: expected a deploy of $sha, got: $output"
    failures=$((failures + 1))
  fi
}

expect_refusal() {
  local input="$1" before output
  before="$(git -C "$work/vps" rev-parse HEAD)"
  if output="$(run "$input")"; then
    echo "FAIL: accepted [$input]: $output"
    failures=$((failures + 1))
  elif [[ "$output" == *"stub deployed"* ]] || [ -e "$work/pwned" ] ||
    [ "$(git -C "$work/vps" rev-parse HEAD)" != "$before" ]; then
    echo "FAIL: refused [$input] but still acted: $output"
    failures=$((failures + 1))
  else
    echo "ok: refuses [$input]"
  fi
}

expect_deploy "$on_main_old"
expect_deploy "$on_main_new"

expect_refusal ""
expect_refusal "hello"
expect_refusal "${on_main_new:0:7}"
expect_refusal "${on_main_new^^}"
expect_refusal "$on_main_new "
expect_refusal "$on_main_new; touch pwned"
expect_refusal "\$(touch pwned)"
expect_refusal "\`touch pwned\`"
expect_refusal "$on_main_new && touch pwned"
expect_refusal "-h"
expect_refusal "$(printf '%s\n%s' "$on_main_new" "$on_main_new")"
expect_refusal "0123456789abcdef0123456789abcdef01234567"
expect_refusal "$off_main"

echo "untracked" > "$work/vps/deploy/auto-deploy.sh"
expect_refusal "$on_main_old"
git -C "$work/vps" checkout -q -- deploy/auto-deploy.sh

if [ "$failures" -ne 0 ]; then
  echo "$failures failed"
  exit 1
fi
echo "all passed"
