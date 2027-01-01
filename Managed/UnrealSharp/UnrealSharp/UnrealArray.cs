using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using UnrealSharp.Core;
using UnrealSharp.Core.Marshallers;
using UnrealSharp.Interop;

namespace UnrealSharp;

public class UnrealArrayEnumerator<T>(UnrealArrayBase<T> array) : IEnumerator<T>
{
    private int _index = -1;
    public T Current => array.Get(_index);
    
    object? System.Collections.IEnumerator.Current => Current;

    public void Dispose()
    {
        
    }
    
    public bool MoveNext()
    {
        ++_index;
        return _index < array.Count;
    }

    public void Reset()
    {
        _index = -1;
    }
}

public abstract unsafe class UnrealArrayBase<T> : IEnumerable<T>
{
    protected readonly IntPtr NativeProperty;
    protected MarshallingDelegates<T>.FromNative FromNative;
    protected MarshallingDelegates<T>.ToNative ToNative;
    
    protected UnmanagedArray* NativeBuffer { get; }

    protected UnrealArrayBase(IntPtr nativeProperty, IntPtr nativeBuffer, MarshallingDelegates<T>.ToNative toNative, MarshallingDelegates<T>.FromNative fromNative)
    {
        NativeProperty = nativeProperty;
        NativeBuffer = (UnmanagedArray*) nativeBuffer;
        FromNative = fromNative;
        ToNative = toNative;
    }

    /// <summary>
    /// The number of elements in the array.
    /// </summary>
    public int Count => NativeBuffer->ArrayNum;

    /// <summary>
    /// The native buffer that holds the array data.
    /// </summary>
    protected IntPtr NativeArrayBuffer => NativeBuffer->Data;

    /// <summary>
    /// Clears the array.
    /// </summary>
    protected void ClearInternal()
    {
        Bind_FArrayProperty.CallEmptyArray(NativeProperty, NativeBuffer);
    }

    /// <summary>
    /// Adds an element to the array.
    /// </summary>
    protected void AddInternal()
    {
        Bind_FArrayProperty.CallAddToArray(NativeProperty, NativeBuffer);
    }

    /// <summary>
    /// Inserts an element into the array at the specified index.
    /// </summary>
    /// <param name="index"> The index to insert the element at. </param>
    protected void InsertInternal(int index)
    {
        Bind_FArrayProperty.CallInsertInArray(NativeProperty, NativeBuffer, index);
    }

    /// <summary>
    /// Removes an element from the array at the specified index.
    /// </summary>
    /// <param name="index"> The index to remove the element at. </param>
    protected void RemoveAtInternal(int index)
    {
        Bind_FArrayProperty.CallRemoveFromArray(NativeProperty, NativeBuffer, index);
    }

    /// <summary>
    /// Gets the element at the specified index.
    /// </summary>
    /// <param name="index"> The index of the element to get. </param>
    /// <returns> The element at the specified index. </returns>
    /// <exception cref="IndexOutOfRangeException"> Thrown if the index is out of bounds. </exception>
    public T Get(int index)
    {
        if (index < 0 || index >= Count)
        {
            throw new IndexOutOfRangeException($"Index {index} out of bounds. Array is size {Count}");
        }
        
        return FromNative(NativeArrayBuffer, index);
    }

