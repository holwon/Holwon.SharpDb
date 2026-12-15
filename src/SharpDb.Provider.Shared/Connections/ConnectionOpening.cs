using System.Data.Common;

namespace SharpDb.Provider.Shared.Connections;

/// <summary>
/// Opens a connection and runs the engine's read-only setup, disposing the connection on any
/// failure so a refused open or setup never leaks a half-open handle.
/// </summary>
internal static class ConnectionOpening
{
    /// <summary>
    /// Creates and opens a connection, runs the read-only setup, and hands the open connection back.
    /// </summary>
    /// <param name="createConnection">Builds the engine's connection with its connection string already applied.</param>
    /// <param name="configureReadOnly">
    /// Runs the engine's read-only setup after opening, or <see langword="null"/> when the connection
    /// string already carries the read-only intent.
    /// </param>
    /// <param name="cancellationToken">Cancels the open or the setup.</param>
    /// <returns>The open connection, owned by the caller.</returns>
    /// <remarks>
    /// Any failure — during <see cref="DbConnection.OpenAsync(CancellationToken)"/> or during the
    /// setup that follows it — disposes the connection before the original exception leaves this
    /// method, the way every Provider already handled it.
    /// </remarks>
    internal static async Task<DbConnection> OpenAsync(
        Func<DbConnection> createConnection,
        Func<DbConnection, CancellationToken, Task>? configureReadOnly,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(createConnection);

        var connection = createConnection();
        try
        {
            await connection.OpenAsync(cancellationToken);

            if (configureReadOnly is not null)
            {
                await configureReadOnly(connection, cancellationToken);
            }

            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
