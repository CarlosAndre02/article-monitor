// The subscription's monthly budget (docs/azure.md). Deployed on its own and out of the environment's stack, so it
// keeps watching after the environment is destroyed. A budget only warns: it never stops a resource.
targetScope = 'subscription'

@description('Monthly amount, in the billing currency of the account.')
@minValue(1)
param amount int

@description('Address that receives the alerts.')
param contactEmail string

// A monthly budget starts on the first day of a month, and a past start must fall within the current month. So every
// deploy moves the start to this month, which keeps the spending of the month already under way.
param startDate string = utcNow('yyyy-MM-01')

// Actual spending at half and at the whole amount; the forecast warns before the month closes over it.
var thresholds = [
  { name: 'actual-50', percent: 50, type: 'Actual' }
  { name: 'actual-100', percent: 100, type: 'Actual' }
  { name: 'forecast-100', percent: 100, type: 'Forecasted' }
]

resource budget 'Microsoft.Consumption/budgets@2026-06-01' = {
  name: 'article-monitor'
  properties: {
    category: 'Cost'
    amount: amount
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: startDate
    }
    notifications: toObject(thresholds, threshold => threshold.name, threshold => {
      enabled: true
      operator: 'GreaterThanOrEqualTo'
      threshold: threshold.percent
      thresholdType: threshold.type
      contactEmails: [contactEmail]
      locale: 'pt-br'
    })
  }
}
