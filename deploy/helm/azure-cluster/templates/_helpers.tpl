{{- define "azure-cluster.name" -}}
{{- $environment := required "environment is required" .Values.environment -}}
{{- $suffix := required "nameSuffix is required (AZURE_NAME_SUFFIX): Azure names are unique worldwide" .Values.nameSuffix -}}
{{- if not (regexMatch "^[a-z0-9]{3,6}$" $suffix) -}}
{{- fail "nameSuffix is 3 to 6 lower case letters or digits" -}}
{{- end -}}
{{- printf "pricing-%s-%s" (trunc 5 $environment) $suffix -}}
{{- end -}}

{{- define "azure-cluster.location" -}}
{{- required "location is required (AZURE_LOCATION)" .Values.location -}}
{{- end -}}

{{- define "azure-cluster.metadata" -}}
name: {{ .name }}
namespace: {{ .root.Release.Namespace }}
labels:
  app.kubernetes.io/name: {{ .name }}
  app.kubernetes.io/part-of: azure-cluster
  app.kubernetes.io/managed-by: {{ .root.Release.Service }}
annotations:
  serviceoperator.azure.com/credential-from: {{ .root.Values.credentialSecret }}
{{- if .keptWhenRemoved }}
  serviceoperator.azure.com/reconcile-policy: detach-on-delete
{{- end }}
{{- end -}}
