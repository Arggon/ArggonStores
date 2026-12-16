# Diagnostics runbook

Routine performance evidence for the running API process. Collect in this order, cheapest first, and attach the output to the incident or change that motivated it.

1. Counters (always first): `dotnet-counters monitor --process-id <pid> --counters System.Runtime`
2. Trace when counters point at CPU or lock contention: `dotnet-trace collect --process-id <pid> --duration 00:00:30 --format Speedscope`
3. Heap snapshot when counters show sustained allocation growth: `dotnet-gcdump collect --process-id <pid> -o heap.gcdump`, then open with a GC heap viewer and compare against the previous snapshot.

Allocation budgets for critical endpoints live in `tests/Clean.Tests/AllocationBudgetTests.cs`; a budget breach fails the test run with the measured byte count.
