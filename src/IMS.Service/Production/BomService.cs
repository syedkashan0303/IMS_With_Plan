using IMS.Core.Constants;
using IMS.Core.Domain.Production;
using IMS.Core.Enums;
using IMS.Core.Exceptions;
using IMS.Core.PagedList;
using IMS.Service.Configuration;
using IMS.Service.Data;
using IMS.Service.Validation;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.Service.Production;

public sealed record BomLineInput(
    int ComponentItemId,
    decimal QtyBase,
    decimal ScrapPercent,
    string? Remarks = null);

public sealed record BomResult(int Id, string BomCode, int Version);

public sealed record BomItemOption(
    int Id,
    string Code,
    string Name,
    ItemType ItemType,
    string BaseUom);

public sealed record BomSummary(
    int ActiveBoms,
    int TotalVersions,
    int ItemsWithoutBom);

public sealed record BomListRow(
    int Id,
    string BomCode,
    string FinishedItemCode,
    string FinishedItemName,
    int Version,
    decimal OutputQtyBase,
    string BaseUom,
    bool IsActive,
    DateTime EffectiveFrom,
    int LineCount);

public sealed record BomLineRow(
    int Id,
    int ComponentItemId,
    string ComponentCode,
    string ComponentName,
    ItemType ComponentType,
    string BaseUom,
    decimal QtyBase,
    decimal ScrapPercent,
    string? Remarks);

public sealed record BomDetails(
    int Id,
    string BomCode,
    int FinishedItemId,
    string FinishedItemCode,
    string FinishedItemName,
    string BaseUom,
    int Version,
    decimal OutputQtyBase,
    bool IsActive,
    DateTime EffectiveFrom,
    string? Notes,
    bool IsUsedInProduction,
    IReadOnlyList<BomLineRow> Lines);

public sealed record BomExplosionNode(
    int Level,
    int ItemId,
    string Code,
    string Name,
    ItemType ItemType,
    string BaseUom,
    decimal QtyRequiredBase,
    decimal ScrapPercent,
    bool IsSubAssembly,
    int? BomId,
    string? BomCode,
    int? BomVersion);

public sealed record BomRawRequirement(
    int ItemId,
    string Code,
    string Name,
    ItemType ItemType,
    string BaseUom,
    decimal TotalRequiredQtyBase,
    decimal AvailableQtyBase,
    decimal ShortageQtyBase);

public sealed record BomExplosionResult(
    int FinishedItemId,
    string FinishedItemCode,
    string FinishedItemName,
    string BaseUom,
    decimal TargetQtyBase,
    int RootBomId,
    string RootBomCode,
    int RootBomVersion,
    IReadOnlyList<BomExplosionNode> Tree,
    IReadOnlyList<BomRawRequirement> RawMaterials);

public sealed class BomSearchQuery
{
    public string? Search { get; set; }

    public bool? IsActive { get; set; }

    public int PageIndex { get; set; } = 1;

    public int PageSize { get; set; } = 10;

    public string? SortColumn { get; set; }

    public string? SortDirection { get; set; }
}

public interface IBomService
{
    Task<BomResult> CreateAsync(
        int finishedItemId,
        decimal outputQtyBase,
        DateTime effectiveFrom,
        bool isActive,
        string? notes,
        IReadOnlyList<BomLineInput> lines,
        CancellationToken cancellationToken = default);

    Task<BomResult> UpdateAsync(
        int id,
        decimal outputQtyBase,
        DateTime effectiveFrom,
        bool isActive,
        string? notes,
        IReadOnlyList<BomLineInput> lines,
        CancellationToken cancellationToken = default);

    Task<BomResult> CreateNewVersionAsync(int sourceBomId, CancellationToken cancellationToken = default);

    Task ActivateAsync(int id, CancellationToken cancellationToken = default);

    Task<BomDetails?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<BomDetails?> GetActiveForItemAsync(int finishedItemId, CancellationToken cancellationToken = default);

