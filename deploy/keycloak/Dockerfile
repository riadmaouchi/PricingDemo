FROM docker.io/library/alpine:3.24 AS fixed-dependencies
RUN wget -q -O /guava.jar https://repo1.maven.org/maven2/com/google/guava/guava/33.7.2-jre/guava-33.7.2-jre.jar \
 && echo "b530942257fb935f8b2cfaa5f8eb5bd59c555fd8e8d01b8ce98912e077ea606c  /guava.jar" | sha256sum -c -

FROM quay.io/keycloak/keycloak:26.8.2 AS built-for-the-platform
COPY --from=fixed-dependencies --chown=1000:0 /guava.jar /opt/keycloak/lib/lib/main/com.google.guava.guava-33.6.0-jre.jar
ENV KC_DB=postgres \
    KC_HEALTH_ENABLED=true \
    KC_METRICS_ENABLED=true \
    KC_CACHE=ispn \
    KC_CACHE_STACK=kubernetes
RUN /opt/keycloak/bin/kc.sh build

FROM quay.io/keycloak/keycloak:26.8.2
COPY --from=built-for-the-platform /opt/keycloak/ /opt/keycloak/
COPY --chmod=0555 reconcile-desk-roles.sh /opt/keycloak/bin/reconcile-desk-roles.sh
ENTRYPOINT ["/opt/keycloak/bin/kc.sh"]
