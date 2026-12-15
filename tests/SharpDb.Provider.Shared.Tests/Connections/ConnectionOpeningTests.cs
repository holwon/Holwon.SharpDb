using SharpDb.Provider.Shared.Connections;
using SharpDb.Provider.Shared.Tests.Fakes;

namespace SharpDb.Provider.Shared.Tests.Connections;

/// <summary>
/// The shared connection-opening scaffold: a connection that fails to open or finish read-only
/// setup is disposed before the failure leaves the Provider.
/// </summary>
public sealed class ConnectionOpeningTests
{
    /// <summary>
    /// A connection whose open fails is disposed and the original failure is rethrown.
    /// </summary>
    [Fact]
    public async Task OpenAsync_disposes_the_connection_when_open_fails()
    {
        var failure = new InvalidOperationException("cannot connect");
        var connection = new FakeDbConnection { OpenFailure = failure };

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ConnectionOpening.OpenAsync(() => connection, configureReadOnly: null, CancellationToken.None));

        Assert.Same(failure, thrown);
        Assert.Equal(1, connection.OpenCount);
        Assert.Equal(1, connection.DisposeCount);
    }

    /// <summary>
    /// A connection whose read-only setup fails is disposed and the setup failure is rethrown.
    /// </summary>
    [Fact]
    public async Task OpenAsync_disposes_the_connection_when_read_only_setup_fails()
    {
        var failure = new InvalidOperationException("read-only refused");
        var connection = new FakeDbConnection();
        var configured = false;

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ConnectionOpening.OpenAsync(
                () => connection,
                (_, _) =>
                {
                    configured = true;
                    return Task.FromException(failure);
                },
                CancellationToken.None));

        Assert.Same(failure, thrown);
        Assert.True(configured);
        Assert.Equal(1, connection.OpenCount);
        Assert.Equal(1, connection.DisposeCount);
    }

    /// <summary>
    /// A connection that opens and finishes setup is returned undisposed, with its setup run.
    /// </summary>
    [Fact]
    public async Task OpenAsync_returns_the_connection_after_setup_succeeds()
    {
        var connection = new FakeDbConnection();
        var configured = false;

        var returned = await ConnectionOpening.OpenAsync(
            () => connection,
            (_, _) =>
            {
                configured = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);

        Assert.Same(connection, returned);
        Assert.True(configured);
        Assert.Equal(1, connection.OpenCount);
        Assert.Equal(0, connection.DisposeCount);
    }
}
