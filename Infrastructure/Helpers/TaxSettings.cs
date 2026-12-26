namespace Infrastructure.Helpers;

public class TaxSettings
{
    public string DefaultCountry { get; set; } = "";

    /// <summary>The countries we sell to, by two letter code (ISO 3166).</summary>
    public Dictionary<string, CountryTaxSettings> Countries { get; set; } = [];

    public bool IsValid() => Countries.ContainsKey(DefaultCountry) &&
        Countries.Values.All(x => x.Rates.Count > 0 && x.Rates.All(r => r.Percent is >= 0 and < 100) &&
            TimeZoneInfo.TryFindSystemTimeZoneById(x.TimeZone, out _));
}

public class CountryTaxSettings
{
    public string Name { get; set; } = "VAT";
    public bool PricesIncludeTax { get; set; } = true;

    /// <summary>A new rate starts at midnight in this time zone.</summary>
    public string TimeZone { get; set; } = "UTC";
    public List<TaxRateSettings> Rates { get; set; } = [];
}

public class TaxRateSettings
{
    public DateOnly From { get; set; }
    public decimal Percent { get; set; }
}
