using System.Globalization;
using IMS.Core.Constants;
using IMS.Core.Domain.Configuration;
using IMS.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace IMS.Service.Configuration;

public interface ISettingService
{
    Task<IReadOnlyList<Setting>> GetAllAsync();

    Task<string?> GetValueAsync(string name);

    Task<bool> GetBooleanAsync(string name, bool defaultValue = false);

    Task<decimal> GetDecimalAsync(string name, decimal defaultValue = 0m);

    Task SetAsync(string name, string value, string? description = null);

    Task<bool> AllowNegativeStockAsync();
}

public class SettingService : ISettingService
{
    private readonly AppDbContext _dbContext;

    public SettingService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<Setting>> GetAllAsync() =>
        await _dbContext.Settings.AsNoTracking().OrderBy(s => s.Name).ToListAsync();

    public async Task<string?> GetValueAsync(string name) =>
        await _dbContext.Settings
            .AsNoTracking()
            .Where(s => s.Name == name)
            .Select(s => s.Value)
            .FirstOrDefaultAsync();

    public async Task<bool> GetBooleanAsync(string name, bool defaultValue = false)
    {
        var value = await GetValueAsync(name);
        return bool.TryParse(value, out var parsed) ? parsed : defaultValue;
    }

    public async Task<decimal> GetDecimalAsync(string name, decimal defaultValue = 0m)
    {
        var value = await GetValueAsync(name);
        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : defaultValue;
    }

    public async Task SetAsync(string name, string value, string? description = null)
    {
        var setting = await _dbContext.Settings.FirstOrDefaultAsync(s => s.Name == name);

        if (setting is null)
        {
            _dbContext.Settings.Add(new Setting { Name = name, Value = value, Description = description });
        }
        else
        {
            setting.Value = value;
            if (description is not null)
            {
                setting.Description = description;
            }
        }

        await _dbContext.SaveChangesAsync();
    }

    public Task<bool> AllowNegativeStockAsync() => GetBooleanAsync(SettingNames.AllowNegativeStock);
}
