#!/usr/bin/env bash
set -euo pipefail

realm="${REALM:?}"
gateway_client_id="${GATEWAY_CLIENT_ID:?}"
engine_client_id="${PRICING_ENGINE_CLIENT_ID:?}"
desk_roles=(client trader)

keycloak_admin() { /opt/keycloak/bin/kcadm.sh "$@" --config /tmp/kcadm.config; }

for attempt in $(seq 1 60); do
  if keycloak_admin config credentials --server "${KEYCLOAK_URL:?}" --realm master --user "${KEYCLOAK_ADMIN:?}" --password "${KEYCLOAK_ADMIN_PASSWORD:?}" >/dev/null 2>&1; then
    break
  fi
  if (( attempt == 60 )); then
    echo "Keycloak at ${KEYCLOAK_URL} did not accept the administrator after 5 minutes" >&2
    exit 1
  fi
  sleep 5
done

for role in "${desk_roles[@]}"; do
  if ! keycloak_admin get "roles/${role}" -r "${realm}" >/dev/null 2>&1; then
    keycloak_admin create roles -r "${realm}" -s name="${role}" -s "description=Desk ${role}" >/dev/null
    echo "role ${role} created"
  fi
done

scope_id="$(keycloak_admin get client-scopes -r "${realm}" --fields id,name --format csv --noquotes | grep ',desk-roles$' | cut -d, -f1 || true)"
if [[ -z "${scope_id}" ]]; then
  scope_id="$(keycloak_admin create client-scopes -r "${realm}" -s name=desk-roles -s protocol=openid-connect -s 'attributes."include.in.token.scope"=false' -i)"
  keycloak_admin create "client-scopes/${scope_id}/protocol-mappers/models" -r "${realm}" -f - >/dev/null <<'MAPPER'
{"name": "desk roles", "protocol": "openid-connect", "protocolMapper": "oidc-usermodel-realm-role-mapper",
 "config": {"claim.name": "desk_roles", "multivalued": "true", "jsonType.label": "String",
            "id.token.claim": "true", "access.token.claim": "false", "userinfo.token.claim": "true"}}
MAPPER
  echo "client scope desk-roles created"
fi

role_representations=""
for role in "${desk_roles[@]}"; do
  representation="$(keycloak_admin get "roles/${role}" -r "${realm}")"
  role_representations="${role_representations:+${role_representations},}${representation}"
done
keycloak_admin create "client-scopes/${scope_id}/scope-mappings/realm" -r "${realm}" -f - >/dev/null <<<"[${role_representations}]"

gateway_client="$(keycloak_admin get clients -r "${realm}" -q clientId="${gateway_client_id}" --fields id --format csv --noquotes)"
keycloak_admin update "clients/${gateway_client}/default-client-scopes/${scope_id}" -r "${realm}" >/dev/null

api_scopes=(positions.read:positions-api request-history.read:request-history-api request-history.read-own:request-history-api market-history.read:market-history-recorder trader-agent.ask:trader-agent-api market-news.read:market-news-api backtests.run:quoting-backtester)
engine_scopes=(market-history.read market-news.read)
engine_client="$(keycloak_admin get clients -r "${realm}" -q clientId="${engine_client_id}" --fields id --format csv --noquotes)"
for api_scope in "${api_scopes[@]}"; do
  scope_name="${api_scope%%:*}"
  audience="${api_scope##*:}"
  api_scope_id="$(keycloak_admin get client-scopes -r "${realm}" --fields id,name --format csv --noquotes | grep ",${scope_name}$" | cut -d, -f1 || true)"
  if [[ -z "${api_scope_id}" ]]; then
    api_scope_id="$(keycloak_admin create client-scopes -r "${realm}" -s name="${scope_name}" -s protocol=openid-connect \
      -s 'attributes."include.in.token.scope"=true' -s 'attributes."display.on.consent.screen"=false' -i)"
    keycloak_admin create "client-scopes/${api_scope_id}/protocol-mappers/models" -r "${realm}" -f - >/dev/null <<MAPPER
{"name": "${audience}-audience", "protocol": "openid-connect", "protocolMapper": "oidc-audience-mapper",
 "config": {"included.custom.audience": "${audience}", "access.token.claim": "true", "introspection.token.claim": "true"}}
MAPPER
    echo "client scope ${scope_name} created"
  fi
  keycloak_admin update "clients/${gateway_client}/optional-client-scopes/${api_scope_id}" -r "${realm}" >/dev/null
  if [[ -n "${engine_client}" && " ${engine_scopes[*]} " == *" ${scope_name} "* ]]; then
    keycloak_admin update "clients/${engine_client}/optional-client-scopes/${api_scope_id}" -r "${realm}" >/dev/null
  fi
done

