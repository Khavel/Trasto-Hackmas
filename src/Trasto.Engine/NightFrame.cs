namespace Trasto.Engine;

// New random ordering for every watch. No local identifiers or runner metadata.
internal sealed record NightFrame(string Series, int Number, string Finished, string Results)
{
    internal const int Maximum=12;
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Journal {get;init;}
    internal bool Valid(DateTimeOffset now) =>
        Series is {Length:32} && Guid.TryParseExact(Series,"N",out var id) && id!=Guid.Empty &&
        Series==id.ToString("N") && Number is >=1 and <=Maximum &&
        Wire.Fresh(Finished,now) && Wire.ReportNumber(Finished)>0 &&
        Results is {Length:>0 and <=8192} && Results.All(bit=>bit is '0' or '1');

    [System.Text.Json.Serialization.JsonIgnore]
    internal int Passed=>Results.Count(c=>c=='1');
    internal bool Follows(NightFrame old)=>Series==old.Series && Journal==old.Journal && Number==old.Number+1 &&
        string.CompareOrdinal(Finished,old.Finished)>0 && Results.Length==old.Results.Length;

    // Both the verified Box shelf and the offline playground use this projection.
    // A bit position has meaning only within the same watch.
    internal Check ToCheck(NightFrame? previous = null)
    {
        int? shared = null;
        if (previous != null)
        {
            if (!Follows(previous)) throw new InvalidDataException("Unrelated runs.");
            shared = 0;
            for (int i = 0; i < Results.Length; i++)
                if (previous.Results[i] == '0' && Results[i] == '0') shared++;
        }
        return new Check("trx", Wire.ReportNumber(Finished), Results.Length, Passed, Finished, shared);
    }
}
