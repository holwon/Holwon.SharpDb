using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace SharpDb.Provider.Shared.Tests.Fakes;

/// <summary>
/// A command that records itself and returns the next scripted reader from its connection.
/// </summary>
internal sealed class FakeDbCommand : DbCommand
{
    private readonly FakeDbConnection _connection;
    private readonly FakeDbParameterCollection _parameters = new();
    private DbConnection? _dbConnection;

    internal FakeDbCommand(FakeDbConnection connection)
    {
        _connection = connection;
    }

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;

    public override int CommandTimeout { get; set; }

    public override CommandType CommandType { get; set; }

    public override bool DesignTimeVisible { get; set; }

    public override UpdateRowSource UpdatedRowSource { get; set; }

    protected override DbConnection? DbConnection
    {
        get => _dbConnection ?? _connection;
        set => _dbConnection = value;
    }

    protected override DbParameterCollection DbParameterCollection => _parameters;

    protected override DbTransaction? DbTransaction { get; set; }

    public override void Cancel()
    {
    }

    public override int ExecuteNonQuery()
    {
        _connection.ExecutedCommands.Add(this);
        return 0;
    }

    public override object? ExecuteScalar()
    {
        _connection.ExecutedCommands.Add(this);
        return null;
    }

    public override void Prepare()
    {
    }

    protected override DbParameter CreateDbParameter() => new FakeDbParameter();

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        _connection.ExecutedCommands.Add(this);

        if (_connection.OnExecuteReader is { } handler)
        {
            return handler(this)
                ?? throw new InvalidOperationException("The reader handler returned no reader.");
        }

        return _connection.Readers.Count > 0
            ? _connection.Readers.Dequeue()
            : throw new InvalidOperationException($"No reader scripted for command '{CommandText}'.");
    }
}
