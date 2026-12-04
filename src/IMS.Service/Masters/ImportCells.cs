using System.Globalization;
using IMS.Core.Exceptions;

namespace IMS.Service.Masters;

/// <summary>One unit conversion written in the Conversions column (for example <c>Gross=144</c>).</summary>
public sealed record ConversionEntry(string UnitName, decimal Factor);

/// <summary>
/// Parsing of small cells of the import template. Kept free of Excel and database types so the
/// rules can be unit tested directly.
/// </summary>
public static class ImportCells
{
    /// <summary>
    /// Parses <c>Gross=144; Carton=14400</c>: one or more <c>unit=factor</c> pairs separated by
    /// semicolons. The factor is how many base units one unit contains.
    /// </summary>
    public static IReadOnlyList<ConversionEntry> ParseConversions(string? text)
    {
        var entries = new List<ConversionEntry>();

        if (string.IsNullOrWhiteSpace(text))
        {
            return entries;
        }

        foreach (var token in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = token.Trim();

            if (trimmed.Length == 0)
            {
                continue;
            }

            var parts = trimmed.Split('=', StringSplitOptions.TrimEntries);

            if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]))
            {
                throw new BusinessException(
                    $"The conversion '{trimmed}' must be written as Unit=Factor (for example Gross=144).");
            }

            if (!decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var factor) ||
                factor <= 0)
            {
                throw new BusinessException(
                    $"The factor of the conversion '{trimmed}' must be a number greater than zero.");
            }

            if (entries.Any(e => string.Equals(e.UnitName, parts[0], StringComparison.OrdinalIgnoreCase)))
            {
                throw new BusinessException(
                    $"The unit '{parts[0]}' appears more than once in the conversions.");
            }

            entries.Add(new ConversionEntry(parts[0], factor));
        }

        return entries;
    }

    /// <summary>Parses a yes/no flag; a blank cell falls back to <paramref name="fallback"/>.</summary>
    public static bool ParseActive(string? text, bool fallback)
    {
        var value = (text ?? string.Empty).Trim();

        if (value.Length == 0)
        {
            return fallback;
        }

        return value.ToLowerInvariant() switch
        {
            "yes" or "y" or "true" or "1" or "active" => true,
            "no" or "n" or "false" or "0" or "inactive" => false,
            _ => throw new BusinessException($"The value '{value}' must be Yes or No.")
        };
    }
}
