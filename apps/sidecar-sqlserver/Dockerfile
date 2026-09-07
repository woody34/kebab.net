FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY .editorconfig ./
COPY libs/Kebab.Domain/ libs/Kebab.Domain/
COPY libs/Kebab.Infrastructure.Assets/ libs/Kebab.Infrastructure.Assets/
COPY libs/Kebab.Infrastructure.Bus/ libs/Kebab.Infrastructure.Bus/
COPY apps/sidecar-sqlserver/ apps/sidecar-sqlserver/
RUN dotnet publish apps/sidecar-sqlserver/Kebab.Sidecar.Sql.csproj -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Kebab.Sidecar.Sql.dll"]
