using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace HoneyDrunk.Flow.Providers.Data.SqlServerTests;

/// <summary>The shipped table scripts, deployed to SQL Server, against the mapping and the constraints they promise.</summary>
public sealed class SqlServerSchemaTests : IDisposable
{
    private const string Created = "'2026-12-01T09:00:00+00:00'";

    private static readonly string[] BinaryColumns = ["Code", "CurrentStepName", "Id", "Status", "WorkflowName"];

    private static readonly string[] PinnedNames =
    [
        "CK_WorkflowInstance_Attempt",
        "CK_WorkflowInstance_Code",
        "CK_WorkflowInstance_Code_Format",
        "CK_WorkflowInstance_CurrentStep",
        "CK_WorkflowInstance_CurrentStepName",
        "CK_WorkflowInstance_CurrentStepName_Format",
        "CK_WorkflowInstance_Id_Format",
        "CK_WorkflowInstance_InFlight",
        "CK_WorkflowInstance_InputJson",
        "CK_WorkflowInstance_ModifiedAt",
        "CK_WorkflowInstance_Revision",
        "CK_WorkflowInstance_Status",
        "CK_WorkflowInstance_StepsJson",
        "CK_WorkflowInstance_WorkflowName_Format",
        "CK_WorkflowInstance_WorkflowVersion",
        "PK_WorkflowInstance",
    ];

    private readonly SqlServerDatabase database = new();

    /// <summary>
    /// Every mapped column is published with the name, type, length and nullability the mapping expects, and no
    /// other column exists. Instants keep seven digits of fractional seconds; the compared text columns use the
    /// binary collation, and the free text uses the database's own.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_script_matches_the_mapping()
    {
        await using var context = this.database.CreateContext();
        var mapped = context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .SelectMany(type => type.GetProperties().Select(property =>
                $"{type.GetSchema()}.{type.GetTableName()}.{property.GetColumnName()} {property.GetColumnType()} null={property.IsNullable}"))
            .Order(StringComparer.Ordinal)
            .ToArray();

        var published = await this.database.QueryAsync(
            """
            SELECT TABLE_SCHEMA + '.' + TABLE_NAME + '.' + COLUMN_NAME + ' ' + DATA_TYPE
                + CASE WHEN CHARACTER_MAXIMUM_LENGTH = -1 THEN '(max)' WHEN CHARACTER_MAXIMUM_LENGTH IS NOT NULL THEN '(' + CAST(CHARACTER_MAXIMUM_LENGTH AS varchar(10)) + ')' ELSE '' END
                + ' null=' + CASE IS_NULLABLE WHEN 'YES' THEN 'True' ELSE 'False' END AS Value
            FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'flow'
            """);
        var precisions = await this.database.QueryAsync(
            "SELECT COLUMN_NAME + '=' + DATA_TYPE + '(' + CAST(DATETIME_PRECISION AS varchar(3)) + ')' AS Value FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'flow' AND DATETIME_PRECISION IS NOT NULL");
        var collations = await this.database.QueryAsync(
            "SELECT COLUMN_NAME + '=' + COLLATION_NAME AS Value FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'flow' AND COLLATION_NAME IS NOT NULL");
        var databaseCollation = Assert.Single(await this.database.QueryAsync("SELECT CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS nvarchar(128)) AS Value"));

        Assert.Equal(16, mapped.Length);
        Assert.Equal(mapped, published.Order(StringComparer.Ordinal));
        Assert.Equal(["CreatedAt=datetimeoffset(7)", "ModifiedAt=datetimeoffset(7)"], precisions.Order(StringComparer.Ordinal));
        Assert.Equal(
            [
                .. BinaryColumns.Select(column => column + "=Latin1_General_100_BIN2"),
                "CausationId=" + databaseCollation,
                "CorrelationId=" + databaseCollation,
                "InputJson=" + databaseCollation,
                "StepsJson=" + databaseCollation,
            ],
            collations.OrderBy(column => column.EndsWith("BIN2", StringComparison.Ordinal) ? 0 : 1).ThenBy(column => column, StringComparer.Ordinal));
        Assert.NotEqual("Latin1_General_100_BIN2", databaseCollation);
    }

