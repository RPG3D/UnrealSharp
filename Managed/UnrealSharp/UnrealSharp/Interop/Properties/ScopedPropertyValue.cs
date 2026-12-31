namespace UnrealSharp.Interop.Properties;

// UnrealSharp Mobile: the caller owns the stack allocation (Size + alignment - 1).
// Keep initialization and destruction paired even when a marshaller throws.
internal readonly ref struct ScopedPropertyValue
{
    private readonly NativeProperty _property;
    internal IntPtr Address { get; }

    internal unsafe ScopedPropertyValue(NativeProperty property, byte* buffer, int alignment)
    {
        _property = property;
        Address = Bind_FProperty.AlignBuffer(buffer, alignment);
        property.InitializeValue(Address);
    }

    public void Dispose() => _property.DestroyValue(Address);
}
