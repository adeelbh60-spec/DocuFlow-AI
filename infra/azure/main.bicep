// ============================================================================
// DocuFlow AI — Azure Container Apps Consumption Infrastructure (Bicep)
// IMPORTANT: Prepared for manual review and execution by the repository owner.
// Features strict scale-to-zero (minReplicas: 0) and hard maxReplicas: 1 cap.
// ============================================================================

@description('Azure region for all resources')
param location string = resourceGroup().location

@description('Base name prefix for resources')
param appName string = 'docuflow-ai'

@description('Container image reference in GHCR (e.g. ghcr.io/<owner>/docuflow-api:latest)')
param containerImage string

@description('Allowed frontend CORS origin (e.g. https://docuflow-ai.pages.dev)')
param allowedCorsOrigin string

@secure()
@description('PostgreSQL connection string (e.g. Supabase transaction pooler SSL string)')
param databaseConnectionString string

@secure()
@description('Optional Groq API key (leave empty for Recorded Demo Mode)')
param groqApiKey string = ''

@description('Groq vision-capable model identifier')
param groqModel string = 'qwen/qwen3.8-27b'

@description('Daily live AI inference cap in public demo mode')
param dailyLiveQuota int = 25

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2022-10-01' = {
  name: '${appName}-logs'
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
    workspaceCapping: {
      dailyQuotaGb: json('0.15') // Strict 150 MB/day cap to remain inside free 5 GB/month allowance
    }
  }
}

resource containerAppEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: '${appName}-env'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
    workloadProfiles: [
      {
        name: 'Consumption'
        workloadProfileType: 'Consumption'
      }
    ]
  }
}

resource apiContainerApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: '${appName}-api'
  location: location
  properties: {
    managedEnvironmentId: containerAppEnv.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false
      }
      secrets: [
        {
          name: 'db-connection-string'
          value: databaseConnectionString
        }
        {
          name: 'groq-api-key'
          value: empty(groqApiKey) ? 'YOUR_OPTIONAL_GROQ_KEY' : groqApiKey
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'docuflow-api'
          image: containerImage
          resources: {
            cpu: json('0.5')
            memory: '1.0Gi'
          }
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'ConnectionStrings__DefaultConnection', secretRef: 'db-connection-string' }
            { name: 'Database__ApplyMigrationsOnStartup', value: 'false' }
            { name: 'Groq__ApiKey', secretRef: 'groq-api-key' }
            { name: 'Groq__Model', value: groqModel }
            { name: 'DemoMode__Enabled', value: 'true' }
            { name: 'DemoMode__DailyLiveInferenceQuota', value: string(dailyLiveQuota) }
            { name: 'Cors__AllowedOrigins__0', value: allowedCorsOrigin }
          ]
          probes: [
            {
              type: 'Liveness'
              httpGet: {
                path: '/api/health'
                port: 8080
              }
              initialDelaySeconds: 10
              periodSeconds: 30
            }
            {
              type: 'Readiness'
              httpGet: {
                path: '/api/health'
                port: 8080
              }
              initialDelaySeconds: 5
              periodSeconds: 15
            }
          ]
        }
      ]
      scale: {
        minReplicas: 0 // Scale-to-zero when idle to preserve free Consumption grant
        maxReplicas: 1 // Strict hard ceiling: never scale horizontally without explicit owner change
        rules: [
          {
            name: 'http-scaling'
            http: {
              metadata: {
                concurrentRequests: '20'
              }
            }
          }
        ]
      }
    }
  }
}

output apiFqdn string = apiContainerApp.properties.configuration.ingress.fqdn
