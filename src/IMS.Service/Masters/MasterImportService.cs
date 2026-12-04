using System.Globalization;
using ClosedXML.Excel;
using IMS.Core.Domain.Masters;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Masters;

/// <summary>One rejected row of an import file.</summary>
public sealed record ImportRowError(int RowNumber, string Message);

/// <summary>
/// Result of an import. Either every row was imported (<see cref="Errors"/> is empty) or nothing
/// was written and every problem is listed in <see cref="Errors"/>.
/// </summary>
public sealed record ImportOutcome(int ImportedCount, IReadOnlyList<ImportRowError> Errors)
{
    public bool Succeeded => Errors.Count == 0 && ImportedCount > 0;
}

public interface IMasterImportService
{
    /// <summary>Builds an empty .xlsx template (data sheet plus an instructions sheet).</summary>
    byte[] CreateTemplate(ImportType type);

    /// <summary>
    /// Reads the first worksheet of the workbook. All rows are validated first; the changes are
    /// saved only when every row is valid.
    /// </summary>
    Task<ImportOutcome> ImportAsync(
        ImportType type,
        Stream stream,
        CancellationToken cancellationToken = default);
}

public class MasterImportService : IMasterImportService
{
    private const int MaxErrorsShown = 50;

    private static readonly IReadOnlyList<TemplateColumn> ItemColumns = new TemplateColumn[]
    {
        new("Code", "Required. Unique item code (max 50 characters).", "BTN-24L"),
        new("Name", "Required. Item name (max 200 characters).", "2 Hole Button 24L"),
        new("Category", "Optional. Existing category name.", "Plastic buttons"),
        new("Type", "Raw material, Semi finished, Finished, Packaging or Consumable. Blank = Finished.", "Finished"),
        new("BaseUom", "Required. Existing unit that stock is kept in.", "Pcs"),
        new("PurchaseUom", "Optional. Existing purchase unit. Blank = base unit.", "Gross"),
        new("SalesUom", "Optional. Existing sales unit. Blank = base unit.", "Gross"),
        new("Size", "Optional. Button size (ligne).", "24L"),
        new("Color", "Optional. Colour.", "Black"),
        new("Material", "Optional. Material.", "ABS plastic"),
        new("Holes", "Optional. Number of holes (whole number).", "2"),
        new("ReorderLevel", "Optional. Reorder level in the base unit.", "144"),
        new("ReorderQty", "Optional. Reorder quantity in the base unit.", "14400"),
        new("StandardCost", "Optional. Standard cost per base unit.", "12.5"),
        new("SalePrice", "Optional. Sale price per base unit.", "20"),
        new("Active", "Yes or No. Blank = Yes.", "Yes"),
        new("Conversions", "Optional. Unit=Factor pairs separated by semicolons, factor = base units in one unit.", "Dozen=12; Gross=144; Carton=14400")
    };

    private static readonly IReadOnlyList<TemplateColumn> SupplierColumns = new TemplateColumn[]
    {
        new("Code", "Required. Unique supplier code (max 50 characters).", "SUP-001"),
        new("Name", "Required. Supplier name (max 200 characters).", "Karachi Plastic Works"),
        new("Phone", "Optional. Phone number.", "0300-1234567"),
        new("Email", "Optional. Email address.", "accounts@plasticworks.test"),
        new("Address", "Optional. Postal address.", "Korangi Industrial Area, Karachi"),
        new("TaxNo", "Optional. NTN / GST number.", "1234567-8"),
        new("PaymentTermsDays", "Optional. Days allowed before payment is due (0-365). Blank = 0.", "30"),
        new("OpeningBalance", "Optional. Opening payable, 0 or more. Blank = 0.", "25000"),
        new("Active", "Yes or No. Blank = Yes.", "Yes")
    };

