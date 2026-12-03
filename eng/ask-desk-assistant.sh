#!/usr/bin/env bash
set -euo pipefail

desk_url="${DESK_URL:-https://pricing.localtest.me:8443}"
trader="${TRADER:-trader}"
trader_password="${TRADER_PASSWORD:-trader}"
method="${1:-tools/list}"
parameters="${2:-}"
[[ -n "${parameters}" ]] || parameters="{}"
cookie_jar="$(mktemp)"
trap 'rm -f "${cookie_jar}"' EXIT
call() { curl -sk -b "${cookie_jar}" -c "${cookie_jar}" --max-time 30 "$@"; }
json_field() { python3 -c 'import json, sys; value = json.load(sys.stdin); [value := value[key] if not key.isdigit() else value[int(key)] for key in sys.argv[1].split(".")]; print(value)' "$1"; }

metadata_path="$(call -o /dev/null -D - -X POST "${desk_url}/mcp" | tr -d '\r' | grep -i '^www-authenticate:' | grep -oE 'resource_metadata="[^"]+"' | sed 's/resource_metadata="//; s/"$//')"
authority="$(call "${metadata_path}" | json_field authorization_servers.0)"
configuration="$(call "${authority}/.well-known/openid-configuration")"
authorization_endpoint="$(json_field authorization_endpoint <<<"${configuration}")"
token_endpoint="$(json_field token_endpoint <<<"${configuration}")"

verifier="$(python3 -c 'import secrets; print(secrets.token_urlsafe(48))')"
challenge="$(python3 -c 'import base64, hashlib, sys; print(base64.urlsafe_b64encode(hashlib.sha256(sys.argv[1].encode()).digest()).decode().rstrip("="))' "${verifier}")"
redirect_uri="http://127.0.0.1/desk-assistant"
login_page="$(call -L -G "${authorization_endpoint}" --data-urlencode client_id=desk-assistant --data-urlencode response_type=code \
  --data-urlencode "redirect_uri=${redirect_uri}" --data-urlencode "scope=openid desk-model-context" \
  --data-urlencode "code_challenge=${challenge}" --data-urlencode code_challenge_method=S256)"
login_action="$(grep -oE 'action="[^"]+"' <<<"${login_page}" | head -1 | sed 's/action="//; s/"$//; s/&amp;/\&/g')"
location="$(call -o /dev/null -w '%{redirect_url}' --data-urlencode "username=${trader}" --data-urlencode "password=${trader_password}" "${login_action}")"
code="$(python3 -c 'import sys, urllib.parse; print(urllib.parse.parse_qs(urllib.parse.urlparse(sys.argv[1]).query)["code"][0])' "${location}")"
access_token="$(call --data-urlencode grant_type=authorization_code --data-urlencode client_id=desk-assistant --data-urlencode "code=${code}" \
  --data-urlencode "redirect_uri=${redirect_uri}" --data-urlencode "code_verifier=${verifier}" "${token_endpoint}" | json_field access_token)"

call -X POST "${desk_url}/mcp" -H "Authorization: Bearer ${access_token}" -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
  --data "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"${method}\",\"params\":${parameters}}" | sed -n 's/^data: //p'
