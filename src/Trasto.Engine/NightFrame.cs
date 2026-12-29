namespace Trasto.Engine;

// New random ordering for every watch. No local identifiers or runner metadata.
internal sealed record NightFrame(string Series, int Number, string Finished, string Results)
{
    internal const int Maximum=12;
    internal bool Valid(DateTimeOffset now) =>
        Series is {Length:32} && Guid.TryParseExact(Series,"N",out var id) && id!=Guid.Empty &&
        Series==id.ToString("N") && Number is >=1 and <=Maximum &&
        Wire.Fresh(Finished,now) && Wire.ReportNumber(Finished)>0 &&
        Results is {Length:>0 and <=8192} && Results.All(bit=>bit is '0' or '1');

    [System.Text.Json.Serialization.JsonIgnore]
    internal int Passed=>Results.Count(c=>c=='1');
    internal bool Follows(NightFrame old)=>Series==old.Series && Number==old.Number+1 &&
        string.CompareOrdinal(Finished,old.Finished)>0 && Results.Length==old.Results.Length;
}
