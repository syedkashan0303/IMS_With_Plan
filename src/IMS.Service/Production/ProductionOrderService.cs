using IMS.Core.Constants;
using IMS.Core.Domain.Production;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Inventory;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Production;

public sealed record ProductionMaterialIssueInput(int ItemId, decimal QtyBase);

public sealed record ProductionMaterialReturnInput(int ItemId, decimal QtyBase);

public sealed record ProductionOrderResult(int Id, string ProdNo);

public sealed record ProductionOrderListRow(
    int Id,
    string ProdNo,
    DateTime OrderDate,
    string FinishedItem,
    string BomCode,
    decimal PlannedQtyBase,
    decimal GoodQtyBase,
    string Status,
    decimal UnitCost);

public sealed record ProductionOrderMaterialRow(
    int Id,
    int ItemId,
    string Code,
    string Name,
    string BaseUom,
    decimal RequiredQtyBase,
    decimal IssuedQtyBase,
    decimal ReturnedQtyBase,
    decimal NetIssuedQtyBase,
    decimal IssuedCost,
    decimal ReturnedCost,
    decimal NetCost,
    decimal AvailableQtyBase,
    decimal ShortageQtyBase)
{
    public decimal VarianceQtyBase => NetIssuedQtyBase - RequiredQtyBase;

    public decimal VariancePercent =>
        RequiredQtyBase > 0m
            ? decimal.Round((VarianceQtyBase / RequiredQtyBase) * 100m, 2)
            : 0m;
}

public sealed record ProductionOrderDetails(
    int Id,
    string ProdNo,
    DateTime OrderDate,
    int FinishedItemId,
    string FinishedItemCode,
    string FinishedItemName,
    string BaseUom,
    int BomId,
    string BomCode,
    int BomVersion,
    decimal PlannedQtyBase,
    ProductionOrderStatus Status,
    DateTime? PlannedStart,
    DateTime? PlannedEnd,
    int SourceWarehouseId,
    string SourceWarehouse,
    int OutputWarehouseId,
    string OutputWarehouse,
    decimal GoodQtyBase,
    decimal ScrapQtyBase,
    decimal MaterialCost,
    decimal LaborCost,
    decimal OverheadCost,
    decimal TotalCost,
    decimal UnitCost,
    int? SalesOrderId,
    string? SalesOrderNo,
    string? Remarks,
    DateTime? ReleasedAtUtc,
    DateTime? CompletedAtUtc,
    IReadOnlyList<ProductionOrderMaterialRow> Materials)
{
    public decimal YieldPercent =>
        (GoodQtyBase + ScrapQtyBase) > 0m
            ? decimal.Round((GoodQtyBase / (GoodQtyBase + ScrapQtyBase)) * 100m, 2)
            : 0m;

    public bool HasMaterialShortage => Materials.Any(m => m.ShortageQtyBase > 0m);
}

public sealed class ProductionOrderSearchQuery
{
    public string? Search { get; set; }

    public string? Status { get; set; }

