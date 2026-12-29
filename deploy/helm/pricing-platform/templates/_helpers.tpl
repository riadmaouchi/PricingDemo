{{- define "pricing-platform.labels" -}}
app.kubernetes.io/part-of: pricing-platform
app.kubernetes.io/managed-by: {{ .Release.Service }}
helm.sh/chart: {{ .Chart.Name }}-{{ .Chart.Version }}
{{- end }}

{{- define "pricing-platform.selector" -}}
app.kubernetes.io/name: {{ .name }}
app.kubernetes.io/instance: {{ .release }}
{{- end }}

{{- define "pricing-platform.profiled" -}}
{{- if and .root.Values.profiling.enabled (not .service.staticSite) (not .service.nativeAot) }}true{{- end }}
{{- end }}

{{- define "pricing-platform.profilerEnvironment" -}}
- name: CORECLR_ENABLE_PROFILING
  value: "1"
- name: CORECLR_PROFILER
  value: "{BD1A650D-AC5D-4896-B64F-D6FA25D6B26A}"
- name: CORECLR_PROFILER_PATH
  value: /opt/profiler/Pyroscope.Profiler.Native.so
- name: LD_PRELOAD
  value: /opt/profiler/Pyroscope.Linux.ApiWrapper.x64.so
- name: PYROSCOPE_PROFILING_ENABLED
  value: "1"
- name: PYROSCOPE_APPLICATION_NAME
  value: {{ .service.name | quote }}
- name: PYROSCOPE_SERVER_ADDRESS
  value: {{ .root.Values.profiling.serverAddress | quote }}
- name: PYROSCOPE_LABELS
  value: {{ printf "service_namespace:%s,release:%s" .root.Release.Namespace .root.Release.Name | quote }}
- name: PYROSCOPE_PROFILING_LOG_DIR
  value: /tmp/pyroscope
- name: PYROSCOPE_PROFILING_ALLOCATION_ENABLED
  value: {{ .root.Values.profiling.allocations | quote }}
- name: PYROSCOPE_PROFILING_LOCK_ENABLED
  value: {{ .root.Values.profiling.lockContention | quote }}
- name: PYROSCOPE_PROFILING_EXCEPTION_ENABLED
  value: {{ .root.Values.profiling.exceptions | quote }}
- name: PYROSCOPE_PROFILING_WALLTIME_ENABLED
  value: {{ .root.Values.profiling.wallTime | quote }}
- name: PYROSCOPE_PROFILING_HEAP_ENABLED
  value: {{ .root.Values.profiling.liveHeap | quote }}
{{- end }}

{{- define "pricing-platform.image" -}}
{{ .root.Values.image.registry }}/{{ .service.repository }}:{{ .service.imageTag | default .root.Values.image.tag | default .root.Chart.AppVersion }}
{{- end }}

{{- define "pricing-platform.messagingEnvironment" -}}
{{- $root := .root }}
{{- $client := .client }}
{{- $ownsItsSecret := has $client $root.Values.messaging.natsAuthentication.clientsWithTheirOwnSecret }}
{{- $authenticated := and (eq $root.Values.messaging.transport "Nats") $root.Values.brokers.nats (not $root.Values.messaging.natsUrl) $root.Values.messaging.natsAuthentication.enabled (or $ownsItsSecret (has $client $root.Values.messaging.natsAuthentication.clients)) }}
- name: Messaging__Transport
  value: {{ $root.Values.messaging.transport | quote }}
{{- if eq $root.Values.messaging.transport "EventHubs" }}
- name: ConnectionStrings__messaging
  valueFrom:
    secretKeyRef:
      name: {{ required "messaging.eventHubs.connectionStringSecret names the Secret holding the Event Hubs connection string" $root.Values.messaging.eventHubs.connectionStringSecret }}
      key: {{ $root.Values.messaging.eventHubs.connectionStringKey }}
{{- with $root.Values.messaging.eventHubs.kafkaEndpoint }}
- name: Messaging__EventHubs__KafkaEndpoint
  value: {{ . | quote }}
{{- end }}
{{- else if eq $root.Values.messaging.transport "RabbitMq" }}
- name: ConnectionStrings__messaging
  valueFrom:
    secretKeyRef:
      name: {{ required "messaging.rabbitMq.connectionStringSecret names the Secret holding the RabbitMQ connection string" $root.Values.messaging.rabbitMq.connectionStringSecret }}
      key: {{ $root.Values.messaging.rabbitMq.connectionStringKey }}
