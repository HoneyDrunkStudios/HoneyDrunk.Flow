using Xunit;

namespace HoneyDrunk.Flow.Providers.Data.Tests;

/// <summary>A text check of the shipped table scripts, read from the provider project's <c>Sql</c> folder; it needs no database.</summary>
public sealed class SchemaScriptTests
{
    private static readonly string[] Scripts = ["flow.sql", "flow.WorkflowInstance.sql"];

    /// <summary>
    /// Each shipped script is a sequence of plain DDL batches: no <c>IF</c>, <c>EXEC</c> or dynamic SQL. A SQL
    /// database project builds only declarative statements, so a guarded script cannot be carried in one.
    /// </summary>
    [Fact]
    public void The_scripts_are_declarative_so_a_database_project_can_carry_them()
    {
        var statements = new[] { "CREATE SCHEMA", "CREATE TABLE", "EXECUTE sp_addextendedproperty" };
        foreach (var lines in Scripts.Select(StatementLines))
        {
            Assert.DoesNotContain(lines, line => line.StartsWith("IF ", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(lines, line => line.StartsWith("EXEC ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("EXEC(", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(lines, line => line.Contains("sp_executesql", StringComparison.OrdinalIgnoreCase));
            Assert.All(
                lines.Where(line => line.StartsWith("CREATE ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("EXECUTE ", StringComparison.OrdinalIgnoreCase)),
                line => Assert.Contains(statements, statement => line.StartsWith(statement, StringComparison.Ordinal)));
        }
    }

    private static string[] StatementLines(string script) =>
        File.ReadAllLines(Path.Join(AppContext.BaseDirectory, "Sql", script))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith("--", StringComparison.Ordinal))
            .ToArray();
}
