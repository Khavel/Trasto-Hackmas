# Trasto on Windows

## What changed in 0.19.4

Trasto’s red sweater now has a cream paw with a heart-shaped pad. Click Trasto and choose **Meet Trasto** to see it in the ten-second sample. The desktop, web replay and film use the same poses.

## What changed in 0.19.3

* **Second look → Run tests once** opens a file picker for one local .csproj. Select a trusted, previously built Release test project. The installed .NET SDK runs dotnet test with --no-build and --no-restore. The confirmation shows all arguments. Cancel is the default. Trasto gives the process two minutes and reads a new TRX in a separate temporary directory. A missing, unsupported or inconsistent report produces an unconfirmed result. Test attachments can remain in the temporary directory.
* A test project can run code with your account's permissions, including network and filesystem access. This action has no sandbox. Only a local user selection can start it. Browser input, incoming agent text, Box files and test results cannot trigger it. The result belongs to this run alone. Rerunning another project cannot resolve an independent Box warning.
* A confirmed pricing notification can interrupt the idle greeting. Permission prompts, manual samples and active alerts still take priority.
* The portable package now includes Trasto.Local.exe beside the companion. See [optional setup](../tools/agent-setup.txt). The separate permission and stop hooks still need approval in your provider. Claude Code can report PermissionRequest directly. A web chat in an ordinary browser tab does not generate these local hooks.

## Portable release

