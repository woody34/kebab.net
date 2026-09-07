FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY .editorconfig ./
COPY libs/Kebab.Domain/ libs/Kebab.Domain/
COPY libs/Kebab.Infrastructure.Assets/ libs/Kebab.Infrastructure.Assets/
COPY libs/Kebab.Infrastructure.Auth/ libs/Kebab.Infrastructure.Auth/
COPY libs/Kebab.Infrastructure.Bus/ libs/Kebab.Infrastructure.Bus/
COPY apps/sidecar-entra-auth/ apps/sidecar-entra-auth/
RUN dotnet publish apps/sidecar-entra-auth/Kebab.Sidecar.EntraAuth.csproj -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Kebab.Sidecar.EntraAuth.dll"]
