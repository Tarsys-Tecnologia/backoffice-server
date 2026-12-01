# Imagem da API do Backoffice (research R9 da spec 002). Serve à homologação (Render) e, depois, à VPS.
# Segredos nunca entram na imagem: connection string, chave do staff, SMTP e afins vêm por variável de ambiente.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Só o necessário para o restore primeiro (camada em cache enquanto os .csproj não mudam).
COPY Directory.Build.props .editorconfig ./
COPY src/Tarsys.Backoffice.Domain/Tarsys.Backoffice.Domain.csproj src/Tarsys.Backoffice.Domain/
COPY src/Tarsys.Backoffice.Application/Tarsys.Backoffice.Application.csproj src/Tarsys.Backoffice.Application/
COPY src/Tarsys.Backoffice.Infrastructure/Tarsys.Backoffice.Infrastructure.csproj src/Tarsys.Backoffice.Infrastructure/
COPY src/Tarsys.Backoffice.Api/Tarsys.Backoffice.Api.csproj src/Tarsys.Backoffice.Api/
RUN dotnet restore src/Tarsys.Backoffice.Api/Tarsys.Backoffice.Api.csproj
COPY src/ src/
RUN dotnet publish src/Tarsys.Backoffice.Api/Tarsys.Backoffice.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
# Usuário não root da imagem; a porta vem de ASPNETCORE_HTTP_PORTS (padrão 8080; no Render, 10000).
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Tarsys.Backoffice.Api.dll"]
