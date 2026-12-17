{{- define "pulsemesh.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 59 | trimSuffix "-" -}}
{{- end -}}

{{- define "pulsemesh.fullname" -}}
{{- $name := include "pulsemesh.name" . -}}
{{- if contains $name .Release.Name -}}
{{- .Release.Name | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- printf "%s-%s" .Release.Name $name | trunc 63 | trimSuffix "-" -}}
{{- end -}}
{{- end -}}

{{- define "pulsemesh.apiName" -}}
{{- printf "%s-api" (include "pulsemesh.fullname" . | trunc 59 | trimSuffix "-") | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{- /*
Name of a component's objects. Call with (dict "root" $ "component" "web").
Gives the same result as pulsemesh.apiName for the api component.
*/ -}}
{{- define "pulsemesh.componentName" -}}
{{- $room := sub 62 (len .component) | int -}}
{{- printf "%s-%s" (include "pulsemesh.fullname" .root | trunc $room | trimSuffix "-") .component -}}
{{- end -}}

{{- define "pulsemesh.labels" -}}
app.kubernetes.io/name: {{ include "pulsemesh.fullname" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
{{- end -}}

{{- /* Labels on every pod of a component. */ -}}
{{- define "pulsemesh.podLabels" -}}
app.kubernetes.io/name: {{ include "pulsemesh.fullname" .root }}
app.kubernetes.io/instance: {{ .root.Release.Name }}
app.kubernetes.io/component: {{ .component }}
{{- end -}}

{{- /*
Selector of a component. The api selector of a release named "pulsemesh" has no
instance label because that release predates it and selectors are immutable.
*/ -}}
{{- define "pulsemesh.selectorLabels" -}}
app.kubernetes.io/name: {{ include "pulsemesh.fullname" .root }}
{{- if not (and (eq .component "api") (eq .root.Release.Name "pulsemesh")) }}
app.kubernetes.io/instance: {{ .root.Release.Name }}
{{- end }}
app.kubernetes.io/component: {{ .component }}
{{- end -}}

{{- define "pulsemesh.serviceAccountName" -}}
{{- if .root.Values.serviceAccount.create -}}
{{- include "pulsemesh.componentName" . -}}
{{- else -}}
default
{{- end -}}
{{- end -}}

{{- /* Call with (dict "root" $ "image" .Values.web.image). */ -}}
{{- define "pulsemesh.image" -}}
{{- with .root.Values.image.registry -}}{{ . }}/{{- end -}}
{{- .image.repository }}:{{ .root.Values.image.tag | default .image.tag -}}
{{- end -}}

{{- /* Pod-level fields shared by every component. Adds "user" to the dict. */ -}}
{{- define "pulsemesh.podSpec" -}}
serviceAccountName: {{ include "pulsemesh.serviceAccountName" . }}
automountServiceAccountToken: false
enableServiceLinks: false
{{- with .root.Values.imagePullSecrets }}
imagePullSecrets:
  {{- toYaml . | nindent 2 }}
{{- end }}
securityContext:
  runAsNonRoot: true
  runAsUser: {{ .user }}
  seccompProfile:
    type: RuntimeDefault
topologySpreadConstraints:
  - maxSkew: 1
    topologyKey: kubernetes.io/hostname
    whenUnsatisfiable: ScheduleAnyway
    labelSelector:
      matchLabels:
        {{- include "pulsemesh.podLabels" . | nindent 8 }}
{{- end -}}

{{- define "pulsemesh.containerSecurityContext" -}}
allowPrivilegeEscalation: false
readOnlyRootFilesystem: true
capabilities:
  drop: ["ALL"]
{{- end -}}

{{- /*
A pod keeps receiving traffic for a moment after it is told to stop, until every
node has dropped it from the Service. Waiting first avoids failed requests.
*/ -}}
{{- define "pulsemesh.drainLifecycle" -}}
preStop:
  sleep:
    seconds: 5
{{- end -}}

{{- /* Never drop below the desired replica count during a rollout. */ -}}
{{- define "pulsemesh.rolloutStrategy" -}}
type: RollingUpdate
rollingUpdate:
  maxUnavailable: 0
  maxSurge: 1
{{- end -}}

{{- define "pulsemesh.kafkaSecretName" -}}
{{- .Values.kafka.existingSecret | default .Values.api.existingSecret -}}
{{- end -}}
