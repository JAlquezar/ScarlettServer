# The engine of the scripts. An old system and its libraries inside, so that the same file also works in other Linux.
FROM ubuntu:22.04 AS native
RUN apt-get update \
    && apt-get install -y --no-install-recommends build-essential ca-certificates curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /native
COPY native/ScarlettScript/ .
RUN LDFLAGS="-static-libstdc++ -static-libgcc" bash build_script.sh

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV ScarlettFramework=net10.0

COPY Directory.Build.props ./
COPY src/ScarlettServer.Core/ScarlettServer.Core.csproj src/ScarlettServer.Core/
COPY src/ScarlettServer.Headless/ScarlettServer.Headless.csproj src/ScarlettServer.Headless/
RUN dotnet restore src/ScarlettServer.Headless/ScarlettServer.Headless.csproj

# These folders go inside of the program: without them it does not compile, or it comes out without the bazaar and the templates.
COPY bazaar/ bazaar/
COPY docs/ docs/
COPY locales/ locales/
COPY templates/ templates/
COPY tools/ tools/
COPY src/ src/
RUN dotnet publish src/ScarlettServer.Headless/ScarlettServer.Headless.csproj -c Release -o /app/publish --no-restore --nologo
COPY --from=native /native/out/libscarlett_script.so /app/publish/
COPY LICENSE NOTICE.md /app/publish/

# For a Linux without Docker and without .NET: docker build --target package -o dist/linux-x64 .
FROM build AS package-build
RUN dotnet publish src/ScarlettServer.Headless/ScarlettServer.Headless.csproj -c Release -r linux-x64 --self-contained true --nologo -o /package \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false
COPY --from=native /native/out/libscarlett_script.so /package/
COPY LICENSE NOTICE.md README.md deploy/scarlett-server.service /package/
COPY resources/scarlett-demo/ /package/resources/scarlett-demo/

FROM scratch AS package
COPY --from=package-build /package/ /

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl libsqlite3-0 tzdata \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd --gid 10001 scarlett \
    && useradd --uid 10001 --gid 10001 --create-home --shell /sbin/nologin scarlett

WORKDIR /app
# The program belongs to root: the server, and the scripts that run inside of it, can only write in /data.
COPY --from=build /app/publish .
COPY --chown=10001:10001 resources/scarlett-demo/ /data/resources/scarlett-demo/
RUN chown 10001:10001 /data /data/resources

USER 10001:10001
VOLUME ["/data"]

# Docker opens it again when it ends, so /restart only has to end it. Without the diagnostics it also works with a read-only disk.
ENV SCARLETT_CONFIG=/data/server-config.json \
    SCARLETT_HTTP_PORT=27020 \
    SCARLETT_UDP_PORT=27019 \
    SCARLETT_SUPERVISED=1 \
    DOTNET_EnableDiagnostics=0

EXPOSE 27020/tcp
EXPOSE 27019/udp

HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --start-interval=2s --retries=3 \
    CMD curl -fsS "http://127.0.0.1:${SCARLETT_HTTP_PORT}/api/info" >/dev/null || exit 1

ENTRYPOINT ["dotnet", "ScarlettServer.Headless.dll"]
