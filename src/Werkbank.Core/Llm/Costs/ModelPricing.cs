using System.Globalization;

namespace Werkbank.Core.Llm.Costs;

/// <summary>Prices of one model in USD per million tokens; cache write is the 5-minute TTL.</summary>
public sealed record ModelPrice(decimal Input, decimal Output, decimal CacheRead, decimal CacheWrite)
{
    /// <summary>Price with the usual cache factors: read 0.1 × input, write 1.25 × input.</summary>
    public static ModelPrice WithDefaultCache(decimal input, decimal output) => new(input, output, input * 0.1m, input * 1.25m);

    public decimal Cost(TokenUsage usage) =>
        ((usage.InputTokens * Input)
            + (usage.OutputTokens * Output)
            + (usage.CacheReadInputTokens * CacheRead)
            + (usage.CacheCreationInputTokens * CacheWrite)) / 1_000_000m;
}

/// <summary>Price for prompts above a token threshold (Claude Haiku 5.5 above 100K tokens).</summary>
public sealed record PriceTier(long AbovePromptTokens, ModelPrice Price);

/// <summary>
/// Cost per model call (spec AK-5.2, plan.md, section 5). Built-in list prices, overridable with
/// <c>WERKBANK_MODEL_PRICES</c>. Unknown models have no cost instead of a guessed one.
/// </summary>
public sealed class ModelPricing
{
    private static readonly Dictionary<string, (ModelPrice Price, PriceTier? Tier)> BuiltIn = new(StringComparer.Ordinal)
    {
        ["claude-sonnet-5-5"] = (new ModelPrice(2.00m, 10.00m, 0.10m, 2.50m), null),
        ["claude-opus-5-5"] = (new ModelPrice(4.00m, 20.00m, 0.20m, 5.00m), null),
        ["claude-haiku-5-5"] = (ModelPrice.WithDefaultCache(0.10m, 0.50m), new PriceTier(100_000, ModelPrice.WithDefaultCache(0.50m, 2.50m))),
    };

    private readonly Dictionary<string, (ModelPrice Price, PriceTier? Tier)> prices;

    private ModelPricing(Dictionary<string, (ModelPrice Price, PriceTier? Tier)> prices) => this.prices = prices;

    public static ModelPricing Default { get; } = new(new(BuiltIn, StringComparer.Ordinal));

    public IReadOnlyCollection<string> KnownModels => prices.Keys;

    /// <summary>Built-in prices with the overrides of <c>WERKBANK_MODEL_PRICES</c>; an override replaces all tiers.</summary>
    public static ModelPricing WithOverrides(IReadOnlyDictionary<string, ModelPrice> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);

        var merged = new Dictionary<string, (ModelPrice Price, PriceTier? Tier)>(BuiltIn, StringComparer.Ordinal);
        foreach (var (model, price) in overrides)
        {
            merged[model] = (price, null);
        }

        return new ModelPricing(merged);
    }

    /// <summary>
    /// Parses <c>model=input,output[,cache_read,cache_write];…</c> (USD per million tokens, decimal point).
    /// Returns the errors instead of throwing, for the configuration report.
    /// </summary>
    public static (IReadOnlyDictionary<string, ModelPrice> Prices, IReadOnlyList<string> Errors) ParseOverrides(string? text)
    {
        var result = new Dictionary<string, ModelPrice>(StringComparer.Ordinal);
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return (result, errors);
        }

        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = entry.Split('=', 2, StringSplitOptions.TrimEntries);
            var numbers = parts.Length == 2 ? parts[1].Split(',', StringSplitOptions.TrimEntries) : [];
            var values = numbers.Select(Parse).ToList();
            if (parts.Length != 2 || parts[0].Length == 0 || numbers.Length is not (2 or 4) || values.Any(value => value is null))
            {
                errors.Add($"WERKBANK_MODEL_PRICES: «{entry}» ist ungültig (erwartet modell=input,output[,cache_read,cache_write]).");
                continue;
            }

            result[parts[0]] = values.Count == 2
                ? ModelPrice.WithDefaultCache(values[0]!.Value, values[1]!.Value)
                : new ModelPrice(values[0]!.Value, values[1]!.Value, values[2]!.Value, values[3]!.Value);
        }

        return (result, errors);
    }

    /// <summary>The base price of a model (without a price tier for long prompts), or null if it has none.</summary>
    public ModelPrice? PriceOf(string model) => prices.TryGetValue(model, out var entry) ? entry.Price : null;

    /// <summary>Cost in USD, or null if the model has no price.</summary>
    public decimal? Cost(string model, TokenUsage usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        if (!prices.TryGetValue(model, out var entry))
        {
            return null;
        }

        var price = entry.Tier is { } tier && usage.ContextTokens > tier.AbovePromptTokens ? tier.Price : entry.Price;
        return price.Cost(usage);
    }

    /// <summary>Cost of a response, each attempt at the price of the model that ran it; null if any model is unknown.</summary>
    public decimal? Cost(ModelResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);

        decimal total = 0;
        foreach (var attempt in response.Usage)
        {
            if (Cost(attempt.Model, attempt.Usage) is not { } cost)
            {
                return null;
            }

            total += cost;
        }

        return total;
    }

    private static decimal? Parse(string value) =>
        decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : null;
}