    private static readonly IReadOnlyList<TemplateColumn> CustomerColumns = new TemplateColumn[]
    {
        new("Code", "Required. Unique customer code (max 50 characters).", "CUS-001"),
        new("Name", "Required. Customer name (max 200 characters).", "Fancy Store Lahore"),
        new("Phone", "Optional. Phone number.", "0301-7654321"),
        new("Email", "Optional. Email address.", "buyer@fancystore.test"),
        new("Address", "Optional. Postal address.", "Liberty Market, Lahore"),
        new("TaxNo", "Optional. NTN / GST number.", "7654321-0"),
        new("PaymentTermsDays", "Optional. Days allowed before payment is due (0-365). Blank = 0.", "15"),
        new("CreditLimit", "Optional. Maximum outstanding receivable, 0 or more. Blank = 0.", "100000"),
        new("OpeningBalance", "Optional. Opening receivable, 0 or more. Blank = 0.", "5000"),
        new("Active", "Yes or No. Blank = Yes.", "Yes")
    };

    private readonly AppDbContext _dbContext;

    public MasterImportService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public byte[] CreateTemplate(ImportType type)
    {
        var columns = GetColumns(type);

        using var workbook = new XLWorkbook();

        var sheet = workbook.Worksheets.Add("Data");

        for (var index = 0; index < columns.Count; index++)
        {
            var header = sheet.Cell(1, index + 1);
            header.Value = columns[index].Name;
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");

            sheet.Column(index + 1).Width = Math.Max(16, columns[index].Name.Length + 4);
        }

        sheet.SheetView.FreezeRows(1);

        var guide = workbook.Worksheets.Add("Instructions");
        guide.Cell(1, 1).Value = $"{type.ToDisplayName()} import template";
        guide.Cell(1, 1).Style.Font.Bold = true;
        guide.Cell(1, 1).Style.Font.FontSize = 14;
        guide.Cell(2, 1).Value =
            "Fill one row per record on the Data sheet. Do not rename, reorder or delete the columns. " +
            "Save as .xlsx and upload the file on the Import master data screen.";
        guide.Cell(2, 1).Style.Alignment.WrapText = true;
        guide.Cell(2, 1).Style.Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        guide.Row(2).Height = 32;

        var headerRow = guide.Row(4);
        headerRow.Cell(1).Value = "Column";
        headerRow.Cell(2).Value = "Description";
        headerRow.Cell(3).Value = "Example";
        headerRow.Style.Font.Bold = true;

        for (var index = 0; index < columns.Count; index++)
        {
            var row = guide.Row(5 + index);
            row.Cell(1).Value = columns[index].Name;
            row.Cell(2).Value = columns[index].Description;
            row.Cell(3).Value = columns[index].Example;
        }

        guide.Column(1).Width = 22;
        guide.Column(2).Width = 80;
        guide.Column(3).Width = 32;
        guide.Column(2).Style.Alignment.WrapText = true;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        return stream.ToArray();
    }

    public async Task<ImportOutcome> ImportAsync(
        ImportType type,
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(type))
        {
            throw new BusinessException("Select what should be imported.");
        }

        XLWorkbook workbook;

        try
        {
            workbook = new XLWorkbook(stream);
        }
        catch (Exception exception) when (exception is not BusinessException)
        {
            throw new BusinessException("The file could not be read. Upload a valid .xlsx workbook.");
        }