model_context_scope_id="$(keycloak_admin get client-scopes -r "${realm}" --fields id,name --format csv --noquotes | grep ',desk-model-context$' | cut -d, -f1 || true)"
if [[ -z "${model_context_scope_id}" ]]; then
  model_context_scope_id="$(keycloak_admin create client-scopes -r "${realm}" -s name=desk-model-context -s protocol=openid-connect \
    -s 'attributes."include.in.token.scope"=true' -s 'attributes."display.on.consent.screen"=false' -i)"
  keycloak_admin create "client-scopes/${model_context_scope_id}/protocol-mappers/models" -r "${realm}" -f - >/dev/null <<'MAPPER'
{"name": "desk-model-context-audience", "protocol": "openid-connect", "protocolMapper": "oidc-audience-mapper",
 "config": {"included.custom.audience": "pricing-desk-model-context", "access.token.claim": "true", "introspection.token.claim": "true"}}
MAPPER
  keycloak_admin create "client-scopes/${model_context_scope_id}/protocol-mappers/models" -r "${realm}" -f - >/dev/null <<'MAPPER'
{"name": "desk roles in the access token", "protocol": "openid-connect", "protocolMapper": "oidc-usermodel-realm-role-mapper",
 "config": {"claim.name": "desk_roles", "multivalued": "true", "jsonType.label": "String",
            "id.token.claim": "false", "access.token.claim": "true", "userinfo.token.claim": "false"}}
MAPPER
  echo "client scope desk-model-context created"
fi

client_api_scope_id="$(keycloak_admin get client-scopes -r "${realm}" --fields id,name --format csv --noquotes | grep ',quote-requests.trade$' | cut -d, -f1 || true)"
if [[ -z "${client_api_scope_id}" ]]; then
  client_api_scope_id="$(keycloak_admin create client-scopes -r "${realm}" -s name=quote-requests.trade -s protocol=openid-connect \
    -s 'attributes."include.in.token.scope"=true' -s 'attributes."display.on.consent.screen"=false' -i)"
  keycloak_admin create "client-scopes/${client_api_scope_id}/protocol-mappers/models" -r "${realm}" -f - >/dev/null <<'MAPPER'
{"name": "client-api-audience", "protocol": "openid-connect", "protocolMapper": "oidc-audience-mapper",
 "config": {"included.custom.audience": "pricing-client-api", "access.token.claim": "true", "introspection.token.claim": "true"}}
MAPPER
  keycloak_admin create "client-scopes/${client_api_scope_id}/protocol-mappers/models" -r "${realm}" -f - >/dev/null <<'MAPPER'
{"name": "desk roles in the access token", "protocol": "openid-connect", "protocolMapper": "oidc-usermodel-realm-role-mapper",
 "config": {"claim.name": "desk_roles", "multivalued": "true", "jsonType.label": "String",
            "id.token.claim": "false", "access.token.claim": "true", "userinfo.token.claim": "false"}}
MAPPER
  echo "client scope quote-requests.trade created"
fi

desk_assistant="$(keycloak_admin get clients -r "${realm}" -q clientId=desk-assistant --fields id --format csv --noquotes)"
if [[ -z "${desk_assistant}" ]]; then
  desk_assistant="$(keycloak_admin create clients -r "${realm}" -s clientId=desk-assistant -s name="Desk assistant (model context clients)" \
    -s publicClient=true -s standardFlowEnabled=true -s directAccessGrantsEnabled=false -s implicitFlowEnabled=false \
    -s 'redirectUris=["http://127.0.0.1/*","http://localhost/*"]' -s 'attributes."pkce.code.challenge.method"=S256' -i)"
  echo "client desk-assistant created"
fi
keycloak_admin update "clients/${desk_assistant}/default-client-scopes/${model_context_scope_id}" -r "${realm}" >/dev/null

reconcile_service_client() {
  local client_id="$1" client_name="$2" client_secret="$3" service_client granted_scope granted_scope_id
  shift 3
  service_client="$(keycloak_admin get clients -r "${realm}" -q clientId="${client_id}" --fields id --format csv --noquotes)"
  if [[ -z "${service_client}" ]]; then
    service_client="$(keycloak_admin create clients -r "${realm}" -s clientId="${client_id}" -s name="${client_name}" \
      -s publicClient=false -s serviceAccountsEnabled=true -s standardFlowEnabled=false -s directAccessGrantsEnabled=false \
      -s implicitFlowEnabled=false -s "secret=${client_secret}" -i)"
    echo "client ${client_id} created"
  else
    keycloak_admin update "clients/${service_client}" -r "${realm}" -s "secret=${client_secret}" >/dev/null
  fi
  for granted_scope in "$@"; do
    granted_scope_id="$(keycloak_admin get client-scopes -r "${realm}" --fields id,name --format csv --noquotes | grep ",${granted_scope}$" | cut -d, -f1 || true)"
    if [[ -n "${granted_scope_id}" ]]; then
      keycloak_admin update "clients/${service_client}/default-client-scopes/${granted_scope_id}" -r "${realm}" >/dev/null
    fi
  done
}

if [[ -n "${MARKET_DATA_FEEDER_CLIENT_SECRET:-}" ]]; then
  reconcile_service_client market-data-feeder "Market data feeder" "${MARKET_DATA_FEEDER_CLIENT_SECRET}" instruments.read
