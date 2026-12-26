FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY src/ScarlettServer.Core/ScarlettServer.Core.csproj src/ScarlettServer.Core/
COPY src/ScarlettServer.Headless/ScarlettServer.Headless.csproj src/ScarlettServer.Headless/
COPY locales/ locales/
RUN dotnet restore src/ScarlettServer.Headless/ScarlettServer.Headless.csproj

COPY src/ src/
# What the scripts can call: it goes inside the program.
COPY docs/compat/ docs/compat/
COPY tools/compat/ tools/compat/
COPY resources/ resources/
RUN dotnet publish src/ScarlettServer.Headless/ScarlettServer.Headless.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends libsqlite3-0 ca-certificates curl \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd --gid 10001 scarlett \
    && useradd --uid 10001 --gid 10001 --create-home --shell /sbin/nologin scarlett

WORKDIR /app
COPY --from=build /app/publish .
COPY --chown=scarlett:scarlett resources/ /data/resources/
RUN mkdir -p /data && chown -R scarlett:scarlett /app /data

USER scarlett
VOLUME ["/data"]

ENV SCARLETT_CONFIG=/data/server-config.json \
    SCARLETT_HTTP_PORT=27020 \
    SCARLETT_UDP_PORT=27019 \
    SCARLETT_RCON_PORT=27021

EXPOSE 27020/tcp
EXPOSE 27019/udp
EXPOSE 27021/tcp

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD curl -fsS http://127.0.0.1:27020/api/info >/dev/null || exit 1

ENTRYPOINT ["dotnet", "ScarlettServer.Headless.dll"]
CMD ["--config", "/data/server-config.json"]
