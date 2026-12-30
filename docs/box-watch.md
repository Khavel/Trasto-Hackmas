# Check Box from the Windows companion

## Optional shift log in 0.19.1

Choose **Yes** at the readable log prompt to create a Trasto folder with a random watch identifier in the dedicated Box account. Each changed result adds one Shift-NN.txt. The most recent file includes the UTC timeline, pass counts, the first six shuffled positions in each change category, and references to prior verified Box files. The last line contains the anonymous machine-readable result. The agent checks the entire document after upload and before the following comparison. The first file is the baseline. A repeat makes no new file. Choosing **No** keeps the compact JSON format described below.

Only the PC can relate the positions to test IDs, and only during the watch. Deleting the temporary Sprite leaves the chosen Box files and folder in place. If a folder creation cannot be confirmed, the agent refuses to adopt a conflicting folder. A rerun with identical results advances the latest observed time on the PC. An older pass or a conflicting result at that same time cannot clear the warning.

[December 30 check](../evidence/overnight-0191/trace.txt) · [Changed result](../evidence/overnight-0191/Changed.png) · [Recovery](../evidence/overnight-0191/Clear.png)

## Automatic setup since Trasto 0.18

The **Trasto + Fly** Windows package includes the Linux agent, installer and watch script. In the source tree, build this edition with `./tools/package-pet.ps1 -WithFly` in PowerShell 7. The smaller build without that switch retains the manually configured path below. Both need the .NET 10 Desktop Runtime unless built with `-Portable`.

### Once per test account

Use the standard Fly CLI, signed in to your **personal** organization. In Fly, connect a dedicated, disposable Box account. The grant can include broad read and write access. Keep only the test connection in this organization, with no Sprite attached. Restrict its policy to a unique name prefix such as `trasto-example` and exactly the labels `project:trasto` and `env:demo`. Trasto checks for one connection, two labels, and no existing Sprite under that prefix. It refuses to guess which account to use. It never signs in or grants consent for you.

### Start a session

1. Open Trasto → **Second look → Box on Fly** with alerts enabled.
2. **Live Box demo** runs four fictional TRX samples through a private, disposable mailbox. It creates a baseline, swaps the failing test, repeats that result, then fixes it. The two desktop cards show the change and recovery. No test runner or user file is needed.
3. For your own runner, choose **Set up overnight** instead. Select one existing report that your runner replaces. The ordinary Night watch inbox and return briefing handle those results.
4. Review the prefix and cost notice. Only confirmation starts provisioning. Trasto checks the route again, creates one private stopped Sprite, checks a nine-cent spend threshold, one CPU, one GiB of RAM and idle within 30 seconds. It stages the bundled agent and two scripts, verifies hashes and the managed gateway on the Sprite, then starts watching. Credentials stay with Fly. No user manifest or manual hashing is needed.