- name: Messaging__RabbitMq__QueueReplicas
  value: {{ $root.Values.messaging.streamReplicas | quote }}
{{- else if $authenticated }}
- name: MESSAGING_PASSWORD
  valueFrom:
    secretKeyRef:
      name: {{ $root.Values.messaging.natsAuthentication.credentialsSecret }}{{ if $ownsItsSecret }}-{{ $client }}{{ end }}
      key: {{ $client }}
- name: ConnectionStrings__messaging
  value: {{ printf "nats://%s:$(MESSAGING_PASSWORD)@%s-nats:4222" $client $root.Release.Name | quote }}
{{- else }}
- name: ConnectionStrings__messaging
  value: {{ ternary ($root.Values.messaging.natsUrl | default (printf "nats://%s-nats:4222" $root.Release.Name)) ($root.Values.messaging.redpandaBootstrapServers | default (printf "%s-redpanda:9093" $root.Release.Name)) (eq $root.Values.messaging.transport "Nats") | quote }}
{{- end }}
- name: Messaging__Nats__StreamReplicas
  value: {{ $root.Values.messaging.streamReplicas | quote }}
- name: Messaging__Redpanda__ReplicationFactor
  value: {{ $root.Values.messaging.streamReplicas | quote }}
{{- end }}

{{- define "pricing-platform.traderAgentCredentialsSecret" -}}
{{- .Values.traderAgent.credentialsSecret | default (printf "%s-trader-agent-foundry" .Release.Name) }}
{{- end }}

{{- define "pricing-platform.traderAgentEnvironment" -}}
{{- $agent := .Values.traderAgent }}
- name: TraderAgent__Enabled
  value: "true"
{{- if $agent.simulatesTheModel }}
- name: TraderAgent__SimulatesTheModel
  value: "true"
{{- else }}
- name: TraderAgent__FoundryResource
  value: {{ required "traderAgent.foundryResource names the Microsoft Foundry resource the assistant asks" $agent.foundryResource | quote }}
{{- if not $agent.azureClientId }}
- name: TraderAgent__FoundryApiKey
  valueFrom:
    secretKeyRef:
      name: {{ include "pricing-platform.traderAgentCredentialsSecret" . }}
      key: api-key
{{- end }}
{{- end }}
- name: TraderAgent__Model
  value: {{ $agent.model | quote }}
- name: TraderAgent__RefusalFallbackModel
  value: {{ $agent.refusalFallbackModel | quote }}
- name: TraderAgent__DailyTokensPerTrader
  value: {{ $agent.dailyTokensPerTrader | int64 | quote }}
{{- if $agent.watchesTheDesk }}
- name: TraderAgent__WatchesTheDesk
  value: "true"
{{- range $position, $underlying := $agent.watchedUnderlyings }}
- name: TraderAgent__WatchedUnderlyings__{{ $position }}
  value: {{ $underlying | quote }}
{{- end }}
{{- end }}
{{- range $action, $setting := $agent.actions }}
- name: TraderAgent__Actions__{{ $action }}__Autonomy
  value: {{ $setting.autonomy | quote }}
{{- if hasKey $setting "bound" }}
- name: TraderAgent__Actions__{{ $action }}__Bound
  value: {{ $setting.bound | quote }}
{{- end }}
{{- end }}
{{- end }}

{{- define "pricing-platform.fredKeySecret" -}}
{{- .Values.marketNews.fredKeySecret | default (printf "%s-market-news-fred" .Release.Name) }}
{{- end }}

