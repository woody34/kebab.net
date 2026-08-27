FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY .editorconfig ./
COPY src/Kebab.Domain/ src/Kebab.Domain/
COPY src/Kebab.Infrastructure.Assets/ src/Kebab.Infrastructure.Assets/
COPY src/Kebab.Infrastructure.Auth/ src/Kebab.Infrastructure.Auth/
COPY src/Kebab.Infrastructure.Bus/ src/Kebab.Infrastructure.Bus/
COPY src/Kebab.Infrastructure.Memory/ src/Kebab.Infrastructure.Memory/
COPY src/Kebab.Infrastructure.MemoryAuth/ src/Kebab.Infrastructure.MemoryAuth/
COPY plugins/memory/ plugins/memory/
RUN dotnet publish plugins/memory/Kebab.Sidecar.Memory.csproj -c Release -o /app --nologo

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Kebab.Sidecar.Memory.dll"]
