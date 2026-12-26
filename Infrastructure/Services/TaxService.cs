using Core.Interfaces;
using Core.Pricing;
using Infrastructure.Helpers;
using Microsoft.Extensions.Options;

namespace Infrastructure.Services;

public class TaxService(IOptions<TaxSettings> options, TimeProvider clock) : ITaxService
{
    private readonly TaxSettings _settings = options.Value;

    public string DefaultCountry => _settings.DefaultCountry;

    public IReadOnlyList<CountryTax> GetCountries() =>
        _settings.Countries.Keys.Select(x => GetTax(x)!).ToList();

    public CountryTax? GetTax(string? country)
    {
        var code = string.IsNullOrWhiteSpace(country) ? DefaultCountry : country.Trim().ToUpperInvariant();

        if (!_settings.Countries.TryGetValue(code, out var settings)) return null;

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone).DateTime);

        var rate = settings.Rates.Where(x => x.From <= today).MaxBy(x => x.From)
            ?? throw new InvalidOperationException($"No tax rate configured for {code} on {today}");

        return new CountryTax(code, settings.Name, rate.Percent, settings.PricesIncludeTax);
    }
}