{{- define "pricing-platform.marketNewsEnvironment" -}}
- name: MarketNews__FredApiKey
  valueFrom:
    secretKeyRef:
      name: {{ include "pricing-platform.fredKeySecret" . }}
      key: api-key
      optional: true
{{- end }}

{{- define "pricing-platform.orleansClusteringEnvironment" -}}
- name: Orleans__ClusterId
  value: {{ .Release.Name }}-pricing
- name: Orleans__ServiceId
  value: pricing-engine
- name: Orleans__Clustering__ProviderType
  value: Redis
- name: Orleans__Clustering__ServiceKey
  value: orleans-clustering
{{ include "pricing-platform.redisConnection" (dict "root" . "connection" "orleans-clustering" "store" "orleans-membership" "secret" .Values.orleansMembership.connectionSecret) }}
{{- end }}

{{- define "pricing-platform.orleansEnvironment" -}}
{{ include "pricing-platform.orleansClusteringEnvironment" . }}
{{ include "pricing-platform.redisConnection" (dict "root" . "connection" "desk-state" "store" "desk-state" "secret" .Values.deskState.connectionSecret) }}
{{- end }}

{{- define "pricing-platform.redisConnection" -}}
- name: ConnectionStrings__{{ .connection }}
{{- if .secret }}
  valueFrom:
    secretKeyRef:
      name: {{ .secret }}
      key: connection-string
{{- else }}
  value: {{ .root.Release.Name }}-{{ .store }}:6379
{{- end }}
{{- end }}

{{- define "pricing-platform.identityHost" -}}
identity.{{ .Values.publicHost }}
{{- end }}

{{- define "pricing-platform.clientSiteHost" -}}
client.{{ .Values.publicHost }}
{{- end }}

{{- define "pricing-platform.explorationHost" -}}
explore.{{ .Values.publicHost }}
{{- end }}

{{- define "pricing-platform.explorationServed" -}}
{{- if and .Values.exploration.enabled (include "pricing-platform.serviceEnabled" .Values.services.web) }}true{{ end -}}
{{- end }}

{{- define "pricing-platform.clientSiteOrigin" -}}
https://{{ include "pricing-platform.clientSiteHost" . }}{{ include "pricing-platform.portSuffix" . }}
{{- end }}

{{- define "pricing-platform.portSuffix" -}}
{{- if ne (int .Values.publicHttpsPort) 443 -}}:{{ .Values.publicHttpsPort }}{{- end -}}
{{- end }}

{{- define "pricing-platform.publicOrigin" -}}
https://{{ .Values.publicHost }}{{ include "pricing-platform.portSuffix" . }}
{{- end }}

{{- define "pricing-platform.identityOrigin" -}}
https://{{ include "pricing-platform.identityHost" . }}{{ include "pricing-platform.portSuffix" . }}
{{- end }}

{{- define "pricing-platform.publicAuthority" -}}
{{- if .Values.identity.deployKeycloak -}}
{{ include "pricing-platform.identityOrigin" . }}/realms/{{ .Values.identity.realm }}
{{- else if .Values.identity.entra.enabled -}}
https://login.microsoftonline.com/{{ include "pricing-platform.entraSetting" (dict "root" $ "directory" "desk" "setting" "tenantId") }}/v2.0
{{- else -}}
{{ .Values.identity.externalAuthority }}
{{- end }}
{{- end }}

{{- define "pricing-platform.internalAuthority" -}}
{{- if .Values.identity.deployKeycloak -}}
http://{{ .Release.Name }}-keycloak:8080/realms/{{ .Values.identity.realm }}
{{- else if .Values.identity.entra.enabled -}}
https://login.microsoftonline.com/{{ include "pricing-platform.entraSetting" (dict "root" $ "directory" "desk" "setting" "tenantId") }}/v2.0
{{- else -}}
{{ .Values.identity.externalAuthority }}
{{- end }}
{{- end }}

{{- define "pricing-platform.entraSetting" -}}
{{- required (printf "identity.entra.%s.%s is required to sign in with Entra ID" .directory .setting) (get (get .root.Values.identity.entra .directory) .setting) -}}
{{- end }}