    Task<BomExplosionResult> ExplodeAsync(
        int finishedItemId,
        decimal targetQtyBase,
        CancellationToken cancellationToken = default);

    Task<IPagedList<BomListRow>> SearchAsync(
        BomSearchQuery query,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BomItemOption>> GetFinishedItemOptionsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BomItemOption>> GetAvailableFinishedItemOptionsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BomItemOption>> GetItemsWithActiveBomOptionsAsync(CancellationToken cancellationToken = default);

    Task<bool> HasAnyBomAsync(int finishedItemId, CancellationToken cancellationToken = default);

    Task<BomSummary> GetSummaryAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BomItemOption>> GetComponentItemOptionsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Bill of materials (plan §8.6): batch recipes, versioning (only one active version per finished
/// item; used BOMs are immutable), and recursive multi-level explosion with cycle detection.
/// </summary>
public class BomService : IBomService
{
    private const int MaxLines = 500;
    private const int MaxDepth = 20;

    private readonly AppDbContext _dbContext;
    private readonly IDocumentSequenceService _documentSequence;

    public BomService(AppDbContext dbContext, IDocumentSequenceService documentSequence)
    {
        _dbContext = dbContext;
        _documentSequence = documentSequence;
    }

    public async Task<BomResult> CreateAsync(
        int finishedItemId,
        decimal outputQtyBase,
        DateTime effectiveFrom,
        bool isActive,
        string? notes,
        IReadOnlyList<BomLineInput> lines,
        CancellationToken cancellationToken = default)
    {
        ValidateHeader(outputQtyBase, effectiveFrom);
        var finishedItem = await EnsureValidFinishedItemAsync(finishedItemId, cancellationToken);
        var validatedLines = await ValidateLinesAsync(finishedItemId, lines, cancellationToken);

        await EnsureNoCyclesAsync(finishedItemId, validatedLines.Select(l => l.ComponentItemId), cancellationToken);

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var nextVersion = (await _dbContext.BillOfMaterials
                .Where(b => b.FinishedItemId == finishedItemId)
                .MaxAsync(b => (int?)b.Version, cancellationToken) ?? 0) + 1;

            if (isActive)
            {
                await DeactivateOtherVersionsAsync(finishedItemId, excludeBomId: null, cancellationToken);
            }

            var bomCode = await _documentSequence.NextAsync(
                DocumentTypes.Bom,
                DocumentTypes.Bom,
                effectiveFrom,
                cancellationToken);

            var bom = new BillOfMaterials
            {
                BomCode = bomCode,
                FinishedItemId = finishedItem.Id,
                Version = nextVersion,
                OutputQtyBase = decimal.Round(outputQtyBase, 4),
                IsActive = isActive,
                EffectiveFrom = effectiveFrom.Date,
                Notes = Trim(notes, 500)
            };

            foreach (var line in validatedLines)
            {
                bom.Lines.Add(new BomLine
                {
                    ComponentItemId = line.ComponentItemId,
                    QtyBase = decimal.Round(line.QtyBase, 4),
                    ScrapPercent = decimal.Round(line.ScrapPercent, 4),
                    Remarks = Trim(line.Remarks, 300)
                });
            }

            _dbContext.BillOfMaterials.Add(bom);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new BomResult(bom.Id, bom.BomCode, bom.Version);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(
                "The BOM code or version conflicted with another save. Reload the page and try again.");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<BomResult> UpdateAsync(
        int id,
        decimal outputQtyBase,
        DateTime effectiveFrom,
        bool isActive,
        string? notes,
        IReadOnlyList<BomLineInput> lines,
        CancellationToken cancellationToken = default)
    {
        ValidateHeader(outputQtyBase, effectiveFrom);

        var bom = await _dbContext.BillOfMaterials
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        if (bom is null)
        {
            throw new BusinessException("The bill of materials was not found.");
        }

        var isUsed = await _dbContext.ProductionOrders
            .AnyAsync(p => p.BomId == id && p.Status != ProductionOrderStatus.Cancelled, cancellationToken);

        if (isUsed)
        {
            throw new BusinessException(
                "This BOM has already been used in a production order and cannot be edited. Create a new version instead.");
        }

        var validatedLines = await ValidateLinesAsync(bom.FinishedItemId, lines, cancellationToken);
        await EnsureNoCyclesAsync(bom.FinishedItemId, validatedLines.Select(l => l.ComponentItemId), cancellationToken);

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            if (isActive)
            {
                await DeactivateOtherVersionsAsync(bom.FinishedItemId, excludeBomId: bom.Id, cancellationToken);
            }

            bom.OutputQtyBase = decimal.Round(outputQtyBase, 4);
            bom.EffectiveFrom = effectiveFrom.Date;
            bom.IsActive = isActive;
            bom.Notes = Trim(notes, 500);

            _dbContext.BomLines.RemoveRange(bom.Lines);
            bom.Lines.Clear();

            foreach (var line in validatedLines)
            {
                bom.Lines.Add(new BomLine
                {
                    ComponentItemId = line.ComponentItemId,
                    QtyBase = decimal.Round(line.QtyBase, 4),
                    ScrapPercent = decimal.Round(line.ScrapPercent, 4),
                    Remarks = Trim(line.Remarks, 300)
                });
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return new BomResult(bom.Id, bom.BomCode, bom.Version);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<BomResult> CreateNewVersionAsync(int sourceBomId, CancellationToken cancellationToken = default)
    {
        var source = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == sourceBomId, cancellationToken);

        if (source is null)
        {
            throw new BusinessException("The source bill of materials was not found.");
        }

        var lines = source.Lines
            .OrderBy(l => l.Id)
            .Select(l => new BomLineInput(l.ComponentItemId, l.QtyBase, l.ScrapPercent, l.Remarks))
            .ToList();

        return await CreateAsync(
            source.FinishedItemId,
            source.OutputQtyBase,
            DateTime.Today,
            isActive: true,
            source.Notes,
            lines,
            cancellationToken);
    }

    public async Task ActivateAsync(int id, CancellationToken cancellationToken = default)
    {
        var bom = await _dbContext.BillOfMaterials
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        if (bom is null)
        {
            throw new BusinessException("The bill of materials was not found.");
        }

        if (bom.IsActive)
        {
            return;
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            await DeactivateOtherVersionsAsync(bom.FinishedItemId, excludeBomId: bom.Id, cancellationToken);
            bom.IsActive = true;
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<BomDetails?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

        return header is null ? null : await BuildDetailsAsync(header, cancellationToken);
    }

    public async Task<BomDetails?> GetActiveForItemAsync(
        int finishedItemId,
        CancellationToken cancellationToken = default)
    {
        var header = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .Where(b => b.FinishedItemId == finishedItemId && b.IsActive)
            .OrderByDescending(b => b.Version)
            .FirstOrDefaultAsync(cancellationToken);

        return header is null ? null : await BuildDetailsAsync(header, cancellationToken);
    }

    public async Task<BomExplosionResult> ExplodeAsync(
        int finishedItemId,
        decimal targetQtyBase,
        CancellationToken cancellationToken = default)
    {
        if (targetQtyBase <= 0m)
        {
            throw new BusinessException("Target quantity must be greater than zero.");
        }

        EntryLimits.Qty(targetQtyBase, "Target quantity");

        var rootItem = await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.Id == finishedItemId)
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (rootItem is null)
        {
            throw new BusinessException("The item was not found.");
        }

        var activeBoms = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .Include(b => b.Lines)
            .Where(b => b.IsActive)
            .OrderByDescending(b => b.Version)
            .ToListAsync(cancellationToken);

        var bomByItem = activeBoms
            .GroupBy(b => b.FinishedItemId)
            .ToDictionary(g => g.Key, g => g.First());

        if (!bomByItem.TryGetValue(finishedItemId, out var rootBom))
        {
            throw new BusinessException($"Item '{rootItem.Code}' does not have an active bill of materials.");
        }

        var allItemIds = activeBoms
            .SelectMany(b => b.Lines.Select(l => l.ComponentItemId))
            .Append(finishedItemId)
            .Distinct()
            .ToArray();

        var itemsById = await _dbContext.Items
            .AsNoTracking()
            .Where(i => allItemIds.Contains(i.Id))
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                i.ItemType,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var tree = new List<BomExplosionNode>();
        var rawTotals = new Dictionary<int, decimal>();
        var visiting = new HashSet<int> { finishedItemId };

        void ExplodeChildren(BillOfMaterials currentBom, decimal parentTargetQty, int level)
        {
            if (level > MaxDepth)
            {
                throw new BusinessException("BOM nesting exceeds the maximum supported depth.");
            }

            foreach (var line in currentBom.Lines.OrderBy(l => l.Id))
            {
                if (!visiting.Add(line.ComponentItemId))
                {
                    var cyclicCode = itemsById.TryGetValue(line.ComponentItemId, out var ci)
                        ? ci.Code
                        : line.ComponentItemId.ToString();
                    throw new BusinessException(
                        $"Circular BOM reference detected involving item '{cyclicCode}'.");
                }

                try
                {
                    var needBase = decimal.Round(
                        line.QtyBase * (parentTargetQty / currentBom.OutputQtyBase) * (1m + (line.ScrapPercent / 100m)),
                        4);

                    var comp = itemsById[line.ComponentItemId];
                    var hasSubBom = bomByItem.TryGetValue(line.ComponentItemId, out var subBom);

                    tree.Add(new BomExplosionNode(
                        level,
                        comp.Id,
                        comp.Code,
                        comp.Name,
                        comp.ItemType,
                        comp.BaseUom,
                        needBase,
                        line.ScrapPercent,
                        hasSubBom,
                        subBom?.Id,
                        subBom?.BomCode,
                        subBom?.Version));

                    if (hasSubBom && subBom is not null)
                    {
                        ExplodeChildren(subBom, needBase, level + 1);
                    }
                    else
                    {
                        rawTotals[comp.Id] = rawTotals.GetValueOrDefault(comp.Id) + needBase;
                    }
                }
                finally
                {
                    visiting.Remove(line.ComponentItemId);
                }
            }
        }

        ExplodeChildren(rootBom, targetQtyBase, 1);

        var rawIds = rawTotals.Keys.ToArray();
        var stockByItem = await _dbContext.StockBalances
            .AsNoTracking()
            .Where(b => rawIds.Contains(b.ItemId))
            .GroupBy(b => b.ItemId)
            .Select(g => new { ItemId = g.Key, Qty = g.Sum(x => x.QtyOnHand) })
            .ToDictionaryAsync(x => x.ItemId, x => x.Qty, cancellationToken);

        var rawList = rawTotals
            .Select(pair =>
            {
                var item = itemsById[pair.Key];
                var available = Math.Max(0m, stockByItem.GetValueOrDefault(pair.Key));
                var shortage = Math.Max(0m, pair.Value - available);

                return new BomRawRequirement(
                    item.Id,
                    item.Code,
                    item.Name,
                    item.ItemType,
                    item.BaseUom,
                    decimal.Round(pair.Value, 4),
                    decimal.Round(available, 4),
                    decimal.Round(shortage, 4));
            })
            .OrderBy(r => r.Code)
            .ToList();

        return new BomExplosionResult(
            rootItem.Id,
            rootItem.Code,
            rootItem.Name,
            rootItem.BaseUom,
            targetQtyBase,
            rootBom.Id,
            rootBom.BomCode,
            rootBom.Version,
            tree,
            rawList);
    }

    public async Task<IPagedList<BomListRow>> SearchAsync(
        BomSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        var boms =
            from b in _dbContext.BillOfMaterials.AsNoTracking()
            join i in _dbContext.Items.AsNoTracking() on b.FinishedItemId equals i.Id
            join u in _dbContext.UnitsOfMeasure.AsNoTracking() on i.BaseUomId equals u.Id
            select new
            {
                b,
                ItemCode = i.Code,
                ItemName = i.Name,
                BaseUom = u.Name
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            boms = boms.Where(x =>
                x.b.BomCode.Contains(search)
                || x.ItemCode.Contains(search)
                || x.ItemName.Contains(search));
        }

        if (query.IsActive.HasValue)
        {
            boms = boms.Where(x => x.b.IsActive == query.IsActive.Value);
        }

        boms = (query.SortColumn?.ToLowerInvariant(), query.SortDirection?.ToLowerInvariant()) switch
        {
            ("bomcode", "asc") => boms.OrderBy(x => x.b.BomCode),
            ("bomcode", _) => boms.OrderByDescending(x => x.b.BomCode),
            ("finisheditem", "asc") => boms.OrderBy(x => x.ItemCode).ThenByDescending(x => x.b.Version),
            ("finisheditem", _) => boms.OrderByDescending(x => x.ItemCode).ThenByDescending(x => x.b.Version),
            ("version", "asc") => boms.OrderBy(x => x.b.Version),
            ("version", _) => boms.OrderByDescending(x => x.b.Version),
            _ => boms.OrderByDescending(x => x.b.IsActive).ThenBy(x => x.ItemCode).ThenByDescending(x => x.b.Version)
        };

        var page = await boms
            .Select(x => new
            {
                x.b.Id,
                x.b.BomCode,
                x.ItemCode,
                x.ItemName,
                x.b.Version,
                x.b.OutputQtyBase,
                x.BaseUom,
                x.b.IsActive,
                x.b.EffectiveFrom,
                LineCount = _dbContext.BomLines.Count(l => l.BomId == x.b.Id)
            })
            .ToPagedListAsync(query.PageIndex, query.PageSize, cancellationToken);

        var rows = page
            .Select(x => new BomListRow(
                x.Id,
                x.BomCode,
                x.ItemCode,
                x.ItemName,
                x.Version,
                x.OutputQtyBase,
                x.BaseUom,
                x.IsActive,
                x.EffectiveFrom,
                x.LineCount))
            .ToList();

        return PagedList<BomListRow>.FromPage(rows, page.PageIndex, page.PageSize, page.TotalCount);
    }

    public async Task<IReadOnlyList<BomItemOption>> GetFinishedItemOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive && (i.ItemType == ItemType.Finished || i.ItemType == ItemType.SemiFinished))
            .OrderBy(i => i.Code)
            .Select(i => new BomItemOption(
                i.Id,
                i.Code,
                i.Name,
                i.ItemType,
                i.BaseUom != null ? i.BaseUom.Name : string.Empty))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BomItemOption>> GetAvailableFinishedItemOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive
                        && (i.ItemType == ItemType.Finished || i.ItemType == ItemType.SemiFinished)
                        && !_dbContext.BillOfMaterials.Any(b => b.FinishedItemId == i.Id))
            .OrderBy(i => i.Code)
            .Select(i => new BomItemOption(
                i.Id,
                i.Code,
                i.Name,
                i.ItemType,
                i.BaseUom != null ? i.BaseUom.Name : string.Empty))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BomItemOption>> GetItemsWithActiveBomOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive
                        && (i.ItemType == ItemType.Finished || i.ItemType == ItemType.SemiFinished)
                        && _dbContext.BillOfMaterials.Any(b => b.FinishedItemId == i.Id && b.IsActive))
            .OrderBy(i => i.Code)
            .Select(i => new BomItemOption(
                i.Id,
                i.Code,
                i.Name,
                i.ItemType,
                i.BaseUom != null ? i.BaseUom.Name : string.Empty))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasAnyBomAsync(int finishedItemId, CancellationToken cancellationToken = default) =>
        await _dbContext.BillOfMaterials
            .AsNoTracking()
            .AnyAsync(b => b.FinishedItemId == finishedItemId, cancellationToken);

    public async Task<BomSummary> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var activeBoms = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .CountAsync(b => b.IsActive, cancellationToken);

        var totalVersions = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var itemsWithoutBom = await _dbContext.Items
            .AsNoTracking()
            .CountAsync(i => i.IsActive
                             && (i.ItemType == ItemType.Finished || i.ItemType == ItemType.SemiFinished)
                             && !_dbContext.BillOfMaterials.Any(b => b.FinishedItemId == i.Id),
                cancellationToken);

        return new BomSummary(activeBoms, totalVersions, itemsWithoutBom);
    }

    public async Task<IReadOnlyList<BomItemOption>> GetComponentItemOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _dbContext.Items
            .AsNoTracking()
            .Where(i => i.IsActive)
            .OrderBy(i => i.Code)
            .Select(i => new BomItemOption(
                i.Id,
                i.Code,
                i.Name,
                i.ItemType,
                i.BaseUom != null ? i.BaseUom.Name : string.Empty))
            .ToListAsync(cancellationToken);
    }

