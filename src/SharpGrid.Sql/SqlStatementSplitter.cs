namespace SharpGrid.Sql;

/// <summary>
/// Fast, zero-regex-backtracking SQL statement splitter that respects line comments,
/// nested block comments, single-quoted strings, double-quoted identifiers, and
/// PostgreSQL dollar-quoted blocks.
/// </summary>
public static class SqlStatementSplitter
{
    /// <summary>
    /// Splits a multi-statement SQL script into individual trimmed, non-empty statements.
    /// Segments containing only whitespace and/or comments are omitted.
    /// </summary>
    public static IReadOnlyList<string> Split(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return Split(sql.AsSpan());
    }

    /// <summary>
    /// Splits a multi-statement SQL script span into individual trimmed, non-empty statements.
    /// Segments containing only whitespace and/or comments are omitted.
    /// </summary>
    public static IReadOnlyList<string> Split(ReadOnlySpan<char> sql)
    {
        List<string> statements = [];
        int length = sql.Length;
        int statementStart = 0;
        bool hasCodeToken = false;
        int index = 0;

        while (index < length)
        {
            char current = sql[index];

            if (current == '-' && index + 1 < length && sql[index + 1] == '-')
            {
                index = SkipLineComment(sql, index);
                continue;
            }

            if (current == '/' && index + 1 < length && sql[index + 1] == '*')
            {
                index = SkipBlockComment(sql, index);
                continue;
            }

            if (current == '\'')
            {
                hasCodeToken = true;
                bool isEscapeString = IsPostgresEscapeStringPrefix(sql, index);
                index = SkipSingleQuotedString(sql, index, isEscapeString);
                continue;
            }

            if (current == '"')
            {
                hasCodeToken = true;
                index = SkipDoubleQuotedIdentifier(sql, index);
                continue;
            }

            if (current == '$' && TryMatchDollarTag(sql, index, out int tagLength))
            {
                hasCodeToken = true;
                index = SkipDollarQuotedBlock(sql, index, tagLength);
                continue;
            }

            if (current == ';')
            {
                if (hasCodeToken)
                {
                    ReadOnlySpan<char> slice = sql[statementStart..index].Trim();
                    if (!slice.IsEmpty)
                    {
                        statements.Add(slice.ToString());
                    }
                }

                index++;
                statementStart = index;
                hasCodeToken = false;
                continue;
            }

            if (!char.IsWhiteSpace(current))
            {
                hasCodeToken = true;
            }

            index++;
        }

        if (hasCodeToken && statementStart < length)
        {
            ReadOnlySpan<char> tail = sql[statementStart..].Trim();
            if (!tail.IsEmpty)
            {
                statements.Add(tail.ToString());
            }
        }

        return statements;
    }

    internal static int SkipLineComment(ReadOnlySpan<char> sql, int index)
    {
        index += 2;
        while (index < sql.Length && sql[index] != '\n')
        {
            index++;
        }

        if (index < sql.Length)
        {
            index++;
        }

        return index;
    }

    internal static int SkipBlockComment(ReadOnlySpan<char> sql, int index)
    {
        int depth = 1;
        index += 2;

        while (index < sql.Length && depth > 0)
        {
            if (sql[index] == '/' && index + 1 < sql.Length && sql[index + 1] == '*')
            {
                depth++;
                index += 2;
            }
            else if (sql[index] == '*' && index + 1 < sql.Length && sql[index + 1] == '/')
            {
                depth--;
                index += 2;
            }
            else
            {
                index++;
            }
        }

        return index;
    }

    internal static bool IsPostgresEscapeStringPrefix(ReadOnlySpan<char> sql, int quoteIndex)
    {
        if (quoteIndex <= 0)
        {
            return false;
        }

        char prefix = sql[quoteIndex - 1];
        if (prefix != 'E' && prefix != 'e')
        {
            return false;
        }

        return quoteIndex == 1 || !IsIdentifierPart(sql[quoteIndex - 2]);
    }

    internal static int SkipSingleQuotedString(ReadOnlySpan<char> sql, int index, bool isEscapeString)
    {
        index++;
        while (index < sql.Length)
        {
            char current = sql[index];
            if (isEscapeString && current == '\\' && index + 1 < sql.Length)
            {
                index += 2;
                continue;
            }

            if (current == '\'')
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

    internal static int SkipDoubleQuotedIdentifier(ReadOnlySpan<char> sql, int index)
    {
        index++;
        while (index < sql.Length)
        {
            if (sql[index] == '"')
            {
                if (index + 1 < sql.Length && sql[index + 1] == '"')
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

    internal static bool TryMatchDollarTag(ReadOnlySpan<char> sql, int index, out int tagLength)
    {
        tagLength = 0;
        if (index >= sql.Length || sql[index] != '$')
        {
            return false;
        }

        int cursor = index + 1;
        if (cursor >= sql.Length)
        {
            return false;
        }

        if (sql[cursor] == '$')
        {
            tagLength = 2;
            return true;
        }

        if (!IsIdentifierStart(sql[cursor]))
        {
            return false;
        }

        cursor++;
        while (cursor < sql.Length && IsIdentifierPart(sql[cursor]))
        {
            cursor++;
        }

        if (cursor < sql.Length && sql[cursor] == '$')
        {
            tagLength = cursor - index + 1;
            return true;
        }

        return false;
    }

    internal static int SkipDollarQuotedBlock(ReadOnlySpan<char> sql, int index, int tagLength)
    {
        ReadOnlySpan<char> tag = sql.Slice(index, tagLength);
        int contentStart = index + tagLength;
        int closingOffset = sql[contentStart..].IndexOf(tag);
        return closingOffset >= 0 ? contentStart + closingOffset + tagLength : sql.Length;
    }

    internal static bool IsIdentifierStart(char value) =>
        char.IsAsciiLetter(value) || value == '_';

    internal static bool IsIdentifierPart(char value) =>
        char.IsAsciiLetterOrDigit(value) || value == '_';
}
