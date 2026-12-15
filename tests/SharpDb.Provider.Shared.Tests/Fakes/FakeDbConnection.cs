using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace SharpDb.Provider.Shared.Tests.Fakes;

/// <summary>
/// A connection whose opening, disposal and command execution are driven by the test.
/// </summary>
internal sealed class FakeDbConnection : DbConnection
{
    private ConnectionState _state = ConnectionState.Closed;
    private int _disposeCount;

    /// <summary>
    /// The exception <see cref="OpenAsync"/> fails with, or <see langword="null"/> to open.
    /// </summary>
    internal Exception? OpenFailure { get; set; }

    /// <summary>
    /// Custom reader selection for commands, when set instead of <see cref="Readers"/>.
    /// </summary>
    internal Func<FakeDbCommand, DbDataReader?>? OnExecuteReader { get; set; }

    /// <summary>
    /// The readers commands consume in order.
    /// </summary>
    internal Queue<DbDataReader> Readers { get; } = new();

    /// <summary>
    /// Every command that executed a reader, in call order.
    /// </summary>
    internal List<FakeDbCommand> ExecutedCommands { get; } = [];

    /// <summary>
    /// How many times the connection was opened.
    /// </summary>
    internal int OpenCount { get; private set; }

    /// <summary>
    /// How many times the connection was disposed.
    /// </summary>
    internal int DisposeCount => Volatile.Read(ref _disposeCount);

    [AllowNull]
    public override string ConnectionString { get; set; } = string.Empty;

    public override string Database => "fake";

    public override string DataSource => "fake";

    public override string ServerVersion => "1.0";

    public override ConnectionState State => _state;

    public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();

    public override void Close() => _state = ConnectionState.Closed;

    public override void Open()
    {
        OpenCount++;
        if (OpenFailure is not null)
        {
            throw OpenFailure;
        }

        _state = ConnectionState.Open;
    }

    public override Task OpenAsync(CancellationToken cancellationToken)
    {
        OpenCount++;
        if (OpenFailure is not null)
        {
            return Task.FromException(OpenFailure);
        }

        _state = ConnectionState.Open;
        return Task.CompletedTask;
    }

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) =>
        throw new NotSupportedException();

    protected override DbCommand CreateDbCommand() => new FakeDbCommand(this);

    public override ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref _disposeCount);
        return ValueTask.CompletedTask;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Interlocked.Increment(ref _disposeCount);
        }

        base.Dispose(disposing);
    }
}
