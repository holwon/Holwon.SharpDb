namespace SharpDb.Provider.Shared.Introspection;

/// <summary>
/// The ways engines fold catalog names into reported names.
/// </summary>
/// <remarks>
/// Engines that store unquoted names uppercase (Oracle, Db2) report them lowercase while preserving
/// quoted identifiers exactly; engines that store the spelling as written leave names untouched.
/// </remarks>
internal static class NameFolding
{
    /// <summary>
    /// Reports the catalog spelling unchanged.
    /// </summary>
    /// <param name="name">The name the catalog stores.</param>
    /// <returns>The same name.</returns>
    internal static string Preserve(string name) => name;

    /// <summary>
    /// Folds a name stored entirely in uppercase letters to lowercase, preserving a quoted
    /// identifier that carries any lowercase letter exactly.
    /// </summary>
    /// <param name="name">The name the catalog stores.</param>
    /// <returns>The reported name.</returns>
    internal static string FoldUppercaseUnquoted(string name) =>
        name.All(character => !char.IsLetter(character) || char.IsUpper(character))
            ? name.ToLowerInvariant()
            : name;
}
