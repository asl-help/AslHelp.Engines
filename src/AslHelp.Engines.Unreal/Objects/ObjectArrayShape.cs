using AslHelp.Memory;
using System.Collections.Generic;

namespace AslHelp.Engines.Unreal.Objects;

/// <summary>
///     Represents the storage shape of the object array that a profile lists and creates the <see cref="IObjectArray"/> of that shape.
/// </summary>
internal abstract class ObjectArrayShape
{
    /// <summary>
    ///     Creates the shape of chunks of items behind a pointer to the chunk pointers, which is <c>chunked</c> in a profile.
    /// </summary>
    /// <param name="layout">The offsets inside the array.</param>
    /// <param name="item">The offsets inside an item.</param>
    /// <returns>
    ///     The shape.
    /// </returns>
    public static ObjectArrayShape Chunked(ChunkedObjectArrayLayout layout, ObjectItemLayout item)
    {
        return new ChunkedObjectArrayShape(layout, item);
    }

    /// <summary>
    ///     Creates the shape of chunks of pointers behind a table inside the array, which is <c>indirect</c> in a profile.
    /// </summary>
    /// <param name="layout">The offsets inside the array.</param>
    /// <returns>
    ///     The shape.
    /// </returns>
    public static ObjectArrayShape Indirect(IndirectObjectArrayLayout layout)
    {
        return new IndirectObjectArrayShape(layout);
    }

    /// <summary>
    ///     Creates the shape of items behind 1 pointer, which is <c>flat</c> in a profile.
    /// </summary>
    /// <param name="layout">The offsets inside the array.</param>
    /// <param name="item">The offsets inside an item.</param>
    /// <returns>
    ///     The shape.
    /// </returns>
    public static ObjectArrayShape Item(ItemObjectArrayLayout layout, ObjectItemLayout item)
    {
        return new ItemObjectArrayShape(layout, item);
    }

    /// <summary>
    ///     Creates the shape of 1 array of object pointers, which is <c>pointers</c> in a profile.
    /// </summary>
    /// <returns>
    ///     The shape.
    /// </returns>
    public static ObjectArrayShape Pointer()
    {
        return new PointerObjectArrayShape();
    }

    /// <summary>
    ///     Creates the object array of this shape.
    /// </summary>
    /// <remarks>
    ///     An array with <paramref name="serialNumberBlocks"/> reads the serial number from the blocks for an item that doesn't keep one,
    ///     so <see cref="IObjectItemArray.ReadItem"/> has the serial number on every version or fails with the read of the blocks.
    ///     <see cref="IObjectItemArray.ReadObject"/> doesn't read the blocks.
    /// </remarks>
    /// <param name="memory">The memory to read from.</param>
    /// <param name="array">The address of the array, which is <c>ObjObjects</c> in <c>FUObjectArray</c> or <c>GObjObjects</c> itself.</param>
    /// <param name="serialNumberBlocks">The serial numbers that 4.0 to 4.10 keep apart from the array or <see langword="null"/>.</param>
    /// <returns>
    ///     The object array or a failure when the layout doesn't fit the pointer size of <paramref name="memory"/>.
    /// </returns>
    public Result<IObjectItemArray> Create(IMemoryReader memory, Address array, SerialNumberBlocks? serialNumberBlocks = null)
    {
        if (!CreateArray(memory, array).TryUnwrap(out var objectArray, out var error))
        {
            return error;
        }

        return serialNumberBlocks is null
            ? Result.Ok(objectArray)
            : Result.Ok<IObjectItemArray>(new BlockSerialObjectArray(objectArray, serialNumberBlocks));
    }

    /// <summary>
    ///     Creates the object array of this shape without serial number blocks.
    /// </summary>
    /// <param name="memory">The memory to read from.</param>
    /// <param name="array">The address of the array.</param>
    /// <returns>
    ///     The object array or a failure when the layout doesn't fit the pointer size of <paramref name="memory"/>.
    /// </returns>
    protected abstract Result<IObjectItemArray> CreateArray(IMemoryReader memory, Address array);
}

// Take the serial number of an item from the blocks when the array doesn't keep one, so a weak pointer reads it the same way on every version.
// Read the object of a slot check without the blocks, because a slot check only needs the object.
file sealed class BlockSerialObjectArray(
    IObjectItemArray array,
    SerialNumberBlocks serialNumberBlocks) : IObjectItemArray
{
    public IEnumerable<Result<Address>> Read(int count)
    {
        return array.Read(count);
    }

    public Result<int> ReadCount()
    {
        return array.ReadCount();
    }

    public Result<ObjectItem> ReadItem(int index)
    {
        if (!array.ReadItem(index).TryUnwrap(out var item, out var error))
        {
            return error;
        }

        if (item.Address == Address.Zero || item.SerialNumber is not null)
        {
            return item;
        }

        return serialNumberBlocks.Read(index).TryUnwrap(out int serialNumber, out error) ? item with { SerialNumber = serialNumber } : error;
    }

    public Result<Address> ReadObject(int index)
    {
        return array.ReadObject(index);
    }
}

file sealed class ChunkedObjectArrayShape(
    ChunkedObjectArrayLayout layout,
    ObjectItemLayout item) : ObjectArrayShape
{
    private readonly ObjectItemLayout _item = item;
    private readonly ChunkedObjectArrayLayout _layout = layout;

    protected override Result<IObjectItemArray> CreateArray(IMemoryReader memory, Address array)
    {
        if (ObjectSlots.ValidateChunks(_layout).TryUnwrapErr(out var error)
            || ObjectSlots.ValidateItem(_item, memory.Layout.PointerSize).TryUnwrapErr(out error))
        {
            return error;
        }

        return Result.Ok<IObjectItemArray>(new ChunkedObjectArray(memory, array, _layout, _item));
    }
}

file sealed class IndirectObjectArrayShape(
    IndirectObjectArrayLayout layout) : ObjectArrayShape
{
    private readonly IndirectObjectArrayLayout _layout = layout;

    protected override Result<IObjectItemArray> CreateArray(IMemoryReader memory, Address array)
    {
        return Result.Ok<IObjectItemArray>(new IndirectObjectArray(memory, array, _layout));
    }
}

file sealed class ItemObjectArrayShape(
    ItemObjectArrayLayout layout,
    ObjectItemLayout item) : ObjectArrayShape
{
    private readonly ObjectItemLayout _item = item;
    private readonly ItemObjectArrayLayout _layout = layout;

    protected override Result<IObjectItemArray> CreateArray(IMemoryReader memory, Address array)
    {
        return ObjectSlots.ValidateItem(_item, memory.Layout.PointerSize).TryUnwrapErr(out var error)
            ? error
            : Result.Ok<IObjectItemArray>(new ItemObjectArray(memory, array, _layout, _item));
    }
}

file sealed class PointerObjectArrayShape : ObjectArrayShape
{
    protected override Result<IObjectItemArray> CreateArray(IMemoryReader memory, Address array)
    {
        return Result.Ok<IObjectItemArray>(new PointerObjectArray(memory, array));
    }
}
