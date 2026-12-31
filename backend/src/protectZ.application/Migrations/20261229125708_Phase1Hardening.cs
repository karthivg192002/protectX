using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace protectZ.application.Migrations
{
    /// <inheritdoc />
    public partial class Phase1Hardening : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_platform_audit_events_action",
                schema: "public",
                table: "platform_audit_events");

            migrationBuilder.DropCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events");

            migrationBuilder.AddColumn<Guid>(
                name: "invited_by",
                schema: "public",
                table: "invitations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_platform_audit_events_action",
                schema: "public",
                table: "platform_audit_events",
                sql: "action IN ('operator_granted', 'operator_revoked', 'user_disabled', 'user_enabled', 'user_unlocked', 'sessions_ended', 'mfa_reset')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events",
                sql: "event IN ('registration_requested', 'registration_throttled', 'email_verified', 'login_succeeded', 'login_failed', 'login_locked', 'refresh_token_reused', 'session_revoked', 'password_reset_requested', 'password_reset_throttled', 'password_reset', 'mfa_enabled', 'mfa_failed', 'recovery_code_used', 'account_locked', 'account_unlocked', 'mfa_disabled', 'mfa_reset', 'organization_created', 'invitation_sent')");

            // Policies named the tenant only, not the role (review finding R11). sm_migrator needs them for seeded rows and
            // because the functions below run as their owner. The functions return positions and hashes, never entries.
            migrationBuilder.Sql("""
                DO $$ DECLARE t text; BEGIN
                  FOR t IN SELECT tablename FROM pg_policies WHERE schemaname = 'public' AND policyname = 'tenant_isolation' LOOP
                    EXECUTE format('ALTER POLICY tenant_isolation ON public.%I TO sm_app, sm_migrator', t);
                  END LOOP;
                END $$;

                GRANT DELETE ON public.user_tokens, public.user_sessions, public.user_mfa_methods, public.user_recovery_codes TO sm_auth;
                GRANT DELETE ON public.asset_tags TO sm_app;

                CREATE FUNCTION public.audit_log_heads(ids uuid[])
                  RETURNS TABLE (organization_id uuid, sequence bigint, hash text)
                  LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                #variable_conflict use_column
                DECLARE previous text := current_setting('app.tenant_id', true); org uuid;
                BEGIN
                  IF cardinality(ids) > 500 THEN RAISE EXCEPTION 'at most 500 organizations at a time'; END IF;
                  FOREACH org IN ARRAY coalesce(ids, '{}') LOOP
                    PERFORM set_config('app.tenant_id', org::text, true);
                    RETURN QUERY SELECT a.organization_id, a.chain_seq, encode(a.hash, 'hex') FROM public.audit_logs a
                      WHERE a.organization_id = org ORDER BY a.chain_seq DESC LIMIT 1;
                  END LOOP;
                  PERFORM set_config('app.tenant_id', coalesce(previous, ''), true);
                END $$;

                -- The hash is calculated from the entry, so a changed entry is found even if its stored hash was left alone.
                CREATE FUNCTION public.audit_log_hashes_at(ids uuid[], sequences bigint[])
                  RETURNS TABLE (organization_id uuid, sequence bigint, hash text)
                  LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                #variable_conflict use_column
                DECLARE previous text := current_setting('app.tenant_id', true);
                BEGIN
                  IF cardinality(ids) > 500 OR cardinality(ids) <> cardinality(sequences) THEN RAISE EXCEPTION 'at most 500 pairs at a time'; END IF;
                  FOR i IN 1 .. coalesce(cardinality(ids), 0) LOOP
                    PERFORM set_config('app.tenant_id', ids[i]::text, true);
                    RETURN QUERY SELECT a.organization_id, a.chain_seq, encode(public.audit_log_hash(a), 'hex') FROM public.audit_logs a
                      WHERE a.organization_id = ids[i] AND a.chain_seq = sequences[i];
                  END LOOP;
                  PERFORM set_config('app.tenant_id', coalesce(previous, ''), true);
                END $$;

                CREATE FUNCTION public.platform_audit_check(org uuid)
                  RETURNS TABLE (valid boolean, entries bigint, first_invalid_sequence bigint, last_sequence bigint, last_hash text)
                  LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                #variable_conflict use_column
                DECLARE previous text := current_setting('app.tenant_id', true);
                BEGIN
                  PERFORM set_config('app.tenant_id', org::text, true);
                  RETURN QUERY
                    SELECT count(*) FILTER (WHERE e.bad) = 0, count(*), min(e.chain_seq) FILTER (WHERE e.bad), max(e.chain_seq),
                           encode((array_agg(e.hash ORDER BY e.chain_seq DESC))[1], 'hex')
                    FROM (SELECT a.chain_seq, a.hash,
                                 a.chain_seq <> row_number() OVER chain OR a.prev_hash IS DISTINCT FROM lag(a.hash) OVER chain
                                   OR a.hash <> public.audit_log_hash(a) AS bad
                          FROM public.audit_logs a WHERE a.organization_id = org
                          WINDOW chain AS (ORDER BY a.chain_seq)) AS e;
                  PERFORM set_config('app.tenant_id', coalesce(previous, ''), true);
                END $$;

                REVOKE ALL ON FUNCTION public.audit_log_heads(uuid[]), public.audit_log_hashes_at(uuid[], bigint[]), public.platform_audit_check(uuid) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION public.audit_log_heads(uuid[]), public.audit_log_hashes_at(uuid[], bigint[]), public.platform_audit_check(uuid) TO sm_ops;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // An operator's MFA reset is not deleted: with such rows the constraint below fails and the rollback stops.
            migrationBuilder.Sql("""
                DROP FUNCTION public.platform_audit_check(uuid);
                DROP FUNCTION public.audit_log_hashes_at(uuid[], bigint[]);
                DROP FUNCTION public.audit_log_heads(uuid[]);
                REVOKE DELETE ON public.asset_tags FROM sm_app;
                REVOKE DELETE ON public.user_tokens, public.user_sessions, public.user_mfa_methods, public.user_recovery_codes FROM sm_auth;
                DO $$ DECLARE t text; BEGIN
                  FOR t IN SELECT tablename FROM pg_policies WHERE schemaname = 'public' AND policyname = 'tenant_isolation' LOOP
                    EXECUTE format('ALTER POLICY tenant_isolation ON public.%I TO PUBLIC', t);
                  END LOOP;
                END $$;
                DELETE FROM public.auth_events WHERE event IN ('mfa_disabled', 'mfa_reset', 'organization_created', 'invitation_sent');
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_platform_audit_events_action",
                schema: "public",
                table: "platform_audit_events");

            migrationBuilder.DropCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events");

            migrationBuilder.DropColumn(
                name: "invited_by",
                schema: "public",
                table: "invitations");

            migrationBuilder.AddCheckConstraint(
                name: "ck_platform_audit_events_action",
                schema: "public",
                table: "platform_audit_events",
                sql: "action IN ('operator_granted', 'operator_revoked', 'user_disabled', 'user_enabled', 'user_unlocked', 'sessions_ended')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_auth_events_event",
                schema: "public",
                table: "auth_events",
                sql: "event IN ('registration_requested', 'registration_throttled', 'email_verified', 'login_succeeded', 'login_failed', 'login_locked', 'refresh_token_reused', 'session_revoked', 'password_reset_requested', 'password_reset_throttled', 'password_reset', 'mfa_enabled', 'mfa_failed', 'recovery_code_used', 'account_locked', 'account_unlocked')");
        }
    }
}
