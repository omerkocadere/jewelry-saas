# KuyumSmart Backend

## Migrations

Run these commands from the repository root (project workspace root). When running from root we need to pass both the target project and the startup project so EF and user-secrets know which projects to operate on.

- **Add migration:**
  ```pwsh
  # From repository root (recommended)
  dotnet ef migrations add <Name> --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations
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

- **Add connection string:**

  ```pwsh
  # From repository root
  dotnet user-secrets init --project backend/Api/Api.csproj
  ```

  ```pwsh
  # From repository root
  dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<Value>" --project backend/Api/Api.csproj
  ```
