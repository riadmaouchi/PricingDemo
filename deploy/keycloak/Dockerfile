FROM docker.io/library/alpine:3.24 AS fixed-dependencies
RUN apk add --no-cache curl \
 && maven_artifact() { \
      artifact_path="$1"; \
      target_file="$2"; \
      for repository in https://maven-central.storage-download.googleapis.com/maven2 https://repo1.maven.org/maven2; do \
        curl -fsSL --proto '=https' --tlsv1.2 --retry 3 --retry-max-time 120 -o "$target_file" "$repository/$artifact_path" && return 0; \
      done; \
      return 1; \
    } \
 && maven_artifact com/google/guava/guava/33.7.2-jre/guava-33.7.2-jre.jar /guava.jar \
 && echo "b530942257fb935f8b2cfaa5f8eb5bd59c555fd8e8d01b8ce98912e077ea606c  /guava.jar" | sha256sum -c - \
 && maven_artifact org/mariadb/jdbc/mariadb-java-client/3.5.11/mariadb-java-client-3.5.11.jar /mariadb-java-client.jar \
 && echo "42604178b9e57ec08ee0035079961516f086e455d0141f0b22c6eff29fb2fff4  /mariadb-java-client.jar" | sha256sum -c -

FROM quay.io/keycloak/keycloak:26.8.2 AS built-for-the-platform
COPY --from=fixed-dependencies --chown=1000:0 /guava.jar /opt/keycloak/lib/lib/main/com.google.guava.guava-33.6.0-jre.jar
COPY --from=fixed-dependencies --chown=1000:0 /mariadb-java-client.jar /opt/keycloak/lib/lib/main/org.mariadb.jdbc.mariadb-java-client-3.5.10.jar
ENV KC_DB=postgres \
    KC_HEALTH_ENABLED=true \
    KC_METRICS_ENABLED=true \
    KC_CACHE=ispn \
    KC_CACHE_STACK=kubernetes
RUN /opt/keycloak/bin/kc.sh build

FROM registry.access.redhat.com/ubi9/ubi:9.7@sha256:e9a31af6530caffa3551f266c51a0d43b602e8f76a0dc12826dbeebceb487c92 AS operating-system-fixes
COPY --from=built-for-the-platform / /mnt/rootfs
RUN dnf upgrade -y --installroot /mnt/rootfs --releasever 9 --nodocs --setopt install_weak_deps=0 'glibc*' \
 && dnf clean all --installroot /mnt/rootfs \
 && rm -rf /mnt/rootfs/var/cache/dnf /mnt/rootfs/var/log/dnf* /mnt/rootfs/var/log/hawkey.log

FROM scratch
COPY --from=operating-system-fixes /mnt/rootfs /
COPY --chmod=0555 reconcile-desk-roles.sh /opt/keycloak/bin/reconcile-desk-roles.sh
ENV PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin \
    LANG=en_US.UTF-8 \
    KC_RUN_IN_CONTAINER=true
EXPOSE 8080 8443 9000
WORKDIR /
USER 1000
ENTRYPOINT ["/opt/keycloak/bin/kc.sh"]
