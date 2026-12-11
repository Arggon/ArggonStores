#!/bin/bash
set -euo pipefail

identity=/run/secrets/backup-age-identity
work=/backups/.work

usage() {
    echo "usage: arggonstores-backup dump | sync | prune | verify | restore-file <db-*.age | file.dump> [file.list]" >&2
    exit 2
}

cleanup() {
    rm -rf "$work"
}

prepare() {
    umask 077
    mkdir -p "$work"
    trap cleanup EXIT
}

latest() {
    ls -1 /backups/db-*.age 2>/dev/null | sort | tail -n 1
}

decrypt() {
    if [ ! -s "$identity" ]; then
        echo "backup: $identity is empty; restoring needs the private age key on the host" >&2
        return 1
    fi
    age --decrypt --identity "$identity" --output "$work/restore.dump" "$1"
}

count() {
    psql --no-align --tuples-only --command "$1"
}

dump() {
    : "${BACKUP_AGE_RECIPIENT:?BACKUP_AGE_RECIPIENT must be set}"
    prepare
    local stamp
    stamp="$(date -u +%Y%m%dT%H%M%SZ)"
    pg_dump --format=custom --file "$work/db.dump"
    age --recipient "$BACKUP_AGE_RECIPIENT" --output "/backups/db-$stamp.age" "$work/db.dump"
    rm -f "$work/db.dump"
    if [ -d /keys ] && [ -n "$(ls -A /keys 2>/dev/null)" ]; then
        {
            tar -C /keys -cf - .
            if [ -f /certs/certificate.pfx ]; then tar -C /certs -cf - certificate.pfx; fi
        } | age --recipient "$BACKUP_AGE_RECIPIENT" --output "/backups/keys-$stamp.age"
    fi
    echo "backup: wrote /backups/db-$stamp.age ($(du -h "/backups/db-$stamp.age" | cut -f1))"
}

sync() {
    if [ -z "${BACKUP_S3_BUCKET:-}" ]; then
        echo "backup sync: BACKUP_S3_BUCKET is not set; the dumps stay on this host" >&2
        return 0
    fi
    local remote="S3:${BACKUP_S3_BUCKET:?}/${BACKUP_S3_PREFIX:-arggonstores}"
    rclone copy /backups "$remote" --include '*.age' --min-age 1m
    rclone delete "$remote" --min-age "${BACKUP_REMOTE_RETENTION_DAYS:?}d"
    echo "backup sync: copied to $remote"
}

prune() {
    local removed
    removed="$(find /backups -maxdepth 1 -name '*.age' -mtime "+${BACKUP_LOCAL_RETENTION_DAYS:?}" -print -delete | wc -l)"
    echo "backup prune: removed $removed file(s) older than ${BACKUP_LOCAL_RETENTION_DAYS} day(s)"
}

verify() {
    local file scratch tables stores
    file="$(latest)"
    if [ -z "$file" ]; then
        echo "backup verify: there is no dump in /backups" >&2
        return 1
    fi
    prepare
    decrypt "$file"
    scratch="restore_verify_$$"
    createdb "$scratch"
    trap 'dropdb --if-exists "$scratch"; cleanup' EXIT
    pg_restore --dbname "$scratch" --no-owner --no-privileges --exit-on-error "$work/restore.dump"
    tables="$(count "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'")"
    stores="$(count 'SELECT count(*) FROM "Stores"')"
    dropdb "$scratch"
    trap cleanup EXIT
    echo "restore-verify: OK $file tables=$tables stores=$stores"
}

restore_file() {
    local file list
    file="${1:?pass the dump to restore}"
    list="${2:-}"
    if [ ! -f "$file" ]; then
        echo "backup restore-file: $file does not exist" >&2
        return 1
    fi
    if [ -n "$list" ] && [ ! -f "$list" ]; then
        echo "backup restore-file: $list does not exist" >&2
        return 1
    fi
    prepare
    case "$file" in
        *.age) decrypt "$file" ;;
        *) cp "$file" "$work/restore.dump" ;;
    esac
    local options=()
    [ "${RESTORE_NO_PRIVILEGES:-0}" = "1" ] && options+=(--no-privileges)
    [ "${RESTORE_CLEAN:-0}" = "1" ] && options+=(--clean --if-exists)
    [ -n "$list" ] && options+=(--use-list="$list")
    pg_restore --dbname "${PGDATABASE:?}" --no-owner --role "${RESTORE_OWNER_ROLE:?}" --single-transaction "${options[@]}" --exit-on-error "$work/restore.dump"
    echo "restore-file: OK $file restored into ${PGDATABASE} owned by ${RESTORE_OWNER_ROLE}"
}

case "${1:-}" in
    dump) dump ;;
    sync) sync ;;
    prune) prune ;;
    verify) verify ;;
    restore-file) restore_file "${2:-}" "${3:-}" ;;
    *) usage ;;
esac
