using System.Runtime.CompilerServices;

namespace UnrealSharp.CoreUObject;

// The generated static constructors obtain NativeDataSize and the offsets from
// UE reflection. Compare with managed field addresses once per array binding.
public partial record struct FVector4
{
    internal static bool HasNativeArrayLayout()
    {
        FVector4 value = default;
        ref double start = ref Unsafe.As<FVector4, double>(ref value);
        return NativeDataSize == Unsafe.SizeOf<FVector4>()
            && X_Offset == Unsafe.ByteOffset(ref start, ref value.X)
            && Y_Offset == Unsafe.ByteOffset(ref start, ref value.Y)
            && Z_Offset == Unsafe.ByteOffset(ref start, ref value.Z)
            && W_Offset == Unsafe.ByteOffset(ref start, ref value.W);
    }
}

public partial record struct FColor
{
    internal static bool HasNativeArrayLayout()
    {
        FColor value = default;
        ref byte start = ref Unsafe.As<FColor, byte>(ref value);
        return NativeDataSize == Unsafe.SizeOf<FColor>()
            && B_Offset == Unsafe.ByteOffset(ref start, ref value.B)
            && G_Offset == Unsafe.ByteOffset(ref start, ref value.G)
            && R_Offset == Unsafe.ByteOffset(ref start, ref value.R)
            && A_Offset == Unsafe.ByteOffset(ref start, ref value.A);
    }
}

public partial record struct FIntVector
{
    internal static bool HasNativeArrayLayout()
    {
        FIntVector value = default;
        ref int start = ref Unsafe.As<FIntVector, int>(ref value);
        return NativeDataSize == Unsafe.SizeOf<FIntVector>()
            && X_Offset == Unsafe.ByteOffset(ref start, ref value.X)
            && Y_Offset == Unsafe.ByteOffset(ref start, ref value.Y)
            && Z_Offset == Unsafe.ByteOffset(ref start, ref value.Z);
    }
}
