#!/usr/bin/env bash
# Daily backup of the store database (T-71, D86).
# Every day at BACKUP_HOUR (Israel time): BACKUP DATABASE into the folder shared with the SQL container, gzip, upload to
# s3://$BACKUP_BUCKET/backups/, then delete backups older than BACKUP_RETENTION_DAYS (30) in the bucket and older than 3
# days on the server. "backup.sh --now" runs one backup and exits (before an upgrade, or to test a restore).
set -euo pipefail

: "${MSSQL_SA_PASSWORD:?}" "${BACKUP_BUCKET:?}" "${AWS_ACCESS_KEY_ID:?}" "${AWS_SECRET_ACCESS_KEY:?}" "${AWS_DEFAULT_REGION:?}"
DATABASE="${DATABASE_NAME:-FurnitureStore}"
HOUR="${BACKUP_HOUR:-3}"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-30}"
SHARED=/backup   # the same volume is /var/opt/mssql/backup inside the SQL container
export TZ=Asia/Jerusalem
export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"

log() { echo "[backup $(date '+%Y-%m-%d %H:%M:%S')] $*"; }

# One backup: BACKUP DATABASE, gzip, upload, and the cleanup.
run_backup() {
  local name file
  name="${DATABASE}-$(date '+%Y%m%d-%H%M').bak"
  file="$SHARED/$name"
  log "starting $name"
  # Express has no backup compression; CHECKSUM verifies every page while it is read.
  sqlcmd -S sql -U sa -C -b -Q "BACKUP DATABASE [$DATABASE] TO DISK = N'/var/opt/mssql/backup/$name' WITH CHECKSUM, INIT"
  gzip -f "$file"
  aws s3 cp "$file.gz" "s3://$BACKUP_BUCKET/backups/$name.gz" --only-show-errors
  log "uploaded $name.gz ($(du -h "$file.gz" | cut -f1))"

  local cutoff
  cutoff=$(date -d "@$(( $(date +%s) - RETENTION_DAYS * 86400 ))" '+%Y-%m-%d')
  aws s3 ls "s3://$BACKUP_BUCKET/backups/" | while read -r day _time _size key; do
    if [[ -n "${key:-}" && "$day" < "$cutoff" ]]; then
      aws s3 rm "s3://$BACKUP_BUCKET/backups/$key" --only-show-errors
      log "deleted old $key"
    fi
  done
  find "$SHARED" -name "${DATABASE}-*.bak.gz" -mtime +3 -delete
}

if [[ "${1:-}" == "--now" ]]; then
  run_backup
  exit 0
fi

log "daily backup at ${HOUR}:00 Israel time, kept ${RETENTION_DAYS} days"
while true; do
  now=$(date +%s)
  next=$(date -d "today ${HOUR}:00" +%s)
  (( next <= now )) && next=$(date -d "tomorrow ${HOUR}:00" +%s)
  sleep $(( next - now ))
  # Each backup runs in its own process, so "set -e" stops it at the first failed step (before the old backups are
  # deleted). A failed night is written to the log and tried again the next night; the container keeps running.
  "$0" --now || log "FAILED, see the lines above"
done
