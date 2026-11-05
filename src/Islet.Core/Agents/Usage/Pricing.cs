using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islet.Core.Agents.Usage;

/// <summary>One model's list prices in USD per million tokens; <see cref="Derived"/> names the fields not stated by the provider.</summary>
public sealed record ModelPrice(string Model, decimal Input, decimal Output, decimal Write5m, decimal Write1h, decimal Read, string[]? Derived);

public sealed record PriceTableFile(string AsOf, string? Source, ModelPrice[] Models);

/// <summary>
/// AGT-22: API-equivalent cost per reply from a price table (embedded pricing.json, as of its date),
/// optionally overridden per model by the owner's own file. A dated model id ("…-20251001") uses its
/// base model's prices; an unknown model has no cost (tokens are still counted).
/// </summary>
public sealed class PriceTable
{
    private const decimal Million = 1_000_000m;

    private readonly Dictionary<string, ModelPrice> _byModel;

    private PriceTable(string asOf, string? source, IEnumerable<ModelPrice> models)
    {
        AsOf = asOf;
        Source = source;
        _byModel = models.ToDictionary(m => m.Model, StringComparer.OrdinalIgnoreCase);
    }

    public static PriceTable Embedded { get; } = FromFile(ReadEmbedded()) ?? throw new InvalidOperationException("The price table isn't embedded.");

    public string AsOf { get; }

    public string? Source { get; }

    public IReadOnlyCollection<ModelPrice> Models => _byModel.Values;

    /// <summary>The embedded table with the override file's models laid over it (a broken override is ignored).</summary>
    public static PriceTable Load(string? overrideFile)
    {
        if (overrideFile is null || !File.Exists(overrideFile))
        {
            return Embedded;
        }

        try
        {
            if (FromFile(File.ReadAllText(overrideFile)) is { } custom)
            {
                var merged = Embedded._byModel.Values.ToDictionary(m => m.Model, StringComparer.OrdinalIgnoreCase);
                foreach (var model in custom.Models)
                {
                    merged[model.Model] = model;
                }

                return new PriceTable(custom.AsOf, custom.Source ?? "Your pricing.json", merged.Values);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable: fall back to the embedded prices.
        }

        return Embedded;
    }

    public static PriceTable? FromFile(string json)
    {
        try
        {
            var file = JsonSerializer.Deserialize(json, PricingJsonContext.Default.PriceTableFile);
            return file is { Models.Length: > 0 } ? new PriceTable(file.AsOf, file.Source, file.Models.Where(m => !string.IsNullOrWhiteSpace(m.Model))) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The price for a model id: exact, else the longest known id it starts with.</summary>
    public ModelPrice? For(string model)
    {
        if (string.IsNullOrEmpty(model))
        {
            return null;
        }

        if (_byModel.TryGetValue(model, out var exact))
        {
            return exact;
        }

        return _byModel.Values
            .Where(m => model.StartsWith(m.Model + "-", StringComparison.OrdinalIgnoreCase) || model.StartsWith(m.Model + "[", StringComparison.OrdinalIgnoreCase))
            .MaxBy(m => m.Model.Length);
    }

    /// <summary>API-equivalent USD for a reply, or null when the model isn't in the table.</summary>
    public decimal? Cost(UsageReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        return For(reply.Model) is { } p
            ? ((reply.Input * p.Input) + (reply.Output * p.Output) + (reply.CacheWrite5m * p.Write5m) + (reply.CacheWrite1h * p.Write1h) + (reply.CacheRead * p.Read)) / Million
            : null;
    }

    private static string ReadEmbedded()
    {
        using var stream = typeof(PriceTable).Assembly.GetManifestResourceStream("Islet.Core.Agents.Usage.pricing.json")
            ?? throw new InvalidOperationException("The price table isn't embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[JsonSerializable(typeof(PriceTableFile))]
public sealed partial class PricingJsonContext : JsonSerializerContext;
