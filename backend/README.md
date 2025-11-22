# KuyumSmart Backend

## Secret Management

- **Add connection string:**

  ```sh
  dotnet user-secrets init --project backend/Api/Api.csproj
  ```

  ```sh
  dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<Value>" --project backend/Api/Api.csproj
  ```
