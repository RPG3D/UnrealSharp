using UnrealSharp.Binds;
using UnrealSharp.Core;

namespace UnrealSharp.Interop;

[NativeCallbacks]
public static unsafe partial class Bind_UFunction
{
    public static delegate* unmanaged<IntPtr, UInt16> GetNativeFunctionParamsSize;
    // UnrealSharp Mobile: query parameter alignment independently of the function size.
    public static delegate* unmanaged<IntPtr, int> GetNativeFunctionParamsAlignment;
    public static delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr> CreateNativeFunctionCustomStructSpecialization;
    public static delegate* unmanaged<IntPtr, IntPtr, void> InitializeFunctionParams;
    public static delegate* unmanaged<IntPtr, IntPtr, void> DestroyFunctionParams;
}
