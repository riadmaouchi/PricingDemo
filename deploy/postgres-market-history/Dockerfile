FROM ghcr.io/cloudnative-pg/postgresql:18.7-202612140810-standard-trixie@sha256:4c7059a6c3e560e40347075e8a929c6a62aa3ca87daa0b7d53129f90212de6d5 AS timescaledb-installed
USER root
RUN apt-get update \
 && apt-get install -y --no-install-recommends ca-certificates curl gnupg \
 && curl -fsSL --proto '=https' --tlsv1.2 --retry 5 --retry-all-errors --retry-max-time 300 -o /tmp/timescaledb.asc https://packagecloud.io/timescale/timescaledb/gpgkey \
 && echo "eb53bd3dc31e06fbf1ed769139f12b1fffaf1958a96c9b4f9727c19aada83321  /tmp/timescaledb.asc" | sha256sum -c - \
 && gpg --dearmor -o /usr/share/keyrings/timescaledb.gpg /tmp/timescaledb.asc \
 && echo "deb [signed-by=/usr/share/keyrings/timescaledb.gpg] https://packagecloud.io/timescale/timescaledb/debian/ trixie main" > /etc/apt/sources.list.d/timescaledb.list \
 && apt-get update \
 && apt-get install -y --no-install-recommends \
      timescaledb-2-loader-postgresql-18=2.32.2~debian13-1807 \
      timescaledb-2-postgresql-18=2.32.2~debian13-1807 \
 && apt-mark hold timescaledb-2-loader-postgresql-18 timescaledb-2-postgresql-18 \
 && apt-get upgrade -y --no-install-recommends \
 && apt-get purge -y curl gnupg \
 && apt-get autoremove -y \
 && rm -rf /var/lib/apt/lists/* /tmp/timescaledb.asc \
      /etc/ssl/private/ssl-cert-snakeoil.key /etc/ssl/certs/ssl-cert-snakeoil.pem

FROM ghcr.io/cloudnative-pg/postgresql:18.7-202612140810-standard-trixie@sha256:4c7059a6c3e560e40347075e8a929c6a62aa3ca87daa0b7d53129f90212de6d5 AS flattened
COPY --from=timescaledb-installed / /mnt/rootfs

FROM scratch
COPY --from=flattened /mnt/rootfs /
ENV PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin:/usr/lib/postgresql/18/bin
USER 26
CMD ["bash"]