{{- define "pricing-platform.clientDirectoryAuthority" -}}
https://{{ include "pricing-platform.entraSetting" (dict "root" . "directory" "clients" "setting" "tenantName") }}.ciamlogin.com/{{ include "pricing-platform.entraSetting" (dict "root" . "directory" "clients" "setting" "tenantId") }}/v2.0
{{- end }}

{{- define "pricing-platform.serviceTokenEndpoint" -}}
{{- if .Values.identity.entra.enabled -}}
https://login.microsoftonline.com/{{ include "pricing-platform.entraSetting" (dict "root" . "directory" "desk" "setting" "tenantId") }}/oauth2/v2.0/token
{{- else -}}
{{ include "pricing-platform.internalAuthority" . }}/protocol/openid-connect/token
{{- end }}
{{- end }}

{{- define "pricing-platform.oidcClientsSecretName" -}}
{{ .Release.Name }}-oidc-clients
{{- end }}

{{- define "pricing-platform.databaseSecretName" -}}
{{- $override := get .root.Values.postgres .secretKey -}}
{{- if $override -}}
{{ $override }}
{{- else if eq .purpose "migration" -}}
{{ .root.Release.Name }}-{{ .database }}-db-app
{{- else -}}
{{ .root.Release.Name }}-{{ .database }}-db-runtime
{{- end }}
{{- end }}


{{- define "pricing-platform.serviceEnabled" -}}
{{- if ne (toString .enabled) "false" }}true{{ end }}
{{- end }}

{{- define "pricing-platform.databases" -}}
{{- $databases := list }}
{{- if include "pricing-platform.serviceEnabled" .Values.services.instrumentsApi }}{{ $databases = append $databases "instruments" }}{{ end }}
{{- if include "pricing-platform.serviceEnabled" .Values.services.pricingParametersApi }}{{ $databases = append $databases "pricing-parameters" }}{{ end }}
{{- if include "pricing-platform.serviceEnabled" .Values.services.positionsApi }}{{ $databases = append $databases "positions" }}{{ end }}
{{- if include "pricing-platform.serviceEnabled" .Values.services.requestHistoryApi }}{{ $databases = append $databases "request-history" }}{{ end }}
{{- if include "pricing-platform.serviceEnabled" .Values.services.marketNewsApi }}{{ $databases = append $databases "market-news" }}{{ end }}
{{- if include "pricing-platform.serviceEnabled" .Values.services.tokenLedgerApi }}{{ $databases = append $databases "token-ledger" }}{{ end }}
{{- if include "pricing-platform.serviceEnabled" .Values.services.marketHistoryRecorder }}{{ $databases = append $databases "market-history" }}{{ end }}
{{- toJson $databases }}
{{- end }}

{{- define "pricing-platform.managedDatabases" -}}
{{- $managed := list }}
{{- if .Values.postgres.managedServer.host }}
{{- range $database := include "pricing-platform.databases" . | fromJsonArray }}
{{- if has $database $.Values.postgres.managedServer.databases }}{{ $managed = append $managed $database }}{{ end }}
{{- end }}
{{- end }}
{{- toJson $managed }}
{{- end }}

{{- define "pricing-platform.clusterDatabases" -}}
{{- $managed := include "pricing-platform.managedDatabases" . | fromJsonArray }}
{{- $databases := list }}
{{- range $database := include "pricing-platform.databases" . | fromJsonArray }}
{{- if not (has $database $managed) }}{{ $databases = append $databases $database }}{{ end }}
{{- end }}
{{- toJson $databases }}
{{- end }}

{{- define "pricing-platform.backedUpDatabases" -}}
{{- $databases := include "pricing-platform.clusterDatabases" . | fromJsonArray }}
{{- if .Values.identity.deployKeycloak }}{{ $databases = append $databases "keycloak" }}{{ end }}
{{- toJson $databases }}
{{- end }}

