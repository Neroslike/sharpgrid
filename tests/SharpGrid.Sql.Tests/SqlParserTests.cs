using SharpGrid.Sql;
using Xunit;

namespace SharpGrid.Sql.Tests;

public sealed class SqlParserTests
{
    [Fact]
    public void Split_BasicMultiStatementScript_SplitsAndTrims()
    {
        string sql = "  SELECT 1; SELECT 2;\nSELECT 3  ";

        IReadOnlyList<string> statements = SqlStatementSplitter.Split(sql);

        Assert.Equal(3, statements.Count);
        Assert.Equal("SELECT 1", statements[0]);
        Assert.Equal("SELECT 2", statements[1]);
        Assert.Equal("SELECT 3", statements[2]);
    }

    [Fact]
    public void Split_EmptyStatementsAndCommentOnlySegments_AreIgnored()
    {
        string sql = " ; ; -- only comment;\n /* block; */ ; SELECT 1; -- trailing comment";

        IReadOnlyList<string> statements = SqlStatementSplitter.Split(sql);

        string single = Assert.Single(statements);
        Assert.Equal("SELECT 1", single);
    }

    [Fact]
    public void Split_IgnoresSemicolonsInLineAndNestedBlockComments()
    {
        string sql = """
            -- comment with ; semicolon
            SELECT /* outer /* nested ; comment */ still ; comment */ 1;
            SELECT 2 -- trailing ; comment
            """;

        IReadOnlyList<string> statements = SqlStatementSplitter.Split(sql);

        Assert.Equal(2, statements.Count);
        Assert.Contains("SELECT /* outer /* nested ; comment */ still ; comment */ 1", statements[0], StringComparison.Ordinal);
        Assert.Equal("SELECT 2 -- trailing ; comment", statements[1]);
    }

    [Fact]
    public void Split_IgnoresSemicolonsInSingleQuotedStringsAndEscapes()
    {
        string sql = "SELECT 'a;b', 'it''s; still; inside', E'escaped\\';quote'; SELECT 2;";

        IReadOnlyList<string> statements = SqlStatementSplitter.Split(sql);

        Assert.Equal(2, statements.Count);
        Assert.Equal("SELECT 'a;b', 'it''s; still; inside', E'escaped\\';quote'", statements[0]);
        Assert.Equal("SELECT 2", statements[1]);
    }

    [Fact]
    public void Split_IgnoresSemicolonsInDoubleQuotedIdentifiers()
    {
        string sql = """SELECT "col;1", "weird""name;2" FROM "my;table"; SELECT 2;""";

        IReadOnlyList<string> statements = SqlStatementSplitter.Split(sql);

        Assert.Equal(2, statements.Count);
        Assert.Equal("""SELECT "col;1", "weird""name;2" FROM "my;table" """, statements[0] + " ");
        Assert.Equal("SELECT 2", statements[1]);
    }

    [Fact]
    public void Split_IgnoresSemicolonsInPostgresDollarQuotedPlPgSqlBlocks()
    {
        string sql = """
            CREATE FUNCTION add_one(x int) RETURNS int AS $$
            DECLARE
                result int;
            BEGIN
                result := x + 1;
                RETURN result;
            END;
            $$ LANGUAGE plpgsql;

            DO $fn_body$
            BEGIN
                PERFORM 1;
                PERFORM 'nested $$ ; text';
            END;
            $fn_body$;

            SELECT $1, $2;
            """;

        IReadOnlyList<string> statements = SqlStatementSplitter.Split(sql);

        Assert.Equal(3, statements.Count);
        Assert.StartsWith("CREATE FUNCTION add_one", statements[0], StringComparison.Ordinal);
        Assert.EndsWith("$$ LANGUAGE plpgsql", statements[0], StringComparison.Ordinal);
        Assert.StartsWith("DO $fn_body$", statements[1], StringComparison.Ordinal);
        Assert.EndsWith("$fn_body$", statements[1], StringComparison.Ordinal);
        Assert.Equal("SELECT $1, $2", statements[2]);
    }

    [Theory]
    [InlineData("SELECT * FROM users")]
    [InlineData("SELECT 'DROP TABLE users'")]
    [InlineData("/* DROP TABLE users */ SELECT 1")]
    [InlineData("-- TRUNCATE TABLE users\nWITH cte AS (SELECT 1) SELECT * FROM cte")]
    [InlineData("   -- comment only   ")]
    public void Classify_SafeStatements_ReturnsSafe(string sql)
    {
        SqlSafetyClassification result = SqlSafetyClassifier.Classify(sql);

        Assert.Equal(SqlRiskLevel.Safe, result.RiskLevel);
    }

    [Theory]
    [InlineData("INSERT INTO users (name) VALUES ('Alice')")]
    [InlineData("CREATE TABLE logs (id INT PRIMARY KEY)")]
    [InlineData("DELETE FROM users WHERE id = 42")]
    [InlineData("UPDATE users SET active = false WHERE id = 42")]
    [InlineData("WITH old AS (SELECT id FROM users WHERE active = false) DELETE FROM users WHERE id IN (SELECT id FROM old)")]
    public void Classify_ScopedWrites_ReturnsWrite(string sql)
    {
        SqlSafetyClassification result = SqlSafetyClassifier.Classify(sql);

        Assert.Equal(SqlRiskLevel.Write, result.RiskLevel);
    }

    [Theory]
    [InlineData("DROP TABLE users")]
    [InlineData("drop schema public cascade")]
    [InlineData("TRUNCATE TABLE audit_log")]
    [InlineData("ALTER TABLE users DROP COLUMN email")]
    [InlineData("DELETE FROM users")]
    [InlineData("UPDATE users SET active = false")]
    [InlineData("DELETE FROM users /* WHERE id = 1 */")]
    [InlineData("DELETE FROM users -- WHERE id = 1")]
    [InlineData("UPDATE users SET bio = 'WHERE id = 1'")]
    [InlineData("UPDATE users SET score = (SELECT max(score) FROM scores WHERE active = true)")]
    [InlineData("WITH old AS (SELECT id FROM users WHERE active = false) DELETE FROM users")]
    [InlineData("SELECT 1; DROP TABLE users;")]
    public void Classify_DestructiveStatements_ReturnsDestructive(string sql)
    {
        SqlSafetyClassification result = SqlSafetyClassifier.Classify(sql);

        Assert.Equal(SqlRiskLevel.Destructive, result.RiskLevel);
    }
}
