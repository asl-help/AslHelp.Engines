using AslHelp.Engines.Unreal.Objects;
using AslHelp.Memory;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Engines.Unreal.Tests.Objects;

[TestFixtureSource(nameof(_fixtures))]
public sealed class PointerObjectArrayTests(
    MemoryLayout memoryLayout,
    Address start)
{
    // Starts every address above the signed 4-byte range on x86 and above 4 GB on x64, so a 4-byte or sign-extended pointer read fails.
    private static readonly TestFixtureData[] _fixtures =
    [
        new(MemoryLayouts.X86, new Address(0x8000_0000)),
        new(MemoryLayouts.X64, new Address(0x7FF6_0000_0000)),
    ];

    private readonly Address _array = start;
    private readonly Address _data = start + 0x1000;
    private readonly Address _object = start + 0x10_0000;

    // The count sits 1 pointer past the data pointer.
    [Test]
    public void ReadCount_ReadableArray_ReturnsCount()
    {
        Assert.That(new PointerObjectArray(MemoryWithObjects(20), _array).ReadCount().Unwrap(), Is.EqualTo(20));
    }

    // A failed read fails with the array and the failed read and does not throw.
    [Test]
    public void ReadCount_UnreadableArray_FailsWithArrayAndCause()
    {
        var countAddress = _array + memoryLayout.PointerSize;

        Assert.That(
            new PointerObjectArray(new FakeMemory { Layout = memoryLayout }, _array).ReadCount().UnwrapErr().Message,
            Is.EqualTo($"Can't read the count of the object array at {_array}: reading {countAddress} failed. No block contains {countAddress}."));
    }

    // A count past the array count stops at the array count.
    [Test]
    public void Read_CountAboveArrayCount_StopsAtArrayCount()
    {
        var pointers = ReadAll(new PointerObjectArray(MemoryWithObjects(20), _array), 4_000_000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pointers, Has.Count.EqualTo(20));
            Assert.That(pointers[19], Is.EqualTo(ObjectAt(19)));
        }
    }

    // An empty position comes back as address 0, because the position of a pointer is the index of its object.
    [Test]
    public void Read_ZeroEntry_KeepsItInPlace()
    {
        var memory = MemoryWithObjects(3);
        memory.WritePointer(_data + memoryLayout.PointerSize, Address.Zero);

        Address[] expected = [ObjectAt(0), Address.Zero, ObjectAt(2)];

        Assert.That(ReadAll(new PointerObjectArray(memory, _array), 3), Is.EqualTo(expected));
    }

    // 2000 pointers with memory ending after 1500 read the second block 1 pointer at a time,
    // so the pointers up to 1500 still read and each one after it fails.
    [Test]
    public void Read_BlockPastReadableMemory_ReadsItsItemsOneByOne()
    {
        FakeMemory memory = new() { Layout = memoryLayout };
        memory.Add(_array, new byte[memoryLayout.PointerSize + sizeof(int)]);
        memory.WritePointer(_array, _data);
        memory.WriteInt32(_array + memoryLayout.PointerSize, 2000);
        memory.Add(_data, new byte[1500 * memoryLayout.PointerSize]);

        var items = new PointerObjectArray(memory, _array).Read(2000).ToList();
        var address = _data + (1500 * memoryLayout.PointerSize);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items, Has.Count.EqualTo(2000));
            Assert.That(items.Take(1500).All(static item => item.IsOk), Is.True);
            Assert.That(items.Skip(1500).All(static item => item.IsErr), Is.True);
            Assert.That(
                items[1500].UnwrapErr().Message,
                Is.EqualTo(
                    $"Can't read the 1 object pointers from position 1500 of the object array at {_array}: reading {address} failed. "
                    + $"No block contains {address}."));
        }
    }

    // A sample of 512 takes 1 read of the block and not 1 read per pointer, because a real read is a system call.
    // The header reads once more after the block, to see whether the engine moved the data.
    [Test]
    public void Read_SampleOf512_ReadsOneBlock()
    {
        var memory = MemoryWithObjects(2000);

        var pointers = ReadAll(new PointerObjectArray(memory, _array), 512);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pointers, Has.Count.EqualTo(512));
            Assert.That(memory.ReadsAt(_data), Is.EqualTo(1));
            Assert.That(memory.ReadsAt(_data + memoryLayout.PointerSize), Is.Zero);
            Assert.That(memory.Reads, Is.EqualTo(4));
        }
    }

    // The engine moves the array after the first block and frees the old data, so the enumeration reads that block again
    // from the new data and the second block there too.
    [Test]
    public void Read_DataMovesAndOldDataIsFreedBetweenTwoBlocks_ReadsEveryPointerFromTheNewData()
    {
        var memory = MemoryWithObjects(2000);
        var moved = AddMovedData(memory, 2000);
        memory.AfterRead(_data, () =>
        {
            memory.WritePointer(_array, moved);
            memory.Fail(_data);
            memory.Fail(_data + (1024 * memoryLayout.PointerSize));
        });

        Assert.That(ReadAll(new PointerObjectArray(memory, _array), 2000), Is.EqualTo(MovedObjects(2000)));
    }

    // The engine moves the array after the first block and the old data still reads with stale pointers,
    // so the enumeration reads that block again from the new data and doesn't keep the stale pointers.
    [Test]
    public void Read_DataMovesAndOldDataStaysStaleBetweenTwoBlocks_ReadsEveryPointerFromTheNewData()
    {
        var memory = MemoryWithObjects(2000);
        var moved = AddMovedData(memory, 2000);
        memory.AfterRead(_data, () => memory.WritePointer(_array, moved));

        Assert.That(ReadAll(new PointerObjectArray(memory, _array), 2000), Is.EqualTo(MovedObjects(2000)));
    }

    // The engine moves the array between the reads of the data pointer and the slot and frees the old data,
    // so a read of 1 slot reads it again from the new data.
    [Test]
    public void ReadItem_DataMovesBeforeTheSlotRead_ReadsTheSlotFromTheNewData()
    {
        var memory = MemoryWithObjects(3);
        var moved = AddMovedData(memory, 3);
        memory.AfterRead(_array, () =>
        {
            memory.WritePointer(_array, moved);
            memory.Fail(_data + (2 * memoryLayout.PointerSize));
        });

        Assert.That(((IObjectItemArray)new PointerObjectArray(memory, _array)).ReadItem(2).Unwrap().Address, Is.EqualTo(MovedObjects(3)[2]));
    }

    // A move to a shorter array stops at its count, because the new data ends there.
    [Test]
    public void Read_DataMovesToAShorterArray_StopsAtTheNewCount()
    {
        var memory = MemoryWithObjects(2000);
        var moved = AddMovedData(memory, 1500);
        memory.AfterRead(_data, () =>
        {
            memory.WritePointer(_array, moved);
            memory.WriteInt32(_array + memoryLayout.PointerSize, 1500);
        });

        Assert.That(ReadAll(new PointerObjectArray(memory, _array), 2000), Is.EqualTo(MovedObjects(1500)));
    }

    // 2000 pointers take 2 blocks, the second starting right after the 1024th pointer.
    [Test]
    public void Read_MoreThanOneBlock_ReadsEveryPointerInOrder()
    {
        var memory = MemoryWithObjects(2000);

        var pointers = ReadAll(new PointerObjectArray(memory, _array), 2000);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pointers, Has.Count.EqualTo(2000));
            Assert.That(pointers[1024], Is.EqualTo(ObjectAt(1024)));
            Assert.That(memory.ReadsAt(_data + (1024 * memoryLayout.PointerSize)), Is.EqualTo(1));
        }
    }

    // Calling Read without enumerating reads nothing, because a search can stop early.
    [Test]
    public void Read_NotEnumerated_ReadsNothing()
    {
        var memory = MemoryWithObjects(3);

        _ = new PointerObjectArray(memory, _array).Read(3);

        Assert.That(memory.Reads, Is.Zero);
    }

    // Exactly 1 block takes 1 read and does not try a second block behind it.
    [Test]
    public void Read_ExactlyOneBlock_ReadsOnce()
    {
        var memory = MemoryWithObjects(1024);

        var pointers = ReadAll(new PointerObjectArray(memory, _array), 1024);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pointers, Has.Count.EqualTo(1024));
            Assert.That(pointers[1023], Is.EqualTo(ObjectAt(1023)));
            Assert.That(memory.ReadsAt(_data), Is.EqualTo(1));
            Assert.That(memory.ReadsAt(_data + (1024 * memoryLayout.PointerSize)), Is.Zero);
        }
    }

    // 1 pointer past a block takes a second read of only that pointer.
    [Test]
    public void Read_OnePastABlock_ReadsTheRest()
    {
        var memory = MemoryWithObjects(1025);

        var pointers = ReadAll(new PointerObjectArray(memory, _array), 1025);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pointers, Has.Count.EqualTo(1025));
            Assert.That(pointers[1024], Is.EqualTo(ObjectAt(1024)));
        }
    }

    // A count of 0 or below from the caller or an array count of 0 returns nothing.
    [TestCase(0, 3)]
    [TestCase(-1, 3)]
    [TestCase(int.MinValue, 3)]
    [TestCase(3, 0)]
    public void Read_CountZeroOrBelow_ReturnsNothing(int count, int arrayCount)
    {
        var memory = MemoryWithObjects(3);
        memory.WriteInt32(_array + memoryLayout.PointerSize, arrayCount);

        Assert.That(new PointerObjectArray(memory, _array).Read(count), Is.Empty);
    }

    // A header that does not read yields 1 failure and does not throw.
    [Test]
    public void Read_UnreadableHeader_YieldsOneFailure()
    {
        var items = new PointerObjectArray(new FakeMemory { Layout = memoryLayout }, _array).Read(3).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(items[0].UnwrapErr().Message, Does.StartWith($"Can't read the count of the object array at {_array}"));
        }
    }

    // A data pointer that does not read yields 1 failure with the array, because a count alone has no pointers to read.
    [Test]
    public void Read_UnreadableDataPointer_YieldsOneFailure()
    {
        var countAddress = _array + memoryLayout.PointerSize;
        FakeMemory memory = new() { Layout = memoryLayout };
        memory.Add(countAddress, new byte[sizeof(int)]);
        memory.WriteInt32(countAddress, 3);

        var items = new PointerObjectArray(memory, _array).Read(3).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(
                items[0].UnwrapErr().Message,
                Is.EqualTo($"Can't read the data pointer of the object array at {_array}: reading {_array} failed. No block contains {_array}."));
        }
    }

    // A data pointer of 0 or into nothing yields 1 failure, because a header can be read before its array exists.
    [TestCase(0L)]
    [TestCase(0x1000L)]
    public void Read_DataPointerIntoNothing_YieldsOneFailure(long data)
    {
        var memory = MemoryWithObjects(3);
        var start = new Address((ulong)data);
        memory.WritePointer(_array, start);

        var items = new PointerObjectArray(memory, _array).Read(3).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items, Has.Count.EqualTo(1));
            Assert.That(
                items[0].UnwrapErr().Message,
                Does.Contain($"position 0 of the object array at {_array}").And.Contain($"reading {start} failed"));
        }
    }

    // The header reads again on every call, because the engine moves the data when the array grows.
    [Test]
    public void Read_ArrayCountChangesBetweenCalls_ReadsTheNewCount()
    {
        var memory = MemoryWithObjects(3);
        PointerObjectArray array = new(memory, _array);
        _ = array.Read(3).ToList();

        memory.WriteInt32(_array + memoryLayout.PointerSize, 2);

        Assert.That(ReadAll(array, 3), Has.Count.EqualTo(2));
    }

    // A null memory throws with its parameter name.
    [Test]
    public void Constructor_NullMemory_ThrowsArgumentNullException()
    {
        Assert.That(() => new PointerObjectArray(null!, _array), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("memory"));
    }

    private static List<Address> ReadAll(PointerObjectArray array, int count)
    {
        return [.. array.Read(count).Select(static item => item.Unwrap())];
    }

    private Address ObjectAt(int position)
    {
        return _object + (position * 0x100L);
    }

    // Add the data that the engine moves the array to, with other object pointers than the old data, so a test sees which data a read took.
    private Address AddMovedData(FakeMemory memory, int count)
    {
        var moved = _array + 0x8000;
        memory.AddPointers(moved, MovedObjects(count));

        return moved;
    }

    private Address[] MovedObjects(int count)
    {
        return [.. Enumerable.Range(0, count).Select(position => ObjectAt(position) + 0x80)];
    }

    private FakeMemory MemoryWithObjects(int count)
    {
        FakeMemory memory = new() { Layout = memoryLayout };
        memory.Add(_array, new byte[memoryLayout.PointerSize + sizeof(int)]);
        memory.WritePointer(_array, _data);
        memory.WriteInt32(_array + memoryLayout.PointerSize, count);
        memory.Add(_data, new byte[count * memoryLayout.PointerSize]);

        for (int position = 0; position < count; position++)
        {
            memory.WritePointer(_data + (position * memoryLayout.PointerSize), ObjectAt(position));
        }

        return memory;
    }
}
