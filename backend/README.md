# KuyumSmart Backend

## Migrations

- **Add migration:**
  ```sh
  dotnet ef migrations add <Name> --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations
  ```
- **Remove migration:**
  ```sh
  dotnet ef migrations remove --project backend/Infrastructure --startup-project backend/Api
  ```
- **Update database:**
  ```sh
  dotnet ef database update --project backend/Infrastructure --startup-project backend/Api
  ```
- **Drop database:**
  ```sh
  dotnet ef database drop --project backend/Infrastructure --startup-project backend/Api --force
  ```

## Secret Management

- **Add connection string:**

  ```sh
  dotnet user-secrets init --project backend/Api/Api.csproj
  ```

  ```sh
  dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<Value>" --project backend/Api/Api.csproj
  ```
