using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Islet.Core.Tools;

/// <summary>"5 km in mi", "100 usd to inr": an amount, a unit, and the unit wanted.</summary>
public sealed record ConversionQuery(double Amount, string From, string To);

public static partial class ConversionText
{
    public static ConversionQuery? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Pattern().Match(text.Trim()) is not { Success: true } m
            || !double.TryParse(m.Groups[1].Value.Replace(",", string.Empty, StringComparison.Ordinal), NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
        {
            return null;
        }

        return new ConversionQuery(amount, m.Groups[2].Value.Trim(), m.Groups[3].Value.Trim());
    }

    [GeneratedRegex(@"^(-?[\d,]*\.?\d+)\s*([^\d\s][^\s]*(?:\s[a-zA-Z]+)?)\s+(?:in|to|as|into|=)\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();
}

/// <summary>
/// TLS-14: everyday units without a big library (owner decision, DECISIONS.md: UnitsNet is several MB
/// for units nobody converts from an island). Each unit is a factor to its kind's base unit;
/// temperature has offsets.
/// </summary>
public static class Units
{
    private sealed record Unit(string Kind, double Factor, string Name);

    private static readonly Dictionary<string, Unit> Known = Build();

    public static bool IsUnit(string name) => Known.ContainsKey(Normalize(name)) || Temperature(Normalize(name)) is not null;

    /// <summary>The converted amount and the target unit's display name, or null when the units don't match.</summary>
    public static (double Value, string Unit)? Convert(ConversionQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var from = Normalize(query.From);
        var to = Normalize(query.To);
        if (Temperature(from) is { } f && Temperature(to) is { } t)
        {
            var kelvin = f switch { 'c' => query.Amount + 273.15, 'f' => ((query.Amount - 32) * 5 / 9) + 273.15, _ => query.Amount };
            var value = t switch { 'c' => kelvin - 273.15, 'f' => ((kelvin - 273.15) * 9 / 5) + 32, _ => kelvin };
            return (value, t switch { 'c' => "°C", 'f' => "°F", _ => "K" });
        }

        return Known.TryGetValue(from, out var a) && Known.TryGetValue(to, out var b) && a.Kind == b.Kind
            ? (query.Amount * a.Factor / b.Factor, b.Name)
            : null;
    }

    private static char? Temperature(string unit) => unit switch
    {
        "c" or "°c" or "celsius" or "degc" => 'c',
        "f" or "°f" or "fahrenheit" or "degf" => 'f',
        "k" or "kelvin" => 'k',
        _ => null,
    };

    private static string Normalize(string unit) => unit.Trim().ToLowerInvariant().Replace("²", "2", StringComparison.Ordinal).Replace("³", "3", StringComparison.Ordinal);

    private static Dictionary<string, Unit> Build()
    {
        var all = new Dictionary<string, Unit>(StringComparer.Ordinal);
        void Add(string kind, double factor, string name, params string[] aliases)
        {
            foreach (var alias in aliases.Append(name))
            {
                all[Normalize(alias)] = new Unit(kind, factor, name);
            }
        }

        Add("length", 1e-3, "mm", "millimetre", "millimeter", "millimetres", "millimeters");
        Add("length", 1e-2, "cm", "centimetre", "centimeter", "centimetres", "centimeters");
        Add("length", 1, "m", "metre", "meter", "metres", "meters");
        Add("length", 1e3, "km", "kilometre", "kilometer", "kilometres", "kilometers");
        Add("length", 0.0254, "in", "inch", "inches", "\"");
        Add("length", 0.3048, "ft", "foot", "feet", "'");
        Add("length", 0.9144, "yd", "yard", "yards");
        Add("length", 1609.344, "mi", "mile", "miles");
        Add("length", 1852, "nmi", "nautical mile", "nautical miles");
        Add("mass", 1e-6, "mg", "milligram", "milligrams");
        Add("mass", 1e-3, "g", "gram", "grams");
        Add("mass", 1, "kg", "kilo", "kilos", "kilogram", "kilograms");
        Add("mass", 1000, "t", "tonne", "tonnes");
        Add("mass", 0.028349523125, "oz", "ounce", "ounces");
        Add("mass", 0.45359237, "lb", "lbs", "pound", "pounds");
        Add("mass", 6.35029318, "st", "stone");
        Add("volume", 1e-3, "ml", "millilitre", "milliliter", "millilitres", "milliliters");
        Add("volume", 1, "l", "litre", "liter", "litres", "liters");
        Add("volume", 3.785411784, "gal", "gallon", "gallons", "us gallon");
        Add("volume", 0.946352946, "qt", "quart", "quarts");
        Add("volume", 0.473176473, "pt", "pint", "pints");
        Add("volume", 0.2365882365, "cup", "cups");
        Add("volume", 0.0295735295625, "fl oz", "floz");
        Add("volume", 0.01478676478125, "tbsp", "tablespoon", "tablespoons");
        Add("volume", 0.00492892159375, "tsp", "teaspoon", "teaspoons");
        Add("area", 1e-4, "cm2", "sq cm");
        Add("area", 1, "m2", "sq m", "square metre", "square meter", "square metres", "square meters");
        Add("area", 1e6, "km2", "sq km");
        Add("area", 0.09290304, "ft2", "sq ft", "square foot", "square feet");
        Add("area", 4046.8564224, "acre", "acres");
        Add("area", 1e4, "ha", "hectare", "hectares");
        Add("speed", 1, "m/s", "mps");
        Add("speed", 1 / 3.6, "km/h", "kmh", "kph");
        Add("speed", 0.44704, "mph");
        Add("speed", 0.514444444, "knot", "knots", "kn");
        Add("time", 1e-3, "ms", "millisecond", "milliseconds");
        Add("time", 1, "s", "sec", "second", "seconds");
        Add("time", 60, "min", "minute", "minutes");
        Add("time", 3600, "h", "hr", "hour", "hours");
        Add("time", 86400, "day", "days");
        Add("time", 604800, "week", "weeks");
        Add("data", 1, "B", "byte", "bytes");
        Add("data", 1e3, "kB", "kilobyte", "kilobytes");
        Add("data", 1e6, "MB", "megabyte", "megabytes");
        Add("data", 1e9, "GB", "gigabyte", "gigabytes");
        Add("data", 1e12, "TB", "terabyte", "terabytes");
        Add("data", 1024, "KiB");
        Add("data", 1024d * 1024, "MiB");
        Add("data", 1024d * 1024 * 1024, "GiB");
        Add("energy", 1, "J", "joule", "joules");
        Add("energy", 1e3, "kJ", "kilojoule", "kilojoules");
        Add("energy", 4.184, "cal", "calorie", "calories");
        Add("energy", 4184, "kcal", "kilocalorie", "kilocalories");
        Add("energy", 3.6e6, "kWh");
        return all;
    }
}

/// <summary>TLS-15: reference rates for one base currency on one date (Frankfurter: the ECB's daily rates).</summary>
public sealed record CurrencyRates(string Base, DateOnly Date, IReadOnlyDictionary<string, double> Rates)
{
    /// <summary>Rates older than this are refreshed when a currency is next converted.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromHours(12);

    /// <summary>Frankfurter's current address (api.frankfurter.app moved here).</summary>
    public const string Address = "https://api.frankfurter.dev/v1/latest?base=EUR";

    public static bool IsCurrency(string code) => code.Trim().Length == 3 && code.Trim().All(char.IsAsciiLetter);

    public double? Convert(double amount, string from, string to)
    {
        double? Rate(string code) => string.Equals(code, Base, StringComparison.OrdinalIgnoreCase) ? 1 : Rates.TryGetValue(code.ToUpperInvariant(), out var r) ? r : null;
        return Rate(from) is { } a && Rate(to) is { } b ? amount / a * b : null;
    }

    /// <summary>Frankfurter's JSON: {"base":"EUR","date":"2026-11-04","rates":{"INR":97.1,…}}.</summary>
    public static CurrencyRates? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("base", out var b) || !root.TryGetProperty("date", out var d) || !root.TryGetProperty("rates", out var rates)
                || !DateOnly.TryParse(d.GetString(), CultureInfo.InvariantCulture, out var date))
            {
                return null;
            }

            var table = rates.EnumerateObject().Where(r => r.Value.ValueKind == JsonValueKind.Number).ToDictionary(r => r.Name.ToUpperInvariant(), r => r.Value.GetDouble(), StringComparer.Ordinal);
            return table.Count == 0 ? null : new CurrencyRates(b.GetString() ?? "EUR", date, table);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("base", Base);
            writer.WriteString("date", Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            writer.WriteStartObject("rates");
            foreach (var (code, rate) in Rates)
            {
                writer.WriteNumber(code, rate);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>TLS-16: QR codes as PNG (QRCoder, MIT), dark modules on white with the standard quiet zone.</summary>
public static class QrCodes
{
    /// <summary>QR codes hold about 2,900 bytes at the lowest error correction; Islet keeps some margin.</summary>
    public const int MaxLength = 2000;

    public static byte[]? Png(string? text, int pixelsPerModule = 10)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxLength)
        {
            return null;
        }

        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);
        return new QRCoder.PngByteQRCode(data).GetGraphic(pixelsPerModule);
    }

    /// <summary>The module grid (true = dark), with the quiet zone; for tests and custom drawing.</summary>
    public static bool[][] Modules(string text)
    {
        using var generator = new QRCoder.QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M);
        return [.. data.ModuleMatrix.Select(row => Enumerable.Range(0, row.Length).Select(i => row[i]).ToArray())];
    }
}
