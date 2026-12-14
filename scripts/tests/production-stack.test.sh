#!/usr/bin/env bash

set -uo pipefail

root="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)}"
stack="$root/compose/production"

if ! docker compose version >/dev/null 2>&1; then
  echo "production-stack: docker compose is required" >&2
  exit 1
fi

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
mkdir -p "$tmp/edge" "$tmp/secrets" "$tmp/env"
: > "$tmp/edge/Caddyfile"
: > "$tmp/secrets/backup-age-identity"
printf 'Jwt__Secret=%s\n' "harness-only-value-with-more-than-32-characters" > "$tmp/env/app.env"
tr -d '\r' < "$stack/.env.example" \
  | sed "s#^STACK_DIR=.*#STACK_DIR=$tmp#; s#^APP_ENV_FILE=.*#APP_ENV_FILE=$tmp/env/app.env#" > "$tmp/stack.env"

docker compose -p stacktest -f "$stack/docker-compose.yml" --env-file "$tmp/stack.env" \
  --profile blue --profile green --profile ops config --format json > "$tmp/config.json" 2> "$tmp/config.err" \
  || { echo "FAIL docker compose config rejects the production stack: $(head -n 3 "$tmp/config.err")"; exit 1; }
grep -v '^API_JOBS_' "$tmp/stack.env" > "$tmp/jobs.env"
for jobs in default green-off; do
  [ "$jobs" = default ] || printf 'API_JOBS_GREEN=false\n' >> "$tmp/jobs.env"
  docker compose -p stacktest -f "$stack/docker-compose.yml" --env-file "$tmp/jobs.env" \
    --profile blue --profile green config --format json > "$tmp/config-$jobs.json" 2> "$tmp/jobs.err" \
    || { echo "FAIL docker compose config rejects the production stack with the jobs $jobs: $(head -n 3 "$tmp/jobs.err")"; exit 1; }
done
JWT_SECRET=harness-only-value-with-more-than-32-characters docker compose -p basetest -f "$root/docker-compose.yml" \
  config --format json > "$tmp/base.json" 2> "$tmp/base.err" \
  || { echo "FAIL docker compose config rejects the self-hosting base: $(head -n 3 "$tmp/base.err")"; exit 1; }

caddy_vars='${CADDY_GLOBAL_OPTIONS} ${SITE_ADDRESS} ${API_ADDRESS} ${REL_SITE_ADDRESS} ${REL_API_ADDRESS} ${WEB_UPSTREAM} ${API_UPSTREAM} ${STAGED_WEB_UPSTREAM} ${STAGED_API_UPSTREAM}'
echo "skipped" > "$tmp/caddy.status"
if command -v envsubst >/dev/null 2>&1; then
  (
    set -a
    . <(grep -E '^(ACME_EMAIL|SITE_ADDRESS|API_ADDRESS|REL_SITE_ADDRESS|REL_API_ADDRESS|WEB_UPSTREAM|API_UPSTREAM|STAGED_WEB_UPSTREAM|STAGED_API_UPSTREAM)=' "$tmp/stack.env")
    set +a
    export CADDY_GLOBAL_OPTIONS="email $ACME_EMAIL"
    tr -d '\r' < "$stack/Caddyfile.template" | envsubst "$caddy_vars"
  ) > "$tmp/Caddyfile"
  if [ -z "${SKIP_CADDY_VALIDATE:-}" ]; then
    if caddy_out="$(docker run --rm -v "$tmp/Caddyfile:/etc/caddy/Caddyfile:ro" caddy:2-alpine \
        caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile 2>&1)"; then
      echo "ok" > "$tmp/caddy.status"
    else
      printf 'fail: %s\n' "$(printf '%s' "$caddy_out" | grep -v '^{"level":"info"' | tail -n 2 | tr '\n' ' ' | cut -c1-200)" > "$tmp/caddy.status"
    fi
  fi
fi

python3 -I - "$tmp/config.json" "$tmp/base.json" "$stack" "$tmp/Caddyfile" "$(cat "$tmp/caddy.status")" "$tmp/config-default.json" "$tmp/config-green-off.json" <<'PY'
import json, re, sys

config = json.load(open(sys.argv[1]))
base = json.load(open(sys.argv[2]))
stack = sys.argv[3]
caddy_status = sys.argv[5]
services = config["services"]
passed = failed = 0

def check(name, condition, detail=""):
    global passed, failed
    if condition:
        passed += 1
        print(f"ok   {name}")
    else:
        failed += 1
        print(f"FAIL {name}{(' (' + detail + ')') if detail else ''}")

def read(name):
    with open(f"{stack}/{name}", encoding="utf-8", newline="") as handle:
        return handle.read().replace("\r\n", "\n")

def limit(service):
    return int(service["deploy"]["resources"]["limits"]["memory"])

