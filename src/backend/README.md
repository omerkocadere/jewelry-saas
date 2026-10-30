# KuyumSmart Backend

## Closing What a Run Left Going

**`.\Manage-KuyumSmart.ps1`**, choice 7, finds what a run left running — the server on 5122 (and the
`dotnet watch` above it), the one on 4201, the Cloudflare tunnel, a publish still going — lists each with its
PID and age, and closes only what you answer for (`e` = all, or a number). It finds them by what they do, a
port or a script. The same question is asked wherever a busy port stops a run.

> **Never kill by process name.** `Get-Process dotnet, node | Stop-Process -Force` also ends other tools'
> `node` and `dotnet` processes — the Angular CLI's `ng.js mcp` server, which AI tooling runs, is a `node` — and
> it takes everything else you have open in either with it.

By hand, go by the port instead:

```pwsh
# Who holds the backend (5122) and the dev server (4201)?
Get-NetTCPConnection -LocalPort 5122, 4201 -State Listen -ErrorAction SilentlyContinue |
    Select-Object LocalPort, OwningProcess, @{ n = 'Process'; e = { (Get-Process -Id $_.OwningProcess).ProcessName } }

# Close one of them with what it started (1234 = the PID from above)
taskkill /PID 1234 /T /F
```

---

## Migrations

Run these commands from the repository root. Pass both the target project and the startup project so EF knows which projects to operate on.

- **Add migration:**
  ```pwsh
  dotnet ef migrations add {Name} --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
  ```
- **Remove migration:**
  ```pwsh
  dotnet ef migrations remove --project src/backend/Infrastructure --startup-project src/backend/Api
  ```
- **Update the test database** (`KuyumSmartTest`) — PROD takes migrations only through `Manage-KuyumSmart.ps1`, choice 4:
  ```pwsh
  dotnet ef database update --project src/backend/Infrastructure --startup-project src/backend/Api
  ```

There is no `database drop` here on purpose. With `--force` it asks nothing, and it drops whatever the connection
string points at — the shared test database with all its test data, or another server if a terminal variable
overrides the string. To start over, restore a backup.

## Secret Management

Secrets live in **`src/backend/Api/.env`** — loaded at startup by DotNetEnv (`Env.TraversePath().NoClobber().Load()` in `Program.cs`). The file is git-ignored, and real OS/CI environment variables take precedence over it (`NoClobber`). Edit the file directly; see it for the full key list.

Nested configuration keys use `__` (double underscore) instead of `:`:

```bash
# src/backend/Api/.env   (values redacted)
ConnectionStrings__ProdConnection=...
ConnectionStrings__TestConnection=...
SuperAdmin__Email=...          # used by SuperAdminSeeder to create/update the SuperAdmin on startup
SuperAdmin__Password=...
AWS_ACCESS_KEY_ID=...
AWS_SECRET_ACCESS_KEY=...
AWS__CloudFront__PrivateKeyPem=...
AiStudio__FalAi__ApiKey=...    # required when AiStudio:Provider=FalAi
AiStudio__KieAi__ApiKey=...    # required when AiStudio:Provider=KieAi (both providers stay registered; the
                               # AiStudio:Provider value picks one and takes effect on the next job, no restart)
DeviceAuth__Key=...            # shared secret the RFID handheld sends as X-Device-Key; REQUIRED — the app will not start without it
SecretProtection__Key=...      # base64 of 32 random bytes; encrypts stored third-party credentials (ikas, PayFlex). REQUIRED — the app will not start without it
```

Notes:

- **`SecretProtection__Key` is per environment, and never shared between them.** Local `.env`, the Azure
  test site and the prod IIS server each get their own — set it on both servers **before** deploying a
  build that has it, or the app will not start. Generate one with
  `[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))` (PowerShell).
  A credential stored under one key cannot be read under another; the ikas screen then asks the owner
  to connect again, which is also why a test database restored from prod can never reach a real tenant.
  Losing or rotating the key has the same effect — every tenant reconnects once. See
  `docs/marketplace/IKAS-INTEGRATION.md`.

- **`Invoicing:AllowLive` is the one switch between a demo and real invoices.** At `false` (the
  `appsettings.json` default), no tenant can issue a live e-invoice or write one to ikas, whatever it chooses
  on its own screen. It is `true` in `appsettings.Production.json` only — never in `.env`, which is the
  developer's own file copied to the server by `Publish.ps1`, and anywhere but Production the app refuses
  to start with it. The Azure test site runs as `Staging` (so it refuses `AllowLive` too) and never reads that file;
  see `docs/platform/AZURE-TEST-SITE.md`. The other `Invoicing:*`
  values in `appsettings.json` (PayFlex URLs, timeout, the automatic run's switch and its worker count,
  `AutoIssueWorkers`) need no override.

