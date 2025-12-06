namespace RateAgent.Services.Altinkaynak;

public sealed class AltinkaynakOptions
{
    public const string SectionName = "Altinkaynak";

    public string Url { get; set; } = "http://data.altinkaynak.com/DataService.asmx";
    public int PollingIntervalSeconds { get; set; } = 3;
    public string Username { get; set; } = "AltinkaynakWebServis";
    public string Password { get; set; } = "AltinkaynakWebServis";
    public int TimeoutSeconds { get; set; } = 30;
    public string SoapAction { get; set; } = "http://data.altinkaynak.com/GetGold";
    public string ServiceNamespace { get; set; } = "http://data.altinkaynak.com/";
}