    public int? FinishedItemId { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IProductionOrderService
{
    Task<ProductionOrderResult> CreateAsync(
        int finishedItemId,
        decimal plannedQtyBase,
        DateTime orderDate,
        int sourceWarehouseId,
        int outputWarehouseId,
        DateTime? plannedStart,
        DateTime? plannedEnd,
        int? bomId = null,
        int? salesOrderId = null,
        string? remarks = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a planned production order to InProgress after verifying that the source warehouse
    /// has enough stock for every required BOM component.
    /// </summary>
    Task StartAsync(int id, CancellationToken cancellationToken = default);

    Task IssueMaterialAsync(
        int id,
        DateTime issueDate,
        IReadOnlyList<ProductionMaterialIssueInput> lines,
        string? remarks = null,
        CancellationToken cancellationToken = default);

    Task ReturnMaterialAsync(
        int id,
        DateTime returnDate,
        IReadOnlyList<ProductionMaterialReturnInput> lines,
        string? remarks = null,
        CancellationToken cancellationToken = default);

    Task CompleteAsync(
        int id,
        DateTime completionDate,
        decimal goodQtyBase,
        decimal scrapQtyBase,
        decimal laborCost,
        decimal overheadCost,
        string? remarks = null,
        CancellationToken cancellationToken = default);

    Task<ProductionOrderDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<IPagedList<ProductionOrderListRow>> SearchAsync(
        ProductionOrderSearchQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Production orders (simplified 3-state workflow): Planned → InProgress → Completed.
/// Moving from Planned to InProgress verifies BOM raw material stock in the source warehouse.
/// Material issues and returns move stock via <see cref="IStockService"/>; completion absorbs
/// scrap cost into the good unit cost and posts finished output to the output warehouse.
/// </summary>
public class ProductionOrderService : IProductionOrderService
{
    private readonly AppDbContext _dbContext;
    private readonly IStockService _stockService;
    private readonly IDocumentSequenceService _documentSequence;

    public ProductionOrderService(
        AppDbContext dbContext,
        IStockService stockService,
        IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _stockService = stockService;
        _documentSequence = documentSequence;
    }

    public async Task<ProductionOrderResult> CreateAsync(
        int finishedItemId,
        decimal plannedQtyBase,
        DateTime orderDate,
        int sourceWarehouseId,
        int outputWarehouseId,
        DateTime? plannedStart,
        DateTime? plannedEnd,
        int? bomId = null,
        int? salesOrderId = null,
        string? remarks = null,
        CancellationToken cancellationToken = default)
    {
        if (orderDate == default)
        {
            throw new BusinessException("Enter the production order date.");
        }

        if (plannedQtyBase <= 0m)
        {
            throw new BusinessException("Planned quantity must be greater than zero.");
        }

        EntryLimits.Qty(plannedQtyBase, "Planned quantity");

        if (plannedStart.HasValue && plannedEnd.HasValue && plannedEnd.Value.Date < plannedStart.Value.Date)
        {
            throw new BusinessException("Planned end date cannot be before planned start date.");
        }

        var item = await _dbContext.Items
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == finishedItemId, cancellationToken);

        if (item is null)
        {
            throw new BusinessException("The finished item was not found.");
        }

        if (!item.IsActive)
        {
            throw new BusinessException("An inactive item cannot be scheduled for production.");
        }

        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == sourceWarehouseId, cancellationToken))
        {
            throw new BusinessException("Select a valid source warehouse for raw materials.");
        }

        if (!await _dbContext.Warehouses.AnyAsync(w => w.Id == outputWarehouseId, cancellationToken))
        {
            throw new BusinessException("Select a valid output warehouse for finished goods.");
        }

        if (salesOrderId.HasValue
            && !await _dbContext.SalesOrders.AnyAsync(s => s.Id == salesOrderId.Value, cancellationToken))
        {
            throw new BusinessException("The linked sales order was not found.");
        }

        var bom = bomId.HasValue
            ? await _dbContext.BillOfMaterials
                .AsNoTracking()
                .Include(b => b.Lines)
                .FirstOrDefaultAsync(b => b.Id == bomId.Value && b.FinishedItemId == finishedItemId, cancellationToken)
            : await _dbContext.BillOfMaterials
                .AsNoTracking()
                .Include(b => b.Lines)
                .Where(b => b.FinishedItemId == finishedItemId && b.IsActive)
                .OrderByDescending(b => b.Version)
                .FirstOrDefaultAsync(cancellationToken);

        if (bom is null)
        {
            throw new BusinessException(
                $"No active bill of materials was found for item '{item.Code}'. Create an active BOM first.");
        }

        if (bom.Lines.Count == 0)
        {
            throw new BusinessException("The selected bill of materials has no component lines.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var prodNo = await _documentSequence.NextAsync(
                DocumentTypes.Production,
                DocumentTypes.Production,
                orderDate,
                cancellationToken);

            var order = new ProductionOrder
            {
                ProdNo = prodNo,
                OrderDate = orderDate.Date,
                FinishedItemId = finishedItemId,
                BomId = bom.Id,
                PlannedQtyBase = decimal.Round(plannedQtyBase, 4),
                Status = ProductionOrderStatus.Planned,
                PlannedStart = plannedStart?.Date,
                PlannedEnd = plannedEnd?.Date,
                SourceWarehouseId = sourceWarehouseId,
                OutputWarehouseId = outputWarehouseId,
                SalesOrderId = salesOrderId,
                Remarks = Trim(remarks, 500)
            };

            foreach (var line in bom.Lines.OrderBy(l => l.Id))
            {
                var requiredBase = decimal.Round(
                    line.QtyBase * (plannedQtyBase / bom.OutputQtyBase) * (1m + (line.ScrapPercent / 100m)),
                    4);

                order.Materials.Add(new ProductionOrderMaterial
                {
                    ItemId = line.ComponentItemId,
                    RequiredQtyBase = requiredBase
                });
            }

            _dbContext.ProductionOrders.Add(order);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new ProductionOrderResult(order.Id, prodNo);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "The production order number was taken by another user. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task StartAsync(int id, CancellationToken cancellationToken = default)
    {
        var order = await _dbContext.ProductionOrders
            .Include(p => p.Materials)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (order is null)
        {
            throw new BusinessException("The production order was not found.");
        }

        if (order.Status != ProductionOrderStatus.Planned)
        {
            throw new BusinessException("Only a planned production order can be moved to In Progress.");
        }

        var compIds = order.Materials.Select(m => m.ItemId).Distinct().ToArray();

        var stockByItem = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => b.WarehouseId == order.SourceWarehouseId && compIds.Contains(b.ItemId))
            .ToDictionaryAsync(b => b.ItemId, b => b.QtyOnHand, cancellationToken);

        var items = await _dbContext.Items
            .AsNoTracking()
            .Where(i => compIds.Contains(i.Id))
            .Select(i => new
            {
                i.Id,
                i.Code,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var shortages = new List<string>();
        foreach (var material in order.Materials.OrderBy(m => m.Id))
        {
            var netIssued = Math.Max(0m, material.IssuedQtyBase - material.ReturnedQtyBase);
            var remainingReq = Math.Max(0m, material.RequiredQtyBase - netIssued);
            var available = Math.Max(0m, stockByItem.GetValueOrDefault(material.ItemId));
            var shortage = decimal.Round(Math.Max(0m, remainingReq - available), 4);

            if (shortage > 0m)
            {
                items.TryGetValue(material.ItemId, out var item);
                var code = item?.Code ?? material.ItemId.ToString();
                var uom = item?.BaseUom ?? string.Empty;
                var suffix = string.IsNullOrEmpty(uom) ? string.Empty : $" {uom}";
                shortages.Add(
                    $"{code} (need {remainingReq:0.####}{suffix}, available {available:0.####}{suffix}, short {shortage:0.####}{suffix})");
            }
        }

        if (shortages.Count > 0)
        {
            throw new BusinessException(
                "Insufficient BOM raw material stock in the source warehouse to start production: "
                + string.Join("; ", shortages)
                + ". Replenish stock first.");
        }

        order.Status = ProductionOrderStatus.InProgress;
        order.ReleasedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task IssueMaterialAsync(
        int id,
        DateTime issueDate,
        IReadOnlyList<ProductionMaterialIssueInput> lines,
        string? remarks = null,
        CancellationToken cancellationToken = default)
    {
        if (issueDate == default)
        {
            throw new BusinessException("Enter the material issue date.");
        }

        if (lines is null || lines.Count == 0 || lines.All(l => l.QtyBase <= 0m))
        {
            throw new BusinessException("Enter a quantity greater than zero for at least one material.");
        }

        if (lines.Any(l => l.QtyBase < 0m))
        {
            throw new BusinessException("Issued quantity cannot be negative.");
        }

        var activeLines = lines.Where(l => l.QtyBase > 0m).ToList();

        if (activeLines.GroupBy(l => l.ItemId).Any(g => g.Count() > 1))
        {
            throw new BusinessException("Each material item can appear only once per issue.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var order = await _dbContext.ProductionOrders
                .Include(p => p.Materials)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (order is null)
            {
                throw new BusinessException("The production order was not found.");
            }

            if (order.Status != ProductionOrderStatus.InProgress)
            {
                throw new BusinessException(
                    "Material can only be issued to an in-progress production order. Start production first.");
            }

            var materialsByItem = order.Materials.ToDictionary(m => m.ItemId);
            var itemIds = activeLines.Select(l => l.ItemId).ToArray();
            var itemCodes = await _dbContext.Items
                .AsNoTracking()
                .Where(i => itemIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Code, cancellationToken);

            foreach (var input in activeLines)
            {
                EntryLimits.Qty(input.QtyBase, "Issued quantity");

                if (!materialsByItem.TryGetValue(input.ItemId, out var material))
                {
                    throw new BusinessException("One or more items are not part of this production order's BOM.");
                }

                var newIssued = decimal.Round(material.IssuedQtyBase + input.QtyBase, 4);
                var excessThreshold = decimal.Round(material.RequiredQtyBase * 1.1m, 4);

                if (newIssued > excessThreshold && string.IsNullOrWhiteSpace(remarks))
                {
                    var code = itemCodes.GetValueOrDefault(input.ItemId, input.ItemId.ToString());
                    throw new BusinessException(
                        $"Issuing {newIssued:0.####} of '{code}' exceeds 110% of the required quantity ({material.RequiredQtyBase:0.####}). Enter a reason in remarks.");
                }

                var costUsed = await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = input.ItemId,
                        WarehouseId = order.SourceWarehouseId,
                        Type = MovementType.ProductionConsume,
                        QtyBase = -decimal.Round(input.QtyBase, 4),
                        Date = issueDate.Date,
                        ReferenceType = DocumentTypes.Production,
                        ReferenceId = order.Id,
                        ReferenceNo = order.ProdNo,
                        Remarks = Trim(remarks, 300) ?? $"Issued to {order.ProdNo}"
                    },
                    cancellationToken);

                material.IssuedQtyBase = newIssued;
                material.IssuedCost = decimal.Round(material.IssuedCost + (input.QtyBase * costUsed), 4);
            }

            order.Status = ProductionOrderStatus.InProgress;
            order.MaterialCost = decimal.Round(order.Materials.Sum(m => m.IssuedCost - m.ReturnedCost), 2);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "Stock was changed by another user while issuing material. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task ReturnMaterialAsync(
        int id,
        DateTime returnDate,
        IReadOnlyList<ProductionMaterialReturnInput> lines,
        string? remarks = null,
        CancellationToken cancellationToken = default)
    {
        if (returnDate == default)
        {
            throw new BusinessException("Enter the material return date.");
        }

        if (lines is null || lines.Count == 0 || lines.All(l => l.QtyBase <= 0m))
        {
            throw new BusinessException("Enter a return quantity greater than zero for at least one material.");
        }

        if (lines.Any(l => l.QtyBase < 0m))
        {
            throw new BusinessException("Returned quantity cannot be negative.");
        }

        var activeLines = lines.Where(l => l.QtyBase > 0m).ToList();

        if (activeLines.GroupBy(l => l.ItemId).Any(g => g.Count() > 1))
        {
            throw new BusinessException("Each material item can appear only once per return.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var order = await _dbContext.ProductionOrders
                .Include(p => p.Materials)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (order is null)
            {
                throw new BusinessException("The production order was not found.");
            }

            if (order.Status != ProductionOrderStatus.InProgress)
            {
                throw new BusinessException(
                    "Material can only be returned from an in-progress production order.");
            }

            var materialsByItem = order.Materials.ToDictionary(m => m.ItemId);
            var itemIds = activeLines.Select(l => l.ItemId).ToArray();
            var itemCodes = await _dbContext.Items
                .AsNoTracking()
                .Where(i => itemIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i.Code, cancellationToken);

            foreach (var input in activeLines)
            {
                EntryLimits.Qty(input.QtyBase, "Returned quantity");

                if (!materialsByItem.TryGetValue(input.ItemId, out var material))
                {
                    throw new BusinessException("One or more items are not part of this production order.");
                }

                var netIssued = material.IssuedQtyBase - material.ReturnedQtyBase;
                if (input.QtyBase > netIssued)
                {
                    var code = itemCodes.GetValueOrDefault(input.ItemId, input.ItemId.ToString());
                    throw new BusinessException(
                        $"Cannot return {input.QtyBase:0.####} of '{code}'; net issued quantity is {netIssued:0.####}.");
                }

                var netCost = Math.Max(0m, material.IssuedCost - material.ReturnedCost);
                var unitCost = netIssued > 0m ? decimal.Round(netCost / netIssued, 4) : 0m;
                var returnQty = decimal.Round(input.QtyBase, 4);

                await _stockService.PostAsync(
                    new StockPostingRequest
                    {
                        ItemId = input.ItemId,
                        WarehouseId = order.SourceWarehouseId,
                        Type = MovementType.ProductionReturn,
                        QtyBase = returnQty,
                        UnitCost = unitCost,
                        Date = returnDate.Date,
                        ReferenceType = DocumentTypes.Production,
                        ReferenceId = order.Id,
                        ReferenceNo = order.ProdNo,
                        Remarks = Trim(remarks, 300) ?? $"Returned from {order.ProdNo}"
                    },
                    cancellationToken);

                material.ReturnedQtyBase = decimal.Round(material.ReturnedQtyBase + returnQty, 4);
                material.ReturnedCost = decimal.Round(material.ReturnedCost + (returnQty * unitCost), 4);
            }

            order.MaterialCost = decimal.Round(order.Materials.Sum(m => m.IssuedCost - m.ReturnedCost), 2);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "Stock was changed by another user while returning material. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task CompleteAsync(
        int id,
        DateTime completionDate,
        decimal goodQtyBase,
        decimal scrapQtyBase,
        decimal laborCost,
        decimal overheadCost,
        string? remarks = null,
        CancellationToken cancellationToken = default)
    {
        if (completionDate == default)
        {
            throw new BusinessException("Enter the completion date.");
        }

        if (goodQtyBase <= 0m)
        {
            throw new BusinessException("Good output quantity must be greater than zero.");
        }

        EntryLimits.Qty(goodQtyBase, "Good output quantity");

        if (scrapQtyBase < 0m)
        {
            throw new BusinessException("Scrap quantity cannot be negative.");
        }

        EntryLimits.Qty(scrapQtyBase, "Scrap quantity");

        if (laborCost < 0m || overheadCost < 0m)
        {
            throw new BusinessException("Labor and overhead costs cannot be negative.");
        }

        EntryLimits.Amount(laborCost, "Labor cost");
        EntryLimits.Amount(overheadCost, "Overhead cost");

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var order = await _dbContext.ProductionOrders
                .Include(p => p.Materials)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

            if (order is null)
            {
                throw new BusinessException("The production order was not found.");
            }

            if (order.Status != ProductionOrderStatus.InProgress)
            {
                throw new BusinessException(
                    "Only an in-progress production order can be completed. Issue materials first.");
            }

            var goodQty = decimal.Round(goodQtyBase, 4);
            var scrapQty = decimal.Round(scrapQtyBase, 4);
            var materialCost = decimal.Round(order.Materials.Sum(m => m.IssuedCost - m.ReturnedCost), 2);
            var labor = decimal.Round(laborCost, 2);
            var overhead = decimal.Round(overheadCost, 2);
            var totalCost = decimal.Round(materialCost + labor + overhead, 2);
            var unitCost = decimal.Round(totalCost / goodQty, 4);

            EntryLimits.Total(totalCost, "Total production cost");

            await _stockService.PostAsync(
                new StockPostingRequest
                {
                    ItemId = order.FinishedItemId,
                    WarehouseId = order.OutputWarehouseId,
                    Type = MovementType.ProductionOutput,
                    QtyBase = goodQty,
                    UnitCost = unitCost,
                    Date = completionDate.Date,
                    ReferenceType = DocumentTypes.Production,
                    ReferenceId = order.Id,
                    ReferenceNo = order.ProdNo,
                    Remarks = Trim(remarks, 300) ?? $"Output from {order.ProdNo}"
                },
                cancellationToken);

            order.GoodQtyBase = goodQty;
            order.ScrapQtyBase = scrapQty;
            order.MaterialCost = materialCost;
            order.LaborCost = labor;
            order.OverheadCost = overhead;
            order.TotalCost = totalCost;
            order.UnitCost = unitCost;
            order.Status = ProductionOrderStatus.Completed;
            order.CompletedAtUtc = DateTime.UtcNow;

            if (!string.IsNullOrWhiteSpace(remarks))
            {
                order.Remarks = string.IsNullOrWhiteSpace(order.Remarks)
                    ? Trim(remarks, 500)
                    : Trim($"{order.Remarks} | {remarks.Trim()}", 500);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "Stock was changed by another user while completing the production order. Try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<ProductionOrderDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.ProductionOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (header is null)
        {
            return null;
        }

        var finishedItem = await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.Id == header.FinishedItemId)
            .Select(i => new
            {
                i.Code,
                i.Name,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .FirstOrDefaultAsync(cancellationToken);

        var bom = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .Where(b => b.Id == header.BomId)
            .Select(b => new { b.BomCode, b.Version })
            .FirstOrDefaultAsync(cancellationToken);

        var warehouses = await _dbContext.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == header.SourceWarehouseId || w.Id == header.OutputWarehouseId)
            .ToDictionaryAsync(w => w.Id, w => w.Name, cancellationToken);

        string? soNo = null;
        if (header.SalesOrderId.HasValue)
        {
            soNo = await _dbContext.SalesOrders
                .AsNoTracking()
                .Where(s => s.Id == header.SalesOrderId.Value)
                .Select(s => s.SoNo)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var matData = await _dbContext.ProductionOrderMaterials
            .AsNoTracking()
            .Where(m => m.ProdOrderId == id)
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken);

        var compIds = matData.Select(m => m.ItemId).Distinct().ToArray();

        var components = await _dbContext.Items
            .AsNoTracking()
            .Where(i => compIds.Contains(i.Id))
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var stockByItem = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => b.WarehouseId == header.SourceWarehouseId && compIds.Contains(b.ItemId))
            .ToDictionaryAsync(b => b.ItemId, b => b.QtyOnHand, cancellationToken);

        var materialRows = matData
            .Select(m =>
            {
                components.TryGetValue(m.ItemId, out var comp);
                var netIssued = Math.Max(0m, m.IssuedQtyBase - m.ReturnedQtyBase);
                var netCost = Math.Max(0m, m.IssuedCost - m.ReturnedCost);
                var available = Math.Max(0m, stockByItem.GetValueOrDefault(m.ItemId));
                var remainingReq = Math.Max(0m, m.RequiredQtyBase - netIssued);
                var shortage = Math.Max(0m, remainingReq - available);

                return new ProductionOrderMaterialRow(
                    m.Id,
                    m.ItemId,
                    comp?.Code ?? string.Empty,
                    comp?.Name ?? string.Empty,
                    comp?.BaseUom ?? string.Empty,
                    m.RequiredQtyBase,
                    m.IssuedQtyBase,
                    m.ReturnedQtyBase,
                    netIssued,
                    m.IssuedCost,
                    m.ReturnedCost,
                    netCost,
                    available,
                    shortage);
            })
            .ToList();

        return new ProductionOrderDetails(
            header.Id,
            header.ProdNo,
            header.OrderDate,
            header.FinishedItemId,
            finishedItem?.Code ?? string.Empty,
            finishedItem?.Name ?? string.Empty,
            finishedItem?.BaseUom ?? string.Empty,
            header.BomId,
            bom?.BomCode ?? string.Empty,
            bom?.Version ?? 1,
            header.PlannedQtyBase,
            header.Status,
            header.PlannedStart,
            header.PlannedEnd,
            header.SourceWarehouseId,
            warehouses.GetValueOrDefault(header.SourceWarehouseId, string.Empty),
            header.OutputWarehouseId,
            warehouses.GetValueOrDefault(header.OutputWarehouseId, string.Empty),
            header.GoodQtyBase,
            header.ScrapQtyBase,
            header.MaterialCost,
            header.LaborCost,
            header.OverheadCost,
            header.TotalCost,
            header.UnitCost,
            header.SalesOrderId,
            soNo,
            header.Remarks,
            header.ReleasedAtUtc,
            header.CompletedAtUtc,
            materialRows);
    }

    public async Task<IPagedList<ProductionOrderListRow>> SearchAsync(
        ProductionOrderSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var orders =
            from p in _dbContext.ProductionOrders.AsNoTracking()
            join i in _dbContext.Items.AsNoTracking() on p.FinishedItemId equals i.Id
            join b in _dbContext.BillOfMaterials.AsNoTracking() on p.BomId equals b.Id
            select new
            {
                p,
                FinishedItem = i.Code + " — " + i.Name,
                b.BomCode
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            orders = orders.Where(x =>
                x.p.ProdNo.Contains(search)
                || x.FinishedItem.Contains(search)
                || x.BomCode.Contains(search));
        }

        if (Enum.TryParse<ProductionOrderStatus>(query.Status, ignoreCase: true, out var status))
        {
            orders = orders.Where(x => x.p.Status == status);
        }

        if (query.FinishedItemId.HasValue)
        {
            orders = orders.Where(x => x.p.FinishedItemId == query.FinishedItemId.Value);
        }

        orders = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("prodno", "asc") => orders.OrderBy(x => x.p.ProdNo),
            ("prodno", _) => orders.OrderByDescending(x => x.p.ProdNo),
            ("finisheditem", "asc") => orders.OrderBy(x => x.FinishedItem).ThenByDescending(x => x.p.Id),
            ("finisheditem", _) => orders.OrderByDescending(x => x.FinishedItem).ThenByDescending(x => x.p.Id),
            ("status", "asc") => orders.OrderBy(x => x.p.Status).ThenByDescending(x => x.p.OrderDate),
            ("status", _) => orders.OrderByDescending(x => x.p.Status).ThenByDescending(x => x.p.OrderDate),
            ("orderdate", "asc") => orders.OrderBy(x => x.p.OrderDate).ThenBy(x => x.p.Id),
            _ => orders.OrderByDescending(x => x.p.OrderDate).ThenByDescending(x => x.p.Id)
        };

        var page = await orders
            .Select(x => new
            {
                x.p.Id,
                x.p.ProdNo,
                x.p.OrderDate,
                x.FinishedItem,
                x.BomCode,
                x.p.PlannedQtyBase,
                x.p.GoodQtyBase,
                x.p.Status,
                x.p.UnitCost
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new ProductionOrderListRow(
                x.Id,
                x.ProdNo,
                x.OrderDate,
                x.FinishedItem,
                x.BomCode,
                x.PlannedQtyBase,
                x.GoodQtyBase,
                x.Status.DisplayName(),
                x.UnitCost))
            .ToList();

        return PagedList<ProductionOrderListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