    /// <summary>
    /// Does the array contain the specified element?
    /// </summary>
    /// <param name="item"> The element to check for. </param>
    /// <returns> True if the element is in the array, false otherwise. </returns>
    public bool Contains(T item)
    {
        foreach (T element in this)
        {
            if (EqualityComparer<T>.Default.Equals(element, item))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Gets the enumerator for the array.
    /// </summary>
    /// <returns> The enumerator for the array. </returns>
    public IEnumerator<T> GetEnumerator()
    {
        return new UnrealArrayEnumerator<T>(this);
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}

public class ArrayCopyMarshaller<T>
{
    private readonly IntPtr _nativeProperty;
    private readonly MarshallingDelegates<T>.ToNative _innerTypeToNative;
    private readonly MarshallingDelegates<T>.FromNative _innerTypeFromNative;
    private readonly bool _copyBlittable;

    public ArrayCopyMarshaller(IntPtr nativeProperty, MarshallingDelegates<T>.ToNative toNative, MarshallingDelegates<T>.FromNative fromNative)
    {
        _nativeProperty = nativeProperty;
        _innerTypeFromNative = fromNative;
        _innerTypeToNative = toNative;

        _copyBlittable = CanCopyDirectly(toNative, fromNative);
    }

    private static bool CanCopyDirectly(Delegate? toNative, Delegate? fromNative)
    {
        // Never bypass a custom conversion, even for unmanaged elements.
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>()
            || toNative is not { HasSingleTarget: true, Target: null }
            || fromNative is not { HasSingleTarget: true, Target: null }) return false;

        Type? type = toNative.Method.DeclaringType;
        if (type is not { IsConstructedGenericType: true } || type != fromNative.Method.DeclaringType
            || type.GenericTypeArguments[0] != typeof(T)) return false;

        Type marshaller = type.GetGenericTypeDefinition();
        if (marshaller == typeof(BlittableMarshaller<>)) return true;
        if (marshaller != typeof(StructMarshaller<>)) return false;

        // These generated structs marshal only scalar fields. Verify the actual
        // engine layout before copying any bytes, including BGRA channel order.
        if (typeof(T) == typeof(CoreUObject.FVector4)) return CoreUObject.FVector4.HasNativeArrayLayout();
        if (typeof(T) == typeof(CoreUObject.FColor)) return CoreUObject.FColor.HasNativeArrayLayout();
        if (typeof(T) == typeof(CoreUObject.FIntVector)) return CoreUObject.FIntVector.HasNativeArrayLayout();
        return false;
    }

    public unsafe void ToNative(IntPtr nativeBuffer, int arrayIndex, IEnumerable<T> obj)
    {
        UnmanagedArray* mirror = (UnmanagedArray*)nativeBuffer + arrayIndex;
        if (obj == null)
        {
            Bind_FArrayProperty.CallEmptyArray(_nativeProperty, mirror);
            return;
        }

        // Materialize deferred and native-backed enumerables before resizing:
        // the source may be a view of the same native array.
        ReadOnlySpan<T> source = obj switch
        {
            T[] array => array,
            List<T> list when list.GetType() == typeof(List<T>) => CollectionsMarshal.AsSpan(list),
            _ => obj.ToArray()
        };
        Bind_FArrayProperty.CallInitializeArray(_nativeProperty, mirror, source.Length);
        if (source.IsEmpty) return;

        if (_copyBlittable)
        {
            source.CopyTo(new Span<T>(mirror->Data.ToPointer(), source.Length));
            return;
        }

        for (int i = 0; i < source.Length; ++i)
        {
            _innerTypeToNative(mirror->Data, i, source[i]);
        }
    }

    public unsafe List<T> FromNative(IntPtr nativeBuffer, int arrayIndex)
    {
        UnmanagedArray* array = (UnmanagedArray*)nativeBuffer + arrayIndex;
        int count = array->ArrayNum;
        List<T> result = new(count);
        if (count == 0) return result;

        if (_copyBlittable)
        {
            CollectionsMarshal.SetCount(result, count);
            new ReadOnlySpan<T>(array->Data.ToPointer(), count).CopyTo(CollectionsMarshal.AsSpan(result));
            return result;
        }

        for (int i = 0; i < count; ++i)
        {
            result.Add(_innerTypeFromNative(array->Data, i));
        }
        return result;
    }

    public unsafe void DestructInstance(IntPtr nativeBuffer, int arrayIndex)
    {
        Bind_FArrayProperty.CallEmptyArray(_nativeProperty, (UnmanagedArray*)nativeBuffer + arrayIndex);
    }
}
