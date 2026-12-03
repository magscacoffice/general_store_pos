namespace KhanBabaPos.Wpf.Services;

public static class SalePricingPolicy
{
    public static double DefaultPrice(
        string customerType,
        double retailPrice,
        double wholesalePrice,
        double purchasePrice)
    {
        var requestedPrice = customerType == "Wholesale" && wholesalePrice > 0
            ? wholesalePrice
            : retailPrice;
        return Math.Max(requestedPrice, MinimumAllowedPrice(purchasePrice));
    }

    public static double MinimumAllowedPrice(double purchasePrice) =>
        Math.Round(Math.Max(0d, purchasePrice) * 1.05d, 2, MidpointRounding.AwayFromZero);
}

// Authorized main-branch test artifact build trigger: 2026-11-26.
