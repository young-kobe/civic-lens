# mcr.microsoft.com/dotnet/sdk:10.0.405
FROM mcr.microsoft.com/dotnet/sdk@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src
COPY global.json Directory.Build.props ./
COPY src ./src
RUN dotnet restore src/CivicLens.Host --locked-mode \
 && dotnet restore src/CivicLens.Collector --locked-mode \
 && dotnet restore src/CivicLens.PublicApi --locked-mode
ARG SOURCE_REVISION_ID
RUN test -n "$SOURCE_REVISION_ID" || (echo "SOURCE_REVISION_ID is required" >&2; exit 1)
RUN dotnet publish src/CivicLens.Host --no-restore -c Release -p:UseAppHost=false -p:SourceRevisionId=$SOURCE_REVISION_ID -o /out/host \
 && dotnet publish src/CivicLens.Collector --no-restore -c Release -p:UseAppHost=false -p:SourceRevisionId=$SOURCE_REVISION_ID -o /out/collector \
 && dotnet publish src/CivicLens.PublicApi --no-restore -c Release -p:UseAppHost=false -p:SourceRevisionId=$SOURCE_REVISION_ID -o /out/search

# mcr.microsoft.com/dotnet/aspnet:10.0.16
FROM mcr.microsoft.com/dotnet/aspnet@sha256:e4f02c02f087efd118ac2d279306df7ef2c686945dd9e42e53a5666564830cd7 AS runtime
# Fallback mirror: see docs/operations.md, Container images.
RUN sources=/etc/apt/sources.list.d/ubuntu.sources \
 && cp "$sources" /tmp/ubuntu.sources \
 && if ! apt-get update --error-on=any; then \
      echo "WARNING: Ubuntu archive update failed; using mirrors.ocf.berkeley.edu" >&2 \
      && sed -i -E 's#http://(ports|archive|security)\.ubuntu\.com/#https://mirrors.ocf.berkeley.edu/#' "$sources" \
      && apt-get update --error-on=any; \
    fi \
 && apt-get install --yes --no-install-recommends libgssapi-krb5-2 \
 && mv /tmp/ubuntu.sources "$sources" \
 && rm -rf /var/lib/apt/lists/*
RUN groupadd --gid 10001 civic-lens \
 && useradd --uid 10001 --gid 10001 --no-create-home --shell /usr/sbin/nologin civic-lens
LABEL org.opencontainers.image.source="https://github.com/young-kobe/civic-lens"
USER 10001:10001

FROM runtime AS host
COPY --from=build /out/host /app/host
COPY --from=build /out/collector /app/collector
WORKDIR /app/host
ENTRYPOINT ["dotnet", "CivicLens.Host.dll"]

FROM runtime AS search
COPY --from=build /out/search /app/search
WORKDIR /app/search
ENTRYPOINT ["dotnet", "CivicLens.PublicApi.dll"]
