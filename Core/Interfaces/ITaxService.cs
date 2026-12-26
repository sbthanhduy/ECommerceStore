using Core.Pricing;

namespace Core.Interfaces;

public interface ITaxService
{
    string DefaultCountry { get; }

    /// <summary>The countries we sell to, with the rates that apply today.</summary>
    IReadOnlyList<CountryTax> GetCountries();

    /// <param name="country">Two letter code. Null means the default country.</param>
    /// <returns>Null if we don't sell to this country.</returns>
    CountryTax? GetTax(string? country);
}
