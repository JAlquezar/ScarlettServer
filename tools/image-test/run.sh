#!/usr/bin/env bash
# Starts the image as a hosting would, closed from every side, and checks that it runs a resource of each language,
# that /restart now opens it again with what it had, and that it ends well. Use: tools/image-test/run.sh <image>
set -euo pipefail
export MSYS_NO_PATHCONV=1  # Git Bash would change the paths of inside of the container

image="${1:?the image to test}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && { pwd -W 2>/dev/null || pwd; })"
name="scarlett-image-test-$$"
kept="$name-hosted"
key="test-$RANDOM$RANDOM$RANDOM"
cleanup() { docker rm -f "$name" "$kept" >/dev/null 2>&1 || true; docker volume rm "$name" "$kept" >/dev/null 2>&1 || true; }
trap cleanup EXIT
fail() { echo "FAIL: $1" >&2; docker logs "$name" 2>&1 | tail -60 >&2; exit 1; }
until_true() { for _ in $(seq 1 60); do if eval "$2"; then echo "OK: $1"; return; fi; sleep 0.5; done; fail "$1"; }
says() { docker logs "$name" 2>&1 | grep -qF -- "$1"; }

# What a hosting does with the servers of other people. Each one has its name, so both parts run at the same time.
hosted() {
  local name="$kept" base=http://127.0.0.1:28001/api
  open_it() {
    docker rm -f "$name" >/dev/null 2>&1 || true
    docker run -d --name "$name" --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges --memory 1g --cpus 1 --pids-limit 256 \
      -e SCARLETT_HTTP_PORT=28001 -e SCARLETT_UDP_PORT=28000 -e SCARLETT_ADMIN_KEY="$key" -e SCARLETT_HOSTED=1 -e SCARLETT_HOSTED_PLAYERS=8 "$@" -v "$name:/data" "$image" >/dev/null
  }
  ask() { docker exec "$name" curl -fsS -H "X-Admin-Key: $key" "$@"; }
  open_it -e SCARLETT_MAINTENANCE=1
  until_true "hosted: in maintenance it is healthy" '[ "$(docker inspect -f "{{.State.Health.Status}}" "$name")" = healthy ]'
  ask "$base/admin/status" | grep -q '"maintenance":true' || fail "hosted: it does not say that it is in maintenance"
  if says "listening in 0.0.0.0:28000"; then fail "hosted: in maintenance the game is open"; fi
  ask -d '{"changes":{"ServerName":"Kept","MaxPlayers":8}}' "$base/admin/config" >/dev/null || fail "hosted: a setting was not kept"
  if ask -d '{"changes":{"MaxPlayers":9}}' "$base/admin/config" >/dev/null 2>&1; then fail "hosted: it goes over its ceiling"; fi
  open_it
  until_true "hosted: it opens with what was changed in maintenance" 'says "listening in 0.0.0.0:28000" && ask "$base/info" 2>/dev/null | grep -q "\"name\":\"Kept\""'
  if ask "http://127.0.0.1:28001/admin" >/dev/null 2>&1; then fail "hosted: it has its own panel"; fi
  ask -X POST "$base/admin/backup" -d '{}' | grep -q '"ok":true' || fail "hosted: there is no backup"
  echo "OK: hosted: its ceiling, its settings and its backups"
}
hosted & hosting=$!

# Other ports than the ones of always: the image has to obey the ones that it is given.
docker create --name "$name" --restart on-failure \
  --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges --memory 1g --cpus 1 --pids-limit 256 \
  -e SCARLETT_HTTP_PORT=28001 -e SCARLETT_UDP_PORT=28000 -e SCARLETT_ADMIN_KEY="$key" -v "$name:/data" "$image" >/dev/null
docker cp "$here/smoke-lua" "$name:/data/resources/" >/dev/null
docker cp "$here/smoke-js" "$name:/data/resources/" >/dev/null
docker start "$name" >/dev/null

until_true "the web answers in the port that it was given" '[ "$(docker inspect -f "{{.State.Health.Status}}" "$name")" = healthy ]'
until_true "the UDP of the game listens" 'says "listening in 0.0.0.0:28000"'
until_true "a Lua resource runs" 'says "smoke-lua times=1"'
until_true "a JavaScript resource runs, and calls the Lua one" 'says "smoke-js times=1 double=42"'
if says "[ERROR]"; then fail "there are errors in the log"; fi
[ "$(docker exec "$name" id -u)" = 10001 ] || fail "it does not run as its own user"
if docker exec "$name" sh -c 'touch /app/x || touch /etc/x' 2>/dev/null; then fail "it can write outside of its data"; fi
echo "OK: it cannot write outside of its data"

docker exec "$name" curl -fsS -X POST -H "X-Admin-Key: $key" -H "Content-Type: application/json" -d '{"command":"/restart now"}' http://127.0.0.1:28001/api/admin/rcon >/dev/null || true
until_true "after /restart now it opens again and remembers" 'says "smoke-lua times=2" && says "smoke-js times=2"'
[ "$(docker inspect -f '{{.RestartCount}}' "$name")" = 1 ] || fail "it was not Docker who opened it again"

docker stats --no-stream --format 'memory: {{.MemUsage}}' "$name"
docker stop -t 30 "$name" >/dev/null
code="$(docker inspect -f '{{.State.ExitCode}}' "$name")"
[ "$code" = 0 ] || fail "it ended with $code"
echo "OK: it ends well when it is asked to"
wait "$hosting" || exit 1
