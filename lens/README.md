# Fine print, on its own

A €5 first month and a €20 renewal add up to €225 over twelve payments. Open the fictional Midnight Coffee shop. Trasto reads the visible promotion, checks a short, separately supplied renewal document and brings the answer to the page. No typing or installation. A flat €5 subscription costs €60 over the same period and gets no warning.

## Try it in a minute

Use Node.js 24.2 or newer in the repository root. No external packages or credentials.

```sh
node lens/chrome/coffee.mjs
node lens/build.mjs
node lens/prices.test.mjs
node lens/offer.test.mjs
node lens/shops.test.mjs
node lens/lab.test.mjs
node lens/chrome/verify.mjs
```

1. Open `artifacts/showcase/Trasto-Coffee.html`. The alert appears automatically. Choose **Show the math** to see 1 × €5 + 11 × €20. That’s €165 more than twelve payments at the advertised rate. Open **Renewal terms** to verify the sentence.
2. Select **Flat price**, **Mismatch**, then **No terms**. Watch the earlier result disappear. Return to **Intro deal**. A local copy of the document stands in for the shop’s network. The browser never grants permissions to other sites through this demo.
3. Open `artifacts/showcase/Trasto-Lens.html` or `Trasto-Lupa.html`. Pick **Up to 3 months**. At €8 per discounted month and €15 thereafter, the range is €159–€180 for twelve months. The upper bound assumes no discount. **Show me the line** exposes the exact evidence.
4. **Check a different offer by hand** is the fallback. Enter your own numbers or a public price sentence. **Clear** removes the text. A placeholder may remain.

## Can this run on another site?

The [optional Chrome add-on](chrome/README.md) has two built-in price readers and a narrowly scoped reader for individual, approved HTTPS price pages. A complete visible offer requires no request. If the renewal rate is absent and a specific link is present, a custom page can trigger a single same-host document check without credentials. A merchant can see the request. No model or desktop bridge is used.

The linked [showcase](../showcase/README.md) and offline demos make no external price checks. They use the same matcher and calculations with fictional evidence. The earlier [recorded Fly and Box run](../docs/lookout.md) used C# and an explicit checkout signal. Its browse action read zero documents. The Chrome prototype separately acts on an approved pricing page.

## Scope

- For manual input, use only a public price statement. For example, “€7 for your first month, then €11/month.” Or “0 € por 3 meses. Después, 12,99 € al mes.” Multiple charges, annual plans, ambiguous amounts such as “€7 for 3 months”, and other currencies are outside this grammar. A variable duration means a range. Validity, eligibility, fees, commitment, cancellation and taxes remain your responsibility to verify.
- Prices are whole euro cents. The introductory period must last 1 to 12 monthly instalments. All schedules of 6, 12 or 24 payments use the same calculation. The chart represents the number of payments at each rate, with a small visual marker for a zero payment. The rows under it give exact figures.
- The optional ad field checks the introductory rate and duration only. The page cannot certify that two phrases refer to the same seller, plan or person. A matching price alone is insufficient to identify a contract.
- The standalone files have no network calls, telemetry, browser storage, pasted HTML rendering or models. Each standalone page embeds its art, typefaces, licences, style and script. The page blocks outgoing connections and form submissions. The text boxes opt out of autocomplete and spellcheck. They clear on page exit. The browser, extensions and clipboard can have separate behaviour.
- The numerical tests exhaust 20,736 combinations against a month-by-month sum, compare both historical price observations, and check errors. The automatic offer tests compare 2,016 monthly offers across the visible and document readers. The package tests use in-memory views and simulated Chrome APIs. A test of UI logic cannot establish that an extension is installed or that any particular offer will be visible.