- **`.\Manage-KuyumSmart.ps1`** (repo root), choice 4, applies the prod database's missing migrations: it says what
  each does, flags any step that can lose data, and applies on "PROD".
- **`.\Manage-KuyumSmart.ps1`**, choice 3, runs the backend on this machine as Production — against the
  **prod database**, with "Gerçek fatura" unlocked, so what it issues is real; it asks for "PROD" first, and its
  header says why each setting is there. It takes no background work (`BackgroundWork__Enabled=false`: no Hangfire queue, no sweep — the prod server's), and
  refuses to start while the prod database lacks a migration. The frontend for it is `npm start` (4201,
  straight to localhost:5122) — never an edited `environment.ts`.

- `.env` is NOT committed to git. Never commit real secret values.
- In production, provide the same keys as real environment variables (Docker / ECS / Key Vault) — they override `.env`.

## Running Against the Prod Database

Use **`.\Manage-KuyumSmart.ps1`, choice 3** (above). Never point `ConnectionStrings__TestConnection` at the prod
server and run the Development backend: a Development run
applies the local tree's pending migrations when it starts, with no backup and no `app_offline.htm`
(`DatabaseSeeder`), and it runs the background jobs and sweeps with the local build next to the prod server's
own (`BackgroundWork:Enabled` defaults to true). Choice 3 runs as Production instead: it applies no migration,
refuses to start while the prod database lacks one, and takes no background work.

---

## Publish

From the repo root, **`.\Manage-KuyumSmart.ps1`** choice 5 (test site, `Development`) or 6 (prod,
`Production`) — or `.\Publish.ps1 -Environment Development|Production` directly. It builds the Angular frontend
(into `src/backend/Api/wwwroot`), publishes the .NET API for win-x64 into `Desktop\KuyumSmart-publish[-DEV]-yyyyMMdd`,
copies `.env` with that environment's `ASPNETCORE_ENVIRONMENT` (without `PROD_BACKUP_TOKEN`, and for the test site also without the PROD
connection string and PROD captcha secret), and writes `app_offline.htm` beside the package,
never inside it. Nothing is uploaded.

From the menu it runs in a tab of its own and shows each step; Esc cancels it and deletes the half-made package
folder. One publish runs at a time. Run directly, it waits for Enter before closing only when it opened its own
window (a double-click).

---

## Git Worktrees

Worktrees are created as **siblings** of `Saas/` (at the same directory level), not inside the repo folder.

```
KuyumSmart/
├── Saas/            ← main worktree (develop)
├── worktree-dev/    ← linked worktree (example)
└── worktree-feat/   ← another worktree
```

All commands are run from inside the `src/` (workspace root):

- **Create a new worktree (from develop):**

  ```pwsh
  git worktree add ../worktree-dev -b worktree-dev develop
  ```

- **List existing worktrees:**

  ```pwsh
  git worktree list
  ```

- **Remove a worktree:**

  ```pwsh
  git worktree remove ../worktree-dev
  git branch -d worktree-dev
  ```

- **Prune old/deleted worktree records:**
  ```pwsh
  git worktree prune
  ```

---

## Local SQL Server with Docker

To run a local SQL Server instance for development:

```pwsh
$env:MSSQL_SA_PASSWORD = "<a strong password>"   # not committed; the same value goes into the connection string in .env
docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=$env:MSSQL_SA_PASSWORD" -e "MSSQL_PID=Developer" -e "MSSQL_COLLATION=Turkish_CI_AS" -p 127.0.0.1:1433:1433 --name sqlpreview -v sql_data:/var/opt/mssql -d mcr.microsoft.com/mssql/server:2025-latest
```

This starts SQL Server Developer Edition with a persistent volume, reachable from this machine only. Keep the
`127.0.0.1:` — a bare `-p 1433:1433` opens the `sa` login (the database's owner) to every network the machine is on —
and never use a guessable `sa` password such as `Password@1`.

---

## Claude Code Plugins

Install the plugins in `.claude/settings.json` once per machine, from a terminal, with `--scope project`.

- **Grafana:** ask for an invite to the stack, then `gcx login kuyumsmart --server https://kuyumsmart.grafana.net --oauth`.
- **Windows:** a plugin that is enabled but never loads is a drive-letter casing mismatch.
  `installed_plugins.json` matches `projectPath` case-sensitively, and VS Code opens the repo as
  `c:\` while the terminal records `C:\`. Keep one entry per casing.

---
