#!/bin/sh
# Encrypted restic backup for LectureCompanion on ZimaOS.
#
# Contents of one snapshot:
#   db.dump        PostgreSQL custom-format dump (pg_dump -Fc)
#   blobs.tar.gz   audio blob volume, byte-for-byte
#   config.tar.gz  compose file, Caddyfile, .env (secrets) and env example
#   manifest.txt   timestamps, SHA-256 of each artifact and row counts
#
# The repository is encrypted with restic.key (AES-256 + Poly1305). Keep an
# offsite copy of restic.key: without it the snapshots cannot be restored.
set -eu
umask 077

APP=${LC_APP_DIR:-/DATA/AppData/lecturecompanion/app}
BASE=${LC_BACKUP_DIR:-/DATA/AppData/lecturecompanion/backups}
REPO=$BASE/restic
KEY=$BASE/restic.key
RESTIC_IMAGE=${LC_RESTIC_IMAGE:-restic/restic:0.20.0}
export DOCKER_CONFIG=${LC_DOCKER_CONFIG:-/DATA/AppData/lecturecompanion/home/.docker}

UID_GID="$(id -u):$(id -g)"

cd "$APP"

test -s "$KEY"
STAGE=$(mktemp -d "$BASE/stage.XXXXXX")
trap 'rm -rf -- "$STAGE"' EXIT
trap 'exit 1' HUP INT TERM
API_CONTAINER=$(docker compose ps -a -q api)
test -n "$API_CONTAINER"
BLOB_VOLUME=$(docker inspect --format '{{range .Mounts}}{{if eq .Destination "/data/blobs"}}{{.Name}}{{end}}{{end}}' "$API_CONTAINER")
test -n "$BLOB_VOLUME"

docker compose exec -T db sh -c 'exec pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "$STAGE/db.dump"

docker run --rm -v "$BLOB_VOLUME":/data:ro alpine:3.20 \
  tar -C /data -czf - . > "$STAGE/blobs.tar.gz"

tar -czf "$STAGE/config.tar.gz" -C "$APP" \
  .env docker-compose.yml Caddyfile .env.example

{
  echo "timestamp_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  (cd "$STAGE" && sha256sum db.dump blobs.tar.gz config.tar.gz)
  docker compose exec -T db sh -c 'exec psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "$1"' sh \
    "SELECT 'devices='||count(*) FROM devices; \
     SELECT 'sync_entities='||count(*) FROM sync_entities; \
     SELECT 'blobs='||count(*) FROM blobs; \
     SELECT 'blob_bytes='||COALESCE(sum(size_bytes),0) FROM blobs;"
} > "$STAGE/manifest.txt"

docker run --rm --user "$UID_GID" \
  -e HOME=/tmp -e XDG_CACHE_HOME=/tmp/restic-cache \
  -v "$REPO":/repo -v "$STAGE":/stage:ro -v "$KEY":/key:ro \
  "$RESTIC_IMAGE" -r /repo --password-file /key backup /stage --tag lecturecompanion

docker run --rm --user "$UID_GID" \
  -e HOME=/tmp -e XDG_CACHE_HOME=/tmp/restic-cache \
  -v "$REPO":/repo -v "$KEY":/key:ro \
  "$RESTIC_IMAGE" -r /repo --password-file /key check

echo "BACKUP_OK"
