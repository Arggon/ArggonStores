# Deploy the official cloud with the Compose stack

The official cloud is the production Compose stack under [`compose/production/`](../../compose/production/), running on a Linux host with Docker (ADR-0019). Two workflows in GitHub Actions drive it. Both are started by hand, run from `master` only, and wait for the approval of the `production` environment before any step runs:

- **Provision the production host** ([`provision.yml`](../../.github/workflows/provision.yml)) prepares a fresh host. It runs once per host.
- **Deploy production** ([`deploy.yml`](../../.github/workflows/deploy.yml)) takes a commit of `master` to the host in three modes: `dry-run`, `release` and `rollback`.

The stack takes nothing from a cloud provider: Caddy obtains the TLS certificates, PostgreSQL runs next to the API, and the backups go to any S3-compatible storage. Moving to another provider is provisioning another host and restoring a backup there.

## What lives on the host

Everything is under `DEPLOY_STACK_DIR`, `/opt/arggonstores` unless the variable says otherwise, and belongs to the deploy user:

| Path | Content |
|---|---|
| `releases/<commit>/` | `stack.sh` and `compose/` exactly as that commit had them |
| `current` | Link to the release that is live; the workflows and the backup timer run `current/stack.sh` |
| `env/stack.env` | The settings of the stack and the three database passwords that `init` generated; `0600` |
| `env/app.env` | The settings of the API, written by every release; `0600` |
| `secrets/backup-age-identity` | The `age` identity that decrypts the backups; `0400` |
| `secrets/dataprotection/certificate.pfx` | The certificate that encrypts the key ring at rest; `0644` in a `0755` directory under the `0700` `secrets/` parent, with its password in `env/stack.env` |
| `edge/Caddyfile` | The configuration of the edge, rendered from `stack.env` |
| `state/history.log` | One line per stage, cutover, rollback, discard, seed, restore and key rotation |
| `state/rotate-keys/<stamp>/` | The report of each phase of a key rotation, as `rotate-keys` ran it |

`env/stack.env` is the source of truth of the stack: which image each colour runs, where the edge routes, the database passwords. `stack.sh` changes it; nothing else does, except the backup settings described below.

Nothing needs root on the host after provisioning. The deploy key opens the session of the deploy user, and that user belongs to the `docker` group, which on that host is as much as root: keep the key in the `production` environment and nowhere else.

## Colours, stage and rollback

The stack runs two colours, `blue` and `green`, each one an API and a Web container. One is live: `arggonstores.com` and `api.arggonstores.com` route to it. The other is idle until a release stages on it, and `rel.arggonstores.com` and `rel.api.arggonstores.com` route to whatever is staged.

| Operation | What changes |
|---|---|
| `stage` | Deploys a commit on the idle colour by digest, after a backup and the migrations the release expects. The staged host names point at it. The live colour does not move. The staged colour starts with its recurring workers off, so the release processes no webhooks and changes no data until the cutover |
| `cutover` | Restarts the staged colour with its workers on, routes every host name to it, stops the previous one and records it as the rollback target |
| `rollback` | Starts the colour that was live before the last cutover and routes to it. It never reverts a migration, and it refuses a colour that was only staged |
| `discard` | Stops a staged colour that will not be cut over and points the staged host names at the live colour again. With nothing staged it changes nothing |
| `pending` | Lists the migrations a commit would apply and prints the expectations its `stage` needs. It starts PostgreSQL when it is down and changes nothing else |
| `stop`, `start` | Stop and start the API and the Web of the live colour, around a restore |
| `backup-image` | Records the backup image of a commit, by digest, on a host that has staged nothing yet. `backup` and `restore` need it, and a dry run records it |
| `rotate-keys` | Moves every stored credential onto a Data Protection key that the certificate protects, by staging the idle colour and cutting over to it, and deletes the key file in the clear. `--keep-clear-key` leaves that file until a run without it |

A stage replaces the release that the idle colour held, so it clears the rollback target as soon as it starts. After a failed or a discarded stage there is nothing to roll back to: the way back to the previous release is to release its commit again.

## Before the first run

### The host

- Ubuntu 24.04 LTS or Debian, `amd64` or `arm64`. Two vCPUs and 4 GB of memory are more than enough: one running colour idles at about 210 MiB. Leave 20 GB of disk for the images, the backups and their retention.
- Reachable from the Internet on its ssh port, on 80 and 443 TCP and on 443 UDP. Provisioning closes everything else.
- The four host names of the official cloud resolving to its address, without a proxy in front: `arggonstores.com`, `api.arggonstores.com`, `rel.arggonstores.com` and `rel.api.arggonstores.com`. Let's Encrypt has to reach the edge to issue the certificates. `www` is redirected to the apex at the DNS provider and never reaches the host.

