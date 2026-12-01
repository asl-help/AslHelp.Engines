using AslHelp.Engines.Unreal.Names;
using AslHelp.Memory;
using System;
using System.Globalization;

namespace AslHelp.Engines.Unreal.Errors;

/// <summary>
///     Represents a name that did not read from an <see cref="INameTable"/>.
/// </summary>
/// <remarks>
///     Each failure is a <see langword="file"/> record that stores its values and formats <see cref="ResultError.Message"/> on get,
///     because a search that tries every offset fails millions of reads and reads none of the messages.
/// </remarks>
internal abstract record NameTableError : ResultError
{
    /// <summary>
    ///     Creates the error for a block pointer of 0.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="block">The index of the block.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError BlockNull(int id, int block)
    {
        return new BlockNullError(id, block);
    }

    /// <summary>
    ///     Creates the error for an id in a block past the blocks of a name pool.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="block">The index of the block.</param>
    /// <param name="max">The number of blocks of a name pool.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError BlockOutOfRange(int id, int block, int max)
    {
        return new BlockOutOfRangeError(id, block, max);
    }

    /// <summary>
    ///     Creates the error for an id in a block past the current block of a name pool.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="block">The index of the block.</param>
    /// <param name="current">The index of the current block of the pool.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError BlockPastCurrent(int id, int block, int current)
    {
        return new BlockPastCurrentError(id, block, current);
    }

    /// <summary>
    ///     Creates the error for a chunk pointer of 0.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="chunk">The index of the chunk.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError ChunkNull(int id, int chunk)
    {
        return new ChunkNullError(id, chunk);
    }

    /// <summary>
    ///     Creates the error for the characters of a pool entry that did not read.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="entry">The address of the entry.</param>
    /// <param name="length">The length from the header of the entry.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError EntryCharactersUnreadable(int id, Address entry, int length, ResultError cause)
    {
        return new EntryCharactersUnreadableError(id, entry, length, cause);
    }

    /// <summary>
    ///     Creates the error for a pool entry whose text ends before the length of its header.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="entry">The address of the entry.</param>
    /// <param name="length">The length from the header of the entry.</param>
    /// <param name="characters">The number of characters in front of the terminator.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError EntryLengthMismatch(int id, Address entry, int length, int characters)
    {
        return new EntryLengthMismatchError(id, entry, length, characters);
    }

    /// <summary>
    ///     Creates the error for a pool entry whose header has a length of 0.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="entry">The address of the entry.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError EntryLengthZero(int id, Address entry)
    {
        return new EntryLengthZeroError(id, entry);
    }

    /// <summary>
    ///     Creates the error for a null entry pointer.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError EntryNull(int id)
    {
        return new EntryNullError(id);
    }

    /// <summary>
    ///     Creates the error for a pool entry that ends past the used bytes of its block.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="entry">The address of the entry.</param>
    /// <param name="block">The index of the block.</param>
    /// <param name="end">The offset in the block where the entry ends.</param>
    /// <param name="used">The number of used bytes of the block.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError EntryPastUsed(int id, Address entry, int block, int end, int used)
    {
        return new EntryPastUsedError(id, entry, block, end, used);
    }

    /// <summary>
    ///     Creates the error for a data pointer or a count of the array that did not read.
    /// </summary>
    /// <param name="array">The address of the array.</param>
    /// <param name="address">The address of the failed read.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError HeaderUnreadable(Address array, Address address, ResultError cause)
    {
        return new HeaderUnreadableError(array, address, cause);
    }

    /// <summary>
    ///     Creates the error for an id below 0.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError IdNegative(int id)
    {
        return new IdNegativeError(id);
    }

    /// <summary>
    ///     Creates the error for an id at or past the count of the array.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="count">The count of the array.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError IdOutOfRange(int id, int count)
    {
        return new IdOutOfRangeError(id, count);
    }

    /// <summary>
    ///     Creates the error for an id past the names of a name pool.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="max">The number of names of a name pool.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError IdPastPool(int id, int max)
    {
        return new IdPastPoolError(id, max);
    }

    /// <summary>
    ///     Creates the error for an entry whose index is the index of another id.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="entry">The address of the entry.</param>
    /// <param name="index">The index read from the entry.</param>
    /// <param name="offset">The offset of the index in the entry.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError IndexMismatch(int id, Address entry, int index, int offset)
    {
        return new IndexMismatchError(id, entry, index, offset);
    }

