FROM docker.io/library/alpine:3.24@sha256:f59abe656b692d901e184be3445e084786602108599d2a51d229c0f5a48c71bf AS downloaded
ARG TARGETARCH
ARG PROFILER_VERSION=1.6.1
RUN apk add --no-cache curl \
 && case "${TARGETARCH}" in \
      arm64) architecture=aarch64; checksum=de0f1fc384f2af754bfb331ce4c0028ba92ec6a25ce98efba4aa9e2f81a012c4 ;; \
      amd64) architecture=x86_64; checksum=9efda5cf621511ff937a0f765fe8af0ea59ab8c47a227c8afcf25637779dd36f ;; \
      *) echo "no profiler for ${TARGETARCH}" >&2; exit 1 ;; \
    esac \
 && profiler_release="https://github.com/grafana/pyroscope-dotnet/releases/download/pyroscope-${PROFILER_VERSION}" \
 && curl -fsSL --proto '=https' --tlsv1.2 --retry 5 --retry-all-errors --retry-max-time 300 -o /profiler.tar.gz \
      "${profiler_release}/pyroscope.${PROFILER_VERSION}-glibc-${architecture}.tar.gz" \
 && echo "${checksum}  /profiler.tar.gz" | sha256sum -c - \
 && mkdir /profiler \
 && tar -xzf /profiler.tar.gz -C /profiler \
 && apk add --no-cache binutils >/dev/null \
 && strip --strip-debug /profiler/*.so \
 && chmod 0444 /profiler/*.so

FROM docker.io/library/busybox:1.37@sha256:5b0da975d434fb4475a57a353c505122dffbe8b066b7414a3a4391e20bc41028
COPY --from=downloaded /profiler/ /profiler/
USER 65532:65532
ENTRYPOINT ["cp", "-r", "/profiler/.", "/opt/profiler/"]
