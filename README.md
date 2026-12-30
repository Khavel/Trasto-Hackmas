# Trasto 🦝

**Leave Claude and Codex running. Come back to what needs you.**

[Watch the 53-second film](https://khavel.github.io/Trasto-Hackmas/#film) · [Try Trasto in your browser](https://khavel.github.io/Trasto-Hackmas/try.html#catch) · [Download for Windows x64](https://github.com/Khavel/Trasto-Hackmas/releases/tag/v0.19.4)

[Play the night shift](https://khavel.github.io/Trasto-Hackmas/#night) · [Fly and Box evidence](https://khavel.github.io/Trasto-Hackmas/#proof) · [English captions](showcase/night/night-shift.vtt) · [En español](https://khavel.github.io/Trasto-Hackmas/es.html)

At 2:13 AM two out of three checkout tests still pass. The annual quote is fixed, but now the first month costs €6 instead of €5. Meanwhile, Claude has finished the docs and Codex needs permission to run the tests again. Which chat do you open first?

**Would you wake me?** [Make the call](https://khavel.github.io/Trasto-Hackmas/#challenge) before seeing which test changed. The [35-second evidence reel](showcase/night/run-proof.mp4) labels the real Box run, actual local test results and replayed chat signals separately.

**Windows 0.19.4** includes an optional [chat receiver](tools/agent-setup.txt), an explicit [one-run test command](docs/desktop.md) and an [opt-in Box shift log](docs/box-watch.md). A newer duplicate now prevents a late or conflicting pass from withdrawing the current warning. The [December 30 run](evidence/overnight-0191/trace.txt) verified three uploads, one locally suppressed repeat, recovery and teardown in under a minute using fictional results.

**Try it in 20 seconds.** In [the browser lab](https://khavel.github.io/Trasto-Hackmas/try.html#catch), choose **Find out what changed**. Tap €20 under **After**. Now two tests have started failing. Tap **Fix it** to clear them. The same C# comparison used by the Sprite runs in your tab. You can also compare two recent TRX files locally. No account or upload.

**Follow the story.** In [the desktop replay](https://khavel.github.io/Trasto-Hackmas/) click **Keep watch**, then tap Trasto in the morning. Or choose **Features** to jump to one of four moments.

**Run the desktop app.** The [portable Windows x64 preview](https://github.com/Khavel/Trasto-Hackmas/releases/tag/v0.19.4) is unsigned. Check its SHA-256, extract to a fresh writable folder and quit older copies first. Open Trasto-0.19.4.exe and choose **Meet Trasto** for a ten-second local sample. The optional [Live Box demo](docs/box-watch.md) uses your own Fly and Box accounts and can incur charges.

| Feature | What to look for |
| --- | --- |
| Night Watch | Claude’s routine reply can wait while Codex keeps working. |
| Test changes | A Fly Sprite compares test outcomes through Box. Trasto flags the new failure. An identical retry stays local. |
| Return briefing | Trasto puts the blocked task first. Follow **Needs you** to the sample Codex chat. Opening it does not grant permission. |
| Smart Bin | Approval clears the request. The test warning stays until a fresh report confirms the fix. |

The [interactive replay](showcase/night) uses fictional chats and a [sample shop](fixtures/coffee/shop.mjs). The pet frames came from the Windows renderer. The panels are adapted for the web. **Proof** links to the [recorded 0.19.1 Fly and Box run](evidence/overnight-0191/trace.txt). The Sprite received shuffled outcomes and watch metadata. Prices and chat text stayed on the PC. The demo needs no login, sends no commands and runs without a live backend.

<p><img src="showcase/night/poses/changed.webp" width="260" alt="Trasto points out a different failure behind the same 2 of 3 score"> <img src="showcase/night/poses/clear.webp" width="260" alt="All three pass and Trasto bins the warning"></p>

## What ran where

1. **On Windows**, the managed watch reads one selected test report. It matches test IDs locally and assigns a shuffled position to each test for the duration of the watch. It sends a session identifier, sequence, time and result bits. Repeating the same outcome needs no upload.
2. **On a private Fly Sprite**, the [C# agent](src/Trasto.Agent/OvernightFeed.cs) reads the prior result and writes and verifies the new one through the [managed Box connector](src/Trasto.Box/BoxTransport.cs). It compares which positions failed, determines whether to interrupt and returns a compact decision. The sample uses deterministic rules.
3. **Back on the desktop**, Trasto shows the alert or withdraws it. The [December 30 check](evidence/overnight-0191/trace.txt) used four fictional runs, three verified Box files, two decisions and automatic Sprite removal. The frames above illustrate the two decisions with the original desktop artwork. The recorded trace is from 0.19.1. [Setup, limits and recovery](docs/box-watch.md).

The [separate test puzzle](https://khavel.github.io/Trasto-Hackmas/try.html#catch) replays a [separate run with two full TRX reports](evidence/box-trx-015.json). In that opt-in mode the [Sprite reads the full reports](src/Trasto.Agent/TrxShelf.cs), including test IDs. The [earlier run](evidence/sprite-run.json) covers the second night and an optional checkout example where €5 becomes €20 from month two. All three recordings use sample data. The agent needs no paid inference.

On Windows 0.19.4, try **Meet Trasto** for a ten-second local sample. Click **Choose what to watch** after the bin dive to explore real reports. The [desktop guide](docs/desktop.md) covers setup, privacy and optional Box access.

## Start here

| You have | Try this |
|---|---|
| 10 seconds | Choose **Features → Test changes** and compare the two columns. |
| 50 seconds | Open [More stories](https://khavel.github.io/Trasto-Hackmas/stories.html) and press **Play the night**. Open **See the evidence** to inspect three TRX observations and eight earlier decisions. |
| A puzzle | [Try the puzzle](https://khavel.github.io/Trasto-Hackmas/try.html#catch). Two runs each pass 2/3 tests. Spot what changed, then try two of your own small TRX reports. The local comparison shows counts only. |
| A minute | In the [lab](https://khavel.github.io/Trasto-Hackmas/try.html) choose **Night shift**. Mark an issue as seen, recheck, supply a missing report, then simulate a fix. Or change the prices in **Fine print**. The C# engine runs in your tab with synthetic evidence. |
| An automatic warning | Open [Automatic price check](https://khavel.github.io/Trasto-Hackmas/lens.html) and choose **See Trasto in the shop**. The sample store has separate renewal terms. A flat rate clears the alert. The [optional Chrome build](lens/chrome/README.md) is a separate preview for approved sites. |
| An SDK | Run the agent, compare real test results or build the linked pages below. No sign-in required. |

Both the web demo and the optional Windows companion open in English. The [earlier stories in Spanish](https://khavel.github.io/Trasto-Hackmas/es.html) are under **Proof**. Switch languages under **More options → Language** on Windows.

## Run the agent in a fresh checkout

With the .NET 10 SDK, from the project root, choose a new directory for the sample. The first run may need to restore packages.

```sh
dotnet build src/Trasto.Agent -c Release
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll sample artifacts/first-look
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll replay artifacts/first-look/shelf.json guard
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll replay artifacts/first-look/shelf.json guard
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll replay artifacts/first-look/repaired-shelf.json guard
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll replay artifacts/first-look/shelf.json checkout coffee-es 500
```

Look at `delivery`. The night watch goes through `show`, `repeat` and `withdraw`. Checkout is independent, with `yearCents` of 22500. A missing or stale report cannot clear the last confirmed warning. A reader can acknowledge an exact ticket. Replaying a known observation keeps its read state across processes.

### Same score, different failure

Try this in a fresh directory after building the agent.

```sh
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll sample-trx artifacts/trx-demo
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll replay artifacts/trx-demo/shelf.json guard
dotnet src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll replay artifacts/trx-demo/fixed.json guard
```

You should see `new-failure`, then `withdraw`. The fixture uses two full test reports with the same pass count and different failing cases. The [optional TRX shelf](docs/lookout.md#when-two-full-reports-are-already-in-the-selected-store) also accepts two explicit Box file IDs. The [December 29 Sprite run](evidence/box-trx-015.json) exercised this path through the Box connector. The earlier recording used JSON.

## Why Fly and Box matter

The Linux executable runs **on the Sprite**. The [Box reader](src/Trasto.Box/BoxTransport.cs) fetches a small set of documents through the Sprites gateway. The Box credential stays with the gateway. The initial result determines whether a rerun is needed. The checkout event determines whether a terms document is needed. A private file on the Sprite remembers which alert the user already saw. Every step in the recorded trial started a separate process.

| 27 December 2026 | Evidence |
|---|---|
| Five synthetic files in an isolated Box account | Two reports plus a corrected rerun, a renewal clause and a constant-price alternative |
| Eight agent invocations and ten document reads | Two new alerts. No reads on browse or acknowledgement. Two withdrawals after changing the selected evidence |
| Approximately 25 seconds from creation to deletion | Private machine removed. No always-on endpoint. [Exact times and reproduction](docs/lookout.md) |

The trial was short. Nobody waited overnight, made a purchase or connected a real work repository. The recording is project-supplied evidence. It names the original Linux binary by SHA-256. The current source includes later improvements. [Regression tests](tests/Trasto.Agent.Tests/RecordedProofTests.cs) and the [browser check](workbench/check.mjs) reproduce the decisions on synthetic documents. They cannot independently attest to a provider's service.

## Inspect or rebuild

- [Personal agent, exact connector setup and optional isolated Linux rehearsal](docs/lookout.md). Running a real Sprite may cost money. A Box grant can permit writes. The full-report example reads selected documents. The managed overnight watch also creates new files. Use your own isolated account and narrowly scoped policy.
- [Run four actual xUnit revisions locally](docs/real-runs.md). Use `node tools/real-runs.mjs --watch` after setup. One watched file, scores of 1/3 → 2/3 → 2/3 → 3/3. The only new alert comes at the second 2/3. A different test failed. Then the warning disappears.
- [Optional Windows watch with automatic Sprite setup](docs/box-watch.md). Costs can apply. The demo needs no account.
- [Windows companion and local receipt mailbox](docs/desktop.md). Choose a single TRX once for a shift of up to 24 hours. In the managed watch the test ID map stays in memory on the PC. An optional click can reveal one failed method locally. No chat hooks are installed. Local chat integrations are optional and separate from the connector demo.
- [Check the engine in your browser](workbench/README.md), [watch both stories](showcase/README.md) or [compare another subscription](lens/README.md).
- [Data boundaries and limitations](docs/boundaries.md) and [credits](NOTICE.md).

For the portable test suite and the seven linked static pages, use the .NET 10 SDK and Node 24.19. The WebAssembly project uses the SDK’s matching browser runtime packs. The gallery and calculator also build separately with Node alone.

```sh
dotnet test Trasto.slnx -c Release
dotnet publish src/Trasto.Browser/Trasto.Browser.csproj -c Release -p:DebugType=none -o artifacts/wasm16
node showcase/site.mjs
node showcase/story.test.mjs
node workbench/check.mjs
node lens/prices.test.mjs
node lens/offer.test.mjs
node lens/chrome/verify.mjs
node lens/shops.test.mjs
node lens/lab.test.mjs
node showcase/preview.mjs --site
```

Open the loopback address printed by the last command. The generated static root is `artifacts/showcase/site`. The preview exits after 30 minutes at most. Keep generated reports, local state, credentials and connector manifests out of any shared folder.

## The holiday bit

Trasto wears a red sweater with a little cream paw and a heart-shaped pad and takes a very literal approach to the trash. When the last failure disappears he brings you a *polvorón*, a crumbly Spanish Christmas sweet. Or at least he claims he saved you one.