The demo allows 430 seconds of work plus bounded teardown. The managed overnight session allows up to eight hours. Stop, ordinary exit, failure or completion trigger a deletion attempt for the randomly named Sprite created in that session. Trasto checks for its absence and keeps a local recovery note until confirmed. The [Fly spend limit](https://docs.fly.io/sprites/sprites-2/spend-limits) is delayed and excludes some charges. Box keeps the synthetic or reduced JSON results. If the machine powers down, the network fails or `fly-session.local.txt` remains, check that exact Sprite in Fly. Remove the note only when the resource is confirmed absent. The manual profile below keeps its Sprite in place.

## Existing, user-managed Sprite

Desktop 0.18.0 also offers an optional connection under **Second look → Box on Fly**. The browser demo and local notifications work without it. No network request is made just by opening the menu. There is no background job after Trasto exits.

## Overnight test watch

Give Trasto one report path and let your existing test runner replace that file after each run. After the private Sprite setup below, open **Second look → Box on Fly → Overnight test watch**, select one existing `.trx` and review the data and cost prompt. Keep Trasto and the computer awake. Window locking hides the alerts. The watch ends when Trasto exits. Each new watch needs a fresh baseline.

For example, configure your own runner to write to the same location each time.

```sh
dotnet test MyTests.csproj --logger "trx;LogFileName=live.trx" --results-directory ./results
```

* Every two seconds Trasto checks only that path locally. It waits for the file length and write time to settle on two checks. A partial write, changed set of test IDs or unreliable timestamp cannot clear an alert. If you rebuild the test suite with new IDs, start a new watch. Rapid overwrites between checks or while the PC sleeps can be missed.
* The first valid report establishes a quiet baseline. Each changed result goes through a private Sprite and Fly's managed Box connector. The agent fetches the last stored result, appends the new result to Box and verifies the returned bytes before deciding. A different failure behind the same 2/3 total can trigger an alert. An identical rerun stays local. A verified 3/3 closes the issue and leaves a recovery in the bin.
* Only a random watch identifier, sequence number, UTC completion time and shuffled pass/fail bits are sent. The ordering is stable within that watch. The counts, timing and pattern of changes are observable. The map back to test IDs stays in memory on the PC. Test names, paths, errors and raw TRX stay local. Each new file stays in the root of your dedicated Box test account as `Trasto-<watch>-NN.json`. Removing a Sprite leaves the Box files in place. The Sprite retains a cursor with the Box IDs, digests and compact decision state. Use an isolated test account.
* The watch ends at the first of eight hours, twelve accepted results including the baseline, or sixteen upload attempts including retries. Temporary failures get up to three retries after 5 seconds, 20 seconds and 5 minutes. An unchanged report generates no periodic Fly traffic. **Stop watch** cancels future work. Keep track of Sprite storage charges until deletion.

For a short local rehearsal, build `src/Trasto.Agent` in Release, cache the solution's test dependencies and run `node tools/real-runs.mjs --overnight` in the repository. It prints the temporary path to select after the first real xUnit run. The same file changes again after about 90 seconds, then twice more at about 35-second intervals plus test execution. The runner uses a fictional coffee shop, has no Fly or Box access and never changes the watch. Only an explicitly connected Trasto can publish the reduced results.

## Checking an existing Box pair

**Check now** asks for one decision and allows up to four attempts. **Watch for 30 minutes** starts immediately and allows up to six attempts in total, including retries. After a successful check, the watch waits five minutes. Each new attempt can incur Fly charges. Closing the menu leaves the watch active. Locking Windows keeps the selected watch active and hides notifications. Use **Stop watch**, turn alerts off, hide Trasto, switch to discreet mode or quit to cancel. A request that has already reached Fly may finish there.

## If Box is slow

Trasto retries interrupted reads, temporary transport errors and HTTP 408, 500, 502, 503 or 504. After the first failure it waits five seconds. After the next it waits twenty seconds. After a third temporary failure both modes wait five minutes. **Check now** ends after the next attempt. The longer watch can keep trying at five-minute intervals while there are attempts left. Every attempt rechecks the Sprite's identity, privacy, limits and pins before reading again. The 30-minute ceiling still applies and **Stop watch** cancels a pending delay.

A retry preserves the prior ticket and marks its evidence unconfirmed. An unchanged result stays quiet if it was already announced. A new valid decision restores normal reporting. Only a verified correction withdraws the issue. If access is denied, a report is missing, Box asks the client to wait, or the reply cannot be verified, the session stops. Check the Box on Fly menu before starting a new session. Credential renewal stays with the [managed gateway](https://docs.fly.io/sprites/sprites-2/connectors).

**Upgrading to 0.17.0** requires the new Windows companion, Linux agent and watch script together. Recompute the Linux agent pin and update your private profile. Older scripts do not send retry information to the desktop.

## Bring a private test Sprite

This preview expects you to own and administer the Sprite. Use a disposable Box account with fictional data. The connector grant can include write access. The two selected-pair modes are read-only. Overnight test watch needs upload and download access. Set a name prefix and both labels in the connector trust policy. Keep the profile, manifests and connection details private. See the [agent guide](lookout.md) for the Linux publish steps, report constraints and connector setup.

1. Use a private Sprites 2 machine with authenticated URL access, the two labels `project:trasto` and `env:demo`, 1 CPU, 1 GiB RAM, disk at most 100 GiB, automatic idle within 30 seconds and an unreached spend limit between 1 and 10 US cents. The limit is a stop threshold. Disk, network and delayed metering can add charges. You remain responsible for deleting the machine.
2. On the Sprite, prepare a private directory `/home/sprite/trasto-watch`. Install the published Linux executable there as `agent` with execute permission, plus [box-watch.sh](../tools/box-watch.sh). The overnight mode needs no manifest. For the selected-pair modes only, add a private `shelf.json`. Use a manifest like `{"format":"trx","night":"11111","again":"22222"}` with your two real, explicitly selected test file IDs. The reports must be recent, comparable and from the same suite. This watch reads the selected documents again. It cannot discover new files in a folder.
3. Check that the selected Box connector is the expected one. The script requires `sprite-env`, `jq` and `sha256sum`. Compute the two pins in the trusted environment. The first is SHA-256 of the approved Linux executable. The second is SHA-256 of the exact approved gateway base URL with a final slash removed and no newline. Do not copy the URL or any token to Windows. Keep the script and executable under your control. These checks detect accidental changes and cannot attest to a compromised machine.
4. Sign in with the standard Fly CLI at `%USERPROFILE%\.fly\bin\fly.exe`. Put `box-watch.local.json` beside Trasto. Use the actual organization slug, Sprite name and two 64-character hexadecimal digests. The values below are placeholders.

```json
{
  "organization": "my-org",
  "sprite": "my-private-demo",
  "agentSha256": "REPLACE_WITH_64_HEX_CHARACTERS",
  "gatewaySha256": "REPLACE_WITH_64_HEX_CHARACTERS"
}
```

5. For overnight monitoring, select the single TRX as described above. For an existing pair choose **Check now** and read the cost confirmation. Inspect the result in **Night watch → Return briefing**. Repeating the same issue preserves the local read state. A newer passing report withdraws it. The bin can show a repeat or a recovery. To change the test pair, update the selected manifest atomically on the trusted Sprite between checks. Keep the same baseline when supplying its corrected rerun.

## Failure and privacy boundaries

Each check verifies the selected Sprite before running a fixed command. The command takes two pins and, for overnight monitoring only, a bounded outcome record on standard input. Chats, browsing data and local read markers stay on the PC. The agent can retain compact facts on the Sprite. The desktop validates the receipt structure, source, age, decision and continuity before it updates the local mailbox. The script returns only a short, recognized error label to the desktop on supported failures. The label cannot become a receipt. The desktop discards command diagnostics. Leave the computer clock synchronized.

If the last attempt fails, the previous receipt stays on disk and remains unconfirmed. An unexpected CLI failure or invalid configuration stops the session without a retry. The manual profile leaves cloud provisioning and deletion to you. One profile serves one evidence stream. Keep one dedicated Trasto folder per independent project so their mailbox histories stay separate.

## What was exercised

The [December 29 automatic demo](../evidence/overnight-018/trace.json) ran on Windows 0.18 with the managed Box connector and a temporary private Sprite. Four fictional test runs produced three 106-byte records and two decisions. Three transient failures were retried, including across suspension. The desktop showed a [new failure](../evidence/overnight-018/changed.png) behind the same 2/3 score and a [recovery](../evidence/overnight-018/clear.png) at 3/3. The duplicate stayed local. Deletion of the Sprite was verified. The whole trial took about seven minutes. The included record is a redacted application trace. The 0.19 welcome sample uses generated reports and does not create a Sprite.

The [0.18 record](../evidence/overnight-018/trace.json) covers a separate four-sample demonstration. Trasto discovered the isolated connector and provisioned, configured and deleted one private Sprite. A timeout and two HTTP 500 responses delayed the first successful upload. The app retried automatically. The provider expiry advanced during the fourth attempt. Trasto displayed the [change](../evidence/overnight-018/changed.png), skipped the duplicate locally, then displayed the [recovery](../evidence/overnight-018/clear.png). The trial started at the application’s confirmed session entry point and used the Windows display code. It took 416.324 seconds including independent confirmation of deletion. The temporary demo mailbox was separate from the user’s inbox. The actual eight-hour runner workflow was outside this short trial.

The December 29 test of desktop 0.17.0 used four real xUnit runs from one fictional project on one TRX path. The companion sent three 106-byte records through a private Sprite to the managed Box connector. A different failure behind an unchanged 2/3 score earned a new alert. The duplicate stayed local. The corrected report closed the issue at 3/3. Fly reported the Sprite suspended in both gaps. The test invoked the in-app return handler while the computer was idle and verified one visible briefing. The first two attempts ended after the baseline. All three temporary Sprites were removed. The eight-hour limit was tested with a virtual clock.

On December 29 the 0.16.1 watch began with an expired Box access token. A live read timed out and two more returned HTTP 500. The watch retried after 5, 20 and 300 seconds. Fly updated the connector expiry on the fourth attempt and Trasto displayed one alert, with no preliminary file read or manual reconnection. The exact upstream cause of the two server errors is unknown. Two immediate follow-up checks verified a quiet repeat and a withdrawal. The private Sprite was removed after 398.736 seconds including setup and deletion checks. The final **Check now** fourth attempt was verified separately using controlled failures on a real clock.

The [December 29 recording](../evidence/box-trx-015.json) documents the actual Linux agent, private Sprite, managed connector and three synthetic TRX documents. Desktop 0.15 received those receipts by local command after teardown. The automated 0.16 tests use controlled transport, including a Linux agent with a simulated Box gateway.

A separate live trial on December 29 used a visible Windows 0.16 companion with an isolated mailbox. The first two attempts returned no receipt. On the third attempt a preliminary read of the selected report succeeded. The normal watch script and Linux agent then compared existing synthetic reports through the managed Box connector. A different failure behind the same 2/3 score produced one popup. The repeat stayed quiet and kept the issue unread. We switched the selected rerun on the Sprite to a corrected Box report. Fly reported the Sprite suspended between polls. The next scheduled check read 3/3 and closed the issue automatically. We stopped after one five-minute interval and verified deletion of all three temporary Sprites. This trial covered a selected pair of reports, with no automatic folder discovery or ongoing watch.
