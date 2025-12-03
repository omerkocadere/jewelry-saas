# KuyumSmart Backend

## Migrations

> **Run these commands from the `backend/Api` directory.**

- **Add migration:**
  ```sh
  dotnet ef migrations add <Name> --project ../Infrastructure --output-dir Data/Migrations
  ```
- **Remove migration:**
  ```sh
  dotnet ef migrations remove --project ../Infrastructure
  ```
- **Update database:**
  ```sh
  dotnet ef database update --project ../Infrastructure
  ```
- **Drop database:**
  ```sh
  dotnet ef database drop --project ../Infrastructure --force
  ```

## Secret Management

- **Add connection string:**

  ```sh
  dotnet user-secrets init --project backend/Api/Api.csproj
  ```

  ```sh
  dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<Value>" --project backend/Api/Api.csproj
  ```
