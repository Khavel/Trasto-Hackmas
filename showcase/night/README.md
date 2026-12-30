# The night shift

[Open Trasto](https://khavel.github.io/Trasto-Hackmas/) · [Watch the film](https://khavel.github.io/Trasto-Hackmas/#film) · [Read the transcript](night-shift.vtt)

Run the [site build](../../README.md#inspect-or-rebuild) from a clean checkout. The build writes the interactive homepage to `artifacts/showcase/site/index.html`. The English captions and 53-second film stay separate so the page can load before the film downloads.

## What you see

- Choose **Keep watch** to follow the night or **Would you wake me?** to try the two-score challenge.
- In **Proof**, choose **Try different results** to explore the offline Box comparison. **Sample Box log** shows a synthetic journal and a branch where the previous result has changed.
- **Night Watch** shows the two agents working and one ordinary reply.
- **Test changes** compares which tests passed, then shows why an unchanged retry earns no second alert.
- **Return briefing** takes you to the request that needs a decision. Leave it pending to see the briefing again.
- **Smart Bin** keeps a failed test visible after permission is granted. Once all three pass, open the bin to see the resolved items.

## How it works

The page is an interactive replay of a fictional work session. It cannot grant permissions, open real threads or run tests. [Sample briefing text](sample.json) comes from desktop logic run on synthetic events. [The example shop](../../fixtures/coffee/shop.mjs) provides the prices. The build reads the [recorded agent decisions](../../evidence/overnight-018/trace.json) and [December 30 log](../../evidence/overnight-0191/trace.txt) from a private Fly Sprite using the Box connector. The demo reads the scores and timestamps from the latter. The older evidence is a regression check. The temporary Sprite was removed.

The [decision grid](checkout.json) is generated offline by [CheckoutExamplesUseVerifiedBoxComparisons](../../tests/Trasto.Agent.Tests/OvernightTests.cs). The 56 changed pairs use the production C# agent against in-memory Box responses. Each pair starts in a separate session. The eight identical pairs model local suppression. The separate journal example uses the real formatter with fictional IDs and times.

[The desktop renderer](../../src/Trasto.Pet/Painter.cs) produced the compressed pose frames. The frame map reuses repeated poses. The page draws the winter landscape locally and loads the film on demand. See the [credits](../../NOTICE.md) for the illustration, narration, score and fonts.
