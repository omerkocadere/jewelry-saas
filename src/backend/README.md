# KuyumSmart Backend

## Killing Running Processes

Stop all running backend (and frontend) processes from a PowerShell terminal.

**Kill all dotnet processes (backend + EF tooling):**

```pwsh
Get-Process dotnet -ErrorAction SilentlyContinue | Stop-Process -Force
```

**Kill Angular dev server (node):**

```pwsh
Get-Process node -ErrorAction SilentlyContinue | Stop-Process -Force
```

**Kill both at once:**

```pwsh
Get-Process dotnet, node -ErrorAction SilentlyContinue | Stop-Process -Force
```

**Verify everything is down:**

```pwsh
# Should return nothing if all killed
Get-Process dotnet, node -ErrorAction SilentlyContinue
```

> **Note:** `-ErrorAction SilentlyContinue` prevents an error when the process isn't running. Safe to run even if nothing is up.

---

## Migrations

Run these commands from the repository root (project workspace root). When running from root, you must pass both the target project and the startup project so EF knows which projects to operate on.

- **Add migration:**
  ```pwsh
  # From repository root (recommended)
  dotnet ef migrations add InitialCreate --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations
  ```
- **Remove migration:**
  ```pwsh
  # From repository root
  dotnet ef migrations remove --project backend/Infrastructure --startup-project backend/Api
  ```
- **Update database:**
  ```pwsh
  # From repository root
  dotnet ef database update --project backend/Infrastructure --startup-project backend/Api
  ```
- **Drop database:**
  ```pwsh
  # From repository root
  dotnet ef database drop --project backend/Infrastructure --startup-project backend/Api --force
  ```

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
  to connect again, which is also why a test database restored from prod can never reach a real shop.
  Losing or rotating the key has the same effect — every shop reconnects once. See
  `docs/marketplace/IKAS-INTEGRATION.md`.

- **`Invoicing:AllowLive` is the one switch between a demo and real invoices.** At `false` (the
  `appsettings.json` default), no shop can issue a live e-invoice or write one to ikas, whatever it chooses
  on its own screen. It is `true` in `appsettings.Production.json` only — never in `.env`, which is the
  developer's own file copied to the server by `Publish.ps1`, and anywhere but Production the app refuses
  to start with it. The Azure test site runs as `Staging` and never reads that file. The other `Invoicing:*`
  values in `appsettings.json` (PayFlex URLs, timeout, the automatic run's switch and its worker count,
  `AutoIssueWorkers`) need no override.

- **`.\StartKuyumSmart.ps1`** (repo root), choice 4, applies the prod database's missing migrations: it says what
  each does, flags any step that can lose data, and applies on "PROD".
- **`.\StartKuyumSmart.ps1`**, choice 3, runs the backend on this machine as Production — against the
  **prod database**, with "Gerçek fatura" unlocked, so what it issues is real; it asks for "PROD" first, and its
  header says why each setting is there. It takes no background work (`BackgroundWork__Enabled=false`: no Hangfire queue, no sweep — the prod server's), and
  refuses to start while the prod database lacks a migration. The frontend for it is `npm run start:local` (4201,
  straight to localhost:5122) — never an edited `environment.ts`.

- `.env` is NOT committed to git. Never commit real secret values.
- In production, provide the same keys as real environment variables (Docker / ECS / Key Vault) — they override `.env`.

## Temporarily Connecting to Prod DB Locally

Set the connection string as a terminal-scoped environment variable before running. It disappears automatically when the terminal closes — no file changes, no risk of forgetting.

```pwsh
$env:ConnectionStrings__TestConnection = "Server=<db-host>;Database=KuyumSmart;User Id=<user>;Password=<password>;TrustServerCertificate=True"
dotnet watch
```

To clear it before the terminal closes:

```pwsh
Remove-Item Env:\ConnectionStrings__TestConnection
```

> **Why this works:** `DatabaseServiceExtensions` selects `ProdConnection` only in Production. In all other environments (including local Development) it selects `TestConnection`. Overriding `TestConnection` via a terminal env var temporarily points the local (Development) run at the prod database without touching any file.

---

## Publish

Run from **`src/`** (the workspace root that contains `angular/` and `backend/`). The Angular frontend is built first (outputs to `backend/Api/wwwroot`), then the .NET API is published.

**Step 1 — Build Angular frontend:**

```pwsh
cd angular
npm run build
cd ..
```

**Step 2 — Publish .NET API:**

```pwsh
dotnet publish backend/Api --configuration Release --output publish
```

Output is placed in the `src/publish/` folder.

Or run the single-command publish script from `src/`:

```pwsh
./Publish.ps1
```

Pass `-NonInteractive` to suppress all prompts (CI/CD):

```pwsh
./Publish.ps1 -NonInteractive
```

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
docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=Password@1" -e "MSSQL_PID=Developer" -p 1433:1433 --name sqlpreview -v sql_data:/var/opt/mssql -d mcr.microsoft.com/mssql/server:2025-latest
```

This will start a SQL Server Developer Edition on port 1433 with a persistent volume. Default SA password is `Password@1` (change as needed).

---

## Claude Code Plugins

Install the plugins in `.claude/settings.json` once per machine, from a terminal, with `--scope project`.

- **Grafana:** ask for an invite to the stack, then `gcx login kuyumsmart --server https://kuyumsmart.grafana.net --oauth`.
- **Windows:** a plugin that is enabled but never loads is a drive-letter casing mismatch.
  `installed_plugins.json` matches `projectPath` case-sensitively, and VS Code opens the repo as
  `c:\` while the terminal records `C:\`. Keep one entry per casing.

---
