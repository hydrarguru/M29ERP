namespace M29.Api.Validation;

public static class FieldLimits
{
    public static string? TooLong(params (string Name, string? Value, int Max)[] fields)
    {
        foreach (var (name, value, max) in fields)
        {
            if (value?.Trim().Length > max) return $"{name} is too long (at most {max} characters).";
        }

        return null;
    }
}
