// Settings every container of the environment shares.

// No OTEL_* variable: the environment injects the managed agent's endpoint, protocol (gRPC) and resource attributes,
// but not into a container that defines OTEL_* variables of its own, whose logs then never leave it (ADR 0017).
@export()
var commonEnv = [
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
