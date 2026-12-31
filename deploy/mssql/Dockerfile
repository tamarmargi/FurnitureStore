# SQL Server 2022 Express with Full-Text Search, for the cloud server (T-71, D86). The official image does not include
# Full-Text, and product search (T-13) needs it. Same recipe as the integration-test image
# (backend/tests/Store.Tests/Docker/mssql-fts/Dockerfile).
# A fixed cumulative update, so a rebuild never changes the SQL Server version by itself; raised on purpose, together
# with FTS_VERSION below (the engine in the image is not an apt package, so its version is written here: CU27 = 16.0.4295.3).
FROM mcr.microsoft.com/mssql/server:2022-CU27-ubuntu-22.04
ARG FTS_VERSION=16.0.4295.3-1
LABEL org.opencontainers.image.source=https://github.com/tamarmargi/FurnitureStore

USER root
# Full-Text of exactly the engine version in the base image; the backups folder belongs to the mssql user, so the
# "backups" volume mounted on it does too.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl gnupg ca-certificates \
    && curl -fsSL https://packages.microsoft.com/keys/microsoft.asc | gpg --dearmor -o /usr/share/keyrings/microsoft.gpg \
    && echo "deb [arch=amd64 signed-by=/usr/share/keyrings/microsoft.gpg] https://packages.microsoft.com/ubuntu/22.04/mssql-server-2022 jammy main" \
        > /etc/apt/sources.list.d/mssql-server-2022.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends "mssql-server-fts=${FTS_VERSION}" \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /var/opt/mssql/backup \
    && chown mssql /var/opt/mssql/backup
USER mssql
