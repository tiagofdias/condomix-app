using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Condomix.Api.Data;

/// <summary>The company and user behind the current request. Without a company, no business record is visible.</summary>
public class Tenant
{
    public Guid? CompanyId { get; set; }
    public Guid? UserId { get; set; }
}

/// <summary>
/// Tells PostgreSQL which company is asking, and drops to a role that cannot skip the row rules.
/// Npgsql resets both when the connection goes back to the pool. This needs a direct connection or a
/// session pooler: a transaction pooler such as PgBouncer could mix sessions.
/// </summary>
public class TenantConnectionInterceptor(Tenant tenant) : DbConnectionInterceptor
{
    public const string AppRole = "condomix_app";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = Command(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct = default)
    {
        await using var command = Command(connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private DbCommand Command(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = $"SET ROLE {AppRole}; SELECT set_config('app.company_id', @company, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "company";
        parameter.Value = tenant.CompanyId?.ToString() ?? "";
        command.Parameters.Add(parameter);
        return command;
    }
}
