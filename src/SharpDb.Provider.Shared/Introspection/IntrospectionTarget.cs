using SharpDb.Abstractions.Schema;

namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// The object an object-lookup query found, carrying both the engine handle child reads need and
/// the identity the Schema model reports.
/// </summary>
/// <typeparam name="THandle">
/// The engine's catalog handle: a catalog-spelled name, an object id, or whatever the engine's
/// child statements bind to identify the object.
/// </typeparam>
/// <param name="Handle">The value child reads bind to identify the object.</param>
/// <param name="Name">The object's reported name, before name folding.</param>
/// <param name="Type">Whether the object is a table or a view.</param>
/// <param name="Comment">The object's comment as read, before comment normalisation.</param>
internal sealed record IntrospectionTarget<THandle>(
    THandle Handle,
    string Name,
    TableType Type,
    string? Comment);
