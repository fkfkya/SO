#!/usr/bin/env bash
set -euo pipefail

readonly API_URL="http://127.0.0.1:5080"
readonly HEALTH_ATTEMPTS=60

APP_DIR="$(cd "$(dirname "$0")/.." && pwd)"
OUTPUT_DIR="${1:?usage: scripts/dast.sh <output-dir>}"
cd "$APP_DIR"

if [[ -f .env ]]; then
    set -a && source .env && set +a
fi

json_field() {
    python3 -c "import json,sys; print(json.load(sys.stdin)$1)"
}

login() {
    curl -fsS "$API_URL/auth/login" -H "Content-Type: application/json" \
        -d "{\"login\":\"$1\",\"password\":\"$Seed__Password\"}" | json_field '["token"]'
}

parcel_id() {
    curl -fsS "$API_URL/parcels" -H "Authorization: Bearer $1" | python3 -c \
        "import json,sys; print(next(p['id'] for p in json.load(sys.stdin) if p['trackingNumber']=='$2'))"
}

wait_for_health() {
    for _ in $(seq "$HEALTH_ATTEMPTS"); do
        curl -fsS "$API_URL/health" >/dev/null 2>&1 && return 0
        sleep 1
    done
    echo "API did not become healthy" >&2
    docker compose logs api >&2
    return 1
}

docker compose --profile stand up -d --no-build --wait api
wait_for_health

ZAP_TOKEN="$(login buyer1)"
OWN_PARCEL_ID="$(parcel_id "$ZAP_TOKEN" DT-000001)"
FOREIGN_PARCEL_ID="$(parcel_id "$(login buyer2)" DT-000002)"
export ZAP_TOKEN OWN_PARCEL_ID FOREIGN_PARCEL_ID

mkdir -p zap/reports
chmod 777 zap/reports
rm -f zap/reports/*.json zap/reports/*.md

docker compose --profile stand --profile scan run --rm zap-anon
docker compose --profile stand --profile scan run --rm zap-auth

if grep -rqF "$ZAP_TOKEN" zap/reports; then
    echo "ZAP report contains the bearer token; refusing to store it" >&2
    exit 1
fi

mkdir -p "$OUTPUT_DIR"
cp zap/reports/anon.json zap/reports/anon.md zap/reports/auth.json zap/reports/auth.md "$OUTPUT_DIR/"
{
    echo "commit=$(git rev-parse HEAD)"
    echo "dirty=$([[ -n "$(git status --porcelain -- .)" ]] && echo true || echo false)"
    echo "api_image_id=$(docker image inspect --format '{{.Id}}' dresstrack-api:local)"
    echo "zap_image=$(docker compose config --images | grep zap-stable | head -1)"
    echo "own_parcel=DT-000001 foreign_parcel=DT-000002 identity=buyer1"
    echo "scanned_at=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} > "$OUTPUT_DIR/run.txt"
echo "DAST reports saved to $OUTPUT_DIR"
