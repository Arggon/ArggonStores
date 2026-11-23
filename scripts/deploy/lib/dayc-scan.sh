









dayc_scan() {
  
  
  
  
  
  
  
  
  
  
  
  
  
  
  
  
  
  
  
  local log=$1 rc=${2-0} label=${3:-Day C log} line found bare ok
  local psql_pre='(psql:[^[:space:]]+:[0-9]+: )?'
  local re_p00="${psql_pre}NOTICE:  INFO P00 phase=dayB user=github-actions-arggonstores now_utc=[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}Z"
  local re_p06m="${psql_pre}NOTICE:  INFO P06m member=github-actions-arggonstores admin=t inherit=f set=f  \(PG16: creator gets ADMIN-only membership\)"
  local re_l1500="${psql_pre}NOTICE:  app role check passed: arggon_app and its members own nothing in public; the only accepted ADMIN member is the named migrator's admin-only membership \(\"github-actions-arggonstores\"\)"
  for s in \
    'option B exception EXPIRED' \
    'requires M57 in __EFMigrationsHistory (absent)' \
    'option B exception inert'
  do
    if grep -qF -- "$s" "$log"; then
      echo "STOP: Day C log contains '$s'" >&2
      exit 1
    fi
  done
  while IFS= read -r line || [ -n "$line" ]; do
    if printf '%s\n' "$line" | grep -qiF 'fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc'; then
      echo "STOP: Day C log names fc7e6736-ad57-4d7d-b6b5-b9a68029d9bc" >&2
      exit 1
    fi
    if printf '%s\n' "$line" | grep -qF 'github-actions-arggonstores'; then
      bare=$line
      printf '%s\n' "$line" | grep -qE '^psql:[^[:space:]]+:[0-9]+: ' \
        && bare=$(printf '%s\n' "$line" | sed -E 's/^psql:[^[:space:]]+:[0-9]+: //')
      ok=0
      if [ "$label" = "postchecks (P07)" ]; then
        if printf '%s\n' "$line" | grep -Exq "$re_p00|$re_p06m"; then
          ok=1
        elif grep -Fxq -- "$bare" <<'P07ALLOW'
NOTICE:  PASS P07 public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.purge_state_transition(uuid,text,text,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public
NOTICE:  PASS P07 public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
NOTICE:  PASS P07 public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
NOTICE:  PASS P07 public.subscription_constancia_retention_audit() owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
NOTICE:  PASS P07 public.subscription_constancia_release_legal_hold(uuid,text,uuid) owner=github-actions-arggonstores owner_login=t api_exec=f config=search_path=pg_catalog, public, pg_temp
P07ALLOW
        then
          ok=1
        fi
      elif [ "$label" = "check-app-role" ]; then
        if printf '%s\n' "$line" | grep -Exq "$re_l1500"; then
          ok=1
        elif grep -Fxq -- "$bare" <<'RD2ALLOW'
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, integer) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_credit_note_mark_authorized(uuid, text, date, date, text, text, text, text, text, text, text) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_invoice_attempts_purge_expired(uuid, date, integer) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.platform_subscription_invoice_mark_authorized(uuid, text, date, date, text, text, text, text, text, text, text) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_authorization_mint(uuid, text, text, text, bigint, text, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_state_ensure_pending(uuid, timestamp with time zone, timestamp with time zone) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_state_mark_export_completed(uuid, timestamp with time zone, timestamp with time zone, text, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.purge_state_transition(uuid, text, text, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.subscription_constancia_release_legal_hold(uuid, text, uuid) owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2: SECURITY DEFINER helper public.subscription_constancia_retention_audit() owner "github-actions-arggonstores" can LOGIN: accepted only as the -v migrator, temporary until the NOLOGIN owner D3
NOTICE:  R-D2 SECURITY DEFINER owner exception active: 10 of 10 named helpers owned by the LOGIN migrator "github-actions-arggonstores", temporary until the NOLOGIN owner D3
RD2ALLOW
        then
          ok=1
        fi
      fi
      if [ "$ok" -ne 1 ]; then
        echo "STOP: Day C log names github-actions-arggonstores outside the allowlisted line shapes" >&2
        exit 1
      fi
    fi
  done < "$log"
  if ! grep -qF 'option B accepted by Gonzalo 2026-11-10 09:45 ART (#1291)' "$log"; then
    if grep -qE 'ERROR:|FATAL:|psql: error' "$log"; then
      echo "STOP: $label psql ERROR (rc=$rc)" >&2
      grep -E 'ERROR:|FATAL:|psql: error' "$log" | head -3 >&2
      exit 1
    fi
    if [ "$rc" -ne 0 ]; then
      echo "STOP: $label failed (rc=$rc)" >&2
      exit 1
    fi
    echo "STOP: missing option B accepted by Gonzalo header" >&2
    exit 1
  fi
  found=$(grep -E 'option B L[0-9]+ accepted:' "$log" || true)
  if [ -n "$found" ]; then
    while IFS= read -r line; do
      bare=$line
      printf '%s\n' "$line" | grep -qE '^psql:[^[:space:]]+:[0-9]+: ' \
        && bare=$(printf '%s\n' "$line" | sed -E 's/^psql:[^[:space:]]+:[0-9]+: //')
      grep -Fxq -- "$bare" <<'LALLOW' \
        || { echo "STOP: option B accepted line is not one of the 30 exact L1/L2/L3 lines" >&2; exit 1; }
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.purge_state_transition(uuid,text,text,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.subscription_constancia_retention_audit() via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L1 accepted: "api_identity-zte5gyclyjcfe" on public.subscription_constancia_release_legal_hold(uuid,text,uuid) via INHERIT membership "api_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.purge_state_transition(uuid,text,text,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.subscription_constancia_retention_audit() via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L2 accepted: "db_scripts_identity-zte5gyclyjcfe" on public.subscription_constancia_release_legal_hold(uuid,text,uuid) via INHERIT membership "db_scripts_identity-zte5gyclyjcfe" -> azure_pg_admin (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_authorization_mint(uuid,text,text,text,bigint,text,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_state_mark_export_completed(uuid,timestamp with time zone,timestamp with time zone,text,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_state_ensure_pending(uuid,timestamp with time zone,timestamp with time zone) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.purge_state_transition(uuid,text,text,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_invoice_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_credit_note_mark_authorized(uuid,text,date,date,text,text,text,text,text,text,text) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_invoice_attempts_purge_expired(uuid,date,integer) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.platform_subscription_credit_note_attempts_purge_expired(uuid,date,integer) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.subscription_constancia_retention_audit() via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
NOTICE:  strict DEFINER EXECUTE: option B L3 accepted: azure_pg_admin on public.subscription_constancia_release_legal_hold(uuid,text,uuid) via platform-implicit path (no ACL entry, no membership; pg_has_role USAGE into the owner and arggon_app) (expires c_dayc_expiry 2026-11-26)
LALLOW
    done <<FOUND
$found
FOUND
  fi
}
