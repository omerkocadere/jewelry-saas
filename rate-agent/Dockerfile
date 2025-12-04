FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["KuyumSmart.RateAgent.csproj", "./"]
RUN dotnet restore "KuyumSmart.RateAgent.csproj"
COPY . .
WORKDIR "/src"
RUN dotnet build "KuyumSmart.RateAgent.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "KuyumSmart.RateAgent.csproj" -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "KuyumSmart.RateAgent.dll"]

