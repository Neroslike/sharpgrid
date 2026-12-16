namespace SharpGrid.Sql;

/// <summary>
/// Execution risk level assigned to a SQL statement before execution.
/// </summary>
public enum SqlRiskLevel
{
    Safe = 0,
    Write = 1,
    Destructive = 2,
}

/// <summary>
/// Result of classifying a SQL statement or script.
/// </summary>
public readonly record struct SqlSafetyClassification(
    SqlRiskLevel RiskLevel,
    string Reason);

/// <summary>
/// Zero-regex SQL statement safety classifier that detects destructive DDL/DML
/// operations (<c>DROP</c>, <c>TRUNCATE</c>, <c>ALTER</c>, and <c>DELETE</c>/<c>UPDATE</c>
/// without a top-level <c>WHERE</c> clause).
/// </summary>
public static class SqlSafetyClassifier
{
    public static SqlSafetyClassification Classify(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return Classify(sql.AsSpan());
    }

    public static SqlSafetyClassification Classify(ReadOnlySpan<char> sql)
    {
        IReadOnlyList<string> statements = SqlStatementSplitter.Split(sql);
        if (statements.Count == 0)
        {
            return new SqlSafetyClassification(SqlRiskLevel.Safe, "Empty or comment-only statement");
        }

        SqlSafetyClassification highest = new(SqlRiskLevel.Safe, "Read-only statement");
        for (int i = 0; i < statements.Count; i++)
        {
            SqlSafetyClassification current = ClassifySingleStatement(statements[i].AsSpan());
            if (current.RiskLevel > highest.RiskLevel)
            {
                highest = current;
                if (highest.RiskLevel == SqlRiskLevel.Destructive)
                {
                    return highest;
                }
            }
        }

        return highest;
    }

    private static SqlSafetyClassification ClassifySingleStatement(ReadOnlySpan<char> statement)
    {
        int index = 0;
        int parenDepth = 0;

        if (!TryReadNextKeyword(statement, ref index, ref parenDepth, out ReadOnlySpan<char> verb))
        {
            return new SqlSafetyClassification(SqlRiskLevel.Safe, "Empty or comment-only statement");
        }

        if (verb.Equals("WITH", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryFindCteMainVerb(statement, ref index, ref parenDepth, out verb))
            {
                return new SqlSafetyClassification(SqlRiskLevel.Safe, "CTE query");
            }
        }

        if (verb.Equals("DROP", StringComparison.OrdinalIgnoreCase))
        {
            return new SqlSafetyClassification(SqlRiskLevel.Destructive, "DROP statement");
        }

        if (verb.Equals("TRUNCATE", StringComparison.OrdinalIgnoreCase))
        {
            return new SqlSafetyClassification(SqlRiskLevel.Destructive, "TRUNCATE statement");
        }

        if (verb.Equals("ALTER", StringComparison.OrdinalIgnoreCase))
        {
            return new SqlSafetyClassification(SqlRiskLevel.Destructive, "ALTER statement");
        }

        if (verb.Equals("DELETE", StringComparison.OrdinalIgnoreCase))
        {
            return HasTopLevelWhereClause(statement, index, parenDepth)
                ? new SqlSafetyClassification(SqlRiskLevel.Write, "DELETE with WHERE clause")
                : new SqlSafetyClassification(SqlRiskLevel.Destructive, "DELETE without WHERE clause");
        }

        if (verb.Equals("UPDATE", StringComparison.OrdinalIgnoreCase))
        {
            return HasTopLevelWhereClause(statement, index, parenDepth)
                ? new SqlSafetyClassification(SqlRiskLevel.Write, "UPDATE with WHERE clause")
                : new SqlSafetyClassification(SqlRiskLevel.Destructive, "UPDATE without WHERE clause");
        }

        if (IsWriteVerb(verb))
        {
            return new SqlSafetyClassification(SqlRiskLevel.Write, $"{verb.ToString().ToUpperInvariant()} statement");
        }

        return new SqlSafetyClassification(SqlRiskLevel.Safe, "Read-only statement");
    }

    private static bool TryFindCteMainVerb(
        ReadOnlySpan<char> statement,
        ref int index,
        ref int parenDepth,
        out ReadOnlySpan<char> mainVerb)
    {
        while (TryReadNextKeyword(statement, ref index, ref parenDepth, out ReadOnlySpan<char> token))
        {
            if (parenDepth != 0)
            {
                continue;
            }

            if (token.Equals("SELECT", StringComparison.OrdinalIgnoreCase)
                || token.Equals("INSERT", StringComparison.OrdinalIgnoreCase)
                || token.Equals("UPDATE", StringComparison.OrdinalIgnoreCase)
                || token.Equals("DELETE", StringComparison.OrdinalIgnoreCase)
                || token.Equals("MERGE", StringComparison.OrdinalIgnoreCase)
                || token.Equals("VALUES", StringComparison.OrdinalIgnoreCase))
            {
                mainVerb = token;
                return true;
            }
        }

        mainVerb = default;
        return false;
    }

    private static bool HasTopLevelWhereClause(ReadOnlySpan<char> statement, int index, int parenDepth)
    {
        while (TryReadNextKeyword(statement, ref index, ref parenDepth, out ReadOnlySpan<char> token))
        {
            if (parenDepth == 0 && token.Equals("WHERE", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWriteVerb(ReadOnlySpan<char> verb) =>
        verb.Equals("INSERT", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("CREATE", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("REPLACE", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("MERGE", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("UPSERT", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("GRANT", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("REVOKE", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("VACUUM", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("REINDEX", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("CLUSTER", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("COPY", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("CALL", StringComparison.OrdinalIgnoreCase)
        || verb.Equals("DO", StringComparison.OrdinalIgnoreCase);

    private static bool TryReadNextKeyword(
        ReadOnlySpan<char> sql,
        ref int index,
        ref int parenDepth,
        out ReadOnlySpan<char> keyword)
    {
        int length = sql.Length;

        while (index < length)
        {
            char current = sql[index];

            if (char.IsWhiteSpace(current))
            {
                index++;
                continue;
            }

            if (current == '-' && index + 1 < length && sql[index + 1] == '-')
            {
                index = SqlStatementSplitter.SkipLineComment(sql, index);
                continue;
            }

            if (current == '/' && index + 1 < length && sql[index + 1] == '*')
            {
                index = SqlStatementSplitter.SkipBlockComment(sql, index);
                continue;
            }

            if (current == '\'')
            {
                bool isEscapeString = SqlStatementSplitter.IsPostgresEscapeStringPrefix(sql, index);
                index = SqlStatementSplitter.SkipSingleQuotedString(sql, index, isEscapeString);
                continue;
            }

            if (current == '"')
            {
                index = SqlStatementSplitter.SkipDoubleQuotedIdentifier(sql, index);
                continue;
            }

            if (current == '$' && SqlStatementSplitter.TryMatchDollarTag(sql, index, out int tagLength))
            {
                index = SqlStatementSplitter.SkipDollarQuotedBlock(sql, index, tagLength);
                continue;
            }

            if (current == '(')
            {
                parenDepth++;
                index++;
                continue;
            }

            if (current == ')')
            {
                if (parenDepth > 0)
                {
                    parenDepth--;
                }

                index++;
                continue;
            }

            if (SqlStatementSplitter.IsIdentifierStart(current))
            {
                int start = index;
                index++;
                while (index < length && SqlStatementSplitter.IsIdentifierPart(sql[index]))
                {
                    index++;
                }

                keyword = sql[start..index];
                return true;
            }

            index++;
        }

        keyword = default;
        return false;
    }
}
