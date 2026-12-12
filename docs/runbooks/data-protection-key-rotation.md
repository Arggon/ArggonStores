# Rotate the Data Protection keys and retire the key in the clear

The key ring of the Compose stack protects every credential the API stores for a store, and every antiforgery token it issues. `stack.sh init` gives the ring a certificate, but a host that had keys before the certificate existed keeps a key file in the clear, and that key goes on protecting every new credential until it expires. `stack.sh rotate-keys` moves every stored credential onto a key that the certificate protects, proves that the move worked, and deletes the clear key file from the volume. Nothing else in the stack rewrites a protected value, and the API never deletes a key, so this is the way that key leaves.

The API of the Compose stack cannot write a key in the clear any more: outside Development and Testing it refuses to start in the cloud deployment without a certificate. A key in the clear on the volume comes from a release older than that rule, and from the base `docker-compose.yml` until a certificate is configured.

The command changes the database and the key ring, and reloads the edge twice. It refuses to start, before anything changes, when the stack is not in a state where the rotation can end well.

## What uses the ring

Two things depend on the ring. Losing a key makes unreadable everything it protected.

| Consumer | What the ring protects | Where |
|---|---|---|
| Store credentials | The MercadoPago access token, refresh token and webhook secret of every store, and the API key of the cloud federation | `DataProtectionCredentialProtector` in `src/api/ArggonStores.Infrastructure/Security/`, used by `StoreSettingsService`, `MercadoPagoOAuthService`, `StoreMercadoPagoResolver`, `MercadoPagoHealthCheck` and `CloudFederationSyncCoordinator` |
| Antiforgery tokens | The request token and the cookie token that guard the customer endpoints of `AccountController` | `AddAntiforgery` in `Program.cs`, issued by `AccountController` and validated by `ValidateCustomerAntiforgeryAttribute` |

The sign-in of a manager or of a shopper does not depend on the ring: access and refresh tokens are signed with `Jwt:Secret`, and the refresh token and the cookies of the OAuth flow are stored as they are.

## When to run it

