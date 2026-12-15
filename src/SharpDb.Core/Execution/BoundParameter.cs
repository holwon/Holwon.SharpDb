namespace SharpDb.Core.Execution;

/// <summary>
/// One value a statement binds, with the placeholder name it answers.
/// </summary>
/// <param name="Name">The placeholder's name, without its marker or leading <c>@</c>.</param>
/// <param name="Value">The value the caller supplied for that name.</param>
/// <remarks>
/// For a dialect that binds by name, the name is what the Driver matches and the order is
/// incidental. For a dialect that binds by position (Db2), the order is what pairs each value with
/// its marker; the name is kept so the occurrence sequence stays readable, and a repeated name
/// appears once per occurrence.
/// </remarks>
public readonly record struct BoundParameter(string Name, object? Value);
