using IMS.Core.Domain.Common;

namespace IMS.Core.Domain.Configuration;

/// <summary>
/// Yearly document number counter (plan §8.7). One row per document type and year; the number is
/// incremented atomically in the database so parallel users never receive the same number.
/// </summary>
public class DocumentSequence : BaseEntity
{
    /// <summary>Short document type code, for example <c>ADJ</c> or <c>TRF</c>.</summary>
    public string DocType { get; set; } = string.Empty;

    public int Year { get; set; }

    public int LastNumber { get; set; }

    public string Prefix { get; set; } = string.Empty;
}
