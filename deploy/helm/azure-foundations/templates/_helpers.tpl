{{- define "azure-foundations.name" -}}
{{- $environment := required "environment is required" .Values.environment -}}
{{- $suffix := required "nameSuffix is required (AZURE_NAME_SUFFIX): Azure names are unique worldwide" .Values.nameSuffix -}}
{{- if not (regexMatch "^[a-z0-9]{3,6}$" $suffix) -}}
{{- fail "nameSuffix is 3 to 6 lower case letters or digits" -}}
{{- end -}}
{{- printf "pricing-%s-%s" (trunc 5 $environment) $suffix -}}
{{- end -}}

{{- define "azure-foundations.storageAccount" -}}
{{ include "azure-foundations.name" . | replace "-" "" }}
{{- end -}}

{{- define "azure-foundations.auditStorageAccount" -}}
{{ include "azure-foundations.storageAccount" . }}audit
{{- end -}}

{{- define "azure-foundations.location" -}}
{{- required "location is required (AZURE_LOCATION)" .Values.location -}}
{{- end -}}

{{- define "azure-foundations.metadata" -}}
name: {{ .name }}
namespace: {{ .root.Release.Namespace }}
labels:
  app.kubernetes.io/name: {{ .name }}
  app.kubernetes.io/part-of: azure-foundations
  app.kubernetes.io/managed-by: {{ .root.Release.Service }}
{{- if .keptWhenRemoved }}
annotations:
  serviceoperator.azure.com/reconcile-policy: detach-on-delete
{{- end }}
{{- end -}}

{{- define "azure-foundations.resourceGroup" -}}
/subscriptions/{{ required "subscriptionId is required (AZURE_SUBSCRIPTION_ID)" .Values.subscriptionId }}/resourceGroups/{{ include "azure-foundations.name" . }}
{{- end -}}

{{- define "azure-foundations.virtualNetwork" -}}
{{ include "azure-foundations.resourceGroup" . }}/providers/Microsoft.Network/virtualNetworks/{{ include "azure-foundations.name" . }}
{{- end -}}
