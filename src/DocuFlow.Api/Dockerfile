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

# Install fontconfig + DejaVu fonts for SkiaSharp/PDFium Linux image & PDF rendering,
# and create persistent uploads & benchmark directories owned by non-root app user
RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/uploads /app/benchmark \
    && chown -R app:app /app

COPY --from=build /app/publish .
COPY experiment/results/ /app/benchmark/

USER app

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "DocuFlow.Api.dll"]
