// Settings every container of the environment shares.

// The managed agent's OTLP endpoint is injected by the environment; the agent only speaks gRPC (ADR 0017).
@export()
var commonEnv = [
  { name: 'OTEL_EXPORTER_OTLP_PROTOCOL', value: 'grpc' }
  { name: 'OTEL_RESOURCE_ATTRIBUTES', value: 'deployment.environment.name=azure' }
  // The same logs already go to Application Insights over OTLP; the console keeps only what matters when a
  // container fails before the exporter is up.
  { name: 'Logging__Console__LogLevel__Default', value: 'Warning' }
]

@export()
func sqlConnectionString(serverFqdn string, databaseName string, identityClientId string) string =>
  'Server=tcp:${serverFqdn},1433;Database=${databaseName};Encrypt=True;Authentication=Active Directory Managed Identity;User Id=${identityClientId}'

@export()
func containerResources(cpu string, memory string) object => {
  cpu: json(cpu)
  memory: memory
}

@export()
type identity = {
  id: string
  clientId: string
}
