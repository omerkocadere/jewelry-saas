# KuyumSmart Backend

## Secret Management

```pwsh
# From repository root
dotnet user-secrets init --project RateAgent.csproj
```

- **Add connection string:**

  ```pwsh
  # From repository root
  dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<Value>" --project RateAgent.csproj
  ```

- **Altinkaynak API Key:**

  ```pwsh
  dotnet user-secrets set "Altinkaynak:Username" "<Value>" --project RateAgent.csproj
  ```

  ```pwsh
  dotnet user-secrets set "Altinkaynak:Password" "<Value>" --project RateAgent.csproj
  ```