        using (workbook)
        {
            var sheet = workbook.Worksheets.FirstOrDefault()
                        ?? throw new BusinessException("The workbook does not contain a worksheet.");

            var (reader, firstRow, lastRow) = ReadSheet(sheet, GetColumns(type));

            var (imported, errors) = type switch
            {
                ImportType.Items => await ImportItemsAsync(reader, firstRow, lastRow, cancellationToken),
                ImportType.Suppliers => await ImportSuppliersAsync(reader, firstRow, lastRow, cancellationToken),
                _ => await ImportCustomersAsync(reader, firstRow, lastRow, cancellationToken)
            };

            if (errors.Count > 0)
            {
                return new ImportOutcome(0, errors.Take(MaxErrorsShown).ToList());
            }

            if (imported == 0)
            {
                throw new BusinessException("The file has no data rows to import.");
            }

            return new ImportOutcome(imported, Array.Empty<ImportRowError>());
        }
    }

    // ------------------------------------------------------------------- items

    private async Task<(int Imported, List<ImportRowError> Errors)> ImportItemsAsync(
        SheetReader reader,
        int firstRow,
        int lastRow,
        CancellationToken cancellationToken)
    {
        var units = (await _dbContext.UnitsOfMeasure
                .AsNoTracking()
                .Select(u => new { u.Id, u.Name })
                .ToListAsync(cancellationToken))
            .GroupBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var categories = (await _dbContext.Set<ItemCategory>()
                .AsNoTracking()
                .Select(c => new { c.Id, c.Name })
                .ToListAsync(cancellationToken))
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var existingCodes = new HashSet<string>(
            await _dbContext.Items.AsNoTracking().Select(i => i.Code).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var fileCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<Item>();
        var errors = new List<ImportRowError>();

        for (var row = firstRow; row <= lastRow; row++)
        {
            if (reader.IsBlank(row))
            {
                continue;
            }

            try
            {
                var code = PartyValidation.Code(reader.Text(row, "Code"), "item");
                var name = PartyValidation.Name(reader.Text(row, "Name"), "item");

                if (!fileCodes.Add(code))
                {
                    throw new BusinessException($"The item code '{code}' appears more than once in the file.");
                }

                if (existingCodes.Contains(code))
                {
                    throw new BusinessException($"The item code '{code}' already exists.");
                }

                if (reader.Text(row, "Material").Length > 100)
                {
                    throw new BusinessException("The material cannot exceed 100 characters.");
                }

                var item = new Item
                {
                    Code = code,
                    Name = name,
                    ItemType = ParseItemType(reader.Text(row, "Type")),
                    BaseUomId = UnitId(units, reader.Text(row, "BaseUom"), required: true)!.Value,
                    PurchaseUomId = UnitId(units, reader.Text(row, "PurchaseUom"), required: false),
                    SalesUomId = UnitId(units, reader.Text(row, "SalesUom"), required: false),
                    Size = PartyValidation.Trimmed(reader.Text(row, "Size")),
                    Color = PartyValidation.Trimmed(reader.Text(row, "Color")),
                    Material = PartyValidation.Trimmed(reader.Text(row, "Material")),
                    Holes = reader.IntOrNull(row, "Holes"),
                    ReorderLevel = reader.Decimal(row, "ReorderLevel"),
                    ReorderQty = reader.Decimal(row, "ReorderQty"),
                    StandardCost = reader.Decimal(row, "StandardCost"),
                    SalePrice = reader.Decimal(row, "SalePrice"),
                    IsActive = ImportCells.ParseActive(reader.Text(row, "Active"), fallback: true)
                };

                var categoryName = PartyValidation.Trimmed(reader.Text(row, "Category"));
                if (categoryName is not null)
                {
                    if (!categories.TryGetValue(categoryName, out var categoryId))
                    {
                        throw new BusinessException($"The category '{categoryName}' was not found.");
                    }

                    item.CategoryId = categoryId;
                }

                item.UomConversions.Add(new ItemUom { UomId = item.BaseUomId, FactorToBase = 1m });

                foreach (var conversion in ImportCells.ParseConversions(reader.Text(row, "Conversions")))
                {
                    if (!units.TryGetValue(conversion.UnitName, out var unitId))
                    {
                        throw new BusinessException($"The unit '{conversion.UnitName}' was not found.");
                    }

                    if (unitId == item.BaseUomId)
                    {
                        // The base unit always converts with factor 1; the entered value is ignored.
                        continue;
                    }

                    item.UomConversions.Add(new ItemUom { UomId = unitId, FactorToBase = conversion.Factor });
                }

                items.Add(item);
            }
            catch (BusinessException exception)
            {
                errors.Add(new ImportRowError(row, exception.Message));
            }
        }

        return await SaveAsync(items, errors, cancellationToken);
    }

    // --------------------------------------------------------------- suppliers

    private async Task<(int Imported, List<ImportRowError> Errors)> ImportSuppliersAsync(
        SheetReader reader,
        int firstRow,
        int lastRow,
        CancellationToken cancellationToken)
    {
        var existingCodes = new HashSet<string>(
            await _dbContext.Suppliers.AsNoTracking().Select(s => s.Code).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var fileCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var suppliers = new List<Supplier>();
        var errors = new List<ImportRowError>();

        for (var row = firstRow; row <= lastRow; row++)
        {
            if (reader.IsBlank(row))
            {
                continue;
            }

            try
            {
                var code = PartyValidation.Code(reader.Text(row, "Code"), "supplier");
                var name = PartyValidation.Name(reader.Text(row, "Name"), "supplier");

                if (!fileCodes.Add(code))
                {
                    throw new BusinessException($"The supplier code '{code}' appears more than once in the file.");
                }

                if (existingCodes.Contains(code))
                {
                    throw new BusinessException($"The supplier code '{code}' already exists.");
                }

                var paymentTermsDays = reader.Int(row, "PaymentTermsDays", 0);
                var openingBalance = reader.Decimal(row, "OpeningBalance");

                PartyValidation.PaymentTerms(paymentTermsDays);
                PartyValidation.Amount(openingBalance, "opening balance");

                suppliers.Add(new Supplier
                {
                    Code = code,
                    Name = name,
                    Phone = PartyValidation.Phone(reader.Text(row, "Phone")),
                    Email = PartyValidation.Email(reader.Text(row, "Email")),
                    Address = PartyValidation.Address(reader.Text(row, "Address")),
                    TaxNo = PartyValidation.TaxNo(reader.Text(row, "TaxNo")),
                    PaymentTermsDays = paymentTermsDays,
                    OpeningBalance = openingBalance,
                    IsActive = ImportCells.ParseActive(reader.Text(row, "Active"), fallback: true)
                });
            }
            catch (BusinessException exception)
            {
                errors.Add(new ImportRowError(row, exception.Message));
            }
        }

        return await SaveAsync(suppliers, errors, cancellationToken);
    }

    // --------------------------------------------------------------- customers

    private async Task<(int Imported, List<ImportRowError> Errors)> ImportCustomersAsync(
        SheetReader reader,
        int firstRow,
        int lastRow,
        CancellationToken cancellationToken)
    {
        var existingCodes = new HashSet<string>(
            await _dbContext.Customers.AsNoTracking().Select(c => c.Code).ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var fileCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var customers = new List<Customer>();
        var errors = new List<ImportRowError>();

        for (var row = firstRow; row <= lastRow; row++)
        {
            if (reader.IsBlank(row))
            {
                continue;
            }

            try
            {
                var code = PartyValidation.Code(reader.Text(row, "Code"), "customer");
                var name = PartyValidation.Name(reader.Text(row, "Name"), "customer");

                if (!fileCodes.Add(code))
                {
                    throw new BusinessException($"The customer code '{code}' appears more than once in the file.");
                }

                if (existingCodes.Contains(code))
                {
                    throw new BusinessException($"The customer code '{code}' already exists.");
                }

                var paymentTermsDays = reader.Int(row, "PaymentTermsDays", 0);
                var creditLimit = reader.Decimal(row, "CreditLimit");
                var openingBalance = reader.Decimal(row, "OpeningBalance");

                PartyValidation.PaymentTerms(paymentTermsDays);
                PartyValidation.Amount(creditLimit, "credit limit");
                PartyValidation.Amount(openingBalance, "opening balance");

                customers.Add(new Customer
                {
                    Code = code,
                    Name = name,
                    Phone = PartyValidation.Phone(reader.Text(row, "Phone")),
                    Email = PartyValidation.Email(reader.Text(row, "Email")),
                    Address = PartyValidation.Address(reader.Text(row, "Address")),
                    TaxNo = PartyValidation.TaxNo(reader.Text(row, "TaxNo")),
                    PaymentTermsDays = paymentTermsDays,
                    CreditLimit = creditLimit,
                    OpeningBalance = openingBalance,
                    IsActive = ImportCells.ParseActive(reader.Text(row, "Active"), fallback: true)
                });
            }
            catch (BusinessException exception)
            {
                errors.Add(new ImportRowError(row, exception.Message));
            }
        }

        return await SaveAsync(customers, errors, cancellationToken);
    }

    private async Task<(int Imported, List<ImportRowError> Errors)> SaveAsync<TEntity>(
        List<TEntity> entities,
        List<ImportRowError> errors,
        CancellationToken cancellationToken) where TEntity : class
    {
        if (errors.Count > 0 || entities.Count == 0)
        {
            return (0, errors);
        }

        _dbContext.Set<TEntity>().AddRange(entities);

        try
        {
            // One SaveChanges keeps the import all-or-nothing.
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            _dbContext.ChangeTracker.Clear();
            throw new BusinessException(
                "The file could not be imported. Check that every code is unique and try again: " +
                exception.GetBaseException().Message);
        }

        return (entities.Count, errors);
    }

    // ------------------------------------------------------------------ helpers

    private static (SheetReader Reader, int FirstRow, int LastRow) ReadSheet(
        IXLWorksheet sheet,
        IReadOnlyList<TemplateColumn> columns)
    {
        var headerRow = sheet.FirstRowUsed()
                        ?? throw new BusinessException("The worksheet is empty.");

        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var cell in headerRow.CellsUsed())
        {
            var name = cell.GetString().Trim();

            if (name.Length == 0)
            {
                continue;
            }

            if (!map.TryAdd(name, cell.Address.ColumnNumber))
            {
                throw new BusinessException($"The column '{name}' appears more than once.");
            }
        }

        var missing = columns
            .Where(column => !map.ContainsKey(column.Name))
            .Select(column => column.Name)
            .ToList();

        if (missing.Count > 0)
        {
            throw new BusinessException(
                $"The file is missing the column(s): {string.Join(", ", missing)}. Download the latest template.");
        }

        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? headerRow.RowNumber();
        var reader = new SheetReader(sheet, map);

        return (reader, headerRow.RowNumber() + 1, lastRow);
    }

    private static IReadOnlyList<TemplateColumn> GetColumns(ImportType type) => type switch
    {
        ImportType.Items => ItemColumns,
        ImportType.Suppliers => SupplierColumns,
        ImportType.Customers => CustomerColumns,
        _ => throw new BusinessException("Select what should be imported.")
    };

    private static int? UnitId(
        IReadOnlyDictionary<string, int> units,
        string text,
        bool required)
    {
        var name = (text ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            if (required)
            {
                throw new BusinessException("The base unit of measure is required.");
            }

            return null;
        }

        if (!units.TryGetValue(name, out var id))
        {
            throw new BusinessException($"The unit '{name}' was not found.");
        }

        return id;
    }

    private static ItemType ParseItemType(string? text)
    {
        var value = (text ?? string.Empty).Trim();

        if (value.Length == 0)
        {
            return ItemType.Finished;
        }

        foreach (var type in Enum.GetValues<ItemType>())
        {
            if (string.Equals(type.ToString(), value, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type.ToDisplayName(), value, StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        throw new BusinessException(
            $"The item type '{value}' is not valid. Use Raw material, Semi finished, Finished, Packaging or Consumable.");
    }

    private sealed record TemplateColumn(string Name, string Description, string Example);

    private sealed class SheetReader
    {
        private readonly IXLWorksheet _sheet;
        private readonly IReadOnlyDictionary<string, int> _columns;

        public SheetReader(IXLWorksheet sheet, IReadOnlyDictionary<string, int> columns)
        {
            _sheet = sheet;
            _columns = columns;
        }

        public string Text(int row, string column) => _sheet.Cell(row, _columns[column]).GetString().Trim();

        public bool IsBlank(int row) =>
            _columns.Values.All(column => _sheet.Cell(row, column).GetString().Trim().Length == 0);

        public decimal Decimal(int row, string column, decimal fallback = 0m)
        {
            var text = Text(row, column);

            if (text.Length == 0)
            {
                return fallback;
            }

            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            {
                throw new BusinessException($"The column '{column}' must be a number (found '{text}').");
            }

            if (value < 0)
            {
                throw new BusinessException($"The column '{column}' cannot be negative.");
            }

            return value;
        }

        public int Int(int row, string column, int fallback = 0)
        {
            var value = Decimal(row, column, fallback);

            if (value != System.Math.Truncate(value))
            {
                throw new BusinessException($"The column '{column}' must be a whole number.");
            }

            return (int)value;
        }

        public int? IntOrNull(int row, string column)
        {
            var text = Text(row, column);

            if (text.Length == 0)
            {
                return null;
            }

            var value = Decimal(row, column);

            if (value != System.Math.Truncate(value))
            {
                throw new BusinessException($"The column '{column}' must be a whole number.");
            }

            return (int)value;
        }
    }
}