### Two ssh keys

One key provisions the host and one deploys on it. Generate both off the host, without a passphrase, and keep each private half only where it is used:

```bash
ssh-keygen -t ed25519 -f provision_key -N '' -C 'arggonstores provision'
ssh-keygen -t ed25519 -f deploy_key -N '' -C 'arggonstores deploy'
```

The provisioning key opens the session of `root`, or of a user with passwordless sudo, on the fresh host: add its public half when the host is created, or from the console of the provider. The deploy key never touches root: `provision.yml` puts its public half in `authorized_keys` of the deploy user.

Record the host keys of the host, so that every connection checks them:

```bash
ssh-keyscan -p <ssh port> -t ed25519,ecdsa,rsa <host> > known_hosts
ssh-keygen -lf known_hosts
```

Compare the fingerprints with the ones the provider shows before going on. `PROVISION_KNOWN_HOSTS` and `DEPLOY_KNOWN_HOSTS` can be the same file: one host, the same keys.

### Settings of the `production` environment

| Name | Kind | Content |
|---|---|---|
| `DEPLOY_HOST` | Variable | Host name or address of the host |
| `DEPLOY_SSH_USER` | Variable | Name of the deploy user; provisioning creates it when the host does not have it |
| `DEPLOY_SSH_PORT` | Variable | Ssh port of the host; `22` when empty |
| `DEPLOY_STACK_DIR` | Variable | Where the stack lives; `/opt/arggonstores` when empty |
| `STACK_TLS` | Variable | `acme`, or empty, obtains the certificates from Let's Encrypt. `internal` issues them on the host itself and is only for a rehearsal behind another TLS terminator |
| `ACME_EMAIL` | Variable | Address Let's Encrypt writes to about the certificates |
| `DEPLOY_SSH_PUBLIC_KEY` | Variable | Public half of the deploy key |
| `DEPLOY_SSH_KEY`, `DEPLOY_KNOWN_HOSTS` | Secrets | Private half of the deploy key, and the host keys in the format of `known_hosts` |
| `PROVISION_SSH_KEY`, `PROVISION_KNOWN_HOSTS` | Secrets | The same two for the provisioning key; they are no longer needed once the host runs |
| `PUBLIC_ORIGIN`, `PUBLIC_API_ORIGIN` | Variables | `https://arggonstores.com` and `https://api.arggonstores.com` |
| `STAGED_ORIGIN`, `STAGED_API_ORIGIN` | Variables | `https://rel.arggonstores.com` and `https://rel.api.arggonstores.com` |
| `JWT_SECRET`, `MERCADOPAGO_CLIENT_ID`, `MERCADOPAGO_CLIENT_SECRET`, `MERCADOPAGO_APPLICATION_ACCESS_TOKEN`, `MERCADOPAGO_PLATFORM_ACCESS_TOKEN`, `MERCADOPAGO_WEBHOOK_SECRET`, `PLATFORM_MERCADOPAGO_WEBHOOK_SECRET`, `ADMIN_USERNAME`, `ADMIN_PASSWORD`, `ADMIN_ROLE` | Secrets | The settings of the API. `app-env.sh` writes them into `env/app.env` and refuses to finish while a setting that `app.env.example` leaves blank is still blank |
| `MERCADOPAGO_REDIRECT_URI`, `TAXES_ENABLED` | Variables | Optional. The redirect of the Mercado Pago link is derived from `PUBLIC_API_ORIGIN` when empty; `TAXES_ENABLED` accepts `true` or `false` in any case |
| `EMAIL_PROVIDER`, `EMAIL_FROM_ADDRESS`, `EMAIL_FROM_DISPLAY_NAME`, `EMAIL_SMTP_HOST`, `EMAIL_SMTP_PORT`, `EMAIL_SMTP_USERNAME` | Variables | Optional. `EMAIL_PROVIDER` is `Off` or `Smtp`; with `Smtp` the host, the port and the username go to the API and STARTTLS is turned on |
| `EMAIL_SMTP_PASSWORD` | Secret | The password of the SMTP account, when `EMAIL_PROVIDER` is `Smtp` |

Set them without a value ever reaching the screen or the history of a shell:

