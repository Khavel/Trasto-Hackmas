# Fine print across sites · 0.7.0 beta

## How much evidence does Trasto have?

- **Price matched across two sources** requires a single introductory offer and a single compatible renewal clause. Named labels must agree, including the surrounding heading when present. A pair without labels is accepted only for two single-statement documents. The comparison is still about a public offer. An unseen account could be eligible for a different price.
- **Public trial** means a named offer and a matching card support the price. The terms describe automatic conversion. The terms do not independently establish the price. Check the plan name before using the estimate.
- **Billing clue** means there is an explicit clause about billing or fees. Inspect the leading excerpt and follow the source to confirm which plans it applies to. There is no numeric quote for these alerts.
- **No confirmed price** hides the comparison and year-one estimate. An unsupported page, a conflicting plan, or two competing renewal amounts should never turn into a confident price.

The two bounded source excerpts are visible in the extension under **Show me where**. Text from the website is rendered as plain text. The desktop receives fixed codes, public host and route, validated legal path, and supported numeric fields. The two excerpts never go into the desktop pipe or diagnostic file. The 0.7 worker ignores 0.6 session results and does not request new permissions. To activate the unpacked build in Chrome, reload the existing extension once.

## Little receipts

Pair the unpacked extension and local connector 0.7.0 with desktop 0.11.0. Exit the older desktop copy first. A second launch while another copy is running simply wakes the existing pet. Reload the existing unpacked extension in the same profile. No new Chrome permissions are required.

Keep a supported public pricing tab active. The extension sends the public host, supported route and two fixed capability flags. The connector checks at most two cookie-free public pages. The trial classifier can now corroborate a generic plan heading as well as Premium Individual and Duo. Only fixed labels reach desktop. The assistant looks for explicit English or Spanish billing clauses using [local rules](../src/Trasto.Lens/Costs.cs) and keeps yearly payment options separate from minimum commitments. Per-seat rates, checkout-only renewals, applicable fees and possible cancellation penalties are advisories. It skips common quota phrases and negated fees. This is a prototype. A condition may belong to a different plan or market. Never assume a purchase took place.

For a supported monthly euro transition, the first-year estimate uses 12 monthly periods beginning with the intro. The special Away offer counts 12 paid months. The estimate assumes unchanged rates and excludes unknown taxes and extras. Advisories carry no numeric quote to desktop.

### Verifying automatic delivery

On a fresh foreground visit, look for `connector requested`, a research classification and `connector automatic shown` in the local diagnostic file. Match events by time, since the log omits hostnames. An `extension load inactive` entry means the pricing page loaded in a background tab and research stopped there. A desktop `shown` receipt means the app started playback. It cannot confirm that a person saw the card.

For an independent live desktop preview, run [PublicDesktopReceiptsWhenRequested](../tests/Trasto.Pet.Tests/LiveReceiptTests.cs) with `TRASTO_LIVE_RECEIPT_PREVIEW=four-sites-once` scoped to that test process. This contacts four public sites and can display four real notifications. It leaves Chrome and its automatic delivery log untouched. In the December 28 run, GitHub yielded per-seat pricing, Notion a yearly option, Dropbox renewal information at checkout and Spotify a Premium Individual trial. The browser displayed Premium Duo on the same Spotify URL. Always check the plan label, even when the market matches.

* Click the speech bubble for a receipt. **Show me where** opens the public pricing page. **Read terms** opens the validated legal link when present. Chrome also shows a short supporting excerpt under **Show me where** when available.
* Confirm the actual renewal date before choosing **Remind me before renewal**. The prefilled date is a suggestion. The desktop stores the host and date beside the executable in `renewals.local.json` only after a click. It keeps up to 32 entries. Use **More options → Offers & reminders** to review or remove them. Do not share that file.
* The pet checks locally every 30 seconds. A one-time nudge becomes due at 09:00 local time on the preceding day. If Trasto is closed, locked, busy, hidden or muted, delivery waits until it is running and available. Late delivery is possible. There is no system scheduler, purchase, calendar integration or automatic cancellation.
* **Got it** closes the receipt with the bin animation. Reduced motion keeps the alert still. The last receipt is held in desktop memory until replaced, locked, hidden by discreet mode or closed.

Chrome reuses up to six generic public results for 20 minutes during a session. A result includes the public host and route, amounts, rule codes, a constrained legal path and up to two public excerpts of at most 167 characters each. Cached data may remain in session memory beyond the reuse period until pruned, permission removal or session end. The Chrome button can request fresh evidence within the eight-check hourly budget. The browser never supplies page text to the connector. No external model or metered inference is enabled.

