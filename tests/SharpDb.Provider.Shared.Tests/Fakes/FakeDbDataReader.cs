using System.Collections;
using System.Data.Common;

namespace SharpDb.Provider.Shared.Tests.Fakes;

/// <summary>
/// A forward-only reader over in-memory rows, enough to exercise the shared introspection mappings
/// without a database.
/// </summary>
/// <remarks>
/// A <see langword="null"/> cell stands for the database's NULL, matching what an ADO.NET reader
/// reports through <see cref="IsDBNull"/> for a missing value.
/// </remarks>
internal sealed class FakeDbDataReader : DbDataReader
{
    private readonly string[] _columns;
    private readonly object?[][] _rows;
    private int _rowIndex = -1;

    internal FakeDbDataReader(string[] columns, params object?[][] rows)
    {
        _columns = columns;
        _rows = rows;
    }

    public override int Depth => 0;

    public override int FieldCount => _columns.Length;

    public override bool HasRows => _rows.Length > 0;

    public override bool IsClosed => false;

    public override int RecordsAffected => 0;

    public override object this[int ordinal] => GetValue(ordinal);

    public override object this[string name] => GetValue(GetOrdinal(name));

    public override bool Read() => ++_rowIndex < _rows.Length;

    public override Task<bool> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read());

    public override bool NextResult() => false;

    public override Task<bool> NextResultAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public override object GetValue(int ordinal) => _rows[_rowIndex][ordinal] ?? DBNull.Value;

    public override int GetValues(object[] values)
    {
        var count = Math.Min(values.Length, FieldCount);
        for (var index = 0; index < count; index++)
        {
            values[index] = GetValue(index);
        }

        return count;
    }

    public override bool IsDBNull(int ordinal)
    {
        var value = _rows[_rowIndex][ordinal];
        return value is null or DBNull;
    }

    public override string GetString(int ordinal) => (string)GetValue(ordinal);

    public override int GetInt32(int ordinal) => Convert.ToInt32(GetValue(ordinal));

    public override short GetInt16(int ordinal) => Convert.ToInt16(GetValue(ordinal));

    public override long GetInt64(int ordinal) => Convert.ToInt64(GetValue(ordinal));

    public override bool GetBoolean(int ordinal) => Convert.ToBoolean(GetValue(ordinal));

    public override byte GetByte(int ordinal) => Convert.ToByte(GetValue(ordinal));

    public override char GetChar(int ordinal) => Convert.ToChar(GetValue(ordinal));

    public override DateTime GetDateTime(int ordinal) => Convert.ToDateTime(GetValue(ordinal));

    public override decimal GetDecimal(int ordinal) => Convert.ToDecimal(GetValue(ordinal));

    public override double GetDouble(int ordinal) => Convert.ToDouble(GetValue(ordinal));

    public override float GetFloat(int ordinal) => Convert.ToSingle(GetValue(ordinal));

    public override Guid GetGuid(int ordinal) => (Guid)GetValue(ordinal);

    public override string GetName(int ordinal) => _columns[ordinal];

    public override int GetOrdinal(string name)
    {
        var ordinal = Array.IndexOf(_columns, name);
        return ordinal >= 0
            ? ordinal
            : throw new IndexOutOfRangeException($"No column named '{name}'.");
    }

    public override Type GetFieldType(int ordinal) => _rows[_rowIndex][ordinal]?.GetType() ?? typeof(object);

    public override string GetDataTypeName(int ordinal) => GetFieldType(ordinal).Name;

    public override T GetFieldValue<T>(int ordinal) => (T)GetValue(ordinal);

    public override long GetBytes(
        int ordinal,
        long dataOffset,
        byte[]? buffer,
        int bufferOffset,
        int length)
    {
        var bytes = (byte[])GetValue(ordinal);
        var available = Math.Min(length, bytes.Length - (int)dataOffset);
        if (buffer is not null)
        {
            Array.Copy(bytes, dataOffset, buffer, bufferOffset, available);
        }

        return available;
    }

    public override long GetChars(
        int ordinal,
        long dataOffset,
        char[]? buffer,
        int bufferOffset,
        int length)
    {
        var chars = ((string)GetValue(ordinal)).ToCharArray();
        var available = Math.Min(length, chars.Length - (int)dataOffset);
        if (buffer is not null)
        {
            Array.Copy(chars, dataOffset, buffer, bufferOffset, available);
        }

        return available;
    }

    public override void Close()
    {
    }

    public override IEnumerator GetEnumerator() => throw new NotSupportedException();
}
