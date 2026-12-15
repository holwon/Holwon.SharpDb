using System.Data.Common;
using SharpDb.Abstractions.Schema;

namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// Runs one engine's introspection statements into the Schema model. The engine supplies its SQL
/// and row facts; this module owns the loops, grouping, name folding, comment normalisation,
/// action decoding and model assembly, so a mapping fix reaches every engine at once.
/// </summary>
/// <typeparam name="THandle">
/// The engine's catalog handle: a catalog-spelled name, an object id, or whatever the engine's
/// child statements bind to identify the looked-up object.
/// </typeparam>
internal sealed class SchemaIntrospection<THandle>
{
    /// <summary>
    /// The engine's SQL and facts.
    /// </summary>
    private readonly EngineIntrospection<THandle> _engine;

    /// <summary>
    /// Creates the shared introspection module around one engine's facts.
    /// </summary>
    /// <param name="engine">The engine's SQL, row mappings and facts.</param>
    internal SchemaIntrospection(EngineIntrospection<THandle> engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>
    /// Lists the tables and views in the connection's scope.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The objects the engine's listing query returned, mapped and normalized.</returns>
    internal async Task<IReadOnlyList<TableInfo>> ListTablesAsync(
        DbConnection connection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var tables = await ReadRowsAsync(
            connection,
            _engine.Sql.ListTables,
            bind: null,
            _engine.MapTable,
            cancellationToken);

        for (var index = 0; index < tables.Count; index++)
        {
            var table = tables[index];
            tables[index] = table with
            {
                Name = _engine.FoldName(table.Name),
                Comment = _engine.NormalizeObjectComment(table.Comment, table.Type),
            };
        }

        return _engine.TransformTables is { } transform
            ? transform(tables)
            : tables;
    }

    /// <summary>
    /// Lists the databases the connection's account can see.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The database names the engine's listing query returned, mapped and normalized.</returns>
    internal async Task<IReadOnlyList<string>> ListDatabasesAsync(
        DbConnection connection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var databases = await ReadRowsAsync(
            connection,
            _engine.Sql.ListDatabases,
            bind: null,
            _engine.MapDatabase,
            cancellationToken);

        for (var index = 0; index < databases.Count; index++)
        {
            databases[index] = _engine.FoldName(databases[index]);
        }

        return _engine.TransformDatabases is { } transform
            ? transform(databases)
            : databases;
    }

    /// <summary>
    /// Describes one table or view, or returns <see langword="null"/> when the database holds no
    /// object by that name.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="tableName">The name the caller asked for.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The table's schema, or <see langword="null"/> when it does not exist.</returns>
    internal async Task<TableSchema?> DescribeTableAsync(
        DbConnection connection,
        string tableName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(tableName);

        var target = await FindObjectAsync(connection, tableName, cancellationToken);
        if (target is null)
        {
            return null;
        }

        IReadOnlyList<ColumnInfo> columns;
        IReadOnlyList<string> primaryKey;
        if (_engine.ReadColumnsAndPrimaryKeyCustom is { } readColumnsAndPrimaryKey)
        {
            var tableShape = await readColumnsAndPrimaryKey(
                connection,
                target.Handle,
                cancellationToken);
            columns = NormalizeColumns(tableShape.Columns);
            primaryKey = FoldNames(tableShape.PrimaryKey);
        }
        else
        {
            columns = await ReadColumnsAsync(connection, target, cancellationToken);
            primaryKey = await ReadPrimaryKeyAsync(connection, target, cancellationToken);
        }

        if (_engine.AdjustColumns is { } adjustColumns)
        {
            columns = adjustColumns(columns, primaryKey);
        }

        var foreignKeys = await ReadForeignKeysAsync(connection, target, cancellationToken);
        var indexes = await ReadIndexesAsync(connection, target, cancellationToken);

        return new TableSchema(
            target.Name,
            target.Type,
            target.Comment,
            columns,
            primaryKey,
            foreignKeys,
            indexes);
    }

    /// <summary>
    /// Finds the table or view a caller named and maps its lookup row to the object the child reads
    /// use, applying name folding and object-comment normalisation to the reported identity.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="tableName">The name the caller asked for.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The object, or <see langword="null"/> when the database holds no such object.</returns>
    private async Task<IntrospectionTarget<THandle>?> FindObjectAsync(
        DbConnection connection,
        string tableName,
        CancellationToken cancellationToken)
    {
        await using var command = _engine.CreateCommand(connection);
        command.CommandText = _engine.Sql.FindObject;
        _engine.BindLookupParameter(command, tableName);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var target = _engine.MapObject(reader);
        return target with
        {
            Name = _engine.FoldName(target.Name),
            Comment = _engine.NormalizeObjectComment(target.Comment, target.Type),
        };
    }

    /// <summary>
    /// Reads a table's columns.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="target">The looked-up object child reads key on.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The columns in declaration order.</returns>
    private async Task<IReadOnlyList<ColumnInfo>> ReadColumnsAsync(
        DbConnection connection,
        IntrospectionTarget<THandle> target,
        CancellationToken cancellationToken)
    {
        var columns = await ReadRowsAsync(
            connection,
            _engine.Sql.ReadColumns,
            command => _engine.BindHandleParameter(command, target.Handle),
            reader => _engine.MapColumn(reader, target),
            cancellationToken);

        return NormalizeColumns(columns);
    }

    /// <summary>
    /// Reads a table's primary key, in key order.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="target">The looked-up object child reads key on.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The key's column names, in key order.</returns>
    /// <exception cref="InvalidOperationException">
    /// The engine supplies neither a primary-key statement nor a combined columns-and-primary-key
    /// reader.
    /// </exception>
    private async Task<IReadOnlyList<string>> ReadPrimaryKeyAsync(
        DbConnection connection,
        IntrospectionTarget<THandle> target,
        CancellationToken cancellationToken)
    {
        var sql = _engine.Sql.ReadPrimaryKey
            ?? throw new InvalidOperationException(
                "The engine supplies neither a primary-key statement nor a combined "
                + "columns-and-primary-key reader.");
        var columns = await ReadRowsAsync(
            connection,
            sql,
            command => _engine.BindHandleParameter(command, target.Handle),
            _engine.MapPrimaryKeyColumn,
            cancellationToken);

        return FoldNames(columns);
    }

    /// <summary>
    /// Applies the engine's name folding and column-comment normalisation to read columns.
    /// </summary>
    /// <param name="columns">The columns as mapped from the engine's rows.</param>
    /// <returns>The normalized columns in the same order.</returns>
    private IReadOnlyList<ColumnInfo> NormalizeColumns(IReadOnlyList<ColumnInfo> columns)
    {
        var normalized = columns.ToArray();
        for (var index = 0; index < normalized.Length; index++)
        {
            var column = normalized[index];
            normalized[index] = column with
            {
                Name = _engine.FoldName(column.Name),
                Comment = _engine.NormalizeColumnComment(column.Comment),
            };
        }

        return normalized;
    }

    /// <summary>
    /// Applies the engine's name folding to a list of names.
    /// </summary>
    /// <param name="names">The names as the engine's rows report them.</param>
    /// <returns>The folded names in the same order.</returns>
    private IReadOnlyList<string> FoldNames(IReadOnlyList<string> names)
    {
        var folded = new string[names.Count];
        for (var index = 0; index < names.Count; index++)
        {
            folded[index] = _engine.FoldName(names[index]);
        }

        return folded;
    }

    /// <summary>
    /// Reads a table's foreign keys, grouping rows by constraint name and decoding their actions.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="target">The looked-up object child reads key on.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One entry per foreign key, in the order the query first reported each constraint.</returns>
    private async Task<IReadOnlyList<ForeignKeyInfo>> ReadForeignKeysAsync(
        DbConnection connection,
        IntrospectionTarget<THandle> target,
        CancellationToken cancellationToken)
    {
        var rows = await ReadRowsAsync(
            connection,
            _engine.Sql.ReadForeignKeys,
            command => _engine.BindHandleParameter(command, target.Handle),
            reader => _engine.MapForeignKeyRow(reader, target),
            cancellationToken);

        return rows
            .GroupBy(row => _engine.FoldName(row.Name))
            .Select(group => new ForeignKeyInfo(
                Name: group.Key,
                Columns: group.Select(row => _engine.FoldName(row.LocalColumn)).ToArray(),
                ReferencedTable: _engine.FoldName(group.First().ReferencedTable),
                ReferencedColumns: group
                    .Where(row => row.ReferencedColumn is not null)
                    .Select(row => _engine.FoldName(row.ReferencedColumn!))
                    .ToArray(),
                OnDelete: _engine.DeleteActions.Decode(group.First().OnDeleteCode),
                OnUpdate: _engine.UpdateActions is null
                    ? ForeignKeyAction.NoAction
                    : _engine.UpdateActions.Decode(group.First().OnUpdateCode)))
            .ToArray();
    }

    /// <summary>
    /// Reads a table's indexes, grouping rows by index name and leaving out unnamed expression columns.
    /// </summary>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="target">The looked-up object child reads key on.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One entry per index, in the order the query first reported each index.</returns>
    private async Task<IReadOnlyList<IndexInfo>> ReadIndexesAsync(
        DbConnection connection,
        IntrospectionTarget<THandle> target,
        CancellationToken cancellationToken)
    {
        if (_engine.ReadIndexesCustom is { } readIndexesCustom)
        {
            return await readIndexesCustom(connection, target.Handle, cancellationToken);
        }

        var bind = _engine.BindIndexesParameter ?? _engine.BindHandleParameter;
        var rows = await ReadRowsAsync(
            connection,
            _engine.Sql.ReadIndexes,
            command => bind(command, target.Handle),
            reader => _engine.MapIndexRow(reader, target),
            cancellationToken);

        return rows
            .GroupBy(row => _engine.FoldName(row.Name))
            .Select(group => new IndexInfo(
                group.Key,
                group.First().IsUnique,
                group
                    .Where(row => row.Column is not null)
                    .Select(row => _engine.FoldName(row.Column!))
                    .ToArray()))
            .ToArray();
    }

    /// <summary>
    /// Runs one statement and maps every row it returns.
    /// </summary>
    /// <typeparam name="TRow">The mapped row type.</typeparam>
    /// <param name="connection">An open connection to the database.</param>
    /// <param name="sql">The statement text.</param>
    /// <param name="bind">Binds the statement's parameters, or <see langword="null"/> when it has none.</param>
    /// <param name="map">Maps one reader row.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The mapped rows in query order.</returns>
    private async Task<List<TRow>> ReadRowsAsync<TRow>(
        DbConnection connection,
        string sql,
        Action<DbCommand>? bind,
        Func<DbDataReader, TRow> map,
        CancellationToken cancellationToken)
    {
        await using var command = _engine.CreateCommand(connection);
        command.CommandText = sql;
        bind?.Invoke(command);

        var rows = new List<TRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(map(reader));
        }

        return rows;
    }
}
