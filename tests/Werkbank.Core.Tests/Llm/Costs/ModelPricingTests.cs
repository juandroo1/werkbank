using Werkbank.Core.Configuration;
using Werkbank.Core.Llm;
using Werkbank.Core.Llm.Costs;

namespace Werkbank.Core.Tests.Llm.Costs;

public class ModelPricingTests
{
    [Theory]
    [InlineData("claude-sonnet-5-5", 2.00, 10.00, 0.10, 2.50)]
    [InlineData("claude-opus-5-5", 4.00, 20.00, 0.20, 5.00)]
    [InlineData("claude-haiku-5-5", 0.10, 0.50, 0.01, 0.125)]
    public void Built_in_prices_per_million_tokens(string model, double input, double output, double cacheRead, double cacheWrite)
    {
        // 100'000 tokens stay within Haiku's lower tier; the cost is a tenth of the price per million.
        var pricing = ModelPricing.Default;
        const long Tokens = 100_000;

        Assert.Equal((decimal)input / 10, pricing.Cost(model, new TokenUsage(Tokens, 0, 0, 0)));
        Assert.Equal((decimal)output / 10, pricing.Cost(model, new TokenUsage(0, Tokens, 0, 0)));
        Assert.Equal((decimal)cacheRead / 10, pricing.Cost(model, new TokenUsage(0, 0, Tokens, 0)));
        Assert.Equal((decimal)cacheWrite / 10, pricing.Cost(model, new TokenUsage(0, 0, 0, Tokens)));
    }

    [Fact]
    public void Adds_up_all_token_kinds()
    {
        // 1'200 × 2 + 80 × 10 + 3'000 × 2.5 = 10'700 USD per million tokens
        Assert.Equal(0.0107m, ModelPricing.Default.Cost("claude-sonnet-5-5", new TokenUsage(1_200, 80, 0, 3_000)));
    }

    [Fact]
    public void Haiku_costs_more_above_100k_prompt_tokens()
    {
        var below = ModelPricing.Default.Cost("claude-haiku-5-5", new TokenUsage(60_000, 1_000, 40_000, 0));
        var above = ModelPricing.Default.Cost("claude-haiku-5-5", new TokenUsage(60_001, 1_000, 40_000, 0));

        Assert.Equal(((60_000 * 0.10m) + (1_000 * 0.50m) + (40_000 * 0.01m)) / 1_000_000m, below);
        Assert.Equal(((60_001 * 0.50m) + (1_000 * 2.50m) + (40_000 * 0.05m)) / 1_000_000m, above);
    }

    [Fact]
    public void Unknown_models_have_no_cost()
    {
        Assert.Null(ModelPricing.Default.Cost("claude-unknown-9", new TokenUsage(1, 1, 1, 1)));
    }

    [Fact]
    public void Each_fallback_attempt_is_priced_at_its_own_model()
    {
        var pricing = ModelPricing.WithOverrides(new Dictionary<string, ModelPrice> { ["claude-sonnet-5"] = new(2m, 10m, 0.2m, 2.5m) });
        var response = new ModelResponse
        {
            Model = "claude-sonnet-5",
            Content = [],
            StopReason = StopReason.EndTurn,
            Usage =
            [
                new ModelUsage("claude-sonnet-5-5", new TokenUsage(0, 0, 1_000_000, 0)),
                new ModelUsage("claude-sonnet-5", new TokenUsage(0, 0, 1_000_000, 0)),
            ],
        };

        Assert.Equal(0.30m, pricing.Cost(response));
        Assert.Null(ModelPricing.Default.Cost(response));
    }

    [Fact]
    public void Parses_overrides_with_and_without_cache_prices()
    {
        var (prices, errors) = ModelPricing.ParseOverrides(" claude-sonnet-5-5=3,15 ; claude-x=1.5,7.5,0.3,2 ");

        Assert.Empty(errors);
        Assert.Equal(new ModelPrice(3m, 15m, 0.3m, 3.75m), prices["claude-sonnet-5-5"]);
        Assert.Equal(new ModelPrice(1.5m, 7.5m, 0.3m, 2m), prices["claude-x"]);
        Assert.Equal(3m, ModelPricing.WithOverrides(prices).Cost("claude-sonnet-5-5", new TokenUsage(1_000_000, 0, 0, 0)));
    }

    [Fact]
    public void An_override_replaces_the_haiku_tiers()
    {
        var pricing = ModelPricing.WithOverrides(new Dictionary<string, ModelPrice> { ["claude-haiku-5-5"] = ModelPrice.WithDefaultCache(1m, 5m) });

        Assert.Equal(1m, pricing.Cost("claude-haiku-5-5", new TokenUsage(1_000_000, 0, 0, 0)));
    }

    [Theory]
    [InlineData("claude-x")]
    [InlineData("claude-x=1")]
    [InlineData("claude-x=1,2,3")]
    [InlineData("claude-x=1,5;2")]
    [InlineData("=1,2")]
    [InlineData("claude-x=1,2,a,b")]
    public void Reports_invalid_overrides(string text)
    {
        var (_, errors) = ModelPricing.ParseOverrides(text);

        Assert.NotEmpty(errors);
        Assert.All(errors, error => Assert.StartsWith("WERKBANK_MODEL_PRICES: «", error, StringComparison.Ordinal));
    }

    [Fact]
    public void Configuration_rejects_invalid_price_overrides()
    {
        var result = WerkbankConfiguration.Load(new Dictionary<string, string?> { ["WERKBANK_MODEL_PRICES"] = "claude-x=1,2,3" }, []);

        Assert.False(result.IsValid);
        Assert.Equal(["WERKBANK_MODEL_PRICES: «claude-x=1,2,3» ist ungültig (erwartet modell=input,output[,cache_read,cache_write])."], result.Errors);
    }

    [Fact]
    public void Settings_apply_the_overrides()
    {
        var settings = WerkbankConfiguration.Load(new Dictionary<string, string?> { ["WERKBANK_MODEL_PRICES"] = "claude-sonnet-5-5=3,15" }, []).Settings!;

        Assert.Equal(15m, settings.Pricing().Cost("claude-sonnet-5-5", new TokenUsage(0, 1_000_000, 0, 0)));
    }
}
