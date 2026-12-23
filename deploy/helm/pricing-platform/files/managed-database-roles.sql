\getenv owner_password OWNER_PASSWORD
\getenv runtime_password RUNTIME_PASSWORD
SELECT format('CREATE ROLE %I LOGIN', role) FROM (VALUES (:'owner'), (:'runtime')) AS wanted (role)
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = role) \gexec
ALTER ROLE :"owner" PASSWORD :'owner_password';
ALTER ROLE :"runtime" PASSWORD :'runtime_password';
GRANT :"owner" TO CURRENT_USER;
GRANT CONNECT, CREATE ON DATABASE :"owner" TO :"owner";
GRANT CONNECT ON DATABASE :"owner" TO :"runtime";
SELECT format('CREATE SCHEMA %I AUTHORIZATION %I', :'owner', :'owner')
WHERE NOT EXISTS (SELECT FROM pg_namespace WHERE nspname = :'owner') \gexec
SET ROLE :"owner";
GRANT USAGE ON SCHEMA :"owner" TO :"runtime";
ALTER DEFAULT PRIVILEGES IN SCHEMA :"owner" GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO :"runtime";
ALTER DEFAULT PRIVILEGES IN SCHEMA :"owner" GRANT USAGE, SELECT ON SEQUENCES TO :"runtime";
RESET ROLE;
ALTER ROLE :"runtime" SET search_path TO :"owner";
