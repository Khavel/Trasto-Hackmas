# Measure the desktop components offscreen

DeskLab runs the watcher, inboxes, read ledger and raccoon renderer together in a finite test. It uses synthetic data. It never opens the companion, reads a real profile or changes a preference.

## Run on Windows

From the repository root with .NET 10, build once and pick either run. Allow extra time for the active rounds and ten seconds to settle before each long interval.

```powershell
dotnet build tools/Trasto.DeskLab -c Release --artifacts-path artifacts/lab-build
dotnet artifacts/lab-build/bin/Trasto.DeskLab/release/Trasto.DeskLab.dll --quick
dotnet artifacts/lab-build/bin/Trasto.DeskLab/release/Trasto.DeskLab.dll --hour
```

The first line names a fresh `artifacts/desk-lab-*` directory. Only a passing run writes `result.json`. Its synthetic inputs stay there for inspection. Standard builds use the two original badges from the public source.

## What the numbers mean

Each active round processes eight imaginary conversations across two providers. Four simulated Codex reads must leave four Claude threads unread. A manual acknowledgment clears those four, and reopening the ledger checks persistence. Four watchers remain open, one each for agent events, receipts, the paired inbox and the chosen three-test TRX. Each round tests a renewal increase and its withdrawal, a failure, a repeat, a different failing test and a clean run.

The animation advances to each scheduled frame, painting at normal scale into memory. Drawing takes real time. Active rounds skip the waits between scheduled frames. Long idle intervals each run for 600 actual seconds without forcing garbage collection. CPU percentage uses elapsed processor time divided by wall time on one core. Windows counters have finite resolution. Zero means no measurable advance during that interval.

The harness and the synthetic data count toward process memory. The Windows compositor, overlay presentation, menus, real presence detection, Codex CLI and any external agent workloads are outside the measurement. Zero idle frames establishes the behavior of this harness. Measuring a full interactive session would require a separate test.
