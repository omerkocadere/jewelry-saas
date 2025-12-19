# KuyumSmart Backend

## Migrations

Run these commands from the repository root (project workspace root). When running from root we need to pass both the target project and the startup project so EF and user-secrets know which projects to operate on.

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

```pwsh
# From repository root
dotnet user-secrets init --project backend/Api/Api.csproj
```

- **Add connection string:**

  ```pwsh
  # From repository root
  dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<Value>" --project backend/Api/Api.csproj
  ```

- **Seed SuperAdmin (local development only):**

  These values are used by the `SuperAdminSeeder` to create/update the SuperAdmin account on startup.

  ```pwsh

  # Set SuperAdmin email and password (local only)
  dotnet user-secrets set "SuperAdmin:Email" "<Value>" --project backend/Api/Api.csproj
  dotnet user-secrets set "SuperAdmin:Password" "<Value>" --project backend/Api/Api.csproj
  ```

  Notes:

  - These secrets are stored locally in the user secrets store and are NOT committed to git.
  - DO NOT use these secrets in production. For production use a secure secret manager (Azure Key Vault, AWS Secrets Manager, HashiCorp Vault) or environment variables with proper access control.
  - To change/remove secrets later, use `dotnet user-secrets set` or `dotnet user-secrets remove`.
