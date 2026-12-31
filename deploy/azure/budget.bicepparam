// The amount and the address are personal, so they come from environment variables (docs/azure.md).
using 'budget.bicep'

param amount = int(readEnvironmentVariable('BUDGET_AMOUNT'))
param contactEmail = readEnvironmentVariable('BUDGET_EMAIL')
