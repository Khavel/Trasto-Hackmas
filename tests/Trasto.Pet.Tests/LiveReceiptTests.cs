using Trasto.Lens;
using Trasto.Pet;
using Xunit;

public class LiveReceiptTests
{
    // Explicit preview only. Does not exercise Chrome, write automatic diagnostics,
    // or change the user's extension cache or any notification preferences.
    [Fact]
    public async Task PublicDesktopReceiptsWhenRequested()
    {
        if (Environment.GetEnvironmentVariable("TRASTO_LIVE_RECEIPT_PREVIEW") != "four-sites-once") return;
        PublicIntent[] pages = [
            PublicIntent.Create("github.com", "pricing"),
            PublicIntent.Create("www.notion.com", "pricing"),
            PublicIntent.Create("www.dropbox.com", "plans"),
            PublicIntent.Create("www.spotify.com", "es/premium/")
        ];
        var failures = new List<string>();
        foreach (var site in pages)
        {
            if (site != pages[0]) await Task.Delay(TimeSpan.FromSeconds(12));
            using var stop = new CancellationTokenSource(12000);
            try
            {
                var report = await PublicResearch.Run(site, stop.Token);
                bool note = report.Advisory != null;
                if (!note && report.Public?.Reason is not ("trial" or "verified"))
                {
                    failures.Add($"{site.Domain} has no supported public finding");
                    continue;
                }
                var bytes = report.DetailForPet(site, note);
                var quote = LensPipe.Parse(bytes);
                var card = Companion.LensCard(quote);
                var receipt = await LensPipe.Send(LensPipe.DetailName, bytes, stop.Token);
                Console.WriteLine($"{DateTimeOffset.Now:T} direct preview | {site.Domain} | {card.Title} | {card.First} | {quote.Topic} | {Offers.Animation(quote)} | {receipt}");
                if (receipt != "shown") failures.Add($"{site.Domain} returned {receipt}");
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or TimeoutException or OperationCanceledException)
            {
                failures.Add($"{site.Domain} {ex.GetType().Name}");
            }
        }
        Assert.Empty(failures);
    }
}
