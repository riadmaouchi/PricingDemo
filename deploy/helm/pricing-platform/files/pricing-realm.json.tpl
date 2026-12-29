{{- $appOrigin := include "pricing-platform.publicOrigin" . -}}
{{- $apiScopes := list (list "instruments.read" "instruments-api") (list "instruments.write" "instruments-api") (list "instruments.import" "instruments-api") (list "pricing-parameters.read" "pricing-parameters-api") (list "pricing-parameters.write" "pricing-parameters-api") (list "positions.read" "positions-api") (list "request-history.read" "request-history-api") (list "market-history.read" "market-history-recorder") (list "trader-agent.ask" "trader-agent-api") (list "market-news.read" "market-news-api") (list "token-ledger.read" "token-ledger-api") (list "token-ledger.move" "token-ledger-api") (list "backtests.run" "quoting-backtester") -}}
{
  "realm": {{ .Values.identity.realm | quote }},
  "enabled": true,
  "sslRequired": "external",
  "accessTokenLifespan": 300,
  "ssoSessionIdleTimeout": 28800,
  "revokeRefreshToken": true,
  "bruteForceProtected": true,
  "clientScopes": [
    {"name": "basic", "protocol": "openid-connect", "attributes": {"include.in.token.scope": "false"},
     "protocolMappers": [{"name": "sub", "protocol": "openid-connect", "protocolMapper": "oidc-sub-mapper", "config": {"access.token.claim": "true", "introspection.token.claim": "true"}}]},
    {"name": "profile", "protocol": "openid-connect", "attributes": {"include.in.token.scope": "true"},
     "protocolMappers": [
       {"name": "preferred_username", "protocol": "openid-connect", "protocolMapper": "oidc-usermodel-attribute-mapper", "config": {"user.attribute": "username", "claim.name": "preferred_username", "jsonType.label": "String", "id.token.claim": "true", "access.token.claim": "true", "userinfo.token.claim": "true"}},
       {"name": "full name", "protocol": "openid-connect", "protocolMapper": "oidc-full-name-mapper", "config": {"id.token.claim": "true", "access.token.claim": "true", "userinfo.token.claim": "true"}}]},
    {"name": "offline_access", "protocol": "openid-connect", "attributes": {"include.in.token.scope": "true"}}
    {{- range $scope := $apiScopes }},
    {"name": {{ index $scope 0 | quote }}, "protocol": "openid-connect", "attributes": {"include.in.token.scope": "true", "display.on.consent.screen": "false"},
     "protocolMappers": [{"name": "{{ index $scope 1 }}-audience", "protocol": "openid-connect", "protocolMapper": "oidc-audience-mapper", "config": {"included.custom.audience": {{ index $scope 1 | quote }}, "access.token.claim": "true", "introspection.token.claim": "true"}}]}
    {{- end }}
  ],
  "clients": [
    {"clientId": {{ .Values.identity.gatewayClientId | quote }}, "enabled": true, "publicClient": false,
     "secret": "${PRICING_GATEWAY_CLIENT_SECRET}",
     "standardFlowEnabled": true, "directAccessGrantsEnabled": false, "serviceAccountsEnabled": false, "implicitFlowEnabled": false, "fullScopeAllowed": false,
     "redirectUris": [{{ printf "%s/signin-oidc" $appOrigin | quote }}],
     "webOrigins": [{{ $appOrigin | quote }}],
     "attributes": {"pkce.code.challenge.method": "S256", "post.logout.redirect.uris": {{ printf "%s/*" $appOrigin | quote }}},
     "defaultClientScopes": ["basic", "profile"],
     "optionalClientScopes": ["offline_access"{{ range $scope := $apiScopes }}, {{ index $scope 0 | quote }}{{ end }}]},
    {"clientId": {{ .Values.identity.pricingEngineClientId | quote }}, "enabled": true, "publicClient": false,
     "secret": "${PRICING_ENGINE_CLIENT_SECRET}",
     "standardFlowEnabled": false, "directAccessGrantsEnabled": false, "serviceAccountsEnabled": true, "fullScopeAllowed": false,
     "defaultClientScopes": ["basic"],
     "optionalClientScopes": ["instruments.read", "pricing-parameters.read", "market-history.read", "market-news.read", "positions.read"]}
  ],
  "users": [
    {"username": "service-account-{{ .Values.identity.pricingEngineClientId }}", "enabled": true, "serviceAccountClientId": {{ .Values.identity.pricingEngineClientId | quote }}}
    {{- if .Values.identity.developmentTraderAccount }},
    {"username": "trader", "enabled": true, "emailVerified": true, "email": "trader@pricing.local", "firstName": "Option", "lastName": "Trader",
     "credentials": [{"type": "password", "value": "trader", "temporary": true}]}
    {{- end }}
  ]
}
