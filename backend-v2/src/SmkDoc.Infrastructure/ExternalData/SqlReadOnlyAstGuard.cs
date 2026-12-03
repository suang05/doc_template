using System.Text;
using System.Text.RegularExpressions;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed partial class SqlReadOnlyAstGuard : ISqlQueryGuard
{
    private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "MERGE", "DROP", "ALTER", "CREATE", "TRUNCATE",
        "EXEC", "EXECUTE", "GRANT", "REVOKE", "INTO", "CALL", "COPY", "SET", "USE",
        "PRAGMA", "ATTACH", "DETACH", "VACUUM", "REINDEX", "LOCK",
        "OPENROWSET", "OPENDATASOURCE", "OPENQUERY", "OPENXML", "WAITFOR", "DBCC",
        "SHUTDOWN", "RECONFIGURE", "BULK", "WRITETEXT", "UPDATETEXT", "READTEXT",
        "PG_READ_FILE", "PG_READ_BINARY_FILE", "PG_LS_DIR", "PG_STAT_FILE", "PG_SLEEP",
        "PG_TERMINATE_BACKEND", "PG_CANCEL_BACKEND", "LO_IMPORT", "LO_EXPORT", "LO_FROM_BYTEA",
        "DBLINK", "DBLINK_EXEC", "DBLINK_CONNECT",
        "LOAD_FILE", "BENCHMARK", "SLEEP", "OUTFILE", "DUMPFILE", "HANDLER",
    };

    public void EnsureReadOnlySelect(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            throw new DomainValidationException("SQL query template cannot be empty.", ErrorCodes.InvalidSqlQuery);
        }

        if (sql.Contains("/*!", StringComparison.Ordinal))
        {
            throw new DomainValidationException(
                "MySQL executable conditional comments ('/*!') are prohibited in read-only dataset queries.",
                ErrorCodes.InvalidSqlQuery);
        }

        if (sql.Contains("$$", StringComparison.Ordinal))
        {
            throw new DomainValidationException(
                "Dollar-quoted SQL blocks ('$$') are prohibited in read-only dataset queries.",
                ErrorCodes.InvalidSqlQuery);
        }

        var stripped = StripCommentsAndStringLiterals(sql).Trim();
        if (string.IsNullOrWhiteSpace(stripped))
        {
            throw new DomainValidationException("SQL query template contains no executable statement.", ErrorCodes.InvalidSqlQuery);
        }

        var withoutTrailingSemi = stripped.TrimEnd();
        if (withoutTrailingSemi.EndsWith(';'))
        {
            withoutTrailingSemi = withoutTrailingSemi[..^1].TrimEnd();
        }

        if (withoutTrailingSemi.Contains(';', StringComparison.Ordinal))
        {
            throw new DomainValidationException(
                "Multi-statement SQL queries are strictly prohibited.",
                ErrorCodes.InvalidSqlQuery);
        }

        var tokens = TokenRegex().Matches(withoutTrailingSemi).Select(m => m.Value).ToList();
        if (tokens.Count == 0
            || (!string.Equals(tokens[0], "SELECT", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(tokens[0], "WITH", StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainValidationException(
                "Dataset SQL must be a single read-only SELECT or WITH query.",
                ErrorCodes.InvalidSqlQuery);
        }

        var forbidden = tokens.FirstOrDefault(t =>
            ForbiddenKeywords.Contains(t)
            || t.StartsWith("xp_", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("sp_", StringComparison.OrdinalIgnoreCase));

        if (forbidden is not null)
        {
            throw new DomainValidationException(
                $"SQL token '{forbidden}' is prohibited in read-only dataset queries.",
                ErrorCodes.InvalidSqlQuery);
        }
    }

    private static string StripCommentsAndStringLiterals(string sql)
    {
        var sb = new StringBuilder(sql.Length);
        var i = 0;
        while (i < sql.Length)
        {
            if (sql[i] == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                i = SkipLineComment(sql, i + 2);
                sb.Append(' ');
            }
            else if (sql[i] == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                i = SkipBlockComment(sql, i + 2);
                sb.Append(' ');
            }
            else if (sql[i] == '\'')
            {
                i = SkipSingleQuotedString(sql, i + 1);
                sb.Append(" '' ");
            }
            else
            {
                sb.Append(sql[i]);
                i++;
            }
        }

        return sb.ToString();
    }

    private static int SkipLineComment(string sql, int index)
    {
        while (index < sql.Length && sql[index] != '\n')
        {
            index++;
        }

        return index;
    }

    private static int SkipBlockComment(string sql, int index)
    {
        while (index + 1 < sql.Length)
        {
            if (sql[index] == '*' && sql[index + 1] == '/')
            {
                return index + 2;
            }

            index++;
        }

        return sql.Length;
    }

    private static int SkipSingleQuotedString(string sql, int index)
    {
        while (index < sql.Length)
        {
            if (sql[index] == '\'')
            {
                if (index + 1 < sql.Length && sql[index + 1] == '\'')
                {
                    index += 2;
                    continue;
                }

                return index + 1;
            }

            index++;
        }

        return sql.Length;
    }

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex TokenRegex();
}
