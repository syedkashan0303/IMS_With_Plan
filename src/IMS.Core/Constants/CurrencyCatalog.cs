namespace IMS.Core.Constants;

/// <summary>Standard currency and country lists for National / International trade dropdowns.</summary>
public static class CurrencyCatalog
{
    public const string BaseCurrency = "PKR";
    public const string BaseCountry = "Pakistan";

    public static IReadOnlyList<(string Code, string Label)> Currencies { get; } = new[]
    {
        ("PKR", "PKR — Pakistani Rupee"),
        ("USD", "USD — US Dollar"),
        ("EUR", "EUR — Euro"),
        ("GBP", "GBP — British Pound"),
        ("CNY", "CNY — Chinese Yuan"),
        ("AED", "AED — UAE Dirham"),
        ("SAR", "SAR — Saudi Riyal"),
        ("TRY", "TRY — Turkish Lira")
    };

    public static IReadOnlyList<string> Countries { get; } = new[]
    {
        "Pakistan",
        "China",
        "United Arab Emirates",
        "Saudi Arabia",
        "Turkey",
        "United Kingdom",
        "United States",
        "Germany",
        "Italy",
        "Bangladesh",
        "Vietnam",
        "Other"
    };

    public static IReadOnlyDictionary<string, string> CountryDefaultCurrencies { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Pakistan"] = "PKR",
            ["China"] = "CNY",
            ["United Arab Emirates"] = "AED",
            ["Saudi Arabia"] = "SAR",
            ["Turkey"] = "TRY",
            ["United Kingdom"] = "GBP",
            ["United States"] = "USD",
            ["Germany"] = "EUR",
            ["Italy"] = "EUR",
            ["Bangladesh"] = "USD",
            ["Vietnam"] = "USD",
            ["Other"] = "USD"
        };
}
