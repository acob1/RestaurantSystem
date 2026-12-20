namespace Restaurant.Domain;

/// <summary>The request is understood but the current state or input does not allow it. Safe to show to callers.</summary>
public class BusinessRuleException(string message) : Exception(message);

/// <summary>The addressed resource does not exist.</summary>
public sealed class NotFoundException(string message) : BusinessRuleException(message);

/// <summary>Another request changed or already created the resource.</summary>
public sealed class ConflictException(string message) : BusinessRuleException(message);

public static class Parse
{
    /// <summary>Accepts only declared enum names, never numbers.</summary>
    public static T Name<T>(string? value, string field) where T : struct, Enum =>
        value is not null && Enum.GetNames<T>().FirstOrDefault(x => x.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } name
            ? Enum.Parse<T>(name)
            : throw new BusinessRuleException($"{field} must be one of: {string.Join(", ", Enum.GetNames<T>())}.");
}
