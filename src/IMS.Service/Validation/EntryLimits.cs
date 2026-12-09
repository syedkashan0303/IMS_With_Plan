using System.Globalization;
using IMS.Core.Exceptions;

namespace IMS.Service.Validation;

/// <summary>
/// Upper limits for the numbers entered on documents and masters. Every limit keeps the value
/// inside its numeric column, so a save never fails with a database overflow error.
/// </summary>
public static class EntryLimits
{
    /// <summary>Biggest quantity of one line.</summary>
    public const decimal MaxQty = 1_000_000m;

    /// <summary>Biggest unit price, cost or factor.</summary>
    public const decimal MaxUnitPrice = 100_000_000m;

    /// <summary>Biggest discount or tax percentage.</summary>
    public const decimal MaxPercent = 100m;

    /// <summary>Biggest payment amount or balance.</summary>
    public const decimal MaxAmount = 1_000_000_000m;

    /// <summary>Biggest document total.</summary>
    public const decimal MaxTotal = 1_000_000_000_000m;

    public static void Qty(decimal value, string label = "Quantity")
        => Check(value, MaxQty, label);

    public static void UnitPrice(decimal value, string label = "Unit price")
        => Check(value, MaxUnitPrice, label);

    public static void Percent(decimal value, string label)
        => Check(value, MaxPercent, label);

    public static void Amount(decimal value, string label = "The amount")
        => Check(value, MaxAmount, label);

    public static void Total(decimal value, string label = "The document total")
        => Check(value, MaxTotal, label);

    public static void Factor(decimal value, string label = "The conversion factor")
        => Check(value, MaxUnitPrice, label);

    private static void Check(decimal value, decimal max, string label)
    {
        if (value > max)
        {
            throw new BusinessException(
                $"{label} cannot be more than {max.ToString("#,0.####", CultureInfo.InvariantCulture)}.");
        }
    }
}
