namespace UnrealSharp;

/// <summary>Indexed input for a synchronous native array copy.</summary>
internal static class MarshallingCollection
{
    internal static IList<T> AsIndexed<T>(IEnumerable<T> values)
    {
        // Borrow standard indexed containers for this synchronous copy. The
        // caller must not mutate the input while it is being marshalled.
        // Preserve materialization/enumeration semantics for custom inputs.
        if (values is T[] array) return array;
        if (values.GetType() == typeof(List<T>)) return (List<T>)values;
        return values.ToList();
    }
}
