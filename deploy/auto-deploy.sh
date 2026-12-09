#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
compose=(docker compose -f "$root/deploy/docker-compose.yml")
backup_dir="${BACKUP_DIR:-/var/backups/m29erp}"
keep_days="${KEEP_DAYS:-14}"

deployed="$root/deploy/.deployed"
lock=/tmp/m29erp-deploy.lock

# ssh-deploy.sh already holds the lock across its checkout and hands it down on fd 9.
if [ "$(readlink "/proc/$$/fd/9" 2>/dev/null)" != "$lock" ]; then
  exec 9>"$lock"
fi
if ! flock -n 9; then
  echo "auto-deploy: another deploy is running" >&2
  exit 1
fi

env_value() {
  grep -E "^$1=" "$root/deploy/.env" | tail -1 | cut -d= -f2- | sed 's/\$\$/$/g'
}

running_images() {
  for service in api web proxy; do
    "${compose[@]}" ps -q "$service" | xargs -r docker inspect -f '{{.Image}}'
  done | sort
}

wanted_images() {
  "${compose[@]}" config --images | xargs docker image inspect -f '{{.Id}}' | sort
}

# Covers the resolved Compose file (with deploy/.env) and the Caddyfile, which Compose does not track itself.
fingerprint() {
  { "${compose[@]}" config; wanted_images; cat "$root/deploy/Caddyfile"; } | sha256sum
}

backup_database() {
  mkdir -p "$backup_dir"
  local target="$backup_dir/m29erp-$(date +%F-%H%M%S).sql.gz"
  docker run --rm --add-host=host.docker.internal:host-gateway \
    -e MYSQL_PWD="$(env_value DB_PASSWORD)" mariadb:11.4 \
    mariadb-dump -h "$(env_value DB_HOST)" -P "$(env_value DB_PORT)" -u "$(env_value DB_USER)" \
    --single-transaction "$(env_value DB_NAME)" | gzip > "$target.partial"
  test -s "$target.partial"
  mv "$target.partial" "$target"
  echo "auto-deploy: database backed up to $target"
  find "$backup_dir" -name 'm29erp-*.sql.gz' -mtime "+$keep_days" -delete
}

"${compose[@]}" pull api web proxy

wanted="$(fingerprint)"
if [ "$(running_images)" = "$(wanted_images)" ] && [ "$wanted" = "$(cat "$deployed" 2>/dev/null)" ]; then
  echo "auto-deploy: images and configuration unchanged, nothing to do"
  exit 0
fi

# Migrations run on API start and cannot be rolled back, so a failed backup must stop the deploy.
backup_database
"${compose[@]}" up -d --force-recreate
echo "$wanted" > "$deployed"
docker image prune -f >/dev/null