    /// <summary>The table and all sixteen columns carry a description that says more than the name.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Every_table_and_column_has_a_description()
    {
        var tables = await this.database.QueryAsync(
            """
            SELECT t.name + '=' + ISNULL(CAST(p.value AS nvarchar(max)), '') AS Value
            FROM sys.tables t
            LEFT JOIN sys.extended_properties p ON p.class = 1 AND p.major_id = t.object_id AND p.minor_id = 0 AND p.name = 'MS_Description'
            WHERE SCHEMA_NAME(t.schema_id) = 'flow'
            """);
        var columns = await this.database.QueryAsync(
            """
            SELECT t.name + '.' + c.name + '=' + ISNULL(CAST(p.value AS nvarchar(max)), '') AS Value
            FROM sys.tables t
            JOIN sys.columns c ON c.object_id = t.object_id
            LEFT JOIN sys.extended_properties p ON p.class = 1 AND p.major_id = t.object_id AND p.minor_id = c.column_id AND p.name = 'MS_Description'
            WHERE SCHEMA_NAME(t.schema_id) = 'flow'
            """);

        var table = Assert.Single(tables);
        Assert.Equal(16, columns.Count);
        Assert.StartsWith("WorkflowInstance=One run of one workflow definition", table, StringComparison.Ordinal);
        Assert.Contains("History: none", table, StringComparison.Ordinal);
        Assert.Contains("Growth:", table, StringComparison.Ordinal);
        Assert.Contains("Classification:", table, StringComparison.Ordinal);
        Assert.Contains("Restricted", table, StringComparison.Ordinal);
        Assert.All(tables.Concat(columns), described =>
        {
            var parts = described.Split('=', 2);
            Assert.True(parts[1].Length >= 20, $"'{parts[0]}' has no real description.");
            Assert.NotEqual(parts[0], parts[1]);
        });
        Assert.Contains(columns, column => column.StartsWith("WorkflowInstance.StepsJson=", StringComparison.Ordinal) && column.Contains("1,048,576 bytes", StringComparison.Ordinal));
    }

    /// <summary>
    /// Every constraint carries its pinned name, no other constraint or index exists, every check is enabled and
    /// trusted, and the mapping uses the primary key's name.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Every_constraint_is_named_as_pinned()
    {
        var published = await this.database.QueryAsync(
            """
            SELECT name AS Value FROM sys.objects
            WHERE schema_id = SCHEMA_ID('flow') AND type IN ('PK', 'UQ', 'C', 'F', 'D')
            UNION
            SELECT i.name FROM sys.indexes i
            JOIN sys.tables t ON t.object_id = i.object_id
            WHERE t.schema_id = SCHEMA_ID('flow') AND i.name IS NOT NULL
            """);
        var untrusted = await this.database.QueryAsync("SELECT name AS Value FROM sys.check_constraints WHERE is_disabled = 1 OR is_not_trusted = 1");
        var key = await this.database.QueryAsync(
            """
            SELECT i.name + ':' + STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal) AS Value
            FROM sys.indexes i
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE i.object_id = OBJECT_ID('flow.WorkflowInstance')
            GROUP BY i.name
            """);
        await using var context = this.database.CreateContext();
        var entity = Assert.Single(context.GetService<IDesignTimeModel>().Model.GetEntityTypes());

        Assert.Equal(PinnedNames, published.Order(StringComparer.Ordinal));
        Assert.Empty(untrusted);
        Assert.Equal(["PK_WorkflowInstance:Id"], key);
        Assert.Equal("PK_WorkflowInstance", entity.FindPrimaryKey()!.GetName());
    }

