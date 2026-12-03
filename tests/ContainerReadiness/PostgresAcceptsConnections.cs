using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Npgsql;

namespace ContainerReadiness;

public sealed class PostgresAcceptsConnections(string username = "postgres", string password = "postgres", ushort port = 5432) : IWaitUntil
{
    public async Task<bool> UntilAsync(IContainer container)
    {
        var connectionString = new NpgsqlConnectionStringBuilder
        {
            Host = container.Hostname,
            Port = container.GetMappedPublicPort(port),
            Username = username,
            Password = password,
            Database = "postgres",
            Timeout = 2,
            Pooling = false,
        }.ConnectionString;
        try
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT 1", connection);
            return await command.ExecuteScalarAsync() is 1;
        }
        catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException or TimeoutException or IOException or System.Net.Sockets.SocketException)
        {
            return false;
        }
    }
}
