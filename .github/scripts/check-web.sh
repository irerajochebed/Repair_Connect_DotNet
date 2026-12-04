#!/usr/bin/env bash
set -euo pipefail

container=${1:?Pass the running RepairConnect container name or ID}
bindings=$(docker port "$container" 8080/tcp)
binding=${bindings%%$'\n'*}
base_url="http://127.0.0.1:${binding##*:}"

fail() { echo "RepairConnect check failed: $*" >&2; exit 1; }

page=$(curl -fsS --max-time 5 --retry 12 --retry-all-errors --retry-delay 2 "$base_url/")
[[ $page == *'<div id="root">'* ]] || fail "The homepage did not return React."
dashboard=$(curl -fsS --max-time 5 "$base_url/dashboard")
[[ $dashboard == "$page" ]] || fail "Opening /dashboard directly did not return the homepage."

script=$(sed -n 's/.*src="\(\/assets\/[^"]*\.js\)".*/\1/p' <<< "$page")
stylesheet=$(sed -n 's/.*href="\(\/assets\/[^"]*\.css\)".*/\1/p' <<< "$page")
check_asset() {
  local path=$1 mime=$2 content_type
  [[ -n $path ]] || fail "The homepage is missing its $mime bundle."
  content_type=$(curl -fsS --max-time 10 -o /dev/null -w '%{content_type}' "$base_url$path")
  [[ $content_type == *"$mime"* ]] || fail "Expected $mime for $path, got $content_type."
}
check_asset "$script" javascript
check_asset "$stylesheet" text/css

api_status=$(curl -sS --max-time 5 -o /dev/null -w '%{http_code}' "$base_url/api/auth/me")
[[ $api_status == 401 ]] || fail "Expected an unauthenticated API response (401), got $api_status."
echo "RepairConnect homepage, dashboard, JavaScript, stylesheet, and API passed."