    private async Task<BomDetails> BuildDetailsAsync(BillOfMaterials header, CancellationToken cancellationToken)
    {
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

        var lineData = await _dbContext.BomLines
            .AsNoTracking()
            .Where(l => l.BomId == header.Id)
            .OrderBy(l => l.Id)
            .ToListAsync(cancellationToken);

        var compIds = lineData.Select(l => l.ComponentItemId).Distinct().ToArray();

        var components = await _dbContext.Items
            .AsNoTracking()
            .Where(i => compIds.Contains(i.Id))
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                i.ItemType,
                BaseUom = i.BaseUom != null ? i.BaseUom.Name : string.Empty
            })
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        var isUsed = await _dbContext.ProductionOrders
            .AnyAsync(p => p.BomId == header.Id && p.Status != ProductionOrderStatus.Cancelled, cancellationToken);

        var lines = lineData
            .Select(l =>
            {
                components.TryGetValue(l.ComponentItemId, out var comp);
                return new BomLineRow(
                    l.Id,
                    l.ComponentItemId,
                    comp?.Code ?? string.Empty,
                    comp?.Name ?? string.Empty,
                    comp?.ItemType ?? ItemType.RawMaterial,
                    comp?.BaseUom ?? string.Empty,
                    l.QtyBase,
                    l.ScrapPercent,
                    l.Remarks);
            })
            .ToList();

        return new BomDetails(
            header.Id,
            header.BomCode,
            header.FinishedItemId,
            finishedItem?.Code ?? string.Empty,
            finishedItem?.Name ?? string.Empty,
            finishedItem?.BaseUom ?? string.Empty,
            header.Version,
            header.OutputQtyBase,
            header.IsActive,
            header.EffectiveFrom,
            header.Notes,
            isUsed,
            lines);
    }

    private async Task DeactivateOtherVersionsAsync(
        int finishedItemId,
        int? excludeBomId,
        CancellationToken cancellationToken)
    {
        var others = await _dbContext.BillOfMaterials
            .Where(b => b.FinishedItemId == finishedItemId
                        && b.IsActive
                        && (!excludeBomId.HasValue || b.Id != excludeBomId.Value))
            .ToListAsync(cancellationToken);

        foreach (var other in others)
        {
            other.IsActive = false;
        }
    }

    private async Task<IMS.Core.Domain.Masters.Item> EnsureValidFinishedItemAsync(
        int finishedItemId,
        CancellationToken cancellationToken)
    {
        var item = await _dbContext.Items
            .FirstOrDefaultAsync(i => i.Id == finishedItemId, cancellationToken);

        if (item is null)
        {
            throw new BusinessException("The finished item was not found.");
        }

        if (!item.IsActive)
        {
            throw new BusinessException("An inactive item cannot have a bill of materials.");
        }

        if (item.ItemType is not (ItemType.Finished or ItemType.SemiFinished))
        {
            throw new BusinessException("Only finished or semi-finished items can have a bill of materials.");
        }

        return item;
    }

    private async Task<List<BomLineInput>> ValidateLinesAsync(
        int finishedItemId,
        IReadOnlyList<BomLineInput> lines,
        CancellationToken cancellationToken)
    {
        if (lines is null || lines.Count == 0)
        {
            throw new BusinessException("Add at least one component to the bill of materials.");
        }

        if (lines.Count > MaxLines)
        {
            throw new BusinessException($"A maximum of {MaxLines} BOM lines can be saved at once.");
        }

        foreach (var line in lines)
        {
            if (line.ComponentItemId == finishedItemId)
            {
                throw new BusinessException("An item cannot be a component in its own bill of materials.");
            }

            if (line.QtyBase <= 0m)
            {
                throw new BusinessException("Component quantity must be greater than zero.");
            }

            EntryLimits.Qty(line.QtyBase, "Component quantity");

            if (line.ScrapPercent is < 0m or > 100m)
            {
                throw new BusinessException("Scrap percentage must be between 0 and 100.");
            }
        }

        if (lines.GroupBy(l => l.ComponentItemId).Any(g => g.Count() > 1))
        {
            throw new BusinessException("Each component item can appear only once in a bill of materials.");
        }

        var compIds = lines.Select(l => l.ComponentItemId).ToArray();
        var items = await _dbContext.Items
            .Where(i => compIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, cancellationToken);

        if (items.Count != compIds.Length)
        {
            throw new BusinessException("One or more component items were not found.");
        }

        if (items.Values.Any(i => !i.IsActive))
        {
            throw new BusinessException("An inactive component item cannot be used in a BOM.");
        }

        return lines.ToList();
    }

    private async Task EnsureNoCyclesAsync(
        int finishedItemId,
        IEnumerable<int> directComponents,
        CancellationToken cancellationToken)
    {
        var activeBoms = await _dbContext.BillOfMaterials
            .AsNoTracking()
            .Include(b => b.Lines)
            .Where(b => b.IsActive && b.FinishedItemId != finishedItemId)
            .ToListAsync(cancellationToken);

        var adjacency = activeBoms
            .GroupBy(b => b.FinishedItemId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(b => b.Version).First().Lines.Select(l => l.ComponentItemId).ToArray());

        adjacency[finishedItemId] = directComponents.Distinct().ToArray();

        var visited = new HashSet<int>();
        var stack = new HashSet<int>();

        bool HasCycle(int node)
        {
            if (stack.Contains(node))
            {
                return true;
            }

            if (!visited.Add(node))
            {
                return false;
            }

            stack.Add(node);
            if (adjacency.TryGetValue(node, out var neighbors))
            {
                foreach (var next in neighbors)
                {
                    if (HasCycle(next))
                    {
                        return true;
                    }
                }
            }

            stack.Remove(node);
            return false;
        }

        if (HasCycle(finishedItemId))
        {
            throw new BusinessException(
                "This BOM creates a circular dependency between items (A → B → A). Remove the cyclic component.");
        }
    }

    private static void ValidateHeader(decimal outputQtyBase, DateTime effectiveFrom)
    {
        if (outputQtyBase <= 0m)
        {
            throw new BusinessException("Batch output quantity must be greater than zero.");
        }

        EntryLimits.Qty(outputQtyBase, "Batch output quantity");

        if (effectiveFrom == default)
        {
            throw new BusinessException("Enter the effective date.");
        }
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
