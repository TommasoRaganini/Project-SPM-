namespace Domain.Common;

/// <summary>
/// Shared monetary constraints matching PostgreSQL decimal(10, 2) columns.
/// </summary>
public static class PriceRules
{
    public const decimal MaxPrice = 99_999_999.99m;

    public static bool IsPositive(decimal? price) => price.HasValue && price.Value > 0m;

    public static bool IsWithinPrecision(decimal value) =>
        value <= MaxPrice && decimal.Round(value, 2) == value;
}

