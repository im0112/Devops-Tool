using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.Configuration;

/// <summary>
/// Reads and writes config.json under %AppData%\WorkReportTool, outside the
/// install folder so it survives app updates/reinstalls.
/// </summary>
public sealed class JsonAppConfigProvider : IAppConfigProvider
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Enum values (e.g. ParentTitleStrategy) serialize as their name,
        // not a raw number — config.json is meant to be easy to hand-edit.
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _configPath;

    public JsonAppConfigProvider()
    {
        var appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WorkReportTool");
        Directory.CreateDirectory(appDataDir);
        _configPath = Path.Combine(appDataDir, "config.json");
    }

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_configPath))
        {
            return new AppConfig();
        }

        await using var stream = File.OpenRead(_configPath);
        var config = await JsonSerializer.DeserializeAsync<AppConfig>(stream, SerializerOptions, cancellationToken);
        return config ?? new AppConfig();
    }

    public async Task SaveAsync(AppConfig config, CancellationToken cancellationToken = default)
    {
        await using var stream = File.Create(_configPath);
        await JsonSerializer.SerializeAsync(stream, config, SerializerOptions, cancellationToken);
    }
}
