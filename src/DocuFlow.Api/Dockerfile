FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

COPY src/DocuFlow.Api/*.csproj src/DocuFlow.Api/
COPY src/DocuFlow.Domain/*.csproj src/DocuFlow.Domain/
COPY src/DocuFlow.Application/*.csproj src/DocuFlow.Application/
COPY src/DocuFlow.Infrastructure/*.csproj src/DocuFlow.Infrastructure/

RUN dotnet restore src/DocuFlow.Api/DocuFlow.Api.csproj

COPY src/DocuFlow.Api src/DocuFlow.Api
COPY src/DocuFlow.Domain src/DocuFlow.Domain
COPY src/DocuFlow.Application src/DocuFlow.Application
COPY src/DocuFlow.Infrastructure src/DocuFlow.Infrastructure

RUN dotnet publish src/DocuFlow.Api/DocuFlow.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

WORKDIR /app

COPY --from=build /app/publish .

USER app

EXPOSE 8080

ENTRYPOINT ["dotnet", "DocuFlow.Api.dll"]