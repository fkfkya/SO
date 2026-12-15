#!/usr/bin/env bash
set -euo pipefail

readonly SEMGREP_IMAGE="semgrep/semgrep:1.175.0@sha256:b94b53d02fd4a022f9eac4e2af1380f5c3c4c21400e79d3336bdff1d1db5e796"
readonly GATE_SEVERITY="HIGH,CRITICAL"

APP_DIR="$(cd "$(dirname "$0")/.." && pwd)"
REPO_DIR="$(cd "$APP_DIR/.." && pwd)"
OUTPUT_DIR="$(mkdir -p "${1:?usage: scripts/scan.sh <output-dir>}" && cd "$1" && pwd)"
IMAGE_ARCHIVE="$(mktemp -d)/dresstrack-api.tar"
cd "$APP_DIR"

docker compose --profile stand build api
docker image save dresstrack-api:local -o "$IMAGE_ARCHIVE"
{
    echo "commit=$(git rev-parse HEAD)"
    echo "dirty=$([[ -n "$(git status --porcelain -- .)" ]] && echo true || echo false)"
    echo "image_id=$(docker image inspect --format '{{.Id}}' dresstrack-api:local)"
    echo "image_user=$(docker image inspect --format '{{.Config.User}}' dresstrack-api:local)"
    echo "image_archive_sha256=$(shasum -a 256 "$IMAGE_ARCHIVE" | cut -d' ' -f1)"
    echo "trivy=$(trivy --version | head -1 | awk '{print $2}')"
    echo "syft=$(syft version | awk '/^Version/ {print $2}')"
    echo "gitleaks=$(gitleaks version)"
    echo "semgrep_image=$SEMGREP_IMAGE"
    echo "scanned_at=$(date -u +%Y-%m-%dT%H:%M:%SZ)"
} > "$OUTPUT_DIR/run.txt"

syft "docker-archive:$IMAGE_ARCHIVE" -q \
    -o "cyclonedx-json=$OUTPUT_DIR/sbom.cdx.json" -o "spdx-json=$OUTPUT_DIR/sbom.spdx.json"

trivy image -q --input "$IMAGE_ARCHIVE" --format json --output "$OUTPUT_DIR/trivy-image.json"
trivy image -q --input "$IMAGE_ARCHIVE" --output "$OUTPUT_DIR/trivy-image.txt"
trivy fs -q --scanners vuln --skip-dirs "**/bin" --skip-dirs "**/obj" \
    --format json --output "$OUTPUT_DIR/trivy-fs.json" .
dotnet list package --vulnerable --include-transitive > "$OUTPUT_DIR/nuget-vulnerable.txt"

gitleaks git --redact --report-format json --report-path "$OUTPUT_DIR/gitleaks-git.json" "$REPO_DIR"
gitleaks dir --redact --report-format json --report-path "$OUTPUT_DIR/gitleaks-dir.json" "$APP_DIR"

docker run --rm -v "$REPO_DIR:/src" -w /src "$SEMGREP_IMAGE" \
    semgrep --test --metrics=off app/semgrep > "$OUTPUT_DIR/semgrep-rule-test.txt"
docker run --rm -v "$REPO_DIR:/src" -v "$OUTPUT_DIR:/out" -w /src "$SEMGREP_IMAGE" \
    semgrep scan --metrics=off --config p/csharp --config app/semgrep/dresstrack.yaml \
    --exclude app/semgrep --json-output=/out/semgrep.json --text app > "$OUTPUT_DIR/semgrep.txt"

trivy image -q --input "$IMAGE_ARCHIVE" --severity "$GATE_SEVERITY" --exit-code 1 >/dev/null
echo "Scan results saved to $OUTPUT_DIR"
