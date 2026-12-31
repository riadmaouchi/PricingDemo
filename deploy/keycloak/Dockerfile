FROM docker.io/library/alpine:3.24@sha256:f59abe656b692d901e184be3445e084786602108599d2a51d229c0f5a48c71bf AS fixed-dependencies
RUN apk add --no-cache curl \
 && maven_artifact() { \
      artifact_path="$1"; \
      target_file="$2"; \
      for repository in https://maven-central.storage-download.googleapis.com/maven2 https://repo1.maven.org/maven2; do \
        curl -fsSL --proto '=https' --tlsv1.2 --retry 3 --retry-all-errors --retry-max-time 120 -o "$target_file" "$repository/$artifact_path" && return 0; \
      done; \
      return 1; \
    } \
 && maven_artifact io/opentelemetry/opentelemetry-api/1.67.0/opentelemetry-api-1.67.0.jar /opentelemetry-api.jar \
 && echo "538d1dff2f9a37aecbc0ef98fd17273a3affb058e734e6763a3a07a38a5fdc59  /opentelemetry-api.jar" | sha256sum -c - \
 && maven_artifact io/opentelemetry/opentelemetry-context/1.67.0/opentelemetry-context-1.67.0.jar /opentelemetry-context.jar \
 && echo "40fb813fb5e27ec2691daa29c81b572b5b1541ef9b41e62490c3ee3e6407c55e  /opentelemetry-context.jar" | sha256sum -c -

FROM quay.io/keycloak/keycloak:26.8.3@sha256:d4b6ba7b426d96b94d4b47d631d6eaa435c86a4857785491522aec92c51bc222 AS built-for-the-platform
COPY --from=fixed-dependencies --chown=1000:0 /opentelemetry-api.jar /opt/keycloak/lib/lib/main/io.opentelemetry.opentelemetry-api-1.62.0.jar
COPY --from=fixed-dependencies --chown=1000:0 /opentelemetry-context.jar /opt/keycloak/lib/lib/main/io.opentelemetry.opentelemetry-context-1.62.0.jar
ENV KC_DB=postgres \
    KC_HEALTH_ENABLED=true \
    KC_METRICS_ENABLED=true \
    KC_CACHE=ispn \
    KC_CACHE_STACK=kubernetes
RUN /opt/keycloak/bin/kc.sh build

FROM registry.access.redhat.com/ubi9/ubi:9.7@sha256:e9a31af6530caffa3551f266c51a0d43b602e8f76a0dc12826dbeebceb487c92 AS operating-system-fixes
COPY --from=built-for-the-platform / /mnt/rootfs
RUN dnf upgrade -y --installroot /mnt/rootfs --releasever 9 --nodocs --setopt install_weak_deps=0 'glibc*' sqlite-libs 'nss*' nspr \
 && dnf clean all --installroot /mnt/rootfs \
 && rm -rf /mnt/rootfs/var/cache/dnf /mnt/rootfs/var/log/dnf* /mnt/rootfs/var/log/hawkey.log

FROM scratch
COPY --from=operating-system-fixes /mnt/rootfs /
ENV PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin \
    LANG=en_US.UTF-8 \
    KC_RUN_IN_CONTAINER=true
EXPOSE 8080 8443 9000
WORKDIR /
USER 1000
ENTRYPOINT ["/opt/keycloak/bin/kc.sh"]
