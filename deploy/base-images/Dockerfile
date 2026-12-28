FROM buildpack-deps:resolute-curl@sha256:67639ca52d052e9bae8cd9688295d33c11e9ce42c80d1058383da6efa3a70a3b AS chisel

ARG TARGETARCH
ARG UBUNTU_ARCHIVE_STATE

RUN apt-get update && apt-get install -y --no-install-recommends file && rm -rf /var/lib/apt/lists/*

RUN case "$TARGETARCH" in \
        amd64) \
            chisel_sha384='f8ba3f3d04165b50d91aae7eb3bcaca2a714f1877d2af005989617937cf2e375ab30d4a50b1308263e61a61ecb79de5c' ;; \
        arm64) \
            chisel_sha384='90d2f15242594a20d634a66ed7a2bee7586cfd83498f42b284ca2dcb6ccd29772230172604881e168b5fc12ffd8dda91' ;; \
        *) echo "unsupported architecture $TARGETARCH" >&2; exit 1 ;; \
    esac \
    && curl --proto '=https' --tlsv1.2 --retry 5 --retry-all-errors --retry-max-time 300 \
        --fail --show-error --location --output chisel.tar.gz \
        "https://github.com/canonical/chisel/releases/download/v1.5.0/chisel_v1.5.0_linux_${TARGETARCH}.tar.gz" \
    && echo "$chisel_sha384  chisel.tar.gz" | sha384sum -c - \
    && tar --gzip --extract --no-same-owner --file chisel.tar.gz --directory /usr/bin/ \
    && rm chisel.tar.gz \
    && curl --proto '=https' --tlsv1.2 --retry 5 --retry-all-errors --retry-max-time 300 \
        --fail --show-error --location --output /usr/bin/chisel-wrapper \
        https://raw.githubusercontent.com/canonical/rocks-toolbox/v1.2.1/chisel-wrapper \
    && chisel_wrapper_sha256='6186db1e6a9cfb157e3a256a1eff26ba144096b02d4249eba9ac5d6681a646b9' \
    && echo "$chisel_wrapper_sha256  /usr/bin/chisel-wrapper" | sha256sum -c - \
    && chmod 755 /usr/bin/chisel-wrapper

RUN groupadd --gid=1654 app \
    && useradd --no-log-init --uid=1654 --gid=1654 --shell /bin/false app \
    && install --directory --mode 0755 --owner 1654 --group 1654 /rootfs/home/app \
    && mkdir --parents /rootfs/etc \
    && grep '^\(root\|app\):' /etc/passwd > /rootfs/etc/passwd \
    && grep '^\(root\|app\):' /etc/group > /rootfs/etc/group

RUN echo "Ubuntu archive state: $UBUNTU_ARCHIVE_STATE" \
    && attempt=1 \
    && until rm -rf /chiselled \
        && mkdir --parents /chiselled/var/lib/dpkg \
        && chisel-wrapper --generate-dpkg-status /chiselled/var/lib/dpkg/status -- \
            --release ubuntu-26.04 --ignore=unstable --root /chiselled \
                base-files_base \
                base-files_chisel \
                base-files_release-info \
                ca-certificates_data \
                libc6_libs \
                libgcc-s1_libs \
                libssl3t64_libs \
                libstdc++6_libs; \
    do \
        if [ "$attempt" -ge 5 ]; then exit 1; fi; \
        echo "the Ubuntu archive did not answer attempt $attempt, asked again in $((attempt * 15)) s" >&2; \
        sleep "$((attempt * 15))"; \
        attempt=$((attempt + 1)); \
    done \
    && cp --archive /chiselled/. /rootfs/

FROM buildpack-deps:resolute-curl@sha256:67639ca52d052e9bae8cd9688295d33c11e9ce42c80d1058383da6efa3a70a3b AS aspnet-runtime

ARG TARGETARCH
ARG ASPNET_VERSION=11.0.1

RUN case "$TARGETARCH" in \
        amd64) dotnet_architecture=x64; \
            runtime_sha512='9c24e0a15f2bb54d8a487bce8240dc0e0fdba847037317e59fef4506863704dd01833b373521cbf823c5410371dda389afd83ce0a0a40e4a3d2e51d055be95a9' ;; \
        arm64) dotnet_architecture=arm64; \
            runtime_sha512='da8d78f25650adfc34fe34420f1a5995e5350288eb9b481199068b72f7d5d9f76df674b648ff1cb45711425d8cb8ae94cf4b101b9292710e947fd0839773f7de' ;; \
        *) echo "unsupported architecture $TARGETARCH" >&2; exit 1 ;; \
    esac \
    && runtime_archive="aspnetcore-runtime-composite-$ASPNET_VERSION-linux-$dotnet_architecture.tar.gz" \
    && curl --proto '=https' --tlsv1.2 --retry 5 --retry-all-errors --retry-max-time 300 \
        --fail --show-error --location --output aspnetcore-runtime.tar.gz \
        "https://builds.dotnet.microsoft.com/dotnet/aspnetcore/Runtime/$ASPNET_VERSION/$runtime_archive" \
    && echo "$runtime_sha512  aspnetcore-runtime.tar.gz" | sha512sum -c - \
    && mkdir --parents /usr/share/dotnet /dotnet-symlink \
    && tar --gzip --extract --no-same-owner --file aspnetcore-runtime.tar.gz --directory /usr/share/dotnet \
    && rm aspnetcore-runtime.tar.gz \
    && ln -s /usr/share/dotnet/dotnet /dotnet-symlink/dotnet

FROM scratch AS runtime-deps

COPY --from=chisel /rootfs /
COPY --from=chisel --chown=1654:1654 /rootfs/home/app /home/app

ENV APP_UID=1654 \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=true

USER 1654

FROM runtime-deps AS aspnet-composite

ARG ASPNET_VERSION=11.0.1

ENV DOTNET_VERSION=$ASPNET_VERSION \
    ASPNET_VERSION=$ASPNET_VERSION

COPY --from=aspnet-runtime /usr/share/dotnet /usr/share/dotnet
COPY --from=aspnet-runtime /dotnet-symlink /usr/bin

ENTRYPOINT ["/usr/bin/dotnet"]
CMD ["--info"]
