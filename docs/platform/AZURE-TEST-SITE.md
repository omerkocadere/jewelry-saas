# Azure test site

The Azure Web App `kuyumsmart` (resource group `kuyum-smart`, plan `kuyumsmart-plan`, **F1 Free**, Windows) is
what `.github/workflows/kuyumsmart.yml` deploys on every push to `main` that changes `src/**`, or when the workflow is
run by hand. It is a **test site**. Prod is the
self-hosted IIS server (`app.kuyumsmart.com.tr`); the other test site is the hand-uploaded `Development` package
(`Manage-KuyumSmart.ps1` choice 5). Do not mix the three up.

## What it runs as

The CI package carries no environment. The site's `ASPNETCORE_ENVIRONMENT` app setting says **`Staging`**. The
code only tells three cases apart: Production, Development, and everything else, which is where Staging lands.

|                                     | Production        | Development        | Staging (Azure)      |
| ----------------------------------- | ----------------- | ------------------ | -------------------- |
| Database                            | `ProdConnection`  | `TestConnection`   | `TestConnection`     |
| Migrations at start (`DatabaseSeeder`) | none           | applied            | **none**             |
| Real invoices (`Invoicing:AllowLive`)  | allowed        | refused at start   | refused at start     |
| Turnstile secret                    | the real one      | Cloudflare's dummy | Cloudflare's dummy   |
| Exchange-rate dev feed              | off               | on when configured | off                  |

Staging applies no migration, so `KuyumSmartTest` must already have `main`'s migrations. A local Development
start applies them, so in practice it does.

## Settings on Azure

Names only. The values live in the portal (Settings → Environment variables), never in git.

- `ASPNETCORE_ENVIRONMENT` = `Staging`
- `ConnectionStrings__TestConnection` → **`KuyumSmartTest`**, the same database a local run writes to.
- `BackgroundWork__Enabled` = `false` — see below.
- `SecretProtection__Key`, `DeviceAuth__Key` — **fresh random keys made on 2026-10-19**, only in Azure. The app
  does not start without either. `SecretProtection__Key` is per environment on purpose (README → Notes): a
  credential another environment stored cannot be opened here, and the ikas/PayFlex screens say "reconnect".
  Never copy the local or prod key into Azure.
- `AWS_*`, `AWS__CloudFront__PrivateKeyPem`, `OTEL_*`, `SuperAdmin__*` — older. `SuperAdmin__Password` differs
  from the local `.env`; the seeder creates the user only when missing and never resets a password.
- **Not set:** `AiStudio__*__ApiKey` (no render runs here, see below), `PROD_BACKUP_TOKEN`,
  `Turnstile__ProdSecretKey` (Production only).
- **No connection string named `DefaultConnection`.** It held the **prod** database login (`<db-host>` =
  `213.159.7.111`, database `KuyumSmart`) and nothing had read it since the code moved to
  `ProdConnection`/`TestConnection` (June 2026), so it was deleted on 2026-10-19. The same login is
  `ProdConnection` in the local `.env`. Never put a prod login back on the test site.

## Why background work is off

Hangfire stores its queue inside the application database. Azure and a local run share `KuyumSmartTest`, so two
servers on it would take each other's jobs: Azure's older `main` build would run what a local run enqueued, without
the AI keys, and every sweep would run twice. `BackgroundWork__Enabled=false` (`BackgroundWork.cs`) makes Azure
enqueue but never work.

So an AI Studio render started on Azure waits in the queue until a local backend, with background work on (the
default), takes it. It runs there with the local build and the local AI keys, and the image goes to S3, so the
result shows up on the Azure site too. With no local backend running, the job waits.

Check who is working the queue:

```sql
SELECT Id, LastHeartbeat FROM HangFire.Server;   -- on KuyumSmartTest; only local machines should be listed
```

## Start-up side effects on KuyumSmartTest

On every start the seeder syncs its catalogs (AI Studio creative directions, gold coins) to the version of the
code that is running. An Azure start writes `main`'s version; the next local start writes the local tree's again.

## Deploy failure: "Internal Server Error (CODE: 500)"

Seen on 2026-10-16 (runs 38865499635, 38868895738, 38871987636). The action only prints the 500. Kudu's trace
says `There is not enough space on the disk` while saving the zip to `C:\local\Temp\zipdeploy`. That is the
worker's local temp volume, not the 1 GB site quota (`D:\home`, about 245 MB used). Each deploy leaves its zip
(~100 MB) and its extracted copy (~230 MB) there. That the leftovers piled up until the volume was full is the
likely reading, not a proven one.

- The workflow's **Free the worker's temp space** step empties that folder before each deploy. It is best effort
  (`continue-on-error`) and runs as the pipeline's service principal; it was run by hand against Kudu, not yet
  seen in CI.
- By hand, or to read the traces (the Azure CLI must be logged in):

  ```powershell
  $token = az account get-access-token --resource https://management.azure.com --query accessToken -o tsv
  # traces:    GET  https://kuyumsmart.scm.azurewebsites.net/api/vfs/LogFiles/kudu/trace/   (…_POST_api-publish_500_….xml)
  # event log: GET  https://kuyumsmart.scm.azurewebsites.net/api/vfs/LogFiles/eventlog.xml
  # command:   POST https://kuyumsmart.scm.azurewebsites.net/api/command  { "command": "powershell -EncodedCommand …", "dir": "C:\\local" }
  # header on each: Authorization: Bearer $token
  ```

- A failed deploy never shows in `az webapp log deployment list`; the failure comes before Kudu registers one.
- The lasting fix is a paid plan: B1 has 11 GB of local storage. Not needed while the step holds.

## Log

- **2026-10-19** — Deploys had failed since 10-16 (disk, above). The site itself had crashed on every cold start
  since at least 09-10: no `TestConnection`, so no connection string. Done: emptied `C:\local\Temp\zipdeploy` by
  hand; added the cleanup step and `concurrency: azure-deploy` to the deploy job; set `BackgroundWork__Enabled=false`
  and `ConnectionStrings__TestConnection` together (one call, so the site never ran with the queue on); then the two
  fresh keys. Result: `/` and `/health` answer 200, `HangFire.Server` lists only the local machine.
  Later the same day: deleted the unused `DefaultConnection` (prod login) from Azure; the site restarted cleanly
  (a few seconds of 503 while it did, then `/` and `/health` 200, no crash in the event log).
- **Open:** the workflow change is uncommitted until it reaches `main`.
