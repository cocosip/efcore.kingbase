namespace Kingbase.EntityFrameworkCore;

/// <summary>
///     The server compatibility mode for which the provider generates SQL and model conventions.
/// </summary>
public enum KingbaseCompatibilityMode
{
    /// <summary>
    ///     KingbaseES V9 in PostgreSQL compatibility mode.
    /// </summary>
    PostgreSql,

    /// <summary>
    ///     KingbaseES V9 in Oracle compatibility mode.
    /// </summary>
    Oracle,

    /// <summary>
    ///     KingbaseES V9 in MySQL compatibility mode.
    /// </summary>
    MySql,

    /// <summary>
    ///     KingbaseES V9 in SQL Server compatibility mode.
    /// </summary>
    SqlServer
}
