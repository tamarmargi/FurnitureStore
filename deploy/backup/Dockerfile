# The daily database backup (T-71, D86): BACKUP DATABASE to the shared folder, then a copy to the backups bucket.
FROM alpine:3.22
LABEL org.opencontainers.image.source=https://github.com/tamarmargi/FurnitureStore

ARG SQLCMD_VERSION=v1.11.0
# coreutils: GNU date for "today 03:00" and "tomorrow 03:00" (the busybox date does not understand them).
RUN apk add --no-cache aws-cli bash ca-certificates coreutils tzdata \
    && wget -qO /tmp/sqlcmd.tar.bz2 "https://github.com/microsoft/go-sqlcmd/releases/download/${SQLCMD_VERSION}/sqlcmd-linux-amd64.tar.bz2" \
    && tar -xjf /tmp/sqlcmd.tar.bz2 -C /usr/local/bin sqlcmd \
    && rm /tmp/sqlcmd.tar.bz2

COPY backup.sh /usr/local/bin/backup.sh
RUN chmod +x /usr/local/bin/backup.sh
CMD ["/usr/local/bin/backup.sh"]