check("caddy validates the rendered Caddyfile", caddy_status == "ok", caddy_status)

check("the stack has the eight services",
      set(services) == {"edge", "postgres", "api-blue", "api-green", "web-blue", "web-green", "migrate", "backup"},
      ", ".join(sorted(services)))

published = {name: sorted(str(port["published"]) for port in service.get("ports", []))
             for name, service in services.items() if service.get("ports")}
check("only the edge publishes ports", set(published) == {"edge"}, ", ".join(sorted(published)))
check("the edge publishes 80 and 443 only", published.get("edge") == ["443", "443", "80"], ", ".join(published.get("edge", [])))

postgres = services["postgres"]
check("postgres is the major of production", postgres["image"].startswith("postgres:16"), postgres["image"])
check("postgres is only on the internal network", set(postgres["networks"]) == {"data"}, ", ".join(postgres["networks"]))
check("the data network is internal", config["networks"]["data"].get("internal") is True)
check("the edge network reaches the internet", not config["networks"]["edge"].get("internal", False))
check("postgres keeps a superuser apart from the migrator and the runtime roles",
      set(postgres["environment"]) == {"POSTGRES_DB", "POSTGRES_PASSWORD", "POSTGRES_OWNER_PASSWORD", "POSTGRES_APP_PASSWORD"},
      ", ".join(sorted(postgres["environment"])))
check("postgres has a memory limit", limit(postgres) > 0)

for colour in ("blue", "green"):
    api = services[f"api-{colour}"]
    mounts = [f"{volume['source']}:{volume['target']}" for volume in api["volumes"]]
    check(f"api-{colour} shares the key ring volume", "dataprotection_keys:/var/lib/arggonstores/dataprotection-keys" in mounts, ", ".join(mounts))
    check(f"api-{colour} never migrates at startup",
          api["environment"].get("Database__AutoMigrate") == "false" and api["environment"].get("Database__SeedData") == "false")
    check(f"api-{colour} runs as Production", api["environment"].get("ASPNETCORE_ENVIRONMENT") == "Production")
    check(f"api-{colour} connects with the runtime role", "Username=arggonstores_app;" in api["environment"]["ConnectionStrings__DefaultConnection"])
    check(f"api-{colour} trusts the Docker networks only", api["environment"].get("ForwardedHeaders__KnownNetworks__0") == "172.16.0.0/12")
    check(f"api-{colour} belongs to the {colour} profile only", api.get("profiles") == [colour])
    check(f"api-{colour} has a memory limit", limit(api) > 0)
    check(f"api-{colour} reads the application settings from the private file",
          api["environment"].get("Jwt__Secret") == "harness-only-value-with-more-than-32-characters")
    cert_mounts = [volume for volume in api["volumes"]
                   if volume.get("type") == "bind" and volume["target"] == "/var/lib/arggonstores/dataprotection-certificates"]
    check(f"api-{colour} reads its certificate from the private directory of the host",
          len(cert_mounts) == 1 and cert_mounts[0]["source"].endswith("/secrets/dataprotection")
          and cert_mounts[0].get("read_only") is True and cert_mounts[0].get("bind", {}).get("create_host_path") is False,
          ", ".join(str(volume) for volume in cert_mounts))
    check(f"api-{colour} protects the key ring with the certificate of the stack",
          api["environment"].get("DataProtection__CertificatePath") == "/var/lib/arggonstores/dataprotection-certificates/certificate.pfx"
          and api["environment"].get("DataProtection__CertificatePassword") == "replace-with-the-generated-password")
    check(f"api-{colour} takes the certificate of a rotation from the env file",
          api["environment"].get("DataProtection__PreviousCertificatePath") == ""
          and api["environment"].get("DataProtection__PreviousCertificatePassword") == "")
    web = services[f"web-{colour}"]
    check(f"web-{colour} serves the cloud",
          web["environment"].get("DEPLOYMENT_MODE") == "Cloud" and web["environment"].get("MARKETPLACE_ENABLED") == "true"
          and web["environment"].get("STOREFRONT_ENABLED") == "true")
    check(f"web-{colour} belongs to the {colour} profile only", web.get("profiles") == [colour])
    check(f"web-{colour} has a memory limit and never sees the application secrets",
          limit(web) > 0 and "Jwt__Secret" not in web["environment"])

def api_jobs(path):
    with open(path) as handle:
        return {name: service["environment"].get("Jobs__Enabled")
                for name, service in json.load(handle)["services"].items() if name.startswith("api-")}

for jobs, path, expected in ((
        "default", sys.argv[6], {"api-blue": "true", "api-green": "true"}),
        ("green-off", sys.argv[7], {"api-blue": "true", "api-green": "false"})):
    rendered = api_jobs(path)
    check(f"with the jobs {jobs} each colour reads its own Jobs__Enabled", rendered == expected,
          ", ".join(f"{name}={value}" for name, value in sorted(rendered.items())))
