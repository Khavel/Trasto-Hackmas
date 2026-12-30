# Trasto on the night shift

The [new homepage](night) follows a shift from bedtime to the morning briefing. Use **Film** for the narrated version or **Features** to jump between scenes. The public build below installs it at the root and keeps the original English and Spanish stories at `stories.html` and `es.html`.

## Earlier interactive stories

Choose **Wake me** or **Let me sleep** for two identical scores. **Play the night** runs the full tour in about 50 seconds. You can also click through them, switch language and open the exact clause behind the second price. Click Trasto himself to see where he puts stale alerts. The player pauses when you switch tabs. It respects reduced motion and includes a manual control.

**See the evidence** opens three TRX decisions from December 29 and eight decisions from December 27, with read counts and sanitized recordings. The tour never buys anything.

## Build with Node 24

From the repository root, no packages to install.

```sh
node showcase/build.mjs
node showcase/story.test.mjs
```

Open `artifacts/showcase/Trasto.html` in English or `artifacts/showcase/Trasto-ES.html` in Spanish. Each file includes all its assets and runs offline. For a static site the complete directory is `artifacts/showcase/web/`, including the art and font subdirectories. Keep the HTML bytes unchanged so the script hash still matches. To check the site locally, `node showcase/preview.mjs` prints a loopback-only URL, serves the explicit asset list and exits after 30 minutes at most.

## Connected pages for the judges

Build the [browser lab](../workbench/README.md) with the .NET 10 SDK first. Then run the following from the repository root. No deployment happens.

```sh
node showcase/site.mjs
node showcase/story.test.mjs
node workbench/check.mjs
node lens/lab.test.mjs
node lens/offer.test.mjs
node showcase/preview.mjs --site
```

Open the loopback address and choose **Proof → More stories**. **Play both** replays the Sprite results. **Try the puzzle** opens the two-report challenge in the browser. The puzzle starts with zero simulated requests. Choose **Night shift** to run the C# guard on adjustable sample data. Choose **Fine print → Automatic price check** for a [fresh offer](../lens/README.md). Select **See Trasto in the shop** for the separate Midnight Coffee storefront in English. A real subscription is never started. Click the Trasto logo in the calculator to return. The language switch changes the destination of the links. They never carry the input or a session identifier.

The shareable folder for the eight linked pages is `artifacts/showcase/site/`. Its builder checks an explicit file list, local resources, script and style hashes. Each page uses a content policy that denies network requests from the application. Opening a hosted copy still requests static files from its host. The host can see those ordinary HTTP requests. Separate standalone files for offline use do not link to other pages.

## What is real

The [eight decisions](../evidence/sprite-run.json) were made on a private Fly Sprite with the Box connector and synthetic data. The [C# agent](../docs/lookout.md) is the executable part. The player groups the decisions by story, so the two examples can be viewed in either order. The evidence panel keeps the original execution order. On the Sprite the last two observations used alternate files with a passing rerun and a constant price, respectively.

Replaying a screen does not contact Fly or Box. The page has no forms, analytics, credentials, persistent storage or external libraries. There is no checkout or access to other tabs. You can verify all this offline. Try changing the sample data for the CLI if you want to test new decisions.

## Credits

The Trasto poses, winter workshop and fictional coffee product photograph were generated for this demo during Hack-mas. Typefaces are [Bricolage Grotesque](fonts/bricolage-grotesque/OFL.txt) and [Nunito Sans](fonts/nunito-sans/OFL.txt), Latin variable WOFF2 builds from Fontsource. The OFL texts are included in both versions under **See the evidence → Font credits and licenses**.
