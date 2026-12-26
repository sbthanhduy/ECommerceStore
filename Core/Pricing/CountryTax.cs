namespace Core.Pricing;

/// <summary>The tax rules that apply to an order today.</summary>
/// <param name="PricesIncludeTax">True: the tax is part of the shop prices. False: it is added on top.</param>
public record CountryTax(string Country, string Name, decimal RatePercent, bool PricesIncludeTax)
{
    /// <summary>Tax in cents for an amount in cents.</summary>
    public long CalculateFor(long amount)
    {
        var tax = PricesIncludeTax
            ? amount * RatePercent / (100 + RatePercent)
            : amount * RatePercent / 100;

        return (long)Math.Round(tax, MidpointRounding.AwayFromZero);
    }
}