green_off = json.load(open(sys.argv[7]))["services"]
check("switching the jobs of one colour off changes no other setting of it",
      {key: value for key, value in green_off["api-green"]["environment"].items() if key != "Jobs__Enabled"}
      == {key: value for key, value in services["api-green"]["environment"].items() if key != "Jobs__Enabled"}
      and green_off["api-blue"]["environment"] == services["api-blue"]["environment"])

for name in ("api-blue", "api-green", "web-blue", "web-green", "migrate", "backup"):
    check(f"{name} is pinned by digest", "@sha256:" in services[name]["image"], services[name]["image"])

migrate = services["migrate"]
owner_connection = migrate["environment"]["ConnectionStrings__DefaultConnection"]
check("migrate connects with the migrator role", "Username=arggonstores_owner;" in owner_connection and "Password=" in owner_connection)
check("migrate is only on the internal network", set(migrate["networks"]) == {"data"}, ", ".join(migrate["networks"]))
check("migrate lists the schema unless told otherwise", migrate["command"] == ["list"], " ".join(migrate["command"]))
check("migrate and backup never restart", migrate["restart"] == "no" and services["backup"]["restart"] == "no")

backup = services["backup"]
keys_mounts = [volume for volume in backup["volumes"] if volume["source"] == "dataprotection_keys"]
check("backup mounts the key ring read-only",
      len(keys_mounts) == 1 and keys_mounts[0]["target"] == "/keys" and keys_mounts[0].get("read_only") is True)
check("backup restores as the migrator role",
      backup["environment"].get("PGUSER") == "arggonstores_owner" and backup["environment"].get("RESTORE_OWNER_ROLE") == "arggonstores_owner")
check("the restore flags are never part of the stack configuration",
      not {"RESTORE_CLEAN", "RESTORE_NO_PRIVILEGES"} & set(backup["environment"]))
check("the backup container runs as root to read the keys of the API", backup.get("user") == "0:0")
check("the backup container drops every capability", backup.get("cap_drop") == ["ALL"])
check("the backup container keeps only the capability that reaches the files of other users", backup.get("cap_add") == ["DAC_OVERRIDE"])
check("the backup container cannot gain privileges", backup.get("security_opt") == ["no-new-privileges:true"])
check("the backup container runs on a read-only filesystem", backup.get("read_only") is True)
check("the backup container only writes to the backups volume and a tmpfs",
      [volume["target"] for volume in backup["volumes"] if not volume.get("read_only")] == ["/backups"] and [entry.partition(":")[0] for entry in backup.get("tmpfs", [])] == ["/tmp"])
cert_mounts = [volume for volume in backup["volumes"]
               if volume.get("type") == "bind" and volume["target"] == "/certs"]
check("backup reads the certificate from the same private directory of the host",
      len(cert_mounts) == 1 and cert_mounts[0]["source"].endswith("/secrets/dataprotection")
      and cert_mounts[0].get("read_only") is True and cert_mounts[0].get("bind", {}).get("create_host_path") is False,
      ", ".join(str(volume) for volume in cert_mounts))

not_set_in_production = {
    "Billing__SubscriptionsEnabled", "CloudFederation__Enabled", "CloudFederation__Endpoint",
    "CloudFederation__PublicStorefrontUrl", "CloudFederation__SyncIntervalMinutes", "Deployment__Mode",
    "Features__Marketplace__Enabled", "Features__Storefront__Enabled",
}
app_env = {}
for line in read("app.env.example").splitlines():
    if line.strip():
        key, _, value = line.partition("=")
        app_env[key] = value