{{- define "pricing-platform.databaseArchive" -}}
{{- $postgres := .root.Values.postgres }}
{{- if and $postgres.recovery.fromBackup $postgres.backup.enabled (eq $postgres.backup.archiveSuffix $postgres.recovery.fromArchiveSuffix) }}
{{- fail "postgres.backup.archiveSuffix must change when databases are restored: a restored database never archives over the backups it comes from (for example -restored-2027-01-15)" }}
{{- end }}
{{- if $postgres.backup.enabled -}}
plugins:
  - name: barman-cloud.cloudnative-pg.io
    isWALArchiver: true
    parameters:
      barmanObjectName: {{ .root.Release.Name }}-{{ .database }}-db-backups
      serverName: {{ .root.Release.Name }}-{{ .database }}-db{{ $postgres.backup.archiveSuffix }}
{{- end }}
{{- end }}

{{- define "pricing-platform.databaseRecovery" -}}
bootstrap:
  recovery:
    source: {{ .database }}-db-backup
    database: {{ .owner }}
    owner: {{ .owner }}
externalClusters:
  - name: {{ .database }}-db-backup
    plugin:
      name: barman-cloud.cloudnative-pg.io
      parameters:
        barmanObjectName: {{ .root.Release.Name }}-{{ .database }}-db-backups
        serverName: {{ .root.Release.Name }}-{{ .database }}-db{{ .root.Values.postgres.recovery.fromArchiveSuffix }}
{{- end }}

{{- define "pricing-platform.isStatefulSet" -}}
{{- if not (empty (and .service.sharing .service.sharing.enabled)) }}true{{- end }}
{{- end }}

{{- define "pricing-platform.progressivelyDelivered" -}}
{{- if and .root.Values.progressiveDelivery.enabled (not (include "pricing-platform.isStatefulSet" .)) (not .service.staticSite) (ne (toString .service.canary) "false") }}true{{- end }}
{{- end }}

{{- define "pricing-platform.scaledWorkload" -}}
{{- if include "pricing-platform.progressivelyDelivered" . }}
apiVersion: argoproj.io/v1alpha1
kind: Rollout
{{- else }}
apiVersion: apps/v1
kind: {{ ternary "StatefulSet" "Deployment" (not (empty (include "pricing-platform.isStatefulSet" .))) }}
{{- end }}
name: {{ .service.name }}
{{- end }}

{{- define "pricing-platform.scalingBehavior" -}}
scaleUp:
  stabilizationWindowSeconds: 60
  policies:
    - type: Pods
      value: 2
      periodSeconds: 60
scaleDown:
  stabilizationWindowSeconds: {{ default 300 .autoscaling.scaleDownStabilizationSeconds }}
  policies:
    - type: Pods
      value: 1
      periodSeconds: 120
{{- end }}

{{- define "pricing-platform.canaryAnalysed" -}}
{{- if and .Values.progressiveDelivery.enabled .Values.progressiveDelivery.analysis.enabled .Values.observability.enabled }}true{{- end }}
{{- end }}

{{- define "pricing-platform.configurationOf" -}}
{{- $configuration := deepCopy (.service.configuration | default dict) }}
{{- if .root.Values.market.simulated }}
{{- if eq .key "instrumentsApi" }}
{{- $configuration = mergeOverwrite $configuration (dict "Catalogs" (dict "Simulated" (dict "Enabled" true))) }}
{{- else if eq .key "pricingParametersApi" }}
{{- $configuration = mergeOverwrite $configuration (dict "MarketSources" (dict "Simulated" (dict "Enabled" true))) }}
{{- else if eq .key "marketDataFeeder" }}
{{- $marketData := $configuration.MarketData | default dict }}
{{- $_ := set $marketData "Sources" (list "Simulated") }}
{{- $_ := set $marketData "Symbols" (list "BTC" "ETH" "SPX") }}
{{- $_ := set $configuration "MarketData" $marketData }}
{{- end }}
{{- end }}
{{- if eq .key "quotingSilo" }}
{{- $configuration = mergeOverwrite (deepCopy (.root.Values.services.pricingSilo.configuration | default dict)) $configuration }}
{{- end }}
{{- if and (has .key (list "pricingSilo" "quotingSilo")) (include "pricing-platform.serviceEnabled" .root.Values.services.quotingSilo) }}
{{- $configuration = mergeOverwrite $configuration (dict "Silo" (dict "Role" (ternary "Quoting" "Pricing" (eq .key "quotingSilo")))) }}
{{- end }}
{{- if has .key (list "pricingSilo" "quotingSilo") }}
{{- $configuration = mergeOverwrite $configuration (dict "Quoting" (dict "RequestMemory" .root.Values.quoting.requestMemory "TraderAbsenceTimeout" .root.Values.quoting.traderAbsenceTimeout "TraderAbsenceWarning" .root.Values.quoting.traderAbsenceWarning "HedgeOrderBooks" (dict "Enabled" (and .root.Values.quoting.hedgesOnOrderBooks (not .root.Values.market.simulated)) "Simulated" (and .root.Values.quoting.hedgesOnOrderBooks .root.Values.market.simulated) "RefusingVenue" .root.Values.quoting.simulatedVenueRefusingOrders))) }}
{{- end }}
{{- toJson $configuration }}
{{- end }}