```bash
gh secret set PROVISION_SSH_KEY --env production < provision_key
gh secret set PROVISION_KNOWN_HOSTS --env production < known_hosts
gh secret set DEPLOY_SSH_KEY --env production < deploy_key
gh secret set DEPLOY_KNOWN_HOSTS --env production < known_hosts
gh variable set DEPLOY_SSH_PUBLIC_KEY --env production < deploy_key.pub
gh variable set DEPLOY_HOST --env production --body '<host>'
gh variable set DEPLOY_SSH_USER --env production --body '<deploy user>'
```

The database passwords are not settings of the environment: `stack.sh init` generates them on the host. The environment `production` keeps its required reviewers and its restriction to `master`; it needs no federated credential any more.

## Provisioning a host

1. Create the host, put the provisioning key in place and point the four host names at it.
2. Set the settings above.
3. Dispatch **Provision the production host** with the host, `provision_user` (`root`, or a user with passwordless sudo), its ssh port and `tls=acme`.
4. Approve the run on the `production` environment.

The run installs Docker with the Compose plugin, bounds the container logs, turns on the unattended upgrades, creates the deploy user with its key, initialises the stack directory with its database passwords and its backup identity, installs the daily backup timer, enables a firewall that only leaves ssh, HTTP and HTTPS open, and closes ssh to passwords: from then on every login is by key, and `root` only by the key that provisioned it. It ends by checking the host as the deploy user.

Then, off the host and into a password manager, copy the two files that no backup contains: `env/stack.env`, which holds the database passwords and the password of the Data Protection certificate, and the identity that decrypts the backups.

```bash
ssh -i deploy_key -p 22 <deploy user>@<host> 'cat /opt/arggonstores/env/stack.env' > stack.env.copy
ssh -i deploy_key -p 22 <deploy user>@<host> 'cat /opt/arggonstores/secrets/backup-age-identity' > backup-age-identity.copy
chmod 600 stack.env.copy backup-age-identity.copy
```

Remove the provisioning key from `root` once a release works, and delete `PROVISION_SSH_KEY` and `PROVISION_KNOWN_HOSTS` from the environment.

With that key gone, nothing goes in as `root` over ssh. The console of the provider, with the password of `root`, is the way in when the host itself is the problem: keep that password in the password manager too. Provisioning closes ssh to passwords on purpose. A host that must keep them is provisioned by hand with `SSH_PASSWORD_AUTH=yes`; the workflow never does that.

The firewall refuses the sixth ssh connection from one address within thirty seconds. The workflows stay below it; by hand, reuse one session instead of opening many.

Provisioning is for a fresh host. Running it again on a live host upgrades packages and may restart Docker, which restarts every container: do it in a maintenance window, or not at all.

### Backups off the host

A backup is written on the host before it goes anywhere. To keep a copy elsewhere, add these lines to `env/stack.env` on the host with the editor of your choice, as the deploy user:

```text
BACKUP_S3_BUCKET=<bucket>
BACKUP_S3_PREFIX=arggonstores
BACKUP_S3_PROVIDER=Other
BACKUP_S3_ENDPOINT=https://<account>.r2.cloudflarestorage.com
BACKUP_S3_ACCESS_KEY_ID=<key id>
BACKUP_S3_SECRET_ACCESS_KEY=<key>
```

`BACKUP_S3_PROVIDER` and `BACKUP_S3_ENDPOINT` are the ones `rclone` uses for its `s3` backend, so any S3-compatible service works. Without `BACKUP_S3_BUCKET` the dumps stay on the host. The timer runs at 03:30 UTC, the dumps stay seven days on the host and thirty days off it.

## Releasing

1. Merge to `master` and wait for the **Release Container Images** run of that commit. Until `sha-<commit>` exists, a run of `deploy.yml` stops at the image verification.
2. Dispatch **Deploy production** with `mode=dry-run` and the commit. The run verifies the images, writes the tooling of the commit under `releases/<commit>`, lists the migrations the commit would apply and records its backup image. On a host that has no release yet it also points `current` at that tooling. Nothing that serves traffic changes. The summary ends with a line such as:

   ```text
   stack: expect: --expect-pending 20261201151754_AddFederatedStoresAndSettings --expect-last-applied 20261124142535_SeedMerchantAgreementDpaDraft5LegalValidation
   ```

