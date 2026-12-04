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

APP=/DATA/AppData/lecturecompanion/app
BASE=/DATA/AppData/lecturecompanion/backups
REPO=$BASE/restic
KEY=$BASE/restic.key
STAGE=$BASE/stage
export HOME=/DATA/AppData/lecturecompanion/home

UID_GID="$(id -u):$(id -g)"

cd "$APP"
set -a
. ./.env
set +a

test -s "$KEY"
mkdir -p "$BASE"
rm -rf "$STAGE"
mkdir -p "$STAGE"

docker exec lecturecompanion-db-1 \
  pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc > "$STAGE/db.dump"

docker run --rm -v lecturecompanion_lc_blobs:/data:ro alpine:3.20 \
  tar -C /data -czf - . > "$STAGE/blobs.tar.gz"

tar -czf "$STAGE/config.tar.gz" -C "$APP" \
  .env docker-compose.yml Caddyfile .env.example

{
  echo "timestamp_utc=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  (cd "$STAGE" && sha256sum db.dump blobs.tar.gz config.tar.gz)
  docker exec lecturecompanion-db-1 psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc \
    "SELECT 'devices='||count(*) FROM devices; \
     SELECT 'sync_entities='||count(*) FROM sync_entities; \
     SELECT 'blobs='||count(*) FROM blobs; \
     SELECT 'blob_bytes='||COALESCE(sum(size_bytes),0) FROM blobs;"
} > "$STAGE/manifest.txt"

docker run --rm --user "$UID_GID" \
  -e HOME=/tmp -e XDG_CACHE_HOME=/tmp/restic-cache \
  -v "$REPO":/repo -v "$STAGE":/stage:ro -v "$KEY":/key:ro \
  restic/restic -r /repo --password-file /key backup /stage --tag phase3

docker run --rm --user "$UID_GID" \
  -e HOME=/tmp -e XDG_CACHE_HOME=/tmp/restic-cache \
  -v "$REPO":/repo -v "$KEY":/key:ro \
  restic/restic -r /repo --password-file /key check

rm -rf "$STAGE"
echo "BACKUP_OK"
