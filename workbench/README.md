# Trasto’s workbench

Try to fool the raccoon. Mark the cart failure as seen. Check the same reports again. Simulate a fix, then see which notice disappears. Select **Fine print**, browse, change the renewal price and try an expired clause. **See decisions** explains each choice. The last eight steps are visible. A reset empties the session.

This is the current [C# engine](../src/Trasto.Engine) running in the tab via WebAssembly. A small [document generator](../src/Trasto.Workbench/Examples.cs) converts the controls into synthetic test reports and a Spanish subscription clause. All decisions use the same validated document types as the [command line agent](../docs/lookout.md). It never has account access. The [Fly recording](../evidence/sprite-run.json) was made separately on the earlier Linux build identified in the recording. The lab compares the eight decisions, read order, counts and amounts against the recording. It does not claim that a laboratory clock, run number, timing, binary or HTTP call is the original.

## Same count, different failure

Choose **The catch**. Both reports pass two tests out of three. Reveal the retry to see the .NET [reader](../experiments/Trasto.Decisions/TrxReader.cs) compare the IDs. Then toggle any price under **After**. Each row represents an independent assertion about a fictional checkout. Changing one test leaves the others alone.

The edits use the same [result mapping](../src/Trasto.Engine/NightFrame.cs) and [failure counts](../src/Trasto.Engine/Memory.cs) as the Sprite. The browser does the calculation locally with a synthetic pair. It does not invoke Box, upload data or run the desktop notification service. [The test](pair.test.mjs) compares all eight combinations against independently generated TRX files.

For your own comparison, select two authorized local `.trx` files together. Each must be at most 2 MiB. Choose complete, flat runs of the same suite from the past 24 hours with stable, unique test IDs and distinct completion times. [Make a pair yourself](../docs/real-runs.md) with the .NET example. Runs two and three are the tricky pair. Real files often include paths and names. Use a copy of the page you trust and a browser profile appropriate for those files.

The [file handler](pair.mjs) reads the selected bytes into memory, [WebAssembly](../src/Trasto.Workbench/PairInspector.cs) compares them by finish time and only counts return to the view. Nothing from this path is sent to the server or written to the session’s eight decisions. Switch topics or reset to clear the comparison. The app cannot control browser extensions, operating system file history, or when runtime copies are reclaimed. The readable output makes no claim that an author or execution was authentic.

## Build locally

The tested setup uses Node 24.19 and the .NET 10 SDK. Run from the repository root. The first restore needs the matching Microsoft WebAssembly runtime packs. The project interprets trimmed managed code with the prebuilt runtime. No system AOT workload is required.

```sh
dotnet publish src/Trasto.Browser/Trasto.Browser.csproj -c Release -p:DebugType=none -o artifacts/wasm16
node workbench/build.mjs
node workbench/check.mjs
```

Choose a fresh output folder if switching SDKs or rebuilding with different inputs. Pass the same folder to each Node command as its optional first argument. Building fails on unexpected files, unknown export shapes or missing runtime licences. The SDK entry module is embedded intact, with other assets resolved through .NET's resource loader. Runtime libraries and both font licences are under **How it works**. The build compares the native bytes to the exact runtime pack providing the notices.

Open `artifacts/showcase/Trasto-Lab.html` or `Trasto-Taller.html`. Each file carries its own assets. To test with HTTP, run `node showcase/preview.mjs` and append `try.html` or `prueba.html` to the loopback address. For a direct start, add `#catch` to either lab URL for the two-report puzzle or `#offer` for the pricing exercise. Neither runs the guard or creates entries until requested. Only these literal fragments are accepted. Use a recent browser with ES modules, WebAssembly and DecompressionStream. Browsers and managed devices can restrict local files, Wasm or blob modules.

## Limits

- The page controls the sample inputs. It cannot verify a real purchase, a signed-in offer, a live CI run or a conversation in another app.
- A lookup counts an attempted document read, including missing documents. A nudge counts a fresh warning, including a different unresolved run. It is not the number of open incidents. No calls go to Fly, a model or Box.
- The simulated clock advances by twelve seconds per action. File comparisons use the device clock and do not advance the simulation. A session is capped at 4,096 steps. The latest eight results are kept in page memory. Reset or reload to clear them. The tester never types a credential, URL or file identifier.
- The page checks normal and discounted prices in integer euro cents. A year here means the first month and eleven renewals. For multi-month offers use the [separate calculator](../lens/README.md).
