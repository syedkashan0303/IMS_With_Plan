using System.Data;
using System.Globalization;
using IMS.Core.Exceptions;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace IMS.Service.Configuration;

public interface IDocumentSequenceService
{
    /// <summary>
    /// Reserves the next number for a document type and year (plan §8.7). The counter is incremented
    /// atomically in PostgreSQL, so parallel users never receive the same number.
    /// </summary>
    Task<string> NextAsync(
        string docType,
        string prefix,
        DateTime date,
        CancellationToken cancellationToken = default);

    /// <summary>Formats a reserved number (for example <c>ADJ-2026-0001</c>).</summary>
    string Format(string prefix, int year, int number);
}

/// <summary>
/// Yearly document numbers such as <c>ADJ-2026-0001</c>. The number is reserved with a single
/// <c>INSERT ... ON CONFLICT ... RETURNING</c> statement, which is atomic even when many users save at
/// the same moment. The counter restarts on every new year.
/// </summary>
public class DocumentSequenceService : IDocumentSequenceService
{
    private readonly AppDbContext _dbContext;

    public DocumentSequenceService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<string> NextAsync(
        string docType,
        string prefix,
        DateTime date,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(docType) || docType.Length > 10)
        {
            throw new BusinessException("The document type is invalid.");
        }

        docType = docType.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(prefix))
        {
            prefix = docType;
        }

        prefix = prefix.Trim().ToUpperInvariant();

        if (prefix.Length > 10)
        {
            throw new BusinessException("The document prefix is invalid.");
        }

        var year = date.Year;

        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            await using var command = connection.CreateCommand();

            if (_dbContext.Database.CurrentTransaction is { } transaction)
            {
                command.Transaction = transaction.GetDbTransaction();
            }

            // The unique index on (DocType, Year) is the conflict target. A single statement makes the
            // read/increment/write step atomic; the transaction of the caller is reused when present.
            command.CommandText = """
                INSERT INTO "DocumentSequences"
                    ("DocType", "Year", "LastNumber", "Prefix", "CreatedAtUtc", "IsDeleted")
                VALUES (@docType, @year, 1, @prefix, now(), false)
                ON CONFLICT ("DocType", "Year") DO UPDATE
                    SET "LastNumber" = "DocumentSequences"."LastNumber" + 1,
                        "UpdatedAtUtc" = now()
                RETURNING "LastNumber";
                """;

            AddParameter(command, "docType", docType);
            AddParameter(command, "year", year);
            AddParameter(command, "prefix", prefix);

            var result = await command.ExecuteScalarAsync(cancellationToken);

            if (result is null or DBNull)
            {
                throw new BusinessException("The document number could not be generated. Try again.");
            }

            var lastNumber = Convert.ToInt32(result, CultureInfo.InvariantCulture);

            return Format(prefix, year, lastNumber);
        }
        finally
        {
            if (shouldClose)
            {
                await connection.CloseAsync();
            }
        }
    }

    public string Format(string prefix, int year, int number) => $"{prefix}-{year}-{number:D4}";

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
