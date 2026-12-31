# SentinelMesh

Status and evidence: `docs/06-implementation/05-implementation-tracker.md`. Still to do: `docs/06-implementation/09-pending-work.md`.

## Run (needs .NET 10 SDK)
    dotnet build backend/protectZ.slnx
    scripts/test.sh               # build, unit, integration, boundary and health tests
    scripts/test-database.sh      # database tests on a temporary PostgreSQL 18 (part of test.sh; set PROTECTZ_TEST_RABBITMQ to include the broker)
    scripts/db-migrate.sh         # apply migrations as sm_migrator
    scripts/security-scan.sh      # Linux x64
    scripts/dev-up.sh             # local services in Docker; fills missing passwords in deployment/docker/.env
    scripts/image-scan.sh         # builds the API and web images and scans them; needs Docker
    scripts/agent-publish.sh      # the agent for Linux and Windows, into dist/agent

Backend: `protectZ.api` → `protectZ.application` → `protectZ.domain`, one folder per module. The agent for monitored servers is a program of its own in `agent/`.

## Run the API locally (PowerShell, PostgreSQL 18, empty database `protect_z`)
1. Create the database roles. Choose four passwords; `psql` asks for the password of `postgres`.
```powershell
$env:SM_MIGRATOR_PASSWORD='...'; $env:SM_APP_PASSWORD='...'; $env:SM_AUTH_PASSWORD='...'; $env:SM_OPS_PASSWORD='...'
& 'C:\Program Files\PostgreSQL\18\bin\psql.exe' -h localhost -U postgres -d protect_z -f deployment/database/bootstrap.sql
```
2. Store the migration connection outside the repository, then create or update the tables. Run the script again after each update of the code, with the API stopped.
```powershell
dotnet user-secrets --project backend/src/protectZ.api set ConnectionStrings:Migrator "Host=localhost;Database=protect_z;Username=sm_migrator;Password=$env:SM_MIGRATOR_PASSWORD"
powershell -ExecutionPolicy Bypass -File scripts/db-migrate.ps1
```
3. Store the three API connections, then start.
```powershell
dotnet user-secrets --project backend/src/protectZ.api set ConnectionStrings:Database "Host=localhost;Database=protect_z;Username=sm_app;Password=$env:SM_APP_PASSWORD"
dotnet user-secrets --project backend/src/protectZ.api set ConnectionStrings:AuthDatabase "Host=localhost;Database=protect_z;Username=sm_auth;Password=$env:SM_AUTH_PASSWORD"
dotnet user-secrets --project backend/src/protectZ.api set ConnectionStrings:Ops "Host=localhost;Database=protect_z;Username=sm_ops;Password=$env:SM_OPS_PASSWORD"
dotnet run --project backend/src/protectZ.api
```
The API listens on http://localhost:5080. In development, emails are written to `backend/src/protectZ.api/mail-pickup` and not sent, about a second after the request.

To make an account a platform operator (organizations, users and their locks, operator activity), with the `Migrator` connection string above:
```powershell
dotnet run --project backend/src/protectZ.api -- platform-operator grant you@example.com   # also: revoke <email>, list
```
The account needs two-step sign-in; sign in again after granting. The Platform section then appears in the menu.

If authenticator codes are refused although they are typed correctly, this computer's clock is probably wrong (codes allow about 30 seconds). Correct the clock; if that is not possible, for example on a computer synced to a drifting domain time server, allow more in development only: `dotnet user-secrets --project backend/src/protectZ.api set Auth:TotpClockSteps 4` (30-second steps each way, 1 to 4; outside development the API refuses anything but 1).

RabbitMQ is optional in development: without it, messages are handled directly and not retried. To use the one from `scripts/dev-up.sh`, store its address with the password from `deployment/docker/.env`:
```powershell
dotnet user-secrets --project backend/src/protectZ.api set ConnectionStrings:RabbitMq "amqp://sentinelmesh:PASSWORD@localhost:5672"
```

Other environments must set `Auth__SigningKey` (`openssl rand -base64 32`), `Auth__PublicUrl`, `DataProtection__KeyDirectory`, `Email__From`, `Email__SmtpHost` and `ConnectionStrings__RabbitMq` (`amqps://`); the API does not start without them. It also refuses an `http` public address, a mail pickup folder, `Email__RequireTls=false` and `Auth__CheckBreachedPasswords=false`. Behind the gateway, list it in `ForwardedHeaders__KnownProxies__0` (or `KnownNetworks`, CIDR). The key directory holds the keys that encrypt MFA secrets and waiting emails: keep it private, share it between instances and back it up.

Optional settings: `ConnectionStrings__Redis` (rate limits shared by several instances), `Audit__CheckpointDirectory` (last hash of every audit log, outside the database), `Quotas__OrganizationsPerDay`, `Quotas__InvitationsPerHour`.

## Monitor files on a server
1. In the web application register the server as an asset of type Server, then open Servers, choose it and create a token.
2. `scripts/agent-publish.sh`, and copy `dist/agent/linux-x64` or `dist/agent/win-x64` to the server.
3. Linux: `sudo ./install.sh https://<address> /var/www/html`. Windows, elevated: `.\install.ps1 -Server https://<address> -Allow C:\inetpub\wwwroot`. Enter the token when asked. The agent monitors only inside the folders given here.
4. Under Servers add the directory. When it has been read, approve its state as the baseline.

To try it on this computer without installing (PowerShell; `http` is accepted for localhost only):
```powershell
dotnet run --project agent/protectZ.agent -- enrol --server http://localhost:5080 --allow C:\temp\site --data C:\temp\agent --config C:\temp\agent.json
dotnet run --project agent/protectZ.agent -- run --config C:\temp\agent.json
```

## Run the web application locally (needs Node.js 24)
With the API running:
```powershell
cd frontend; npm ci; npm start
```
Open http://localhost:4200; `/api` is passed on to the API (another address: `$env:PROTECTZ_API`). Links in emails point to this address.

Browser journeys (Playwright, part of `scripts/test-database.sh`) need, once: `npx playwright install chromium` in `frontend`. Other browsers: install `firefox` or `webkit` and set `PROTECTZ_E2E_BROWSER`. After an API change: `scripts/test-database.sh Access.Tests` with `PROTECTZ_UPDATE_OPENAPI=1`, review `docs/05-api/openapi-v1.json`, then `npm run api:types`.

## Documents
Decisions and risks: `docs/06-implementation/07-assumptions-and-clarifications.md`. Architecture: `docs/02-architecture/`. Plan: `docs/06-implementation/01-development-roadmap.md`.

Start here for the full plan: `docs/06-implementation/08-implementation-guide.md`.