{{- define "pricing-platform.serviceIdentitySecret" -}}
apiVersion: generators.external-secrets.io/v1alpha1
kind: Password
metadata:
  name: {{ .root.Release.Name }}-{{ .service }}-identity
  namespace: {{ .root.Release.Namespace }}
  labels:
    {{- include "pricing-platform.labels" .root | nindent 4 }}
  annotations:
    argocd.argoproj.io/sync-wave: "-1"
spec:
  length: 40
  digits: 10
  symbols: 0
  noUpper: false
  allowRepeat: true
---
apiVersion: external-secrets.io/v1
kind: ExternalSecret
metadata:
  name: {{ .root.Release.Name }}-{{ .service }}-identity
  namespace: {{ .root.Release.Namespace }}
  labels:
    {{- include "pricing-platform.labels" .root | nindent 4 }}
  annotations:
    argocd.argoproj.io/sync-wave: "-1"
spec:
  refreshPolicy: CreatedOnce
  target:
    name: {{ .root.Release.Name }}-{{ .service }}-identity
    creationPolicy: Owner
    template:
      data:
        client-secret: "{{ "{{ .password }}" }}"
  dataFrom:
    - sourceRef:
        generatorRef:
          apiVersion: generators.external-secrets.io/v1alpha1
          kind: Password
          name: {{ .root.Release.Name }}-{{ .service }}-identity
{{- end }}

{{- define "pricing-platform.serviceAuthentication" -}}
{{- $entra := .root.Values.identity.entra }}
- name: ServiceAuthentication__TokenEndpoint
  value: {{ include "pricing-platform.serviceTokenEndpoint" .root | quote }}
{{- if $entra.enabled }}
- name: ServiceAuthentication__Scope
  value: {{ printf "api://%s/.default" (include "pricing-platform.entraSetting" (dict "root" .root "directory" "desk" "setting" "applicationId")) | quote }}
{{- end }}
- name: ServiceAuthentication__ClientId
  value: {{ ternary (get $entra .application).applicationId .service $entra.enabled | quote }}
- name: ServiceAuthentication__ClientSecret
  valueFrom:
    secretKeyRef:
      name: {{ .root.Release.Name }}-{{ .service }}-identity
      key: client-secret
{{- end }}

{{- define "pricing-platform.ledgerSettlesExpiries" -}}
{{- if and (include "pricing-platform.serviceEnabled" .Values.services.tokenLedgerApi) (include "pricing-platform.serviceEnabled" .Values.services.positionsApi) }}true{{- end }}
{{- end }}

{{- define "pricing-platform.backtesterRuns" -}}
{{- if include "pricing-platform.serviceEnabled" .Values.services.quotingBacktester }}true{{- end }}
{{- end }}

{{- define "pricing-platform.meshTunnelPort" -}}
{{- if .Values.serviceMesh.enabled -}}
- port: {{ .Values.serviceMesh.tunnelPort }}
{{- end -}}
{{- end -}}
