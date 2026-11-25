using System.Security.Claims;
using M29.Contracts;

namespace M29.Api.FollowUp;

public static class FollowUpRules
{
    public const int MaxText = 500;
    private const decimal MaxValue = 9_999_999.99m;

    public static bool IsValidDecimal(decimal value) => value is >= 0 and <= MaxValue && value == OfferMath.Round(value);

    public static bool IsValidText(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= MaxText;

    public static int CurrentUserId(ClaimsPrincipal user) => int.Parse(user.FindFirst("sub")!.Value);

    public static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
