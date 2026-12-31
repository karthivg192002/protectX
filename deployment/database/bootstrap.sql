-- Prepares an empty database for migrations. Run once with psql as an administrator, connected to that database.
-- Passwords come from the environment. Running it again only resets the role passwords and grants.
\set ON_ERROR_STOP on
-- An unset variable stays empty, and is then refused below.
\set migrator_password ''
\set app_password ''
\set auth_password ''
\set ops_password ''
\getenv migrator_password SM_MIGRATOR_PASSWORD
\getenv app_password SM_APP_PASSWORD
\getenv auth_password SM_AUTH_PASSWORD
\getenv ops_password SM_OPS_PASSWORD

-- PostgreSQL would accept an empty password and remove the role's password instead.
SELECT '' IN (:'migrator_password', :'app_password', :'auth_password', :'ops_password') AS password_missing \gset
\if :password_missing
  \warn 'Set SM_MIGRATOR_PASSWORD, SM_APP_PASSWORD, SM_AUTH_PASSWORD and SM_OPS_PASSWORD first. Nothing was changed.'
  -- Not \quit, which would report success.
  DO $$ BEGIN RAISE EXCEPTION 'a role password is empty'; END $$;
\endif

SELECT format('CREATE ROLE %I', name)
FROM unnest(ARRAY['sm_migrator', 'sm_app', 'sm_auth', 'sm_ops']) AS name
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = name) \gexec

ALTER ROLE sm_migrator LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD :'migrator_password';
ALTER ROLE sm_app      LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD :'app_password';
ALTER ROLE sm_auth     LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD :'auth_password';
ALTER ROLE sm_ops      LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE PASSWORD :'ops_password';

REVOKE ALL ON DATABASE :"DBNAME" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"DBNAME" TO sm_migrator, sm_app, sm_auth, sm_ops;
REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO sm_migrator;
GRANT USAGE ON SCHEMA public TO sm_app, sm_auth, sm_ops;

-- Installed here so that the migrator needs no right to create objects outside the public schema.
CREATE EXTENSION IF NOT EXISTS citext WITH SCHEMA public;