fi

if [[ -n "${QUOTING_BACKTESTER_CLIENT_SECRET:-}" ]]; then
  reconcile_service_client quoting-backtester "Quoting backtester" "${QUOTING_BACKTESTER_CLIENT_SECRET}" \
    market-history.read request-history.read instruments.read pricing-parameters.read
fi

if [[ -n "${DESK_MODEL_CONTEXT_CLIENT_SECRET:-}" ]]; then
  reconcile_service_client desk-model-context "Desk model context" "${DESK_MODEL_CONTEXT_CLIENT_SECRET}" backtests.run
fi

if [[ -n "${CLIENT_SITE_CLIENT_SECRET:-}" ]]; then
  client_site_id="${CLIENT_SITE_CLIENT_ID:?}"
  client_site_origin="${CLIENT_SITE_ORIGIN:?}"
  client_site="$(keycloak_admin get clients -r "${realm}" -q clientId="${client_site_id}" --fields id --format csv --noquotes)"
  if [[ -z "${client_site}" ]]; then
    client_site="$(keycloak_admin create clients -r "${realm}" -s clientId="${client_site_id}" -s name="Client site" \
      -s publicClient=false -s standardFlowEnabled=true -s directAccessGrantsEnabled=false -s implicitFlowEnabled=false \
      -s serviceAccountsEnabled=false -i)"
    echo "client ${client_site_id} created"
  fi
  keycloak_admin update "clients/${client_site}" -r "${realm}" -s "secret=${CLIENT_SITE_CLIENT_SECRET}" \
    -s "redirectUris=[\"${client_site_origin}/signin-oidc\"]" -s "webOrigins=[\"${client_site_origin}\"]" \
    -s "attributes.\"post.logout.redirect.uris\"=${client_site_origin}/*" -s 'attributes."pkce.code.challenge.method"=S256' >/dev/null
  for default_scope in $(keycloak_admin get "clients/${gateway_client}/default-client-scopes" -r "${realm}" --fields id --format csv --noquotes); do
    keycloak_admin update "clients/${client_site}/default-client-scopes/${default_scope}" -r "${realm}" >/dev/null
  done
  for optional_scope in $(keycloak_admin get "clients/${gateway_client}/optional-client-scopes" -r "${realm}" --fields id,name --format csv --noquotes | grep -v -E ',(positions\.read|request-history\.read|trader-agent\.ask|market-news\.read|backtests\.run)$' | cut -d, -f1); do
    keycloak_admin update "clients/${client_site}/optional-client-scopes/${optional_scope}" -r "${realm}" >/dev/null
  done
fi

user_exists() {
  local username="$1"
  keycloak_admin get users -r "${realm}" -q exact=true -q username="${username}" --fields id --format csv --noquotes | grep -q .
}

if [[ "${DEVELOPMENT_ACCOUNTS:-false}" == "true" ]]; then
  if user_exists trader; then
    keycloak_admin add-roles -r "${realm}" --uusername trader --rolename client --rolename trader
  fi
  if ! user_exists client; then
    keycloak_admin create users -r "${realm}" -s username=client -s enabled=true -s emailVerified=true \
      -s email=client@pricing.local -s firstName=Option -s lastName=Client >/dev/null
    keycloak_admin set-password -r "${realm}" --username client --new-password client --temporary
    echo "development account client created"
  fi
  keycloak_admin add-roles -r "${realm}" --uusername client --rolename client
  if ! user_exists trader-webkit; then
    keycloak_admin create users -r "${realm}" -s username=trader-webkit -s enabled=true -s emailVerified=true \
      -s email=trader-webkit@pricing.local -s firstName=Webkit -s lastName=Trader >/dev/null
    keycloak_admin set-password -r "${realm}" --username trader-webkit --new-password trader-webkit
    echo "development account trader-webkit created"
  fi
  keycloak_admin add-roles -r "${realm}" --uusername trader-webkit --rolename client --rolename trader

  load_test_traders="${LOAD_TEST_TRADERS:-0}"
  if (( load_test_traders > 0 )); then
    load_traders=""
    for trader in $(seq 1 "${load_test_traders}"); do
      username="$(printf 'load-trader-%03d' "${trader}")"
      load_traders="${load_traders:+${load_traders},}{\"username\":\"${username}\",\"enabled\":true,\"emailVerified\":true,\"email\":\"${username}@pricing.local\",\"firstName\":\"Load\",\"lastName\":\"Trader ${trader}\",\"credentials\":[{\"type\":\"password\",\"value\":\"${username}\",\"temporary\":false}],\"realmRoles\":[\"client\",\"trader\"]}"
    done
    keycloak_admin create partialImport -r "${realm}" -f - >/dev/null <<<"{\"ifResourceExists\":\"SKIP\",\"users\":[${load_traders}]}"
    echo "${load_test_traders} load test traders reconciled"
  fi
fi

echo "desk roles reconciled in realm ${realm}"