Run it at a time without traffic. The command stages the idle colour and cuts over to it, which reloads the edge twice, as a release does, and then stops the colour that was live. The antiforgery tokens add no reason to wait: [one request can be refused](#antiforgery-tokens-across-the-rotation).

A release must not run at the same time. The command refuses to start while a colour is staged and waiting for its cutover.

## How to run it

On the host, as the deploy user, from the release that carries the command:

```bash
ssh -i deploy_key -p 22 <deploy user>@<host> 'STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh' rotate-keys
```

`rotate-keys --keep-clear-key` does the same and leaves the key file in the clear on the volume: [Keeping the clear key for later](#keeping-the-clear-key-for-later).

## What it does, in order

1. **Refuses, before anything changes**, when the stack cannot be rotated now: no env file, no certificate or no password for it, no backup image recorded, no `jq` on the host, a colour staged, the live colour not healthy, or a migration to apply.
2. **Asks the live colour where the ring stands.** `inspect` lists the keys, which one protects new values, and whether each sits in the clear or encrypted with the certificate. `verify` reports which stored values decrypt and asks MercadoPago whether the access token of each store with MercadoPago enabled still works. Both reports are printed and kept. A stored value that does not decrypt before the rotation stops the command here: the rotation cannot bring it back.
3. **Takes a backup** of the database and the key ring.
4. **Creates the new key** on the live colour, protected with the certificate and valid ninety days. When the ring already holds a key that the certificate protects and that can protect now, the phase reuses it: that is what a run interrupted after `create` finds, and what a later run finds when it retires a key that was kept.
5. **Stages the images of the live colour on the idle colour and cuts over to it.** This is why the command exists. An API process goes on protecting with the key it loaded at its start, even after another process writes a new key, so the only way to have every API protect with the new key is to start them again. `stage` and `cutover` are the ordinary ones, with their backup, their migrations check and their health checks.
6. **Checks that the colour it just left is down.** `cutover` stops it without failing when the stop fails. The Mercado Pago token refresh and the federation sync run in every API process and write the protected columns, and a process of the colour that was left alive would go on protecting with the old key, the one in the clear: a value written that way after the clear key file is deleted is one that no fresh process can decrypt. So the command stops that colour again, and gives up before re-protecting anything when it is still alive.
7. **Re-protects and verifies on the colour that is live now.** `reprotect` reads every stored credential, decrypts it, protects it again with the new key and stores it with a compare-and-swap, so a credential that a manager saves at the same moment is never overwritten. Then it reads everything again.
8. **Retires the clear key**, only when every value decrypts and names a key that the certificate protects. A key that still names a stored value is never deleted. With `--keep-clear-key` this step is left out.
9. **Verifies once more, in a fresh process**, and fails when the key that protects new values is not protected with the certificate, or when a key file is still in the clear and the run did not keep it.
10. **Runs `doctor`** and prints a summary.

When the key that protects new values is already encrypted with the certificate and the volume holds no key in the clear, `create` says `nothingToDo`: the command says so and exits with `0` without touching a colour. Running it again after a rotation is harmless.

A phase that fails exits with `1` and the command stops there. Nothing is deleted before step 8, and a value that does not decrypt is never replaced.

### Where a one-off container fits

`inspect`, `create`, `reprotect` and `verify` run through `docker compose run`, as a one-off container of a colour: the image, the settings and the volumes of the API of that colour, without the network alias of the service and without a published port. The edge goes on routing to the long-lived API, which no phase replaces or restarts. The phases start no web server: the process builds the host of the API, does its work, writes its report and exits.

## What a good rotation prints

Each phase prints one line, `stack: <phase>: ` followed by the report of the API as one JSON document, and the command ends with a summary. This is the shape of it, with the reports cut and the identifiers left out:

```
stack: rotating the Data Protection keys: live=green
stack: inspect: {"phase":"inspect","outcome":"inspected", … "protectingKeyAtRest":"clear", …}
stack: verify before the rotation: {"phase":"verify","outcome":"notVerified", …}
stack: taking a backup of the database and the key ring; if it fails, the rotation stops here and nothing was changed
stack: backups taken: db-<stamp>.age keys-<stamp>.age
stack: create: {"phase":"create","outcome":"created", …}
stack: staging the images of green on blue and cutting over to it, so that every API process loads the new key; if the stage or the cutover stops, blue is staged: stack.sh discard abandons it, or stack.sh cutover finishes it, and rotate-keys runs again
stack: live=green; staging blue
stack: staged on blue; smoke https://rel.arggonstores.com and https://rel.api.arggonstores.com, then run cutover, or discard to abandon it
stack: live=blue (was green); rollback with: stack.sh rollback green
stack: reprotect: {"phase":"reprotect","outcome":"reprotected","verified":true, …}
stack: verify after the rotation: {"phase":"verify","outcome":"verified","verified":true, …}
stack: the keys are rotated and the rotation is verified
stack: doctor found no blocking problem
stack: rotate-keys summary
stack:   protecting key: <key that was in the clear> (clear) before, <new key> (certificate) after
stack:   values re-protected: 3, with 0 compare-and-swap retries
stack:   values that decrypt: 3 of 3 before, 3 of 3 after
stack:   key files removed: key-<key that was in the clear>.xml
stack:   backups taken: db-<stamp>.age keys-<stamp>.age
stack:   reports kept in /opt/arggonstores/state/rotate-keys/<stamp>
stack:   Mercado Pago: no store has Mercado Pago enabled with an access token
```

The verify before the rotation says `notVerified` on a ring that still protects with a key in the clear, even when every value decrypts: the rotation is what turns it into `verified`.

A rotation is good when:

- the exit status is `0`;
- `create` says `created`, or `reused` when it went on from an earlier run;
- `reprotect` says `"verified":true`;
- the `verify` after the rotation says `"outcome":"verified"`;
- `values that decrypt` shows the same two numbers before and after, and they are equal;
- `key files removed` names the key that was in the clear, unless `--keep-clear-key` was given.

The lines about MercadoPago are information and never fail the command: a token that had stopped working before the rotation goes on not working after it, with the same answer on both lines.

## The reports

A phase writes its report as one JSON document on a single line of stdout, after `ROTATION-REPORT: `, and everything the application logs goes to stderr. A report names keys by identifier and never carries a protected value, a decrypted value, a token or key material. The exit status is `0` when the phase did what it was asked, `1` when it failed or could not verify, and `2` for a wrong command line.

| Phase | Writes | Outcomes |
|---|---|---|
| `inspect` | Nothing | `inspected` |
| `create` | A key file, protected with the certificate | `created`, `reused` or `nothingToDo` |
| `reprotect`, with `--no-retire` to keep the clear key | Every stored credential, one by one; the clear key file unless `--no-retire` | `reprotected` or `alreadyOnProtectingKey` |
| `verify` | Nothing | `verified` or `notVerified` |

A phase that cannot do its part refuses with an outcome that says why, exits with `1` and writes nothing: `certificateMissing`, `noProtectingKey`, `protectingKeyNotActive`, `protectingKeyNotProtectedAtRest`. `reprotect` that is left with a value it cannot read ends as `notVerified` and deletes nothing.

Every report is printed and kept, as it came, under `state/rotate-keys/<stamp>/` on the host: one file per phase that ran, in order, `1-inspect.json`, `2-verify.json`, `3-create.json`, `4-reprotect.json` and `5-verify.json`.

These are the keys of the report, with the names they come out with:

| Key | Meaning |
|---|---|
| `phase`, `outcome`, `exitCode` | The phase, what came of it, and the exit status of the process |
| `verified` | `reprotect` and `verify` only: whether every stored value decrypts and names a key that the certificate protects |
| `generatedAtUtc`, `keyDirectory`, `certificateConfigured` | When it ran, where the ring lives, and whether a certificate was configured |
| `error` | `type` and `message`, when the phase failed with an exception |
| `keys` | Every key of the ring: `id`, `file`, `createdAtUtc`, `activatedAtUtc`, `expiresAtUtc`, `revoked` and `atRest`, which is `certificate`, `clear` or `unknown` |
| `unloadedKeyFiles` | Key files on the volume that the API did not load: `file`, `id` and `atRest` |
| `protectingKeyId`, `protectingKeyAtRest` | The key the process protects new values with, and how it sits at rest |
| `clearKeyIds` | The keys whose file is in the clear, loaded by the API or not |
| `createdKeyId`, `reusedKeyId`, `newKeyLifetimeDays` | `create` only |
| `values` | Per column (`mercadoPagoAccessTokenEncrypted`, `mercadoPagoWebhookSecretEncrypted`, `mercadoPagoRefreshTokenEncrypted`, `federationApiKeyEncrypted`) and in `total`: `nonEmpty`, `decrypt`, `notDecrypting`, `onProtectingKey`, `onCertificateKeys`, and `keyIds`, a count per key that the values name |
| `failures` | `count`, `storeIds`, and `items` of `storeId`, `column` and `reason`, which is `doesNotDecrypt`, `unparseable`, `namesClearKey` or `namesUnknownKey` |
| `reprotected`, `compareAndSwapRetries` | `reprotect` only: how many values were stored again, and how many of them needed more than one attempt |
| `retire`, `removedFiles`, `clearKeysLeft` | `reprotect` only: whether it set out to delete, what it deleted, and which keys in the clear are left |
| `clearKeysStillNamed` | The keys in the clear that still name a stored value |
| `mercadoPago` | `verify` only: `checked`, `skipped`, and `stores`, one per store with MercadoPago enabled and an access token, each with `storeId`, `httpStatus`, `idMatches` and `error` |
| `antiforgery` | `verify` only: `checked`, `roundTrip` and the `keyId` of the token it issued |

### Running the phases by hand

A self-hosting deployment of the base `docker-compose.yml` with a certificate has the same ring and no `stack.sh`. The phases are arguments of the image, and this is their order:

```bash
docker compose run --rm --no-deps -T api --rotate-data-protection-keys inspect
docker compose run --rm --no-deps -T api --rotate-data-protection-keys create
docker compose up -d --wait api
docker compose run --rm --no-deps -T api --rotate-data-protection-keys reprotect
docker compose run --rm --no-deps -T api --rotate-data-protection-keys verify
```

Every API process has to be started again between `create` and `reprotect`: the one that protects with the new key is the one that re-protects, and `reprotect` refuses with `protectingKeyNotProtectedAtRest` while the process would protect with a key in the clear.

## Antiforgery tokens across the rotation

Both antiforgery tokens of a request, the one in the header and the one in the cookie, are protected with the ring. A token is in flight between the moment the Web fetches it and the moment its request reaches the API. Retiring the old key means that an API process which starts afterwards can no longer unprotect a token issued before, and refuses such a request as a forgery.

The Web does not keep the token for the session: `CustomerSessionState.GetAntiforgeryTokenAsync` fetches a fresh one from `GET /api/account/antiforgery/token` for every operation that needs it, and `AccountController` answers with a new one. So a request can only be refused when it carries a token issued before the clear key file was deleted and reaches an API process that started after it, which takes a process of the live colour starting again within the seconds that a token is in flight. The shopper sees that request fail once; the next operation brings a new token and works. Nothing has to be done about it.

A process that loaded the old key before it was deleted goes on accepting old tokens until it restarts, because the key stays in its memory. That is also why the command does not rely on a restart for the move: `reprotect` runs where the new key is already the one that protects.

Choose a time without traffic because of the two reloads of the edge, not because of the tokens. `verify` proves the path in a fresh process without starting a web server: it issues a token, sends it back and validates it, and reports the outcome in `antiforgery`.

## Keeping the clear key for later

`stack.sh rotate-keys --keep-clear-key` moves every credential to the new key and proves the move, and leaves the key file in the clear on the volume. The report says so: `reprotect` comes out with `"retire":false`, an empty `removedFiles` and the key in `clearKeysLeft`. The summary says that the file is still on disk and which run removes it.

It splits the change in two: the credentials first, and the deletion when nothing from before the rotation can still arrive. To retire the key afterwards, run `stack.sh rotate-keys` with no option. It stages and cuts over as the first run did, finds nothing to re-protect, reuses the key of the first run, and deletes the clear key file once everything decrypts. From then on a third run says that there is nothing to rotate.

The file does not go away any other way. The API never deletes a key, and deleting the file by hand skips the check that no stored value names it and the restart of every API process that loaded it.

## If it stops

The command exits with `1` and its last line says where. This is what each stop leaves and what to do next.

| Where it stopped | State of the stack | What to do |
|---|---|---|
| A refusal before the first phase | Untouched. The message says what is missing | Run `init`, record the backup image, cut over or discard the staged colour, or bring the schema to what the release expects, and run it again |
| The `verify` before the rotation finds a value that does not decrypt | Untouched | Those values do not come back with a rotation. Have those stores save their MercadoPago credentials again, then run the command |
| The backup | Untouched | Read what the backup printed. The backup timer fails the same way |
| `create` | Nothing to undo: at most a new key is on the volume, and nothing uses it. No colour was touched | Fix what the report says and run the command again: `create` reuses that key |
| `stage` or `cutover` | The idle colour is staged: `stack.sh plan` says so, and it may be running | `stack.sh discard` abandons the stage and `stack.sh cutover` finishes it, when that colour is healthy. Then run the command again: it refuses while a colour is staged |
| The colour it just left is still alive | The new colour is live, the stage is finished, nothing was re-protected and nothing was deleted | Run `stack.sh stop`, then `stack.sh start`, which brings the live colour back alone, then the command again |
| `reprotect` | The new colour is live. Every value it could re-protect is on the new key and nothing was deleted | The report names each value that is missing. Fix it and run the command again: it reuses the key |
| The `verify` after the rotation | The new colour is live, and the clear key file is gone if `reprotect` retired it | The report names what is missing. Fix it and run the command again, or [bring the deleted key file back](#bringing-a-deleted-key-file-back) |
| The last verify, when the key that protects new values is not protected with the certificate or a key file is still in the clear | The new colour is live. Nothing was deleted after the `reprotect` | Read `protectingKeyAtRest`, `clearKeyIds`, `clearKeysStillNamed` and `unloadedKeyFiles` in the reports, fix the cause, and run the command again |
| `doctor` | The rotation is done and verified, and the summary was printed | What `doctor` found is something else of the stack |

Waiting changes nothing after any of these stops: the rotation only moves when the command runs.

## Bringing a deleted key file back

The backup that the command takes before `create` holds the key ring of that moment, the key in the clear included, next to the dump of the database: `keys-<stamp>.age` with `db-<stamp>.age`. The summary of the rotation names the pair, and its `reprotect` report names in `removedFiles` the file it deleted.

Bring that file back when a stored value turns out to name the key after the rotation: `inspect` and `verify` report the value as `doesNotDecrypt`, and under `values` they count it for a key that is not among `keys`. Something protected it with the clear key after the file was deleted, from a process that had loaded the key before, which is why the command stops the colour it left before re-protecting anything. With the file back the value decrypts again, and `stack.sh rotate-keys` moves it to the new key and deletes the file a second time.

1. Take the backup of the rotation out of the volume of the backups and decrypt it into a directory of the deploy user. `backup-tar` wraps the file in a tar, so the file comes out of that tar first. `$BACKUP_IMAGE` is the backup image of the stack, which `stack.sh plan` lists as `BACKUP_IMAGE`. The container runs as the deploy user, the only one that can read the identity of the backups, which is `0400`:

    ```bash
    STACK_DIR=/opt/arggonstores bash /opt/arggonstores/current/stack.sh backup-tar keys-<stamp>.age > /tmp/keys.tar
    mkdir -m 700 /tmp/ring
    docker run --rm -i --user "$(id -u):$(id -g)" -v /opt/arggonstores/secrets/backup-age-identity:/id:ro -v /tmp/ring:/ring \
      --entrypoint sh "$BACKUP_IMAGE" -c "tar -xOf - keys-<stamp>.age | age -d -i /id - | tar -x -C /ring" < /tmp/keys.tar
    ls /tmp/ring
    ```

2. Copy that one file into the volume of the keys. `ls` of the step before shows every key of that moment: take the one the report named, not the others, because the keys that the certificate wrote since are the ones in use. The container runs as root because the key files belong to the user of the API, and it hands the new file to that user:

    ```bash
    docker run --rm --user 0:0 -v arggonstores_dataprotection_keys:/keys -v /tmp/ring:/ring:ro \
      --entrypoint sh "$BACKUP_IMAGE" -c "cp /ring/key-<identifier>.xml /keys/ && chown --reference=/keys /keys/key-<identifier>.xml && chmod 600 /keys/key-<identifier>.xml"
    rm -rf /tmp/ring /tmp/keys.tar
    ```

3. Run `stack.sh rotate-keys`. Each phase runs in a process that starts there, so `inspect` sees the key in the clear again and the values that decrypt with it, `create` reuses the key of the certificate, and the run ends by deleting the file again.

Going back to how everything was before the rotation takes the database too: restore `db-<stamp>.age` of the same backup as [Restoring on the same host](deploy-stack.md#restoring-on-the-same-host) describes, and bring the key file back before `stack.sh start`, because the values of that dump name it. That is the only undo the rotation has.

## Backups from before the rotation

Every dump taken before the rotation stores credentials protected with the clear key. Restoring one of them after the key was retired brings back values that name a key the volume no longer has, and `inspect` reports each of them as `doesNotDecrypt`. Bring the key file of that backup back [as above](#bringing-a-deleted-key-file-back) together with the dump, or save the MercadoPago credentials of every store again afterwards.

Retiring a key deletes its file from the volume and nothing else. The key stays inside every `keys-*.age` taken before the rotation: `stack.sh backup`, which the backup timer runs, removes the local copies older than `BACKUP_LOCAL_RETENTION_DAYS` and the remote ones older than `BACKUP_REMOTE_RETENTION_DAYS`, seven and thirty days unless the env file says otherwise, and a copy fetched from the host keeps it for as long as the copy lives. Each of those files is encrypted with the `age` identity of the host, so the key in the clear is readable there by whoever holds that identity. Shorten the retention, or delete those backups by hand, when closing that matters more than the recovery window.
