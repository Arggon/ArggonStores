FROM postgres:16-bookworm

RUN apt-get update \
    && apt-get install -y --no-install-recommends age rclone \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir /backups \
    && chown postgres:postgres /backups

COPY compose/production/backup/backup.sh /usr/local/bin/arggonstores-backup
RUN chmod 755 /usr/local/bin/arggonstores-backup

USER postgres
WORKDIR /backups

ENTRYPOINT ["arggonstores-backup"]