    /// <summary>
    /// The database itself refuses rows the rules forbid, each by its named constraint. Each case breaks one rule
    /// and no other, so the name in the message is the one the case expects.
    /// </summary>
    /// <param name="constraint">The constraint the insert must break.</param>
    /// <param name="overrides">The column values, as SQL text, that differ from a valid running row.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("CK_WorkflowInstance_Id_Format", "Id='Order:42'")]
    [InlineData("CK_WorkflowInstance_Id_Format", "Id=''")]
    [InlineData("CK_WorkflowInstance_Id_Format", "Id='order 42'")]
    [InlineData("CK_WorkflowInstance_Id_Format", "Id='order:42 '")]
    [InlineData("CK_WorkflowInstance_Id_Format", "Id='order:42' + CHAR(10)")]
    [InlineData("CK_WorkflowInstance_WorkflowName_Format", "WorkflowName='Order-Fulfilment'")]
    [InlineData("CK_WorkflowInstance_WorkflowName_Format", "WorkflowName='-order'")]
    [InlineData("CK_WorkflowInstance_WorkflowVersion", "WorkflowVersion=0")]
    [InlineData("CK_WorkflowInstance_Status", "Status='suspended'")]
    [InlineData("CK_WorkflowInstance_Status", "Status='Running'")]
    [InlineData("CK_WorkflowInstance_Status", "Status='running '")]
    [InlineData("CK_WorkflowInstance_CurrentStep", "CurrentStep=-1")]
    [InlineData("CK_WorkflowInstance_CurrentStep", "CurrentStep=33")]
    [InlineData("CK_WorkflowInstance_CurrentStepName_Format", "CurrentStepName='Reserve'")]
    [InlineData("CK_WorkflowInstance_CurrentStepName_Format", "CurrentStepName=''")]
    [InlineData("CK_WorkflowInstance_CurrentStepName", "CurrentStepName=NULL")]
    [InlineData("CK_WorkflowInstance_CurrentStepName", "Status='completed'")]
    [InlineData("CK_WorkflowInstance_Attempt", "Attempt=-1")]
    [InlineData("CK_WorkflowInstance_InFlight", "Status='waiting'|Code='awaiting_payment'|IsStepInFlight=1")]
    [InlineData("CK_WorkflowInstance_InFlight", "Status='failed'|Code='out_of_stock'|IsStepInFlight=1")]
    [InlineData("CK_WorkflowInstance_Code", "Status='waiting'")]
    [InlineData("CK_WorkflowInstance_Code", "Status='cancelling'")]
    [InlineData("CK_WorkflowInstance_Code", "Status='completed'|CurrentStepName=NULL|Code='awaiting_payment'")]
    [InlineData("CK_WorkflowInstance_Code_Format", "Status='waiting'|Code='Awaiting-Payment'")]
    [InlineData("CK_WorkflowInstance_Code_Format", "Code=''")]
    [InlineData("CK_WorkflowInstance_InputJson", "InputJson=N'5'")]
    [InlineData("CK_WorkflowInstance_InputJson", "InputJson=N'\"text\"'")]
    [InlineData("CK_WorkflowInstance_InputJson", "InputJson=N'null'")]
    [InlineData("CK_WorkflowInstance_InputJson", "InputJson=N'[1]'")]
    [InlineData("CK_WorkflowInstance_InputJson", "InputJson=N'{\"sku\":'")]
    [InlineData("CK_WorkflowInstance_StepsJson", "StepsJson=N'not json'")]
    [InlineData("CK_WorkflowInstance_StepsJson", "StepsJson=N'[1,'")]
    [InlineData("CK_WorkflowInstance_StepsJson", "StepsJson=N'[\"' + REPLICATE(CAST(N'x' AS nvarchar(max)), 524285) + N'\"]'")]
    [InlineData("CK_WorkflowInstance_ModifiedAt", "ModifiedAt='2026-12-01T08:59:59.9999999+00:00'")]
    [InlineData("CK_WorkflowInstance_Revision", "Revision=0")]
    [InlineData("CK_WorkflowInstance_Revision", "Revision=-1")]
    public async Task The_checks_refuse_what_the_rules_refuse(string constraint, string overrides)
    {
        var refused = await Assert.ThrowsAsync<SqlException>(() => this.database.ExecuteAsync(Row(overrides)));

        Assert.Contains($"\"{constraint}\"", refused.Message, StringComparison.Ordinal);
        Assert.Equal(["0"], await this.database.QueryAsync("SELECT CAST(COUNT(*) AS varchar(10)) AS Value FROM flow.WorkflowInstance"));
    }

