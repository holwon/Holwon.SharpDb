using System.IO.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SharpDb.Abstractions;
using SharpDb.Core.Configuration;
using SharpDb.Core.Guard;
using SharpDb.Core.Mcp;

namespace SharpDb.Core.Tests.Mcp;

/// <summary>
/// A running server with a client attached to it over an in-memory pipe.
/// </summary>
/// <remarks>
/// The client is a real <see cref="McpClient"/> talking to a real server, so a test exercises the
/// whole path a client takes — tool registration, invocation, and the result the protocol carries
/// back — while the database stays a double.
/// </remarks>
internal sealed class McpSession : IAsyncDisposable
{
    /// <summary>
    /// The host the server runs in.
    /// </summary>
    private readonly IHost _host;

    /// <summary>
    /// The client connected to the server.
    /// </summary>
    private readonly McpClient _client;

    /// <summary>
    /// Creates a session from an already-started host and client.
    /// </summary>
    /// <param name="host">The running host.</param>
    /// <param name="client">The connected client.</param>
    private McpSession(IHost host, McpClient client)
    {
        _host = host;
        _client = client;
    }

    /// <summary>
    /// The client the test drives.
    /// </summary>
    internal McpClient Client => _client;

    /// <summary>
    /// Starts a server with the schema tools and connects a client to it.
    /// </summary>
    /// <param name="provider">The database double the tools answer through, or <see langword="null"/> for the default double.</param>
    /// <param name="options">The configuration the tools read, or <see langword="null"/> for the default stub configuration.</param>
    /// <param name="loggerProvider">A provider that captures the server's logs, or <see langword="null"/> when logs are not asserted.</param>
    /// <returns>The connected session, which the caller disposes.</returns>
    internal static async Task<McpSession> StartAsync(
        StubDatabaseProvider? provider = null,
        SharpDbOptions? options = null,
        ILoggerProvider? loggerProvider = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(
            new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory });

        if (loggerProvider is not null)
        {
            builder.Logging.AddProvider(loggerProvider);
        }

        builder.Services.AddSingleton<IDatabaseProvider>(provider ?? new StubDatabaseProvider());
        builder.Services.AddSingleton(options ?? new SharpDbOptions
        {
            Type = "stub",
            ConnectionString = "stub",
        });
        builder.Services.AddSingleton(new ReadOnlyGuard(SharedReadOnlyPolicy.Generic));

        // The pipe carries the client's words one way and the server's the other; each stream is
        // read at one end and written at the other, so the two are crossed deliberately.
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();

        builder.Services
            .AddMcpServer()
            .WithTools<SchemaTools>()
            .WithTools<QueryTools>()
            .WithStreamServerTransport(
                clientToServer.Reader.AsStream(),
                serverToClient.Writer.AsStream());

        var host = builder.Build();
        await host.StartAsync();

        var client = await McpClient.CreateAsync(new StreamClientTransport(
            clientToServer.Writer.AsStream(),
            serverToClient.Reader.AsStream()));

        return new McpSession(host, client);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _host.StopAsync();
        _host.Dispose();
    }
}
