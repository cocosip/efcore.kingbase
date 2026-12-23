namespace Microsoft.EntityFrameworkCore;

/// <summary>
///     Provider-specific database function mappings for KingbaseES.
///     All methods are translation-only and must be invoked inside an EF LINQ query.
/// </summary>
public static class KingbaseDbFunctionsExtensions
{
    /// <summary>Translates to SQL <c>concat_ws(separator, first, second)</c>.</summary>
    public static string? KingbaseConcatWs(
        this DbFunctions _,
        string? separator,
        string? first,
        string? second)
        => throw new InvalidOperationException("KingbaseConcatWs is only supported inside an EF query.");

    /// <summary>Translates to SQL <c>concat_ws(separator, first, second, third)</c>.</summary>
    public static string? KingbaseConcatWs(
        this DbFunctions _,
        string? separator,
        string? first,
        string? second,
        string? third)
        => throw new InvalidOperationException("KingbaseConcatWs is only supported inside an EF query.");

    /// <summary>Translates to SQL <c>left(value, length)</c>.</summary>
    public static string? KingbaseLeft(
        this DbFunctions _,
        string? value,
        int length)
        => throw new InvalidOperationException("KingbaseLeft is only supported inside an EF query.");

    /// <summary>Translates to SQL <c>split_part(value, delimiter, fieldNumber)</c>.</summary>
    public static string? KingbaseSplitPart(
        this DbFunctions _,
        string? value,
        string delimiter,
        int fieldNumber)
        => throw new InvalidOperationException("KingbaseSplitPart is only supported inside an EF query.");
}