3. Dispatch `mode=release` with the same commit and both values: `expected_pending` and `expected_last_applied`. A schema that needs nothing reads `--expect-pending none`. The `stage` job ships the tooling, writes the settings of the API, stages the commit on the idle colour and smokes it on the `rel.` host names.
4. Approve the `cutover` job on the `production` environment. It cuts over under a poller that records every failed request to the live hosts, with the exit code and the message of curl when a request gets no answer, then smokes the live hosts. A request that gets no answer is sent again at once: when it answers, the line stays in the log and the job goes on with a warning, because Caddy drops a few connections at a reload that changes the server ([caddyserver/caddy#8461](https://github.com/caddyserver/caddy/issues/8461)). Any other failed request fails the job, unless the live hosts were already failing before the cutover, as on the first cutover of a host: then the log says so and the smokes decide.
5. Verify from outside: `https://arggonstores.com`, `https://api.arggonstores.com/health/ready`, a login in the POS and the storefront.

`seed=true` in a release runs `stack.sh seed` once the commit is staged: the default store, its users and the demo data. It is for a host that has no data yet; never on a host that already has its data.

If a release does not get through the `stage` job, the colour it staged is discarded: its containers stop and the `rel.` host names point at the live colour again. The live colour never moved. The containers of the discarded colour stay on the host, stopped, for `docker logs`. When the run failed before a colour was staged, there is nothing to discard and the step says so.

### When the expectations are not given

A release without the expectations is refused by `stage` when the commit has migrations to apply: it prints the pending ones and the last applied one and changes nothing live. Take both values from that message and dispatch again. That is the same pair the dry run prints, one step earlier.

## Rolling back

Dispatch `mode=rollback`. It returns to the colour that was live before the last cutover, under the same poller and the same smokes. `rollback_colour` names the colour to return to and has to be that one; `auto` takes it. The schema is never reverted: a rollback is for a release that misbehaves with the schema it found, not for a migration that went wrong.

There is nothing to roll back to when no cutover happened yet, when the first cutover had nothing live before it, or when a later stage began replacing the release that the other colour held. A colour that is only staged is never promoted by a rollback.

## Backups and restore

Backups run before every stage and from the timer of the host. `restore-verify` restores the latest dump into a scratch database, counts its tables and stores, and drops it:

```bash
ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' restore-verify
```

### A copy on another computer

Without S3-compatible storage, `release.sh fetch-backups` copies the dumps of a host to a directory of another computer over ssh, with the key and the known hosts of the deploy user. It brings only the files that are missing or changed, checks the size and the checksum of each one against what the host reports, and keeps the copies readable by their owner only. It opens two ssh connections, below the limit of the firewall:

```bash
DEPLOY_HOST=<host> DEPLOY_SSH_USER=<deploy user> DEPLOY_SSH_KEY_FILE=<absolute path to the key> DEPLOY_KNOWN_HOSTS_FILE=<absolute path to known_hosts> \
  bash scripts/deploy/release.sh fetch-backups --max-age 30 <absolute path of the directory>
```

`--max-age` makes the command fail when the newest dump on the host is older than that many hours, so a daily timer also tells when the backup of the host stops running. On a computer with systemd, two files under `~/.config/systemd/user/` run it every day. The timer:

```ini
[Unit]
Description=Daily copy of the ArggonStores backups

[Timer]
OnCalendar=*-*-* 14:20:00
Persistent=true

[Install]
WantedBy=timers.target
```

The service, `arggonstores-fetch-backups.service`, with the absolute paths of that computer:

```ini
[Unit]
Description=Copy the ArggonStores backups from the host

[Service]
Type=oneshot
Environment=DEPLOY_HOST=<host>
Environment=DEPLOY_SSH_USER=<deploy user>
Environment=DEPLOY_SSH_KEY_FILE=%h/.local/share/arggonstores-deploy/deploy_key
Environment=DEPLOY_KNOWN_HOSTS_FILE=%h/.local/share/arggonstores-deploy/known_hosts
ExecStart=<checkout of master>/scripts/deploy/release.sh fetch-backups --max-age 30 %h/.local/share/arggonstores-backups
```

The timer starts with `systemctl --user enable --now arggonstores-fetch-backups.timer`. The dumps stay on the host for `BACKUP_LOCAL_RETENTION_DAYS` days, seven by default: raise it in `env/stack.env` when the other computer may be off for longer than that. Nothing expires on the computer that keeps the copies.

### Restoring on the same host

`restore` puts a dump back into the database. It refuses while an API is running, so stop the live colour first, and `--clean` drops what the database already has:

```bash
ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' stop
ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' restore --clean latest
ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' start
```

`latest` is the newest dump in the backups of the stack, `db-<stamp>.age` names one of them, and a path on the host works as well. The Data Protection keys are not in a dump: what the API protected after the dump was written stays readable, because the keys never left their volume, and neither did the certificate that encrypts them at rest. Run `doctor` afterwards, and a login.

A restore runs in one transaction: when it fails, the database is left as it was. `--list /path/file.list` restores only the entries the list names: `pg_restore --list` writes that list for a dump, and a line that starts with a semicolon is left out.

### Restoring onto a new host

1. Provision the host as above, with the host names still pointing at the old one.
2. Put the dump on the host, in the home of the deploy user for example, having copied it from the storage with `rclone` or from the old host.
3. Put the copy of the identity of the old host in `secrets/backup-age-identity`, `0400` and owned by the deploy user: the dumps are encrypted for the identity of the host that wrote them. Copy the `BACKUP_AGE_RECIPIENT` line of the old `stack.env` over the new one as well, so that the dumps written from now on stay readable with the same key.
4. Restore it. `restore` refuses while an API is running, and `--clean` drops the objects that are already there: on a host that has just been provisioned the database is empty, so leave it out. `current` does not exist until a run of `deploy.yml` put the tooling there, and `restore` needs the backup image of the commit, so run a dry run first: it provides both. Restore before the first release of the host: `--clean` drops only what the dump contains, and whatever a newer release added stays in the way of the next release.

   ```bash
   ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' restore /home/<deploy user>/db-<stamp>.age
   ```

5. If the database holds credentials that the keys of the old host protected, bring the key ring and its certificate back the way [The keys at rest](#the-keys-at-rest) describes, before this host serves traffic.
6. Dispatch a release. Its first `stage` checks that the schema is what the commit expects.

When this host replaces one that is live, the order matters. Stop the API of the old host before taking the dump, so that nothing is written after it, and point the live names at the new host before dispatching the release. The edge starts with the first `stage` and asks at once for the certificates of every name it serves, and a validation from Let's Encrypt only passes when the name leads to this host. Let's Encrypt also limits the failed validations per name and hour, so a rehearsal whose live names still point at the old host ends with the edge stopped; the release that cuts over starts it again. Wait until the public resolvers give the new address of the live names, which takes as long as their records say a cached answer may live, before dispatching: a smoke that still reaches the old host fails there.

### A dump written by another server

A dump carries the grants of the server that wrote it. `restore` keeps them and gives the objects to `arggonstores_owner`, so the API role keeps reading only what it read there. A server of another kind also puts roles of its own in a dump, and the restore stops at the first statement that names a role that does not exist here.

1. Take the dump with the tools of the major version of the stack, in the custom format and with its privileges. The `postgres:16-bookworm` image has `pg_dump` 16, and the stack cannot read an archive written by a newer major version. That image ships without the certificates of the system, so when the old server verifies TLS, mount the ones of the host:

   ```bash
   docker run --rm --network host -e PGPASSWORD -e PGHOST -e PGUSER -e PGDATABASE \
     -e PGSSLROOTCERT=/etc/ssl/certs/ca-certificates.crt \
     -v /etc/ssl/certs/ca-certificates.crt:/etc/ssl/certs/ca-certificates.crt:ro -v "$PWD:/dump" postgres:16-bookworm \
     pg_dump --format=custom --file /dump/db.dump
   ```

2. List the entries of the dump and the roles they name:

   ```bash
   docker run --rm -v "$PWD:/dump:ro" --entrypoint pg_restore postgres:16-bookworm --list /dump/db.dump > db.list
   docker run --rm -v "$PWD:/dump:ro" --entrypoint pg_restore postgres:16-bookworm --no-owner -f - /dump/db.dump \
     | grep -oE 'TO "?[a-z_0-9.@-]+"?|FOR ROLE "?[a-z_0-9.@-]+"?' | sort | uniq -c
   ```

   `arggonstores_owner`, `arggon_app` and `arggonstores_app` are the roles of the stack. Remove from `db.list` every entry that names another role: usually the one that creates the schema `public` (`SCHEMA - public`), the grants on the catalogs of the old server (`ACL pg_catalog`) and the default privileges of its migrator (`DEFAULT ACL`). Keep the entries that grant to `arggon_app`. In a list, the last word of an `ACL` entry is the owner of the object, not the role that receives the grant: `ACL public TABLE "Products" <old migrator>` is a grant to `arggon_app` and stays. To see the statements of one entry, write it alone to standard output with `pg_restore --no-owner --file=- --use-list=<a list with that entry alone> db.dump`; never do it with a `TABLE DATA` entry, which writes its rows.

3. Copy the dump and the list to the host, and restore with both:

   ```bash
   ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' restore --clean --list /home/<deploy user>/db.list /home/<deploy user>/db.dump
   ```

4. Give `arggonstores_owner` the default privileges the dump gave to its own migrator: the two `ALTER DEFAULT PRIVILEGES` lines of the dump with the role replaced, in a file for `stack.sh sql`. Without them the tables of the next migration cannot be read by the API.

   ```sql
   ALTER DEFAULT PRIVILEGES FOR ROLE arggonstores_owner IN SCHEMA public GRANT SELECT,USAGE ON SEQUENCES TO arggon_app;
   ALTER DEFAULT PRIVILEGES FOR ROLE arggonstores_owner IN SCHEMA public GRANT SELECT,INSERT ON TABLES TO arggon_app;
   ```

5. Run `doctor`. It fails when the API role cannot read a table, and when the owner grants nothing by default in `public`.

`--no-privileges` restores the data without the grants of the dump. Only use it for a dump whose grants mean nothing here, and write the grants again with `stack.sh sql` before a release: `doctor` fails while the API role cannot read a table.

## The keys at rest

The key ring that protects the MercadoPago credentials of every store lives in the `dataprotection_keys` volume that both colours share, encrypted at rest: `init` generates a self-signed RSA 3072 certificate, valid ten years, in `secrets/dataprotection/certificate.pfx`, and puts its password in `DATA_PROTECTION_CERT_PASSWORD` inside `env/stack.env`. Neither value is ever printed. The colours mount the directory read-only, and the API protects every key it writes with the certificate, so a key file carries an `<encryptedSecret>` element instead of a clear `<masterKey>`. The keys written before the certificate keep working until they expire: the API decrypts them as it finds them and writes every new key encrypted. A host that ran before this existed gets its certificate the next time `init` runs: dispatch a dry run of the commit first, so the release that carries the new tooling is on the host, and run `init` from that release.

The file is `0644` in a `0755` directory under the `0700` `secrets/` parent: the directory lets the container user open the certificate through its read-only mount, and the parent keeps every other local user away from the path, because the secret is the password, which lives in `env/stack.env`. Every command of `stack.sh` that would run the stack names `init` when the password or the certificate is missing, before anything changes. `stage` refuses to run, before its first change, on a host that has no certificate or no password for it; `doctor` reports whether the key ring is protected, without printing anything; and the API itself refuses to start in a deployment of the cloud when a persistent key ring has no certificate. A self-hosting deployment of the base `docker-compose.yml` needs none of this: protection is optional there, and `DataProtection:CertificatePath` with `DataProtection:CertificatePassword` turn it on. The certificate needs no setting of the `production` environment: `init` generates it on the host and no deploy run ever sees it.

### A ring that is already in the clear

The first release that carries the certificate lands on a ring whose keys are already on the volume in the clear, and the adoption is gradual by design: the key that is the default keeps protecting every credential the API stores until it expires, ninety days after its creation, and only then does the ring create its first encrypted key and make it the default. The keys of a ring are never rewritten, and a key file in the clear does not disappear by itself.

Three consequences decide how to deploy it:

- Until the clear key stops being the default, every credential the API protects is still encrypted with a key that sits in the volume without encryption. The certificate protects the keys written after it, not the payloads protected before it. The API never re-encrypts old payloads, so the clear key is needed to unprotect them for as long as they must decrypt: it only leaves the volume when nothing that has to stay readable was protected with it, not when a new key takes over.
- Do not dispatch the first release that carries the certificate close to the expiry of the clear key while the other colour still runs a release without one. When the clear key expires, the colour with the certificate makes an encrypted key the default, and an API without a certificate cannot start on that ring: the stage fails its health checks and the run discards it, and a rollback to the release without the certificate stops being possible at the same moment. Bring the two colours onto releases that carry the certificate within one window, or dispatch away from the expiry date of the clear key.
- While the default key is the one in the clear, a rollback to a release without the certificate still works; after an encrypted key is the default, it does not: the API of that release refuses to start, and the rollback stops before anything moves.

`stack.sh rotate-keys` does not wait for the clear key to expire: it moves every stored credential onto a key that the certificate protects, verifies the move, and deletes the clear key file. [data-protection-key-rotation.md](data-protection-key-rotation.md) says when and how.

To see where the ring stands, list its keys from an ephemeral container that mounts the volume read-only; this prints the dates of every key and whether its secret is in the clear, and no key material. The container runs as root because the key files are `0600` and belong to the user of the API: a backup image published before `a9cf9c8d` starts as `postgres` and cannot read them, and a file that the container cannot read is listed as `unreadable`, never as `encrypted`. On the host, with the backup image that `stack.sh plan` names as `BACKUP_IMAGE`:

```bash
docker run --rm --network none --user 0:0 -v arggonstores_dataprotection_keys:/keys:ro \
  --entrypoint sh "$BACKUP_IMAGE" -c '
    for f in /keys/key-*.xml; do
      [ -e "$f" ] || continue
      if [ ! -r "$f" ]; then
        printf "%s unreadable\n" "$(basename "$f")"
        continue
      fi
      if grep -q masterKey "$f"; then state=plaintext
      elif grep -q encryptedSecret "$f"; then state=encrypted
      else state=unknown; fi
      printf "%s created %s active %s expires %s %s\n" \
        "$(basename "$f")" \
        "$(sed -n "s/.*<creationDate>\([^<]*\).*/\1/p" "$f")" \
        "$(sed -n "s/.*<activationDate>\([^<]*\).*/\1/p" "$f")" \
        "$(sed -n "s/.*<expirationDate>\([^<]*\).*/\1/p" "$f")" \
        "$state"
    done'
```

### Rotating the certificate

A rotation replaces the certificate that encrypts new keys and keeps the old one for decryption: the keys encrypted with it never re-encrypt themselves, so removing it would make every credential protected before the rotation unreadable. `doctor` warns while a previous certificate is configured, and the pair stays configured for good. On the host, as the deploy user:

1. Plan the change for a moment that tolerates a restart: a colour reads the configuration at start, and `stack.sh stop` with `stack.sh start` applies it at once.
2. Generate a new certificate the way `init` does, and keep the new password in the variable of the shell; nothing here prints it:

```bash
umask 077
d=$(mktemp -d secrets/dataprotection/.new.XXXXXX)
openssl req -x509 -newkey rsa:3072 -nodes -sha256 -days 3650 \
  -subj /CN=arggonstores-dataprotection -keyout "$d/key.pem" -out "$d/cert.pem"
pw=$(openssl rand -hex 24)
DP_CERT_PASSWORD="$pw" openssl pkcs12 -export -inkey "$d/key.pem" -in "$d/cert.pem" \
  -name arggonstores-dataprotection -passout env:DP_CERT_PASSWORD -out "$d/certificate.pfx"
```

3. Move the old certificate aside and the new one in its place:

```bash
mv secrets/dataprotection/certificate.pfx secrets/dataprotection/previous-certificate.pfx
mv "$d/certificate.pfx" secrets/dataprotection/certificate.pfx
rm -rf "$d"
```

4. Edit `env/stack.env`: `DATA_PROTECTION_CERT_PASSWORD` becomes the new password, and two lines are added, `DATA_PROTECTION_PREVIOUS_CERT_PATH=/var/lib/arggonstores/dataprotection-certificates/previous-certificate.pfx` and `DATA_PROTECTION_PREVIOUS_CERT_PASSWORD` with the password the old certificate had.
5. Apply it with `stack.sh stop` and `stack.sh start`, or let the next stage carry it to the colours.

### Recovering the ring on a new host

The `keys-*.age` backup carries the key ring and the certificate together, and a database restore without them decrypts nothing that the keys of the old host protected. On a host that replaces one that is lost, after provisioning it and restoring the dump:

1. Edit `env/stack.env` and put the `DATA_PROTECTION_CERT_PASSWORD` line of the old host's copy back, keeping the database passwords the new host generated.
2. Bring the ring back from its backup, with the backup image that `stack.sh plan` names as `BACKUP_IMAGE`; this extracts the keys and the certificate together. `backup-tar` wraps the `.age` file in a tar, so the file comes out of that tar before `age` reads it, and the decrypted archive is extracted with `tar -xi`: the certificate follows a zeroed block that a plain `tar -x` stops at. The first container runs as the deploy user, the only one that can read the identity of the backups, which is `0400`. The second runs as root because the volume belongs to the user of the API: if no API container has populated the volume yet, `/keys` still belongs to root and gets `1654:1654` (the `app` user of the API image), and every key file then takes the owner of `/keys` (`chown --reference=/keys`):

```bash
ssh -i deploy_key -p 22 <deploy user>@<host> '
set -e
STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh backup-tar keys-<stamp>.age > /tmp/keys.tar
mkdir -m 700 /tmp/ring
mkdir -p /opt/arggonstores/secrets/dataprotection
docker run --rm -i --user "$(id -u):$(id -g)" -v /opt/arggonstores/secrets/backup-age-identity:/id:ro -v /tmp/ring:/ring \
  --entrypoint bash <BACKUP_IMAGE> -c "set -o pipefail; tar -xOf - keys-<stamp>.age | age -d -i /id - | tar -xi --no-overwrite-dir -C /ring" < /tmp/keys.tar
cp /tmp/ring/certificate.pfx /opt/arggonstores/secrets/dataprotection/certificate.pfx
chmod 644 /opt/arggonstores/secrets/dataprotection/certificate.pfx
docker run --rm --user 0:0 -v arggonstores_dataprotection_keys:/keys -v /tmp/ring:/ring:ro \
  --entrypoint sh <BACKUP_IMAGE> -c "if [ -O /keys ]; then chown 1654:1654 /keys; fi && cp /ring/key-*.xml /keys/ && chown --reference=/keys /keys/key-*.xml && chmod 600 /keys/key-*.xml"
rm -rf /tmp/keys.tar /tmp/ring
'
```

3. `doctor` then reports the ring as protected, and the first release of the host stages normally. The keys of the old host now decrypt what they protected there, and the API writes every new key with the certificate they came with.

## When a run fails

| Where | Look at |
|---|---|
| Refuse a run this workflow cannot do | The message: the run is not on `master`, or only one of the two expectations was given |
| Resolve the commit to deploy | The commit is not on `master`, or it is not the one that was asked for |
| Verify the published images and their provenance | The release of that commit has not published its images yet, or the digest has no provenance from `release.yml` at that commit |
| Print the plan of the stack | Nothing that serves traffic changed. If the migrations could not be listed, PostgreSQL is not running: on a new host, provision it first |
| Stage the commit on the idle colour | The live colour was not touched. The log says whether a backup, a pull, a migration or a health check failed; a schema that is not what the commit expects prints the values of the next run |
| Smoke the staged hosts | The new colour answers on the `rel.` host names but failed a smoke. The stage is discarded and the live colour never moved; the run log has the answer that failed |
| Cut over under a poller on the live hosts | If the cutover itself refused, nothing moved. After it, the log lists every failed request to the live hosts: roll back with `mode=rollback`. When the live hosts were already failing before the cutover, the log says so and the job goes on: the smokes decide. A request that got no answer and answered when sent again is listed too, and ends with a warning: read the line and go on |
| `stage` refuses before its first change | The host has no certificate for the key ring, or `env/stack.env` has no password for it: run `init` from the release of the commit and dispatch again |
| A colour fails its health checks on a ring that already has an encrypted default key | The release that colour runs has no certificate, and its API refuses to start: the log of the container carries the validator message about `DataProtection:CertificatePath`. Run `init` on the host and dispatch a release that carries the certificate for every colour |
| Discard the stage when the release did not get there | Its own message says whether a colour was discarded or nothing was staged. When it could not discard, run `stack.sh discard` on the host |

After every run, the summary of the job shows the plan of the stack: which colour is live, the colour to roll back to, the image of each colour, the state of the schema and the last lines of the history.

On the host, `stack.sh doctor` checks the same things and more:

```bash
ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' doctor
```

## What is not here any more

The previous deployment is retired: `azure-pipelines.yml` and the Azure DevOps self-hosted agent, Azure Container Apps with the `aspire deploy` publishing model of the AppHost (the prebuilt image contract, the custom domain, the zero-percent revision rollout, the identities and the Entra administrator), Azure Static Web Apps with `staticwebapp.config.json` and the emulator step of CI, and the scripts that existed only for them (`deploy-prod.sh`, `deploy-local.sh`, `apply-migrations.sh`, `run-release-prechecks.sh`, `api-revision-rollout.sh`, `postgres-cutover.sh`, `check-prb-app-role.sh`, `create-api-db-principal.sh`, `revoke-app-append-only.sh`, `check-table-owners.sh`, `check-run-commit.sh`, `check-run-parameters.sh`, `publish-spa.sh`, `set-canonical-origin.sh` and `lib/`), the `infra/azure-automation` nightly stop, `infra/postgres-chile` and the never applied `infra/monitoring` alerts. The application's optional Azure features (Communication Services e-mail with `infra/email/`, Data Protection in Blob Storage and Key Vault, and Entra ID database authentication) are retired too; only PlatformAdmin keeps Microsoft Entra as its back-office identity provider. What remains here deploys through this stack only; ADR-0019 records the decision.
