// #748c — MercadoPago order reconcile alerts. Do not deploy until Reconcile:Enabled
// is approved. Parameterized so non-prod and prod can share the same template.
@description('Application Insights component name in the target resource group.')
param appInsightsName string

@description('Log Analytics workspace resource id used by the App Insights component.')
param logAnalyticsWorkspaceId string

@description('Action group resource id for alert notifications.')
param actionGroupId string

@description('Enable the heartbeat-missing alert. Keep false while Reconcile:Enabled=false.')
param enableHeartbeatAlert bool = false

@description('Enable the candidates-without-reconcile drift alert.')
param enableDriftAlert bool = false

@description('Period minutes used by Reconcile:PeriodMinutes (default 15). Heartbeat window is 2x.')
param periodMinutes int = 15

resource appInsights 'Microsoft.Insights/components@2020-02-02' existing = {
  name: appInsightsName
}

resource sweepFailure 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: 'mp-reconcile-sweep-failure'
  location: resourceGroup().location
  properties: {
    displayName: 'MP reconcile sweep failure (#748)'
    description: 'Fires when MercadoPagoOrderReconcileService logs a sweep failure. Safe while Enabled=false (no sweeps).'
    severity: 2
    enabled: true
    evaluationFrequency: 'PT15M'
    windowSize: 'PT30M'
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: '''
AppTraces
| where Message has "MP reconcile sweep" and Message has "failed"
| where SeverityLevel >= 3
| summarize Failures=count() by bin(TimeGenerated, 15m)
| where Failures > 0
'''
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 0
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    actions: {
      actionGroups: [ actionGroupId ]
    }
  }
}

resource heartbeat 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = if (enableHeartbeatAlert) {
  name: 'mp-reconcile-heartbeat-missing'
  location: resourceGroup().location
  properties: {
    displayName: 'MP reconcile heartbeat missing (#748)'
    description: 'No successful sweep log for > 2 periods (window PT30M assumes PeriodMinutes=${periodMinutes}). Only enable when Reconcile:Enabled=true.'
    severity: 2
    enabled: true
    evaluationFrequency: 'PT15M'
    windowSize: 'PT30M'
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: '''
AppTraces
| where Message has "MP reconcile sweep" and Message has "finished"
| summarize Sweeps=count() by bin(TimeGenerated, 15m)
'''
          timeAggregation: 'Count'
          operator: 'LessThan'
          threshold: 1
          failingPeriods: {
            numberOfEvaluationPeriods: 2
            minFailingPeriodsToAlert: 2
          }
        }
      ]
    }
    actions: {
      actionGroups: [ actionGroupId ]
    }
  }
}

resource drift 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = if (enableDriftAlert) {
  name: 'mp-reconcile-candidates-without-paid'
  location: resourceGroup().location
  properties: {
    displayName: 'MP reconcile drift: candidates without reconcile (#748)'
    description: 'Sweeps report candidates>0 and reconciled=0 for sustained windows (search/token drift).'
    severity: 3
    enabled: true
    evaluationFrequency: 'PT15M'
    windowSize: 'PT1H'
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: '''
AppTraces
| where Message has "MP reconcile sweep" and Message has "finished"
| extend Candidates = toint(extract(@"candidates=(\\d+)", 1, Message))
| extend Reconciled = toint(extract(@"reconciled=(\\d+)", 1, Message))
| where Candidates > 0 and Reconciled == 0
| summarize DriftSweeps=count() by bin(TimeGenerated, 15m)
| where DriftSweeps > 0
'''
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 2
          failingPeriods: {
            numberOfEvaluationPeriods: 1
            minFailingPeriodsToAlert: 1
          }
        }
      ]
    }
    actions: {
      actionGroups: [ actionGroupId ]
    }
  }
}

output sweepFailureAlertId string = sweepFailure.id
output heartbeatAlertId string = enableHeartbeatAlert ? heartbeat.id : ''
output driftAlertId string = enableDriftAlert ? drift.id : ''
output appInsightsId string = appInsights.id
