using Npgsql;
using NpgsqlTypes;

namespace MiniFab.Api.Data;

/// <summary>A query result in a JSON-friendly shape.</summary>
public sealed record TableResult(IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows, bool Truncated);

public sealed record SqlParam(string Name, object? Value, NpgsqlDbType Type);

/// <summary>
/// Runs every query inside a READ ONLY transaction that is always rolled back,
/// with a statement timeout. The agent can read anything but change nothing.
/// </summary>
public sealed class Db(NpgsqlDataSource dataSource)
{
    private const int StatementTimeoutMs = 10_000;

    public async Task<TableResult> QueryAsync(
        string sql, IEnumerable<SqlParam>? parameters = null, int maxRows = 200, CancellationToken ct = default)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        try
        {
            await using (var setup = new NpgsqlCommand(
                $"SET TRANSACTION READ ONLY; SET LOCAL statement_timeout = {StatementTimeoutMs}", conn, tx))
            {
                await setup.ExecuteNonQueryAsync(ct);
            }

            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            foreach (var p in parameters ?? [])
                cmd.Parameters.Add(new NpgsqlParameter(p.Name, p.Type) { Value = p.Value ?? DBNull.Value });

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
            var rows = new List<object?[]>();
            var truncated = false;
            while (await reader.ReadAsync(ct))
            {
                if (rows.Count == maxRows) { truncated = true; break; }
                var row = new object?[reader.FieldCount];
                for (var i = 0; i < row.Length; i++)
                    row[i] = reader.IsDBNull(i) ? null : Normalize(Read(reader, i));
                rows.Add(row);
            }
            return new TableResult(columns, rows, truncated);
        }
        finally
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
    }

    // PostgreSQL numeric can exceed System.Decimal (e.g. an unrounded division); fall back to double.
    private static object Read(NpgsqlDataReader reader, int i)
    {
        if (reader.GetFieldType(i) != typeof(decimal)) return reader.GetValue(i);
        try
        {
            return reader.GetDecimal(i);
        }
        catch (OverflowException)
        {
            return reader.GetDouble(i);
        }
    }

    // JSON has no Infinity; the simulator uses it for "waiting for input".
    private static object Normalize(object value) => value switch
    {
        double d when double.IsPositiveInfinity(d) => "Infinity",
        double d when double.IsNegativeInfinity(d) => "-Infinity",
        double d when double.IsNaN(d) => "NaN",
        double d => Math.Round(d, 6),
        decimal m => m,
        DateTime t => t.ToString("O"),
        _ => value,
    };
}
