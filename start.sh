#!/usr/bin/env bash
set -euo pipefail

repository_root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
cd -- "$repository_root"

if [[ ! -f .env && -z "${POSTGRES_PASSWORD:-}" ]]; then
    printf '%s\n' 'Setze POSTGRES_PASSWORD in der lokalen .env oder in der Umgebung. Siehe backend/README.md.' >&2
    exit 1
fi

if [[ ! -x frontend/node_modules/.bin/ng ]]; then
    npm --prefix frontend ci
fi

docker compose up -d --wait db

trusted_proxy=${AUTH_TRUSTED_PROXY:-}
if [[ -z "$trusted_proxy" ]]; then
    database_container=$(docker compose ps -q db)
    if [[ -z "$database_container" ]]; then
        printf '%s\n' 'Der PostgreSQL-Container konnte nicht ermittelt werden.' >&2
        exit 1
    fi
    trusted_proxy=$(docker inspect --format '{{range .NetworkSettings.Networks}}{{.Gateway}}{{end}}' "$database_container")
    if [[ -z "$trusted_proxy" ]]; then
        printf '%s\n' 'Das Compose-Gateway konnte nicht ermittelt werden. Setze AUTH_TRUSTED_PROXY in der Umgebung.' >&2
        exit 1
    fi
fi

AUTH_TRUSTED_PROXY="$trusted_proxy" docker compose up --build -d api

api_binding=$(docker compose port api 8080)
api_port=${api_binding##*:}
ready_url="http://127.0.0.1:$api_port/health/ready"
for ((attempt = 1; attempt <= 60; attempt++)); do
    if curl --silent --fail --max-time 2 --output /dev/null "$ready_url"; then
        printf 'Backend bereit auf %s. Starte das HTTPS-Frontend.\n' "$api_binding"
        cd frontend
        export PATHFINDER_API_PORT="$api_port"
        exec npm run start:library -- "$@"
    fi
    sleep 1
done

printf '%s\n' 'Die API ist noch nicht bereit. Prüfe die Ausgabe von docker compose logs api.' >&2
exit 1