    /// <summary>
    ///     Creates the error for a pointer to the chunk table that is 0.
    /// </summary>
    /// <param name="table">The address of the pointer to the chunk table.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError TableNull(Address table)
    {
        return new TableNullError(table);
    }

    /// <summary>
    ///     Creates the error for a pointer to the chunk table that did not read.
    /// </summary>
    /// <param name="table">The address of the pointer to the chunk table.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError TablePointerUnreadable(Address table, ResultError cause)
    {
        return new TablePointerUnreadableError(table, cause);
    }

    /// <summary>
    ///     Creates the error for a text without a terminator within the longest name.
    /// </summary>
    /// <param name="id">The id of the name.</param>
    /// <param name="entry">The address of the entry.</param>
    /// <param name="address">The address of the text.</param>
    /// <param name="offset">The offset of the text in the entry.</param>
    /// <param name="maxLength">The largest number of chars in front of the terminator.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError TextUnterminated(int id, Address entry, Address address, int offset, int maxLength)
    {
        return new EntryTextUnterminatedError(id, entry, address, offset, maxLength);
    }

    /// <summary>
    ///     Creates the error for a part of a name table or a pool entry that did not read.
    /// </summary>
    /// <param name="member">The part that did not read.</param>
    /// <param name="id">The id of the name.</param>
    /// <param name="address">The address of the failed read, which is the address of the entry for <see cref="Member.EntryHeader"/>.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError Unreadable(Member member, int id, Address address, ResultError cause)
    {
        return new UnreadableError(member, id, address, cause);
    }

    /// <summary>
    ///     Creates the error for a block pointer or a chunk pointer of a name table that did not read.
    /// </summary>
    /// <param name="member">The pointer that did not read.</param>
    /// <param name="id">The id of the name.</param>
    /// <param name="index">The index of the block or the chunk.</param>
    /// <param name="address">The address of the pointer.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError Unreadable(Member member, int id, int index, Address address, ResultError cause)
    {
        return new PointerUnreadableError(member, id, index, address, cause);
    }

    /// <summary>
    ///     Creates the error for the index or the text of a name entry that did not read.
    /// </summary>
    /// <param name="member">The part of the entry that did not read.</param>
    /// <param name="id">The id of the name.</param>
    /// <param name="entry">The address of the entry.</param>
    /// <param name="address">The address of the failed read.</param>
    /// <param name="offset">The offset of the part in the entry.</param>
    /// <param name="cause">The error of the read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static NameTableError Unreadable(Member member, int id, Address entry, Address address, int offset, ResultError cause)
    {
        return new EntryUnreadableError(member, id, entry, address, offset, cause);
    }

    /// <summary>
    ///     Specifies the part of a name table or a pool entry that did not read.
    /// </summary>
    public enum Member
    {
        /// <summary>
        ///     The pointer to a block of a name pool.
        /// </summary>
        BlockPointer,

        /// <summary>
        ///     The pointer to a chunk of entry pointers.
        /// </summary>
        ChunkPointer,
        /// <summary>
        ///     The cursors of a name pool.
        /// </summary>
        Cursors,

        /// <summary>
        ///     The header of a pool entry.
        /// </summary>
        EntryHeader,

        /// <summary>
        ///     The entry pointer.
        /// </summary>
        EntryPointer,

        /// <summary>
        ///     The index of a name entry, which the entry keeps to check its id.
        /// </summary>
        Index,

        /// <summary>
        ///     The text of a name entry.
        /// </summary>
        Text,
    }
}

file sealed record BlockNullError(
    int Id,
    int Block) : NameTableError
{
    public override string Message => SR.FormatNameBlockNull(Id, Block);
}

file sealed record BlockOutOfRangeError(
    int Id,
    int Block,
    int Max) : NameTableError
{
    public override string Message => SR.FormatNameBlockOutOfRange(Id, Block, Max);
}

file sealed record BlockPastCurrentError(
    int Id,
    int Block,
    int Current) : NameTableError
{
    public override string Message => SR.FormatNameBlockPastCurrent(Id, Block, Current);
}

file sealed record ChunkNullError(
    int Id,
    int Chunk) : NameTableError
{
    public override string Message => SR.FormatNameChunkNull(Id, Chunk);
}

