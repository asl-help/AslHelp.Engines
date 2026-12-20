using AslHelp.Engines.Errors;
using AslHelp.Memory.Watching;
using System;

namespace AslHelp.Engines;

/// <summary>
///     Represents a path from a root object of a game through members and items to a value, like <c>World.Player.Items[2]</c>.
/// </summary>
/// <remarks>
///     <para>
///         A path is immutable. Each step returns a new path, so 2 paths can share a start.
///     </para>
///     <para>
///         A step doesn't read the game. The first read that reaches a step that doesn't fit the game, like a member the class doesn't have,
///         fails with a <see cref="MemberPathError"/> whose <see cref="MemberPathError.IsShapeMismatch"/> is <see langword="true"/>.
///     </para>
///     <para>
///         <see cref="CreateWatcher(ITickCounter)"/> watches the value at the end in the type the engine reads it as,
///         like an <see cref="int"/>, a <see cref="string"/> or a <see cref="StructValue"/>.
///         <see cref="CreateWatcher{T}(ITickCounter)"/> watches it in a type the caller picks and <see cref="Read"/> reads it once.
///     </para>
///     <para>
///         Override <see cref="object.ToString"/> to return the path as it's written, like <c>World.Player.Items[2]</c>.
///         Error messages show that text.
///     </para>
/// </remarks>
public interface IMemberPath : IWatcherSource
{
    /// <summary>
    ///     Gets the path to the number of items of the collection at the end of this path.
    /// </summary>
    /// <remarks>
    ///     A read fails when the end of this path isn't a collection.
    /// </remarks>
    IMemberPath Count { get; }

    /// <summary>
    ///     Creates a new watcher for the value at the end of this path in the type the engine reads it as.
    /// </summary>
    /// <param name="ticks">The tick counter that limits the watcher to 1 read per tick.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    new Watcher<object?> CreateWatcher(ITickCounter ticks);

    /// <summary>
    ///     Creates a new watcher for the value of type <typeparamref name="T"/> at the end of this path.
    /// </summary>
    /// <remarks>
    ///     Each read of the watcher fails when the engine doesn't read the value as <typeparamref name="T"/>.
    /// </remarks>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="ticks">The tick counter that limits the watcher to 1 read per tick.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    Watcher<T> CreateWatcher<T>(ITickCounter ticks);

    /// <summary>
    ///     Creates the path to the item of <paramref name="key"/> in the collection at the end of this path.
    /// </summary>
    /// <remarks>
    ///     After an object or a struct, a string key is the member of that name and reads like <see cref="Member"/>,
    ///     so a script can write a member whose name isn't an identifier, like <c>Stats["Max HP"]</c>.
    ///     Any other key after an object or a struct fails the read.
    /// </remarks>
    /// <param name="key">The index or key of the item.</param>
    /// <returns>
    ///     The longer path like <c>Items[2]</c>.
    /// </returns>
    IMemberPath Item(PathKey key);

    /// <summary>
    ///     Creates the path to the member <paramref name="name"/> of the object or struct at the end of this path.
    /// </summary>
    /// <remarks>
    ///     A member called <c>Count</c> after a collection reads the number of its items like <see cref="Count"/>,
    ///     so a script can write the count like a member. The name matches with the case rule of the engine, like any other member name.
    /// </remarks>
    /// <param name="name">The name of the member.</param>
    /// <returns>
    ///     The longer path.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    IMemberPath Member(string name);

    /// <summary>
    ///     Reads the value at the end of this path once, in the type the engine reads it as.
    /// </summary>
    /// <remarks>
    ///     Reads every step again and doesn't use or change what the watchers of a tick keep, so a write in the current tick shows up.
    /// </remarks>
    /// <returns>
    ///     The value or a failure. It's a <see cref="MemberPathError"/> for a path that doesn't read now or doesn't fit the game.
    /// </returns>
    Result<object?> Read();

    /// <summary>
    ///     Reads the value of type <typeparamref name="T"/> at the end of this path once.
    /// </summary>
    /// <remarks>
    ///     Reads like <see cref="Read()"/>.
    /// </remarks>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <returns>
    ///     The value or a failure, also when the engine doesn't read the value as <typeparamref name="T"/>.
    /// </returns>
    Result<T> Read<T>();
}
