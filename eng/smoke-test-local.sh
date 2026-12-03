#!/usr/bin/env bash
set -euo pipefail

desk_url="${DESK_URL:-https://localhost:5173}"
trader="${TRADER:-trader}"
trader_password="${TRADER_PASSWORD:-trader}"
trader_new_password="${TRADER_NEW_PASSWORD:-${trader_password}}"
cookie_jar="${COOKIE_JAR:-$(mktemp)}"
: > "${cookie_jar}"
[[ -n "${COOKIE_JAR:-}" ]] || trap 'rm -f "${cookie_jar}"' EXIT

check() { printf '%-48s %s\n' "$1" "$2"; [[ "$2" == "$3" ]] || { echo "  expected $3"; exit 1; }; }
call() { curl -sk -b "${cookie_jar}" -c "${cookie_jar}" --max-time 30 "$@"; }

login_page="$(call -L "${desk_url}/bff/login?returnUrl=/")"
login_action="$(grep -oE 'action="[^"]+"' <<<"${login_page}" | head -1 | sed 's/action="//; s/"$//; s/&amp;/\&/g')"
form_post="$(call -L --data-urlencode "username=${trader}" --data-urlencode "password=${trader_password}" "${login_action}")"
if grep -q 'name="password-new"' <<<"${form_post}"; then
  update_action="$(grep -oE 'action="[^"]+"' <<<"${form_post}" | head -1 | sed 's/action="//; s/"$//; s/&amp;/\&/g')"
  form_post="$(call -L --data-urlencode "password-new=${trader_new_password}" --data-urlencode "password-confirm=${trader_new_password}" "${update_action}")"
  echo "first sign-in: password of ${trader} updated as required by the realm"
fi
callback="$(grep -oiE 'action="[^"]+"' <<<"${form_post}" | head -1 | sed 's/action="//I; s/"$//')"
callback_fields="$(python3 -c '
import sys, re, html, urllib.parse
page = sys.stdin.read()
print(urllib.parse.urlencode([(name, html.unescape(value)) for name, value in re.findall(r"<input[^>]*name=\"([^\"]+)\"[^>]*value=\"([^\"]*)\"", page, re.I)]))' <<<"${form_post}")"

check "OIDC callback redirects back to the desk" "$(call -o /dev/null -w '%{http_code}' --data "${callback_fields}" "${callback}")" "302"
check "signed-in trader session" "$(call -o /dev/null -w '%{http_code}' "${desk_url}/bff/user")" "200"
check "API call without anti-forgery header refused" "$(call -o /dev/null -w '%{http_code}' "${desk_url}/api/instruments/underlyings")" "400"
check "API call with the trader token" "$(call -o /dev/null -w '%{http_code}' -H 'X-CSRF: 1' "${desk_url}/api/instruments/underlyings")" "200"
check "pricing parameters readable" "$(call -o /dev/null -w '%{http_code}' -H 'X-CSRF: 1' "${desk_url}/api/pricing-parameters/underlying-pricing-parameters")" "200"
echo "Smoke test passed for ${trader} on ${desk_url}"
