// #748c — MercadoPago order reconcile alerts. Do not deploy until Reconcile:Enabled
// is approved. Parameterized so non-prod and prod can share the same template.
// #1089 P3: heartbeat / DoubleCharge windows derive from periodMinutes; dedicated
// DoubleCharge alert. Still IaC-only — no pipeline applies this.
// DevOps #1106: KQL queries use format() so periodMinutes interpolates (''' ${} does not).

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

@description('Enable the DoubleCharge attention alert. Safe to leave true in the template; apply only after Gonzalo OK.')
param enableDoubleChargeAlert bool = true

@description('Period minutes used by Reconcile:PeriodMinutes (default 15). Heartbeat window is 2x. Restricted to values whose 1x/2x/4x ISO durations Azure Monitor accepts.')
@allowed([
  15
  30
  60
])
param periodMinutes int = 15

// Map to Azure Monitor scheduledQueryRules ISO durations (PT60M is not accepted — use PT1H).
var evaluationFrequencyIso = periodMinutes == 60 ? 'PT1H' : 'PT${periodMinutes}M'
var heartbeatWindowIso = periodMinutes == 15 ? 'PT30M' : (periodMinutes == 30 ? 'PT1H' : 'PT2H')
var driftWindowIso = periodMinutes == 15 ? 'PT1H' : (periodMinutes == 30 ? 'PT2H' : 'PT4H')

// Multiline ''' strings do not interpolate ${periodMinutes}; build KQL with format().
var sweepFailureQuery = format('''
AppTraces
| where Message has "MP reconcile sweep" and Message has "failed"
| where SeverityLevel >= 3
| summarize Failures=count() by bin(TimeGenerated, {0}m)
| where Failures > 0
''', periodMinutes)

var heartbeatQuery = format('''
AppTraces
| where Message has "MP reconcile sweep" and Message has "finished"
| summarize Sweeps=count() by bin(TimeGenerated, {0}m)
''', periodMinutes)

var driftQuery = format('''
AppTraces
| where Message has "MP reconcile sweep" and Message has "finished"
| extend Candidates = toint(extract(@"candidates=(\\d+)", 1, Message))
| extend Reconciled = toint(extract(@"reconciled=(\\d+)", 1, Message))
| where Candidates > 0 and Reconciled == 0
| summarize DriftSweeps=count() by bin(TimeGenerated, {0}m)
| where DriftSweeps > 0
''', periodMinutes)

var doubleChargeQuery = format('''
AppTraces
| where Message has "AUDIT order-attention-raised" and Message has "raised DoubleCharge"
| summarize Raises=count() by bin(TimeGenerated, {0}m)
| where Raises > 0
''', periodMinutes)

resource appInsights 'Microsoft.Insights/components@2020-02-02' existing = {
  name: appInsightsName
}

resource sweepFailure 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: 'mp-reconcile-sweep-failure'
  location: resourceGroup().location
  properties: {
    displayName: 'MP reconcile sweep failure (#748)'
    description: 'Fires when MercadoPagoOrderReconcileService logs a sweep failure. Safe while Enabled=false (no sweeps). Evaluation ${evaluationFrequencyIso} / window ${heartbeatWindowIso}.'
    severity: 2
    enabled: true
    autoMitigate: true
    evaluationFrequency: evaluationFrequencyIso
    windowSize: heartbeatWindowIso
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: sweepFailureQuery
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
    description: 'No successful sweep log for > 2 periods (window ${heartbeatWindowIso} from PeriodMinutes=${periodMinutes}). Only enable when Reconcile:Enabled=true.'
    severity: 2
    enabled: true
    autoMitigate: true
    evaluationFrequency: evaluationFrequencyIso
    windowSize: heartbeatWindowIso
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: heartbeatQuery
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
    description: 'Sweeps report candidates>0 and reconciled=0 for sustained windows (search/token drift). Window ${driftWindowIso} from PeriodMinutes=${periodMinutes}.'
    severity: 3
    enabled: true
    autoMitigate: true
    evaluationFrequency: evaluationFrequencyIso
    windowSize: driftWindowIso
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: driftQuery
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

resource doubleCharge 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = if (enableDoubleChargeAlert) {
  name: 'mp-reconcile-double-charge'
  location: resourceGroup().location
  properties: {
    displayName: 'MP DoubleCharge attention raised (#748/#759)'
    description: 'Fires when AUDIT order-attention-raised logs contain the rendered text "raised DoubleCharge" (OrderAttentionReason.DoubleCharge via webhook or reconcile). Low cardinality — message match only. Apply with the rest of this template after Gonzalo OK; keep Reconcile:Enabled=false until then.'
    severity: 2
    enabled: true
    autoMitigate: true
    evaluationFrequency: evaluationFrequencyIso
    windowSize: heartbeatWindowIso
    scopes: [ logAnalyticsWorkspaceId ]
    criteria: {
      allOf: [
        {
          query: doubleChargeQuery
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

output sweepFailureAlertId string = sweepFailure.id
output heartbeatAlertId string = enableHeartbeatAlert ? heartbeat.id : ''
output driftAlertId string = enableDriftAlert ? drift.id : ''
output doubleChargeAlertId string = enableDoubleChargeAlert ? doubleCharge.id : ''
output appInsightsId string = appInsights.id
