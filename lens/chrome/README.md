# Trasto · Automatic Fine print for Chrome

## 0.6.0 · Little receipts

Use desktop 0.11.0 for interactive offers, reminders and billing advisories. The 0.6 connector can still send numeric alerts to earlier desktops. Visit a pricing page for an automatic lookup or use **Check public terms again** to refresh a recent result. See the [usage and privacy notes](../../docs/across-sites.md#little-receipts).

## 0.5.2 · Desktop confirmation

Reload the extension once after updating. A brief window focus change during a public lookup can recover on the same tab. See [confirmation diagnostics](../../docs/across-sites.md#confirmation-in-052).

## 0.5.1 · Public trial alerts

A small local English and Spanish text classifier checks linked trial clauses for automatic billing. Named promotions must agree with the matching price card. The price comes from the vendor's public listing, which may differ from the offer in your tab. Read the [evidence rules and limitations](../../docs/across-sites.md). Upgrade the native connector and reload the extension once.

## 0.5.0 · Across sites beta

Reload the unpacked extension, open Trasto, and enable **Across sites** once. The existing Orbtile grant works independently. Switching broad access off returns you to the earlier scope. See the [pilot results and privacy limits](../../docs/across-sites.md).

Run `node lens/chrome/intent.test.mjs` to test the packaged worker and popup against simulated Chrome events. Run `dotnet run --project src/Trasto.Lens -- --public-offer www.spotify.com es/premium/` to check two public sources without opening the desktop pet. Use the same extension and connector version.

## 0.4.3 · Orbtile-only mode and local diagnostics

The limited mode supports [Orbtile pricing](https://orbtile.com/pricing). A visit must be active, complete and match that exact HTTPS address. Chrome can have one active tab per window. The existing Orbtile check follows the tab that raised the event in a non-minimized window, even if another window has focus. Changing tabs in that window cancels a pending check. The worker has no content scripts, scripting permission, history API or screenshots. The optional Orbtile host grant covers the domain. The local rule excludes fragments, queries, checkout and account pages.

The worker sends `{"domain":"orbtile.com","intent":"pricing"}` to the registered C# connector. It independently reads two fixed public HTML documents, pricing and [subscription terms](https://orbtile.com/terms#orbtile-away), without browser cookies, redirects or account details. Orbtile can observe the requests and IP address. No paid models or remote compute are involved. A strict reader compares the standard monthly amount in both sources, distinguishes licences and trials, and withholds an unverified claim. It cannot see personalized discounts or establish which product you are buying.

After verification the worker rechecks access and the active tab. It acknowledges with `manual` or `automatic` plus a fixed trigger and flags. The updated connector also accepts 0.4.1 labels and the 0.4.0 boolean acknowledgement. Only the backend creates the quote for desktop 0.10.1. No card is inserted into the merchant page. Automatic checks reuse a successful result for two minutes. Manual recheck is available on the approved page.

**Last automatic check** in the toolbar panel shows the trigger, progress and any recovery steps. A manual recheck leaves that trace intact. Chrome session memory keeps the latest trace, the latest result and up to one pending host failure. The trace contains no URLs, tab IDs or page text. A badge failure does not interrupt delivery.

### Reading the local log

The private pilot uses an empty `fine-print.log` beside the registered connector to enable logging. Read it with `Get-Content -LiteralPath 'artifacts/bridge-034/fine-print.log' -Tail 12` from the repository root. Renaming or deleting that file disables further writes. The connector never creates it. Install the matching connector before reloading the unpacked extension.

The file keeps the last 64 entries across restarts. Entries contain the local timestamp and fixed event codes only. No URLs, page text, prices, cookies, browser identifiers or raw exceptions are written. As this pilot supports one offer, check times can imply when Orbtile was visited. Diagnostics stay on the device.

- `connector requested` means a pricing intent reached the host. A following `connector automatic shown` means the desktop started the display sequence. `quiet` means the pet suppressed it. Neither proves a person saw the alert.
- `extension focus cooldown` means the worker skipped a repeat. Other skip reasons include `minimized`, `inactive` and `changed`. Matching bursts are coalesced for five seconds. Diagnostic-only messages cannot fetch a page or request desktop delivery.
- The worker reports Orbtile permission once per Chrome session on startup, regardless of the website in front. Look for `extension worker enabled` or `extension worker disabled`. This check never reads the current tab or requests research. Install, startup and permission events also report whether research is enabled.
- The one-shot diagnostic call sends an object with a single `diagnostic` field. Research uses a separate connection. The popup shows a warning if the log is disabled, unreachable or the connector rejects the message. When the host is missing or forbidden, the worker can report the last such failure after a successful verification in the same Chrome session. Revoking access clears that pending report.
- The old one-shot marker `delivery-probe.local` remains available for compatibility. It works for 20 minutes when set to exactly `pending` without a newline. Routine tests use the rolling log.

Build with `node lens/chrome/build.mjs`, verify the packaged worker with `node lens/chrome/intent.test.mjs`, and run a network-only check with `dotnet run --project src/Trasto.Lens -- --research-orbtile`. Keep the registered host and unpacked extension paths fixed. The previous ZIPs remain standalone browser demos. The old browser reader can still be built explicitly with `--legacy` or `--listed-only`.

## 0.3.4 · Archived standalone previews

Open an approved pricing page normally. Trasto looks for a clear monthly euro offer, checks what happens after the discount and shows a small card only when there is a price increase or a specific uncertainty. **Show the math** explains the total. A confirmed flat price clears the warning. Closing the card does not reopen it for the same result. Prices on a new document can be checked again.

Try [the sample shop](../README.md) first. It works offline and requires no installation or permissions. Its controls swap the visible offer while the same price reader, matcher and pop-up renderer run. The sample replaces Chrome permissions and the merchant network with a fictional document. The optional unpacked extension is a developer preview, separate from the desktop and the recorded Box demonstration.

## Decide which access to try

| Build | Chrome permissions | Checks |
|---|---|---|
| Standard | `scripting` and temporary [activeTab](https://developer.chrome.com/docs/extensions/develop/concepts/activeTab). The manifest declares optional `https://*/*`. The switch requests a single, literal HTTPS host. | Two built-in options, plus up to eight approved custom hosts with one exact pricing page each. |
| Listed only | `scripting` with just two optional host patterns. No `activeTab`. | Only the two addresses below. No general-purpose page approval. Both adapters read visible text and make no extra requests. |

Both start off on a clean profile. Chrome's [host permission](https://developer.chrome.com/docs/extensions/develop/concepts/match-patterns) is broader than a page. The extension adds a second condition, a saved registration for the particular page. A host grant alone does not add a page. The standard popup can see the active URL when opened so it can offer a switch. Unapproved pages receive no reader. There is no general `tabs` permission, history or clipboard access, native messaging in either distribution ZIP, incognito operation, analytics, model request, Fly or Box request.

| Exact public address | What the reader compares | What you still need to check |
|---|---|---|
| [Spotify Premium Spain](https://www.spotify.com/es/premium/) | An Individual or Duo offer with recognized Spanish text for the price, introductory period, renewal and eligibility | Your eligibility, taxes, student rates and variant offers |
| [Orbtile Away](https://orbtile.com/pricing) | The card amount and the terms for a first subscription without a licence. The crossed-out figure is ignored. | Your licence status, any trial and additional discounts |

On December 27 the public page and a Chrome tab showed different Spotify promotions. Trasto looks at the visible offer in that tab. “Up to” produces a range that includes no discount. “No additional cost” can still include a monthly fee. When a supported offer specifies an end date, Trasto conservatively stops quoting it at the start of that day in Madrid. A missing date cannot establish future availability.

## Approving a page

1. In a separate test profile, review the code and [load the unpacked folder](https://developer.chrome.com/docs/extensions/get-started/tutorial/hello-world#load-unpacked). A ZIP must be extracted first. Installing software and accepting site access are separate decisions.
2. On the exact public price page, click **Trasto → Automatic checks**. Confirm the hostname and path in the switch before turning it on. Chrome may ask for access to that host. Declining must leave the page off.
3. Return to that address. Trasto waits for the price card to settle and checks it automatically. The extension icon shows ↑ for a rise and ? for specific unresolved offers. No arrow does not guarantee a good price. Open the icon for details. The pop-up defaults to English with an optional Spanish view. Short on-page notices are in English.
4. To stop, turn the switch off. The extension removes its registration, asks Chrome to revoke the host grant and tells matching open tabs to drop the card. Review Chrome’s site permissions and reload to unload any code left in a page. Remove the extension to stop all checks.

## 0.3.4 diagnostics and desktop preview

Expand **Last automatic check** before interpreting the new manual result. The panel shows current access and registration separately from the last automatic outcome. Opening the popup can grant temporary access. It cannot prove a persistent site grant. The storage permission is used for Chrome session memory only. There is one time and pair of status codes per built-in adapter and one shared slot across all custom pages. No price, URL or page text is stored in this diagnostic. A missing result means there is no recorded automatic check in this session. A tab activation or completed navigation can restart the bootstrap for an approved page. The isolated observer is idempotent and can retry one transient wake failure.

The private developer build also requests native messaging. Close the prior pet, run **Connect Trasto.cmd** in the staged bridge folder, then reload the same unpacked extension in Chrome. This sets the current user's Chrome native host entry for io.trasto.lens and starts the new pet in its existing folder. No administrator rights are needed. The unpacked path determines the allowed extension ID. Moving it or loading a second copy breaks that pairing. The companion must be running. Use **Disconnect Trasto.cmd** in the same folder to remove that registration.

Only an attached price increase card can trigger a desktop request. The worker sends a version, EUR amounts in cents, the introductory duration, a variable-discount flag and one of four plan codes. The Away code implies Orbtile and the music codes imply Spotify. The host checks a single allowed extension origin, validates the message and waits for a same-user pipe response. No account, URL, page text or browsing log crosses the pipe. Other programs running as the same Windows user can also write to that pipe. The desktop validates again, displays fixed labels and never executes input. The app keeps the latest quote in process memory for duplicate suppression. Hidden, busy, locked, discreet or muted companions leave the page card as the fallback. “Desktop accepted” confirms a display request was handled, not that anyone saw it.

## Reading boundaries

[Public routes](../public.mjs) require an HTTPS hostname, no credentials, no nonstandard port, no query or fragment and a recognized marketing path such as `/pricing`, `/plans` or `/es/precios`. The exact address must match. URLs that look like account, login, banking, private network or checkout pages are excluded. This syntax does not prove that a page is public. Approve only public pages you would open signed out.

The [worker](bridge.mjs) checks the top document, active tab, address and current permission before and after each read. A [registered script](https://developer.chrome.com/docs/extensions/reference/api/scripting) observes structural changes in the [isolated world](https://developer.chrome.com/docs/extensions/develop/concepts/content-scripts). The generic reader needs one visible pricing card in a recognized container with bounded price elements. It skips editors, forms and hidden blocks. A visible purchase button label may contradict a price. It can veto a quote but cannot supply an amount. The reader never uses field values. It rejects detectable strike-throughs, invisible digits, generated labels and extra charges, including unfamiliar decorative styling that could hide an exception. It does not read the entire document as text. It rejects ambiguous cards, including unsupported competing charges. Some merchants put conditions elsewhere. Trasto cannot verify a final cart, lifetime costs, hidden fees or eligibility.

- **Visible evidence first.** A complete monthly statement uses no additional request. The watcher waits 320 ms after a relevant change, coalesces bursts, pauses on hidden tabs and limits automatic reads to 12 per minute per document. Opening the popup is an explicit recheck.
- **Only if needed.** On a custom page with an introductory amount or explicit monthly rate, a clearly labeled link such as “Renewal terms” may trigger one GET to a fixed public path on that exact host. No request goes to an arbitrary href. No query, fragment, credentials, referrer, redirect, remote script or paid model. Two and a half seconds and 16 KiB are the limits. The page can see the new alert element. The server can observe an ordinary request, including an IP address.
- **Evidence must agree.** Accept a short UTF-8 price statement in plain text or a simple static HTML paragraph. The clause must restate the initial price and include the duration and renewal. A known duration must also match. PDFs, full legal sites, login pages, annual commitments and confusing text are outside this prototype. A request result stays in memory for reuse for up to five minutes. Reload for a fresh document. No continuous polling.
- **Keep control.** The alert disappears after 20 seconds unless its calculation is open. If the site redraws a price, Trasto removes the old quote during verification. The same confirmed quote resumes with its original deadline. A changed price gets its own warning only if there is a reason to interrupt. It never clicks, buys or starts a subscription. A page can imitate an overlay. Use the actual extension icon for confirmation. A website, browser or another extension can impose further limits.

## Reproduce the checks

Version 0.3.3 hands the selected page to the worker before Chrome opens the permission prompt. If the popup closes, the worker can finish registration when Chrome reports that exact origin. A pending choice lasts at most 60 seconds in memory and disappears if the worker shuts down. Denied, cancelled and unrelated grants do not enable a page.

The private Orbtile repair is excluded from the two distribution ZIPs. On update from 0.3.2 or 0.3.3 it can restore a previously requested Orbtile registration only with an existing, literal Orbtile grant. It cannot grant access. A subsequent reload of 0.3.4 does not repeat the migration.

For an optional live comparison, run `node lens/chrome/live-away.mjs "<Chrome for Testing executable>" "<clean 0.3.2 unpacked folder>"` in the project root. Add `--trace` to check registration and worker messages. The test visits the public Orbtile pricing page and saves browser captures in a new local artifacts directory. It uses separate extension paths to avoid cached workers. Both temporary manifests declare only the Orbtile host. Chrome treats these command-line loads as fresh installs, so this test exercises actual registration and rendering with a fixed grant. The 0.3.2 upgrade event and disappearing popup are tested separately with simulated events. No personal browser profile is used.

For a local Orbtile replay, run `node release/desk/away-check.mjs` from the repository root. You can pass the unpacked extension folder as its first argument to test that specific build. Open `artifacts/showcase/away-check.html` in a visible Chrome tab. The four bundled scripts run against a saved offer, with simulated extension APIs and no network calls. The test checks the disabled state, activation, a second visit without opening the popup, and a flat renewal before restoring the introductory offer. A pass here cannot confirm installation, real site permission, or injection into the merchant page.

From the repository root with Node 24. No external packages, login or browser installation.

```sh
node lens/shops.test.mjs
node lens/offer.test.mjs
node lens/chrome/verify.mjs
node lens/chrome/coffee.mjs
```

The tests run both packed script sets against local fixtures, including a simulated grant, a changed plan, expiry, a delayed document, revocation during a request and repeated changes. The worker and content scripts run with simulated Chrome APIs. The sample shop also runs in Chrome without installing the extension. These checks do not prove that a particular merchant still uses a compatible layout or that a real Chrome grant succeeded.

Use `node lens/chrome/build.mjs` or `node lens/chrome/build.mjs --listed-only` for a fresh `artifacts/Trasto-Lens-Chrome-*` folder. For an inert panel review run `node lens/chrome/review.mjs` and `node showcase/preview.mjs`, then open `/lens-review.html` on the printed loopback address. No build command modifies a browser profile.
