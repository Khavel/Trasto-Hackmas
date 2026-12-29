using AngleSharp.Html.Parser;
using Trasto.Lens;
using Xunit;

public class QualityProbe
{
    public static IEnumerable<object[]> Cases()
    {
        (string id,string example,string? terms,string desired)[] rows=[
          ("explicit", "A cancellation fee applies.",null,"cancel"),
          ("no fee", "No cancellation fee applies.",null,"quiet"),
          ("zero fee","Cancellation fee: €0.",null,"quiet"),
          ("zero spaced","Cancellation fee: € 0.00.",null,"quiet"),
          ("waived","The cancellation fee is waived.",null,"quiet"),
          ("faq","Is there an annual commitment?",null,"quiet"),
          ("annual unavailable","Annual billing is not available.",null,"quiet"),
          ("annual negation ES","No ofrecemos facturación anual.",null,"quiet"),
          ("quota","30 credits per user per month",null,"quiet"),
          ("annual+seat","€12 per user per month billed annually.",null,"annual"),
          ("negated seat","The price is per team, not per user.",null,"quiet"),
          ("optional","Optional setup fee of €20.",null,"quiet"),
          ("terms","Subscribe", "A cancellation fee applies to this subscription.","cancel"),
          ("excluded VAT","IVA no incluido.",null,"extra"),
          ("zero intro","€0 for the first month. A cancellation fee applies.",null,"cancel"),
          ("hidden inline","Try now <span style='display:none'>Annual billing</span>",null,"quiet"),
          ("split negation","No <strong>annual commitment</strong> required.",null,"quiet"),
          ("wrong plan","Basic costs €5 for the first month.","Pro renews automatically at €20/month.","quiet"),
          ("same plan","Basic costs €5 for the first month.","Basic renews automatically at €20/month.","verified"),
          ("no renewal","€5 for the first month.","Does not renew automatically at €20/month.","quiet"),
          ("different prices","€5 for the first month, then €20/month.","Renews automatically at €25/month.","quiet"),
          ("promo restriction","€5 for the first month.","Renews automatically at €20/month. New subscribers only.","quiet"),
          ("monthly x 12","12 monthly payments required.",null,"commit"),
          ("spanish seat","10 € al mes por usuario.",null,"seat"),
          ("spanish commitment","Permanencia mínima de 12 meses.",null,"commit"),
          ("negated fee ES","No hay gastos adicionales.",null,"quiet"),
          ("mixed terms","Basic has no cancellation fee.</p><p>Pro has a cancellation fee of €30.",null,"cancel"),
          ("wrong plan heading","</p><h2>Basic</h2><p>€5 for the first month.","</p><h2>Pro</h2><p>Renews automatically at €20/month.","quiet"),
          ("same plan heading","</p><h2>Basic</h2><p>€5 for the first month.","</p><h2>Basic</h2><p>Renews automatically at €20/month.","verified"),
          ("wrong plan paid","Basic: €5 for the first month, then €20/month.","Pro renews automatically at €20/month.","quiet"),
          ("Spanish mismatch","</p><h2>Familia</h2><p>5 € el primer mes.","Individual se renueva automáticamente por 20 €/mes.","quiet"),
          ("Spanish same","</p><h2>Familia</h2><p>5 € el primer mes.","Familia se renueva automáticamente por 20 €/mes.","verified")
        ];
        foreach (var (id,example,terms,desired) in rows)
            yield return new object[]{id,example,terms!,desired};
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Label(string id,string example,string? terms,string desired)
    {
        var parser=new HtmlParser();
        var r=PublicResearch.Analyze(parser.ParseDocument($"<p>{example}</p>"),terms==null?null:parser.ParseDocument($"<p>{terms}</p>"),terms==null?null:"/terms");
        var actual=r.Advisory??(r.Public?.Reason is "verified" or "trial"?r.Public.Reason:"quiet");
        Assert.True(actual==desired,$"{id}: expected {desired} / got {actual}");
        if(actual is not ("verified" or "trial"))
            Assert.Equal((0,0,0),(r.First,r.Renewal,r.Public!.Months));
    }
}
