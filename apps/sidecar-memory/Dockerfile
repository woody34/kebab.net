FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY .editorconfig ./
COPY libs/Kebab.Domain/ libs/Kebab.Domain/
COPY libs/Kebab.Infrastructure.Assets/ libs/Kebab.Infrastructure.Assets/
COPY libs/Kebab.Infrastructure.Auth/ libs/Kebab.Infrastructure.Auth/
COPY libs/Kebab.Infrastructure.Bus/ libs/Kebab.Infrastructure.Bus/
COPY libs/Kebab.Infrastructure.Memory/ libs/Kebab.Infrastructure.Memory/
COPY libs/Kebab.Infrastructure.MemoryAuth/ libs/Kebab.Infrastructure.MemoryAuth/
COPY apps/sidecar-memory/ apps/sidecar-memory/
RUN dotnet publish apps/sidecar-memory/Kebab.Sidecar.Memory.csproj -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Kebab.Sidecar.Memory.dll"]