    /// <summary>The primary key refuses a second row with the same id, byte for byte.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_key_refuses_a_second_row_with_the_same_id()
    {
        await this.database.ExecuteAsync(Row(string.Empty));

        var refused = await Assert.ThrowsAsync<SqlException>(() => this.database.ExecuteAsync(Row(string.Empty)));

        Assert.Contains("PK_WorkflowInstance", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>A valid row of each status is accepted, so the checks do not simply refuse everything.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="currentStepName">The current step's name as SQL text; null exactly when completed.</param>
    /// <param name="code">The code as SQL text, or NULL.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("running", "'reserve'", "NULL")]
    [InlineData("waiting", "'reserve'", "'awaiting_payment'")]
    [InlineData("paused", "'reserve'", "'operator_hold'")]
    [InlineData("failing", "'charge'", "'card_declined'")]
    [InlineData("cancelling", "'charge'", "'cancel_requested'")]
    [InlineData("completed", "NULL", "NULL")]
    [InlineData("failed", "'charge'", "'card_declined'")]
    [InlineData("cancelled", "'ship'", "'cancel_requested'")]
    public async Task A_valid_row_of_each_status_is_accepted(string status, string currentStepName, string code)
    {
        await this.database.ExecuteAsync(Row($"Status='{status}'|CurrentStepName={currentStepName}|Code={code}"));

        Assert.Equal([status], await this.database.QueryAsync("SELECT Status AS Value FROM flow.WorkflowInstance"));
    }

    /// <summary>
    /// The edges of the rules are accepted: an instance in flight while paused, no input, an input of the longest
    /// size, the last step, steps text of exactly 1,048,576 bytes, a modification time equal to the creation time,
    /// and a longest-length id.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_checks_accept_the_edges_of_each_rule()
    {
        var longestId = new string('a', 128);
        await this.database.ExecuteAsync(Row("Status='paused'|Code='operator_hold'|IsStepInFlight=1"));
        await this.database.ExecuteAsync(Row($"Id='{longestId}'|InputJson=NULL|CurrentStep=32|Attempt=0|ModifiedAt={Created}"));
        await this.database.ExecuteAsync(Row("Id='order:3'|InputJson=N'{\"k\":\"' + REPLICATE(CAST(N'x' AS nvarchar(max)), 3992) + N'\"}'"));
        await this.database.ExecuteAsync(Row("Id='order:4'|StepsJson=N'[\"' + REPLICATE(CAST(N'x' AS nvarchar(max)), 524284) + N'\"]'"));

        Assert.Equal(["4"], await this.database.QueryAsync("SELECT CAST(COUNT(*) AS varchar(10)) AS Value FROM flow.WorkflowInstance"));
        Assert.Equal(["1048576"], await this.database.QueryAsync("SELECT CAST(SUM(DATALENGTH(StepsJson)) AS varchar(20)) AS Value FROM flow.WorkflowInstance WHERE Id = 'order:4'"));
    }

    /// <summary>
    /// Each shipped script is a sequence of plain DDL batches: no <c>IF</c>, <c>EXEC</c> or dynamic SQL. A SQL
    /// database project builds only declarative statements, so a guarded script cannot be carried in one.
    /// </summary>
    [Fact]
    public void The_scripts_are_declarative_so_a_database_project_can_carry_them()
    {
        var statements = new[] { "CREATE SCHEMA", "CREATE TABLE", "EXECUTE sp_addextendedproperty" };
        foreach (var script in SqlServerDatabase.Scripts)
        {
            var lines = File.ReadAllLines(Path.Join(AppContext.BaseDirectory, "Sql", script))
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && !line.StartsWith("--", StringComparison.Ordinal))
                .ToArray();

            Assert.DoesNotContain(lines, line => line.StartsWith("IF ", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(lines, line => line.StartsWith("EXEC ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("EXEC(", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(lines, line => line.Contains("sp_executesql", StringComparison.OrdinalIgnoreCase));
            Assert.All(
                lines.Where(line => line.StartsWith("CREATE ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("EXECUTE ", StringComparison.OrdinalIgnoreCase)),
                line => Assert.Contains(statements, statement => line.StartsWith(statement, StringComparison.Ordinal)));
        }
    }

    /// <inheritdoc />
    public void Dispose() => this.database.Dispose();

    // An insert of a valid running row, with columns replaced by 'Column=SQL' pairs separated by '|'.
    private static string Row(string overrides)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Id"] = "'order:42'",
            ["WorkflowName"] = "'order-fulfilment'",
            ["WorkflowVersion"] = "1",
            ["Status"] = "'running'",
            ["CurrentStep"] = "1",
            ["CurrentStepName"] = "'charge'",
            ["Attempt"] = "1",
            ["IsStepInFlight"] = "0",
            ["Code"] = "NULL",
            ["InputJson"] = "N'{\"sku\":\"a1\"}'",
            ["StepsJson"] = "N'[]'",
            ["CorrelationId"] = "N'corr-1'",
            ["CausationId"] = "NULL",
            ["CreatedAt"] = Created,
            ["ModifiedAt"] = Created,
            ["Revision"] = "1",
        };
        foreach (var pair in overrides.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(entry => entry.Split('=', 2)))
        {
            values[pair[0]] = pair[1];
        }

        return "INSERT INTO flow.WorkflowInstance (" + string.Join(", ", values.Keys) + ") VALUES (" + string.Join(", ", values.Values) + ")";
    }
}
