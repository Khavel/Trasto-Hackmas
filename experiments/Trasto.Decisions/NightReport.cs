namespace Trasto.Decisions;

// The complete wire contract. Never add machine names, test names or failure details.
public sealed record NightReport(int RunNumber, int Total, int Passed, string CompletedUtc)
{
    public const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";
}
