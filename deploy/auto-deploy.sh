#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
compose=(docker compose -f "$root/deploy/docker-compose.yml")
backup_dir="${BACKUP_DIR:-/var/backups/m29erp}"
keep_days="${KEEP_DAYS:-14}"

exec 9>"/tmp/m29erp-auto-deploy.lock"
flock -n 9 || exit 0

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

backup_database() {
  mkdir -p "$backup_dir"
  local target="$backup_dir/m29erp-$(date +%F-%H%M%S).sql.gz"
  docker run --rm --add-host=host.docker.internal:host-gateway \
    -e MYSQL_PWD="$(env_value DB_PASSWORD)" mariadb:11.4 \
    mariadb-dump -h "$(env_value DB_HOST)" -P "$(env_value DB_PORT)" -u "$(env_value DB_USER)" \
    --single-transaction "$(env_value DB_NAME)" | gzip > "$target.partial"
  test -s "$target.partial"
  mv "$target.partial" "$target"
  find "$backup_dir" -name 'm29erp-*.sql.gz' -mtime "+$keep_days" -delete
}

"${compose[@]}" pull api web proxy

if [ "$(running_images)" = "$(wanted_images)" ]; then
  exit 0
fi

# Migrations run on API start and cannot be rolled back, so a failed backup must stop the deploy.
backup_database
"${compose[@]}" up -d --force-recreate
docker image prune -f >/dev/null
