# Test the night shift on real test results

This is an optional local workflow for the .NET 10 SDK. It works without a Fly or Box account. The only required inputs are the TRX test reports you explicitly select. Keep private work reports local. It can contain machine names, test data, console output and locations on your computer.

## A reproducible run on a disposable shop

Run these commands at the project root. Node.js 24 and the test packages restored by the second command are required for this exercise.

```sh
dotnet build src/Trasto.Agent -c Release
dotnet restore tests/Trasto.Agent.Tests
node tools/real-runs.mjs
```

[The rehearsal](../tools/real-runs.mjs) creates a tiny xUnit project in a **fresh** subdirectory of `artifacts` and uses the already restored test packages. It calculates the annual cost of the same fictional shop as the demo. Two of its tests should fail at first. The next revision fixes the renewal amount. The third revision fixes the annual sum but introduces a first-month error. The fourth fixes that error too. All four revisions use the real .NET test runner.

The script checks the progression 1/3 → 2/3 → 2/3 → 3/3. **Which failure survived the middle two runs? None.** One test recovered and a different one started failing. The agent gives this observation a new ticket even if you have read the previous alert. The script also checks deduplication, acknowledgement, withdrawal after the final repair and rejection of the stale report. This is separate from the [recorded Box run](lookout.md). It also reads the middle two TRX files directly through the [opt-in report shelf](lookout.md#when-two-full-reports-are-already-in-the-selected-store) and verifies that the repaired result clears the local mailbox. This never uploads a file. The script prints a compact summary and the relative directory. Keep the directory private, including its TRX files.

## Feed one path to the overnight watch

`node tools/real-runs.mjs --overnight` exercises a different sequence. A fresh runner writes four real results into a single disposable `private/live.trx`. Its first JSON line gives you the path. The annual sum fails first. Then the annual sum recovers but the first-month amount fails. The next rerun repeats that failure. The last passes all three tests. The expected scores are 2/3, 2/3, 2/3 and 3/3.

The runner has no cloud connection. To exercise the paid integration, follow the [private setup and cost limits](box-watch.md) first. Select that single path in Trasto during the first 90-second pause. The other pauses are 35 seconds each, plus runner time. No one has to switch file IDs, select the correction or ask for another check. Keep these fictional reports separate from work projects.

## Exercise the same live watcher as the Windows pet

For a stronger check, use `node tools/real-runs.mjs --watch` instead of the last command above. The example uses its own private, newly created test folder. VSTest writes all four revisions to the **same filename**. A small, time-limited [console lab](../tools/Trasto.FollowLab/Program.cs) uses the desktop's actual `ReportFollow` component. It does not open a window or interact with a running pet. Each step must be confirmed before the next test begins.

| Run | Passing | Expected response |
|---|---|---|
| 1 | 1 of 3 | Baseline chosen by the user |
| 2 | 2 of 3 | Quiet. One issue resolved, no new failure |
| 3 | 2 of 3 | Notify once. A different test failed. The lab checks the optional method hint privately and records only success. |
| 4 | 3 of 3 | Withdraw the unread warning |

The script keeps separate private copies for the pair checks, as well as a reduced `summary.json`. The app's file watcher never creates these copies. It only receives events and reads the file. For your own project see [Follow one report](desktop.md#follow-one-report-as-it-changes).

### Optional idle measurement

Independently of the watcher rehearsal, run `dotnet run -c Release --project tools/Trasto.FollowLab -- --measure` from the repository root. This finite, headless exercise takes about eleven minutes. It measures the current console process with one watcher, a generated 1,000-case suite and a ten-minute quiet period. Five new failures should alert, including one after the idle period. The last fix clears the queue. The 24 unrelated writes should never produce a callback. Look for `result.json` in the new output folder.

This isolates one watcher. It excludes the desktop renderer, Windows compositor, chat integrations and Fly. The measured CPU interval is a sample with finite clock resolution. The end points of private memory do not establish peak memory or prove the absence of a leak.

## Review a project of your own

Run the same suite before and after the change you want to check. Use a fresh results directory and a different file name each time. Choose the same target framework and filter both times. These examples assume a project with one target framework.

```sh
dotnet test YOUR_PROJECT --results-directory YOUR_PRIVATE_DIRECTORY --logger "trx;LogFileName=first.trx"
dotnet test YOUR_PROJECT --results-directory YOUR_PRIVATE_DIRECTORY --logger "trx;LogFileName=retry.trx"
```

For a suite that failed the first time, run these two commands from the Trasto repository. Substitute your own **new** output directory, batch number, increasing run numbers and local paths. Batch 27 here starts at run 41 and the retry is run 42.

```sh
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll pair artifacts/pair-27 27 41 FIRST.trx 42 RETRY.trx
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll replay artifacts/pair-27/shelf.json guard
```

- The command accepts one to three groups of four arguments. The first is `suite-1`, the next is `suite-2` and so on. Keep their order stable. A first run entirely green takes `- -` in the last two positions. A failing suite needs a rerun. The reader accepts flat, completed, fully executed TRX files, with no skipped, aborted or pending tests. It checks the counters, timestamps and status.
- For a pair, every test must have a unique, nonempty GUID in `testId`. The two sets must be identical. Names and failure text do not participate. Some test runners regenerate IDs or emit nested results. This version refuses those pairs. A changed set of tests requires a new baseline. The local reader compares outcomes by ID and keeps only counts. The optional `sharedFailures` on each rerun means how many tests failed both times. One remaining failure need not be the same test. A changed assertion within a test with an unchanged ID still counts as the same test.
- Each result must be less than 24 hours old. The export truncates time to whole UTC seconds. Use separate completion seconds and strictly increasing run numbers.
- The **only** output documents before replay are `night.json`, optional `again.json` and `shelf.json`. The last is written after both reports. It names only the local documents. They carry a schema number, synthetic lane slots, batch and run numbers, counts (including the overlap) and completion times. Review them before sharing. Even basic counts and timing can be sensitive. Replaying adds private memory files that stay in the directory.
- To use a later retry, prepare a second pair with the same baseline in a **different** output directory. In your first directory give the newer retry a distinct filename, such as `repaired.json`. Use a second local manifest there, for example `{"night":"night.json","again":"repaired.json"}`. Replay it in place of the first manifest. The common directory keeps the original read history. Using a fresh directory starts a new history.

No reports are uploaded automatically. If you have permission to share the aggregate data and choose to use Box, only the redacted night and rerun files are needed. Configure those two numeric IDs as strings in a separate private Box manifest. Follow the [connector and cost guidance](lookout.md) before running a cloud command.
