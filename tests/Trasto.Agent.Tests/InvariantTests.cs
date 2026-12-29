using System.Globalization;
using Xunit;

namespace Trasto.Agent.Tests;

public sealed class InvariantTests
{
    [Fact]
    public async Task PriceIsExactToACentAcrossTheSupportedRange()
    {
        static string Euros(int cents) => (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
        var random = new Random(20261227);
        var books = new Books();
        var lookout = new Lookout(books, new Clock());
        var empty = new Memory(1, "replay", null, null);
        for (int i = 0; i < 2048; i++)
        {
            int intro = i switch { 0 => 0, 1 => 99_999_999, _ => random.Next(100_000_000) };
            int renewal = (i % 4) switch { 0 => intro, 1 => 99_999_999, _ => random.Next(100_000_000) };
            var text = $"Plan Café · {Euros(intro)} € el primer mes. Desde el segundo mes, " +
                $"{Euros(renewal)} € al mes. España · IVA incluido · Nuevas altas.";
            books.Set["terms.json"] = books.Terms with { Text = text };
            var result = await lookout.HandleAsync(new("checkout", FirstCents:intro), empty, default);
            var receipt = result.Receipt;
            Assert.Equal(intro + 11L * renewal, receipt.Price!.YearCents);
            Assert.Equal(renewal > intro ? "show" : "none", receipt.Delivery);
            Assert.Single(receipt.Reads);
        }
    }

    [Fact]
    public async Task RepeatedReturnsOnlyInterruptForTheLatestUnresolvedRun()
    {
        var books = new Books();
        var lookout = new Lookout(books, new Clock());
        var memory = new Memory(1, "replay", null, null);
        var start = Clock.Now.AddHours(-8);
        var random = new Random(2211);
        for (int i = 0; i < 400; i++)
        {
            int failures = random.Next(0, 4);
            var earlier = new Check("suite-1", i * 2 + 1, 25, 21, Wire.Stamp(start.AddMinutes(i)));
            var later = earlier with
            {
                RunNumber = earlier.RunNumber + 1, Passed = 25 - failures,
                CompletedUtc = Wire.Stamp(start.AddMinutes(i).AddSeconds(30))
            };
            books.Set["night.json"] = new Batch(1, i + 1, [earlier]);
            books.Set["again.json"] = new Batch(1, i + 1, [later]);
            var first = await lookout.HandleAsync(new("guard"), memory, default);
            Assert.Equal(failures > 0, first.Receipt.Delivery == "show");
            var second = await lookout.HandleAsync(new("guard"), first.Next, default);
            Assert.Equal(failures > 0 ? "repeat" : "none", second.Receipt.Delivery);
            if (first.Receipt.Ticket is { } ticket)
            {
                var ack = await lookout.HandleAsync(new("ack", ticket), second.Next, default);
                var seen = await lookout.HandleAsync(new("guard"), ack.Next, default);
                Assert.Equal("read", seen.Receipt.Delivery);
                memory = seen.Next;
            }
            else memory = second.Next;
        }
    }
}