file sealed record EntryCharactersUnreadableError(
    int Id,
    Address Entry,
    int Length,
    ResultError Cause) : NameTableError
{
    public override string Message => SR.FormatNameEntryCharactersUnreadable(Id, Entry, Length, Cause.Message);
}

file sealed record EntryLengthMismatchError(
    int Id,
    Address Entry,
    int Length,
    int Characters) : NameTableError
{
    public override string Message => SR.FormatNameEntryLengthMismatch(Id, Entry, Length, Characters);
}

file sealed record EntryLengthZeroError(
    int Id,
    Address Entry) : NameTableError
{
    public override string Message => SR.FormatNameEntryLengthZero(Id, Entry);
}

file sealed record EntryPastUsedError(
    int Id,
    Address Entry,
    int Block,
    int End,
    int Used) : NameTableError
{
    public override string Message => SR.FormatNameEntryPastUsed(Id, Entry, End, Used, Block);
}

file sealed record EntryTextUnterminatedError(
    int Id,
    Address Entry,
    Address Address,
    int Offset,
    int MaxLength) : NameTableError
{
    public override string Message
        => SR.FormatNameEntryTextUnterminated(Id, Entry, Address, MaxLength, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record EntryNullError(
    int Id) : NameTableError
{
    public override string Message => SR.FormatNameEntryNull(Id);
}

file sealed record HeaderUnreadableError(
    Address Array,
    Address Address,
    ResultError Cause) : NameTableError
{
    public override string Message => SR.FormatNameArrayHeaderUnreadable(Array, Address, Cause.Message);
}

file sealed record IdNegativeError(
    int Id) : NameTableError
{
    public override string Message => SR.FormatNameIdNegative(Id);
}

file sealed record IdOutOfRangeError(
    int Id,
    int Count) : NameTableError
{
    public override string Message => SR.FormatNameIdOutOfRange(Id, Count);
}

file sealed record IdPastPoolError(
    int Id,
    int Max) : NameTableError
{
    public override string Message => SR.FormatNameIdPastPool(Id, Max);
}

file sealed record IndexMismatchError(
    int Id,
    Address Entry,
    int Index,
    int Offset) : NameTableError
{
    public override string Message
        => SR.FormatNameEntryIndexMismatch(Id, Entry, Index, Index >> 1, Offset.ToString("X", CultureInfo.InvariantCulture));
}

file sealed record TableNullError(
    Address Table) : NameTableError
{
    public override string Message => SR.FormatNameTableNull(Table);
}

file sealed record TablePointerUnreadableError(
    Address Table,
    ResultError Cause) : NameTableError
{
    public override string Message => SR.FormatNameTablePointerUnreadable(Table, Cause.Message);
}

file sealed record UnreadableError(
    NameTableError.Member Part,
    int Id,
    Address Address,
    ResultError Cause) : NameTableError
{
    public override string Message => Part switch
    {
        Member.Cursors => SR.FormatNameCursorsUnreadable(Id, Address, Cause.Message),
        Member.EntryHeader => SR.FormatNameEntryHeaderUnreadable(Id, Address, Cause.Message),
        Member.EntryPointer => SR.FormatNameEntryPointerUnreadable(Id, Address, Cause.Message),
        _ => throw new InvalidOperationException(),
    };
}

file sealed record PointerUnreadableError(
    NameTableError.Member Part,
    int Id,
    int Index,
    Address Address,
    ResultError Cause) : NameTableError
{
    public override string Message => Part switch
    {
        Member.BlockPointer => SR.FormatNameBlockPointerUnreadable(Id, Index, Address, Cause.Message),
        Member.ChunkPointer => SR.FormatNameChunkPointerUnreadable(Id, Index, Address, Cause.Message),
        _ => throw new InvalidOperationException(),
    };
}

file sealed record EntryUnreadableError(
    NameTableError.Member Part,
    int Id,
    Address Entry,
    Address Address,
    int Offset,
    ResultError Cause) : NameTableError
{
    public override string Message
    {
        get
        {
            string offset = Offset.ToString("X", CultureInfo.InvariantCulture);

            return Part switch
            {
                Member.Index => SR.FormatNameEntryIndexUnreadable(Id, Entry, Address, Cause.Message, offset),
                Member.Text => SR.FormatNameEntryTextUnreadable(Id, Entry, Address, Cause.Message, offset),
                _ => throw new InvalidOperationException(),
            };
        }
    }
}
