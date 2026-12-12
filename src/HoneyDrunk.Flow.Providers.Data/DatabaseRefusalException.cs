using System.Data.Common;

namespace HoneyDrunk.Flow.Providers.Data;

/// <summary>
/// Stands in for the database's own exception when a create is refused for a reason that is not a taken id. A
/// database exception's message can quote a stored value, so only its type name and, when it has them, its error
/// code and SQL state are kept.
/// </summary>
internal sealed class DatabaseRefusalException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseRefusalException"/> class.</summary>
    /// <param name="message">The message, which holds no database text.</param>
    private DatabaseRefusalException(string message)
        : base(message)
    {
    }

    /// <summary>Describes a database exception without its message.</summary>
    /// <param name="inner">The exception the database provider threw, or null.</param>
    /// <returns>The stand-in, or null when there was no inner exception.</returns>
    internal static DatabaseRefusalException? From(Exception? inner)
    {
        if (inner is null)
        {
            return null;
        }

        var text = "The database refused the statement; its exception type was " + inner.GetType().Name;
        if (inner is DbException database)
        {
            text += ", error code " + database.ErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(database.SqlState))
            {
                text += ", SQL state " + database.SqlState;
            }
        }

        return new DatabaseRefusalException(text + ".");
    }
}
