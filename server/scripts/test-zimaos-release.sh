#!/bin/sh
# Run inside a disposable copy of server/ with no .env. Uses synthetic data only.
set -eu
umask 077
test ! -e .env
export LC_DOCKER_CONFIG=${LC_DOCKER_CONFIG:-/DATA/AppData/lecturecompanion/home/.docker}
export DOCKER_CONFIG=$LC_DOCKER_CONFIG
random_hex() {
  od -An -N "$1" -tx1 /dev/urandom | tr -d '[:space:]'
}
suffix=$(random_hex 6)
test "${#suffix}" -eq 12
export COMPOSE_PROJECT_NAME=lcphase8_$suffix
export LC_APP_DIR=$PWD
export LC_BACKUP_DIR=$PWD/backup-test
export LC_RESTIC_IMAGE=${LC_RESTIC_IMAGE:-restic/restic:0.20.0}
export LC_HTTPS_PORT=${LC_HTTPS_PORT:-28443}
export LC_BIND_ADDRESS=127.0.0.1
export LC_TLS_HOST=localhost
LC_ADMIN_TOKEN=$(random_hex 32)
test "${#LC_ADMIN_TOKEN}" -eq 64
export LC_ADMIN_TOKEN
export POSTGRES_DB=lecturecompanion
export POSTGRES_USER=lecturecompanion
POSTGRES_PASSWORD=$(random_hex 32)
test "${#POSTGRES_PASSWORD}" -eq 64
export POSTGRES_PASSWORD
restore_volume=${COMPOSE_PROJECT_NAME}_restore_blobs

cleanup() {
  docker compose --project-directory "$LC_APP_DIR" down --volumes > /dev/null 2>&1 || true
  docker volume rm "$restore_volume" > /dev/null 2>&1 || true
  rm -f -- "$LC_APP_DIR/.env"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
cat > .env <<EOF
LC_ADMIN_TOKEN=$LC_ADMIN_TOKEN
LC_TLS_HOST=$LC_TLS_HOST
LC_BIND_ADDRESS=$LC_BIND_ADDRESS
LC_HTTPS_PORT=$LC_HTTPS_PORT
POSTGRES_DB=$POSTGRES_DB
POSTGRES_USER=$POSTGRES_USER
POSTGRES_PASSWORD=$POSTGRES_PASSWORD
EOF
docker compose config -q
if ! docker compose up --build --wait --wait-timeout 180; then
  docker compose ps
  docker compose logs --tail 35 caddy
  exit 1
fi

docker compose cp caddy:/data/caddy/pki/authorities/local/root.crt ./test-ca.crt
curl -fsS --cacert ./test-ca.crt --resolve "localhost:$LC_HTTPS_PORT:127.0.0.1" \
  "https://localhost:$LC_HTTPS_PORT/readyz" | grep -q '"ready"'
blob_volume=${COMPOSE_PROJECT_NAME}_lc_blobs
printf 'Lecture Companion release fixture\n' > fixture.txt
docker run --rm -i -v "$blob_volume":/data alpine:3.20 \
  sh -c 'cat > /data/phase8-fixture.txt' < fixture.txt
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" \
  -c "CREATE TABLE phase8_fixture(value text NOT NULL); INSERT INTO phase8_fixture VALUES ('restore-check');"

mkdir -p "$LC_BACKUP_DIR/restic" "$LC_BACKUP_DIR/restored"
random_hex 32 > "$LC_BACKUP_DIR/restic.key"
restic() {
  docker run --rm --user "$(id -u):$(id -g)" -e HOME=/tmp -e XDG_CACHE_HOME=/tmp/restic-cache \
    -v "$LC_BACKUP_DIR/restic":/repo -v "$LC_BACKUP_DIR/restic.key":/key:ro \
    -v "$LC_BACKUP_DIR/restored":/restore "$LC_RESTIC_IMAGE" -r /repo --password-file /key "$@"
}
restic init
sh scripts/backup.sh
restic restore latest --target /restore
cd "$LC_BACKUP_DIR/restored/stage"
sed -n '/^[0-9a-f]\{64\}  /p' manifest.txt | sha256sum -c -
docker compose --project-directory "$LC_APP_DIR" exec -T db createdb -U "$POSTGRES_USER" restore_check
docker compose --project-directory "$LC_APP_DIR" exec -T db \
  pg_restore --exit-on-error -U "$POSTGRES_USER" -d restore_check < db.dump
restored_row=$(docker compose --project-directory "$LC_APP_DIR" exec -T db \
  psql -At -U "$POSTGRES_USER" -d restore_check -c 'SELECT value FROM phase8_fixture')
test "$restored_row" = restore-check
docker volume create "$restore_volume" > /dev/null
docker run --rm -i -v "$restore_volume":/data alpine:3.20 tar -C /data -xzf - < blobs.tar.gz
docker run --rm -v "$restore_volume":/data:ro alpine:3.20 cat /data/phase8-fixture.txt \
  | cmp "$LC_APP_DIR/fixture.txt" -
cd "$LC_APP_DIR"
echo 'ZIMAOS_RELEASE_RESTORE_OK'
