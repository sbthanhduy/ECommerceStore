export type CountryTax = {
    country: string;
    name: string;
    ratePercent: number;
    pricesIncludeTax: boolean;
}

export type TaxInfo = {
    defaultCountry: string;
    countries: CountryTax[];
}