### Test coverage

The regular Chrome profile showed per-user pricing on [GitHub](https://github.com/pricing), a yearly billing choice on [Notion](https://www.notion.com/pricing) and a different promotion on [Spotify Spain](https://www.spotify.com/es/premium/) from the anonymous result. [Dropbox](https://www.dropbox.com/plans) returned variants across public reads. The checkout advisory needs an explicit renewal clause. The classifier cannot know which promotion a logged-in user sees. A separate [Grammarly](https://www.grammarly.com/plans) check abstained on a per-member usage allowance. Automated bridge tests use isolated receivers. Only a fresh live log entry with `connector automatic shown` confirms desktop delivery in the user profile.

## Changes in 0.5.2

## Confirmation in 0.5.2

An automatic trial alert requires an active tab on the same address, current permission and a focused window. A brief gap in Chrome window focus can recover for up to about 1.9 seconds during final confirmation without a second public lookup. Switching to another Chrome window, changing the active tab, navigating or revoking access cancels the pending confirmation. A focus event after confirmation can no longer discard the desktop receipt.

A closed Chrome port before confirmation is recorded as `unconfirmed disconnected`. Only a failure reaching the desktop after confirmation counts as offline. Fixed extension codes such as `cancel-focus`, `cancel-tab` and `cancel-navigation` identify why a result was dropped without logging URLs or prices.

## Trial alerts in 0.5.1

An ambiguous listing can now produce an informational alert for a named **public** offer. The connector uses the same two public sources. Chrome sends one extra boolean capability flag. The worker confirms the active tab and permission again before delivery, and older workers keep their previous review behavior. No additional Chrome permission, provider account, background inference service or model download is needed.

1. Extract a euro price change from the promotion. Require the same trial duration and paid monthly price on a plan card. Only Premium Individual and Premium Duo currently have desktop labels. A public page can differ from a personal promotion.
2. On the same site's linked terms, find candidate sentences about payment, trial end, cancellation and automatic conversion. A small Rocchio classifier scores English and Spanish clauses using character four-grams and separate centroids for each language. Training data is bundled with [the code](../src/Trasto.Lens/TrialResearch.cs). No browsing history is used for training. A similarity margin below 0.075 or insufficient vocabulary produces no match. The margin is a heuristic, not a probability.
3. Require one supported match. Conflicting rates, unclear billing, unsupported plan labels and weak evidence stay in the extension. The price comes from the advertisement. The terms support the trial mechanism and may omit the exact amount. The panel links both pages and flags eligibility. The pet shows the plan, rate change and a reminder to check eligibility.
4. A successful visit should log `connector research trial` followed by `connector automatic shown` and a trigger. The first entry alone confirms classification only. The optional direct preview test is a separate path and never writes an automatic receipt.

### Cost and limits

Local inference has no metered API cost. Standard traffic is still capped at eight generic checks per hour in a browser session. For comparison, at the [Gemini 2.5 Flash-Lite standard token prices](https://aistudio.google.com/docs/pricing#gemini-2.5-flash-lite) of $0.10 input and $0.40 output per million, 1,000 calls using 2,000 input and 150 total output tokens each would cost about $0.26 before taxes or separate tools. No cloud model is configured. [Chrome's Prompt API](https://developer.chrome.com/docs/ai/prompt-api) could run a generative model locally but depends on device support and a model download.

The classifier is a small prototype. Tests cover known failure modes and are not an independent accuracy benchmark. It cannot determine user history, checkout eligibility, computed CSS visibility, or whether the promotion was selected. Check the linked sources. [Spotify Spain](https://www.spotify.com/es/premium/) advertised Individual at €0 for three months and then €11.99 per month during the 28 December test. The browser highlighted a different Duo promotion. The [paid subscription terms](https://www.spotify.com/es/legal/paid-subscription-terms/) discuss trial conversion and cancellation. The direct desktop preview returned `shown`.

### Verification

Run `node lens/chrome/intent.test.mjs` for the packaged worker simulation. Use `dotnet test tests/Trasto.Pet.Tests -c Release --filter FullyQualifiedName~TrialResearchTests` for offline examples. Only the explicitly enabled SpotifyDesktopPreviewWhenRequested test sends a real notification when TRASTO_LIVE_SPOTIFY_PREVIEW equals send-once. Run it in isolation. The separate staged bridge suite uses a test pipe and live sources that may change.

## Original 0.5.0 beta

### Browser scope

Open Trasto after the extension reload and switch **Across sites** on once. The [optional permission](https://developer.chrome.com/docs/extensions/reference/api/permissions) is requested in response to that gesture. Chrome may display [“Read your browsing history”](https://developer.chrome.com/docs/extensions/reference/permissions-list). The [tabs permission](https://developer.chrome.com/docs/extensions/reference/api/tabs) exposes URLs, pending URLs, titles and favicons across tabs. Trasto uses URLs only, without an installed content script or the history API. The earlier limited Orbtile mode remains available.

The browser checks ordinary public HTTPS addresses locally. A short list of route types covers pricing, plans, premium, subscriptions, offers and Spanish equivalents, optionally with a supported locale. The pilot accepts simple domains, www, and a few multipart domain endings. Queries, fragments, explicit nonstandard ports, account and checkout routes, IP addresses, internal names, arbitrary paths and most subdomains fail the filter. A pricing path alone cannot establish that the visitor is buying anything.

The new checks need an active tab, a focused window and 1.3 seconds on the offer. The browser sends the host and a constrained public route including market and trailing slash. This can reconstruct the exact accepted public address. Nothing from the page body goes to the connector. The active offer is rechecked before delivery. Up to six recent matching public results stay in Chrome session memory and the local diagnostic file contains only timestamps and fixed codes. Removing permission clears the latest offer. When enabled the browser can see sensitive addresses even though the extension drops nonmatching ones.

The C# connector makes at most two cookie-free public requests per new check. The vendor can see the IP and request timing. In native host 0.7.1 the second request may follow one same-origin trailing slash change or a clearly labelled same-origin terms link on a recognized legal path. A slash change consumes the entire remaining request budget. The host rejects other redirects, oversized HTML (3 MiB pricing and 1 MiB terms), other content types and special-use IPv4 destinations. It connects directly to a validated IPv4 address with the original hostname for TLS. See [Microsoft’s connection handler](https://learn.microsoft.com/en-us/dotnet/api/system.net.http.socketshttphandler.connectcallback), the [IANA address registry](https://www.iana.org/assignments/iana-ipv4-special-registry/) and [OWASP guidance](https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html).

The browser limits new generic checks to eight in a rolling hour within a Chrome session. The last successful result has a two-minute repeat guard on the same listing. The dedicated Orbtile check is separate. Model cost is zero. No paid provider or cloud relay is involved.

### Initial evidence and limits

A desktop price alert requires a recognized introductory euro amount, duration and a matching explicit automatic renewal in the public terms. A simple English or Spanish introductory clause and a separate numeric renewal clause can be combined. Detection is heuristic and can miss exclusions. Multiple prices, eligibility conditions, annual billing and per-seat examples stay in the extension. The badge shows **i** for information, **!** for a renewal amount deferred to checkout and **?** for uncertainty or failure. A quiet result never guarantees safe terms.

| Public sample | Result from local connector, 28 December 2026 |
|---|---|
| [Spotify Spain](https://www.spotify.com/es/premium/) | Found €0 for three months followed by €11.99 per month and followed the [terms link](https://www.spotify.com/es/legal/paid-subscription-terms/). Multiple rates. Shown as an example only. |
| [Dropbox](https://www.dropbox.com/plans) | Renewal amount shown at checkout. No amount inferred. |
| [Notion](https://www.notion.com/pricing) | Found an annual billing option. |
| [GitHub](https://github.com/pricing) and [Grammarly](https://www.grammarly.com/plans) | Detected per-user pricing. |
| [Figma](https://www.figma.com/pricing/) | Empty or oversized response. No verdict. |
| [Orbtile](https://orbtile.com/pricing) | Dedicated reader preserved the licence exception and €4.99 to €9.99 first-month transition. |

These are public snapshots. Each of the six new sites was checked without desktop delivery. No new sample cleared the desktop threshold. A synthetic two-document example tested the positive path. The extension tests simulate Chrome events. A subsequent foreground visit triggered research and returned a review result.

## Before expanding further

Measure missed offers and false alerts on a labelled sample. Keep price, currency, billing interval, plan and eligibility together. Read [structured price data](https://schema.org/UnitPriceSpecification) as an extra hint and require visible supporting text. Require explicit provider settings, evidence checks and a hard budget before enabling cloud inference. Cloud inference would reveal more information and incur a separate cost. Review site-specific conditions and [Chrome Web Store data rules](https://developer.chrome.com/docs/webstore/program-policies/user-data-faq) before public distribution.