Get the [Windows x64 ZIP and SHA-256 file](https://github.com/Khavel/Trasto-Hackmas/releases/tag/v0.19.4). The preview is unsigned. Windows may flag an unfamiliar executable. If you prefer, [use the browser lab](https://khavel.github.io/Trasto-Hackmas/try.html#catch) or build the published source yourself. The package includes the .NET runtime, the optional Linux agent and notices. No installer is needed.

1. Compare the ZIP with the published SHA-256 using `Get-FileHash .\Trasto-0.19.4-win-x64.zip -Algorithm SHA256` in PowerShell.
2. Quit any other running copy. Extract the archive to a new writable folder and open `Trasto-0.19.4.exe`. The app stores local settings beside the program.
3. Click the raccoon and choose **Meet Trasto**. The preloaded example works offline. Real coding-agent signals require separately configured hooks. For a live test with your own tools, follow the [single-report exercise](real-runs.md).
4. Choose **More options → Quit Trasto** to exit. If you use the optional paid Fly path, check cleanup in the [Box guide](box-watch.md) first.

To reproduce the release, use PowerShell 7 on Windows x64 with the .NET 10 SDK. Run `./tools/package-pet.ps1 -WithFly -Portable`. Pass the printed output folder to `./tools/portable-zip.ps1 -Package <folder>`. The second script packs only the executable, its hash, instructions and applicable notices.

The optional desktop companion is a transparent, click-to-wake raccoon for Windows x64. English is the default, including upgrades from versions through 0.9. Choose **More options → Language → Español** to switch in place. Switch back with **Más opciones → Idioma → English**. This changes presentation only. Conversation titles, workspace names and method names stay as written. The [browser demo](../showcase/README.md) also supports both languages. The desktop uses Windows Forms with premultiplied bitmaps. The C# [personal agent](lookout.md) also runs without the desktop.

## The first ten seconds · desktop 0.19

On the first quiet launch in a writable folder, Trasto peeks out of his bin. Click **Play my 10s demo** on his speech bubble, or click the raccoon and choose **Meet Trasto** at the top of the menu. Ignoring the invitation sends him back to sleep. An empty `welcome.local` file remembers the invitation in that folder, including after an upgrade. Paused alerts, discreet mode or pending work can postpone it. The menu still offers a replay.

The sample uses generated TRX data in memory. Two runs pass two of three tests, but a different test fails on the retry. On the third run all pass and Trasto bins the warning. Click **Choose what to watch** to open **Second look**. No real watch starts until you choose one. The sample never reads your reports, writes a receipt, contacts Fly or needs Box. Regular desktop watches keep their existing settings. **Reduce motion** shows three still cards.

## Box on Fly and public offers

**Second look → Box on Fly** offers one check or a limited watch on a preconfigured private Sprite. It starts off. See the [setup, cost and test boundaries](box-watch.md). An unconfirmed check cannot turn an old failure into a recovery.

Fine print shows a public example with an eligibility reminder. Named offers can show a monthly change. Unlabelled desktop quotes keep amounts in the detail view. A large number that would be cut off becomes a short reminder to check the renewal. Prices are public observations and can differ at checkout.

## Return briefing and bin · desktop 0.15.0

Open **Night watch → Return briefing** to see what changed during a break. **Can I go to bed? → Keep watch** sets the start time. Otherwise the latest observed break sets it, with a fallback of up to 24 hours. Open requests and current reports can predate the break. The updated-thread count covers the selected interval. The local view can show up to 32 conversations and lists reports separately.

With automatic alerts on, a return after at least 90 seconds of inactivity or unlocking can trigger one briefing. Tap the raccoon while it is showing. **Needs you** leads to the source conversation when supported. **Inspect report** opens a preview when a report is the only issue. Reviewing an alert never authorizes a command. An ordinary reply remains available without a welcome popup. Prices and sample receipts stay in their own channels.

**What’s in the bin?** shows up to eight recent slips in memory. An answered permission, a reviewed notice, a superseded event and a repeated result each have a separate explanation. Trasto credits recoveries only when a comparison contains test identity evidence. Equal scores can hide a regression. The bin counts slips, not problems or time saved. **Dive in!** keeps the playful animation.

Missing evidence stays unconfirmed outside the bin. Locking, quitting or enabling discreet mode clears the slips. A dropped or overwritten update cannot be reconstructed. The older unread ledger and local mailbox retain their normal independent lifetimes. No new hook, model, Chrome permission or cloud account is required for these pages.

### Live Windows check · December 29

The [sanitized Sprite recording](../evidence/box-trx-015.json) uses three synthetic TRX files stored in an isolated Box account. The private agent read the initial report and rerun twice, then the initial report and corrected run. Each pair required two downloads. The score stayed at 2/3 when the failing test changed. The new failure produced one notice, the repeat stayed quiet and 3/3 withdrew it.

After removal of the Sprite, the local receiver delivered the three original receipts to an isolated instance of the Windows companion. The test invoked the return handler with a controlled start time, checked the visible overlay and both windows, then let the file watcher process the repeat and correction. The bin kept one recovery and one repeat slip. This exercise did not measure a natural unlock or install background cloud sync.

## Permission alerts · desktop 0.14.0

A permission request takes priority over an ordinary reply. Trasto gives two small hops, holds the alert for 18 seconds and leaves an amber exclamation mark by his paws. Reduced motion skips the hops. The badge has no idle animation. For Codex with decision detection enabled it survives opening the conversation, since opening a prompt does not answer it. A later turn signal also retires a pending request.

**More options → Detect Codex decisions** opts into a separate local check. The setting is stored as the presence of `permission-check.local` alongside the desktop executable. It is off by default. It requires the Codex PermissionRequest hook. Trasto never approves, denies or runs a requested command.

While a request is outstanding, Trasto opens the default user's Codex diagnostic database read-only through Windows SQLite. Only the requesting thread and the time window since its pending prompts are eligible. The query checks for a specific execution approval event and returns timestamps and a fixed decision code. No log text, commands, tool output or prompts are returned. The decision label is in memory. The ordinary reviewed-through timestamp is saved locally. This check stops while the pet is hidden, the session is locked, discreet mode is on or automatic alerts are disabled. The option is independent of conversation read receipts.

This is a best-effort Windows integration. [Codex batches diagnostic writes](https://github.com/openai/codex/blob/main/codex-rs/state/src/log_db.rs), so the indicator may stay for several seconds after answering. The initial polling interval is 500 ms and increases for older prompts. Only recognized execution approvals and denials are matched. The internal format can change. If multiple requests cannot be disambiguated, the database is unavailable, or the decision type is unsupported, the normal hook fallback applies. Approval does not establish that a command ran or that the agent finished.

## Night watch · desktop 0.13.0

Click Trasto, then **Night watch**. Three new entries appear outside discreet mode. Quit the old companion before launching the new executable in the same folder. Hidden or locked mode disables the shift view. The window shows a snapshot. Use **Refresh** for new events.

- **Needs you** lists unread requests, failures, interruptions and possible blockers or decisions from the most recent signal in each identified thread. A reported request may already have expired. Return to a supported Codex thread or mark a Claude notice reviewed. Neither action approves a tool. An outstanding test failure is assessed separately.
- **Prepare handoff** previews one conversation or one test report. It includes up to six time-stamped classifications and a suggested next step. Add an optional task line or explicitly select a separate report. Switching threads or refreshing removes those additions. **Copy handoff** puts your task line and the preview on the system clipboard. Check the content before pasting. Clipboard history and sync may retain it. No task line is written to the Trasto history. A changed selection requires a new preview.
- **Can I go to bed?** separates flagged threads, other replies, latest requests, starts missing an end signal and recent test results. Acknowledging a warning cannot turn a failed report green. Replays and price notices are excluded. **Keep watch** sets an in-memory checkpoint for up to 24 hours while Trasto is running. On a return with new pending replies, the bubble can show the updated thread count and the number needing attention. Tap the pet to open Night watch. Reopen the bedtime view for the count of observed updates since the checkpoint, including reviewed threads. **End watch** drops the checkpoint and leaves ordinary alerts on. Quitting, turning alerts off or entering discreet mode clears it too.

The scope is up to 32 identified threads from the last 24 hours. An installed Stop-only hook does not capture starts or live requests. The optional receiver accepts provider events through standard input. See [Codex hooks](https://developers.openai.com/codex/hooks/) and [Claude Code hooks](https://code.claude.com/docs/en/hooks) for provider-specific event coverage. An agent's success claim is a hint. Test counts come from a supplied report. The assistant does not inspect arbitrary running apps, determine whether a computer can be shut down or prevent it from sleeping.

## Reactions · desktop 0.12.0

The 0.8 personality update changes the Windows companion. It uses the same desktop messages as Fine print 0.7.0. Quit the old companion once before launching the new executable from the same directory if you want to keep the current local settings. A second launch while another version is open just wakes that instance. Check **More options → Quit Trasto** for the running version.

- Use **Into the bin!** to see a paper slip fold as Trasto dives in. A dismissed receipt gets the shorter, silent version.
- **More options → Demo · Fine print** replays the fictional coffee example with a double take and a rolling receipt. It makes no visit and creates no reminder.
- A conversation alert brings a small sealed letter. A yearly billing clue gets a closer look. Public trials label their status in the bubble, with the yearly estimate inside the receipt.
- A positive result brings out the cookie and three little hearts. The art sits on the transparent, click-through layer. None of the decorations enlarge the pet's clickable area.

The gesture clock stops on the final resting frame. The existing background listeners and reminder checks are separate. Reduced motion skips the moving accents. The optional `--reactions <new-directory>` build tool renders 540 synthetic 720 × 800 frames at 30 fps without opening a desktop window. The preview shortens static holds, not the gestures. It never uses live conversations or browser history.

## Try it without any accounts

Build on Windows with .NET 10 and PowerShell 7 from the repository root.

```powershell
dotnet test tests/Trasto.Pet.Tests -c Release
./tools/package-pet.ps1
```

The packaging command writes a versioned executable, checksum and offscreen checks in `proof` (English) and `proof-es` (Spanish) under a **new** subdirectory of `artifacts`. The output gives its location. The standard package needs the .NET 10 Desktop Runtime. Add `-Portable` to include the x64 runtime. No installer, background service or startup entry is created. The executable is unsigned.

1. Copy only the versioned executable to a new, private, writable local folder. If another version is running, use **More options → Quit Trasto** (older versions use **Más opciones → Salir de Trasto**) first. Only one copy runs at a time.
2. Play the ten-second sample above. For a longer replay, click Trasto and choose **Second look → Watch the Box demo** for a 30-second play based on the recorded Sprite run. It is local and does not create inbox entries. Click Trasto again to interrupt it. **The test that slipped by** plays a separate 12-second example. Two runs each pass two out of three tests. Trasto catches a different test failing.
3. For a real comparison, choose **Second look → Compare two reports…**. Select two completed TRX reports of the same suite from the past day. The code sorts both by finish time and verifies the test IDs in memory. It does not save either file or their names. [Create two sample reports](real-runs.md) if needed. Each file is limited to 16 MiB. The activity menu has a separate, optional inbox described below.
4. Drag Trasto to move him. In **More options**, `Pin in place` locks the position, `Always on top` controls foreground display and `Reduce motion` cuts the extra animation frames. Tap `Discreet mode` before screen sharing to suppress conversation titles. Use **Hide** to hide the whole pet. The tray icon can bring it back.

If a new report clears an alert while it is on screen, Trasto can dive into the bin for a second. He never wakes up just to celebrate. Reduced motion skips the extra frames. Missing, unreadable or unrelated reports cannot trigger this gesture. A confirmed Codex read can also clear the conversation bubble. That only means the chat is marked as seen.

The standard build uses the same two pose sheets as the offline site and our own blue spiral and orange star. Nothing in this build requires files outside the checkout. The normal sleeping frame has no animation timer. Rechecks of a pending event and the optional conversation integrations have their own bounded timers.

## Follow one report as it changes

The quickest real workflow uses one fixed local TRX. First run the same trusted VSTest project with the same framework and test filter. Choose an output filename dedicated to that one suite. The following example overwrites **that file** on future runs. Do not point it at an archive you want to keep. [VSTest logger options](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test-vstest).

```sh
dotnet test YOUR_TEST_PROJECT --results-directory YOUR_PRIVATE_DIRECTORY --logger "trx;LogFileName=live.trx"
```

1. Click Trasto → **Second look → Watch a report…**. Choose the completed local `live.trx`. He shows you the starting score. The initial result counts as your baseline.
2. Keep using the same output name. Your tests run independently of Trasto. Trasto listens for updates to that name. He ignores unrelated files and reads the selected report after 180 ms without a new signal. Fast changes may coalesce. He compares test IDs in memory. A new failure can earn one alert even if the total number of failures stays the same. A previously observed failure that persists stays quiet. If it disappears before you return, he removes the pending item.
3. Click the raccoon while he is showing an alert, or open **Second look**. Click the **Watch** row to review the latest result or its check mark to acknowledge it. Showing a bubble alone never counts as read. A changed suite, missing report or inconsistent result shows as unconfirmed and cannot mark an older warning resolved.
4. **Which test failed?** is optional. Only on that click, the app opens the same file again and checks the results against the last run. It tries to show one short method identifier from a qualified name. It excludes parameters, custom display names with spaces and logs. A method identifier can itself be private or ambiguous. The bubble can truncate a long name. No method is included in an automatic alert or receipt. The button is unavailable in discreet mode. Use the original TRX for diagnosis.
5. Choose **Stop watching** to end the watch. The selected path and current IDs stay in this process only, until you stop, exit the app or the fixed 24-hour lease ends. No automatic reactivation. Turning off alerts or hiding Trasto suppresses pop-ups but keeps the watch active. Windows, the file picker, memory paging, other applications and the test runner have their own data handling.

The workflow accepts complete, flat, recent runs up to 16 MiB, with unique stable IDs and pass/fail outcomes. Select a private file on a trusted local volume. Use a single test writer. Do not choose network, linked or synced folders. This passive local watcher reads only the selected reports. A separate command can run a test project if you choose it and confirm. The separate `Partes` mailbox below is not needed. [Rehearse the full file watcher without a desktop](real-runs.md).

## Automatically compare two local reports

Keep Trasto in a trusted, private local folder. Legacy filenames such as `Partes`, `Recibos` and `Agentes` are the same in both languages so existing producers still work. One producer can write `Partes/ultimo.trx` next to the executable. That single file is enough to report how many tests passed. To check **which** failures survived a second run, give it a baseline named `Partes/inicial.trx` before replacing `ultimo.trx`. Finish writing each report to a temporary file first and rename it into place. Only those two names are watched, without a recursive search. The reports can contain source paths and diagnostics. Do not share that folder.

The baseline must be older than the latest report, under 24 hours old and from the same tests. A broken or stale baseline blocks the paired verdict. Refresh the pair, or remove your own baseline to return to a single report. Writing a baseline for a run that already alerted does not replay the alert. **Latest report** will show the updated details. Automatic report alerts wait while you are away, in discreet mode, using a menu or watching a demo. For this separate inbox, the timestamp in `Partes/visto.local.txt` only suppresses repeats after a card was presented or a clean run arrived. It cannot confirm you saw the card.

## Deliver actual agent results

A desktop is optional. This pipe works locally with two instances of the command-line executable and does not give the raccoon network credentials. **Use a fresh dedicated folder for a separate experiment**. The user who controls the folder is trusted. In PowerShell 7.4 or newer, from the repository root, replace the example desktop location with the chosen local app folder.

```powershell
$desk = 'C:/YOUR-PRIVATE-FOLDER/Recibos'
$agent = 'src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll'
dotnet build src/Trasto.Agent -c Release
dotnet $agent sample artifacts/my-night
dotnet $agent replay artifacts/my-night/shelf.json guard | dotnet $agent deliver $desk
dotnet $agent replay artifacts/my-night/shelf.json checkout coffee-es 500 | dotnet $agent deliver $desk
dotnet $agent replay artifacts/my-night/repaired-shelf.json guard | dotnet $agent deliver $desk
dotnet $agent replay artifacts/my-night/steady-shelf.json checkout coffee-es 500 | dotnet $agent deliver $desk
```

Run the lines one at a time. Look at **Second look** after each. New alerts can animate once. The item stays pending until you open it, mark it seen, the evidence is superseded or it goes stale. A click on a stale row cannot mark a more recent observation. Read status on this desktop stays on this desktop. The separate `ack` command updates state on the agent when explicitly used. An incoming `read` with the full rechecked observation also counts.

For a real Sprite use the stdout of **one** `guard` or `checkout` command from [the Box instructions](lookout.md) instead of `replay`. Transfer the exact UTF-8 JSON privately and pipe it into `deliver` on your own machine. No desktop listener, automatic upload or recurring invocation is needed. A private Sprite and its connector incur their own access and cost constraints.

## Boundaries

- The desktop mailbox accepts one bounded observation at a time. It checks the source label, slot order, timestamps, arithmetic, read plan, ticket format and compatible evidence. An unknown or malformed receipt does not overwrite the previous good state. Shape checks do not prove who ran a command. Do not import arbitrary third-party receipts.
- Four files separate Box and local replay for each topic. A record includes counts or two amounts, timestamps, opaque run and ticket references and read flags. It has no terms, file IDs, names, transcript, instructions or links. The label “Box” comes from the source command. It is not a trusted signature.
- The display window is at most 24 hours from the evidence. The latest stored slot can remain on disk when stale. To reset, stop Trasto and remove only the private `Recibos` folder you own. Never share the folders next to your working executable or commit them to a public repo.
- A fresh build has no hooks and no configured Codex CLI. Optional hook processing is separate. The foreground demo, TRX comparison and receipt mailbox work without permission to read chats. The offscreen check `Trasto.exe --verify NEW_DIRECTORY` (or `--verify-es` for Spanish) uses synthetic examples only. It tests drawing and layout, not desktop input or native window behavior.
