{{- define "pricing-platform.containerResources" -}}
{{- $resources := deepCopy (default (dict) .resources) -}}
{{- $requests := deepCopy (default (dict) (get $resources "requests")) -}}
{{- $limits := deepCopy (default (dict) (get $resources "limits")) -}}
{{- if not (hasKey $requests "ephemeral-storage") }}{{- $_ := set $requests "ephemeral-storage" .root.Values.containerEphemeralStorage.request -}}{{- end }}
{{- if not (hasKey $limits "ephemeral-storage") }}{{- $_ := set $limits "ephemeral-storage" .root.Values.containerEphemeralStorage.limit -}}{{- end }}
{{- $_ := set $resources "requests" $requests -}}
{{- $_ := set $resources "limits" $limits -}}
{{- toYaml $resources -}}
{{- end }}