check("app.env.example holds only environment keys",
      all(re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*", key) for key in app_env), ", ".join(sorted(app_env)[:5]))
secrets = ("Jwt__Secret", "MercadoPagoApplication__AccessToken", "MercadoPagoApplication__ClientSecret",
           "PlatformMercadoPago__AccessToken", "PlatformMercadoPago__WebhookSecret",
           "PosSettings__MercadoPago__WebhookSecret", "SEED_DEFAULT_PASSWORD")
filled = sorted(key for key, value in app_env.items()
                if value and (key in secrets or key.lower().endswith(("secret", "password")) or key.endswith("AccessToken")))
check("app.env.example names every production secret and leaves them empty", not filled and not set(secrets) - set(app_env), ", ".join(filled + sorted(set(secrets) - set(app_env))))
check("no application secret is written in the stack file", "Jwt__Secret" not in read("docker-compose.yml"))
production_keys = set(services["api-blue"]["environment"]) | set(app_env)
missing = sorted(set(base["services"]["api"]["environment"]) - production_keys - not_set_in_production)
check("every self-hosting API setting exists in production or is listed as not set there", not missing, ", ".join(missing))

composed = read("docker-compose.yml") + read("Caddyfile.template")
referenced = set(re.findall(r"\$\{([A-Z][A-Z0-9_]*)", composed)) - {"CADDY_GLOBAL_OPTIONS"}
listed = {line.partition("=")[0] for line in read(".env.example").splitlines() if line.strip()}
unlisted = sorted(referenced - listed)
check(".env.example lists every variable the stack references", not unlisted, ", ".join(unlisted))
check(".env.example keeps its place holders", "@sha256:replace" in read(".env.example") and "replace-with-" in read(".env.example"))

caddy = read("Caddyfile.template")
for address in ("SITE_ADDRESS", "API_ADDRESS", "REL_SITE_ADDRESS", "REL_API_ADDRESS"):
    check(f"the edge serves ${{{address}}}", f"${{{address}}} {{" in caddy)
check("the staged hosts point at the staged colour", "${STAGED_API_UPSTREAM}" in caddy and "${STAGED_WEB_UPSTREAM}" in caddy)
check("the API upstream is health checked", "health_uri /health/live" in caddy)
check("the renderer derives the edge options from STACK_TLS and ACME_EMAIL",
      "${CADDY_GLOBAL_OPTIONS}" in caddy and "email " not in caddy and "CADDY_GLOBAL_OPTIONS=" not in read(".env.example"))
check("the stack chooses between ACME and internal certificates", read(".env.example").count("STACK_TLS=") == 1)
rendered = open(sys.argv[4], encoding="utf-8").read()
check("the rendered Caddyfile has no variable left", not re.search(r"\$\{[A-Z_]+\}", rendered), rendered[:120])
check("the edge reaches the colours inside the network", "reverse_proxy api-blue:8080" in rendered and "reverse_proxy web-blue:8080" in rendered)

init = read("postgres-init/10-roles.sh")
owner = re.search(r"CREATE ROLE %I (LOGIN [A-Z ]+PASSWORD %L)", init)
check("the migrator creates roles and databases but is never a superuser",
      bool(owner) and "CREATEDB CREATEROLE" in owner.group(1) and "SUPERUSER" not in owner.group(1).replace("NOSUPERUSER", ""))
check("the migrator owns the application database", 'ALTER DATABASE :"db" OWNER TO :"owner";' in init)
check("the migrator creates the runtime role, as on Azure",
      init.index('SET ROLE :"owner";') < init.index(":'app_role' || ' NOLOGIN") < init.rindex(":'app_role'")
      and "RESET ROLE" not in init)
check("the runtime role is the one the release kit creates",
      "CREATE ROLE ' || :'app_role' || ' NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS'" in init)
check("the runtime login inherits the runtime role", "WITH INHERIT TRUE" in init and "NOINHERIT" not in init)
check("the role script runs once at first boot, as the instance superuser",
      init.startswith("#!/bin/bash\nset -euo pipefail") and "--username postgres" in init)
check("the passwords travel as psql variables",
      '--set="owner_password=$POSTGRES_OWNER_PASSWORD"' in init and '--set="app_password=$POSTGRES_APP_PASSWORD"' in init
      and "%L" in init and "PASSWORD '$" not in init)

script = read("backup/backup.sh")
check("backup.sh fails on the first error", script.startswith("#!/bin/bash\nset -euo pipefail"))
check("backups are encrypted before they are written", 'age --recipient "$BACKUP_AGE_RECIPIENT" --output "/backups/db-' in script)
check("the keys backup carries the certificate that decrypts the ring",
      '[ -f /certs/certificate.pfx ]' in script and 'tar -C /certs -cf - certificate.pfx' in script)
check("the keys backup never carries a password", "PASSWORD" not in script)
check("a restore never takes the owners of the dump", "--no-owner --role" in script)
check("a restore keeps the privileges and the live objects unless asked",
      '"${RESTORE_NO_PRIVILEGES:-0}" = "1" ] && options+=(--no-privileges)' in script
      and '"${RESTORE_CLEAN:-0}" = "1" ] && options+=(--clean --if-exists)' in script)
check("a restore is one transaction, so a failure leaves the database as it was",
      '--role "${RESTORE_OWNER_ROLE:?}" --single-transaction' in script)
check("a restore can take the list of the entries to put back",
      '[ -n "$list" ] && options+=(--use-list="$list")' in script and 'restore_file "${2:-}" "${3:-}"' in script)
check("verify restores into a scratch database", 'createdb "$scratch"' in script and 'dropdb --if-exists "$scratch"' in script)
dockerfile = read("backup.Dockerfile")
check("the backup image is the postgres major with age and rclone", "FROM postgres:16-bookworm" in dockerfile and "age rclone" in dockerfile)
check("the backup image leaves the user to the stack", "USER " not in dockerfile)

print()
print(f"production-stack: {passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
PY
