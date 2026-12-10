// SPDX-License-Identifier: MPL-2.0
#nullable enable
namespace SuperNes;

/// <summary>A list whose capacity is set once, when it is created: the enemies, the shots or the
/// particles of a level. The elements follow each other in one array, without any other allocation.
/// An index outside 0 to Count - 1 stops the game, like an index outside an array.</summary>
/// <typeparam name="T">The element type: a struct, a class, int, bool, byte or ushort.</typeparam>
public sealed class FixedList<T>
{
    readonly T[] items;
    int count;

    /// <summary>Creates an empty list that can hold up to capacity elements.</summary>
    public FixedList(int capacity) => items = new T[capacity];

    /// <summary>The number of elements in the list.</summary>
    public int Count => count;

    /// <summary>The maximum number of elements, set when the list was created.</summary>
    public int Capacity => items.Length;

    /// <summary>True when the list holds Capacity elements: Add then returns false.</summary>
    public bool IsFull => count == items.Length;

    /// <summary>The element at index, from 0 to Count - 1. For a struct, list[i].X += 1 changes the element
    /// in the list.</summary>
    public ref T this[int index]
    {
        // -1 is outside the array: the access stops the game.
        get => ref items[index < count ? index : -1];
    }

    /// <summary>Adds an element at the end of the list.</summary>
    /// <returns>False, without adding anything, when the list is full.</returns>
    public bool Add(T item)
    {
        if (count == items.Length) return false;
        items[count] = item;
        count++;
        return true;
    }

    /// <summary>Removes the element at index. The elements that follow move back by one place, so the
    /// order is kept.</summary>
    public void RemoveAt(int index)
    {
        Check(index);
        count--;
        for (int i = index; i < count; i++) items[i] = items[i + 1];
    }

    /// <summary>Removes the element at index and puts the last element in its place. Faster than RemoveAt
    /// when the order does not matter, such as for the shots on screen.</summary>
    public void RemoveAtSwapBack(int index)
    {
        Check(index);
        count--;
        items[index] = items[count];
    }

    // An index outside 0 to Count - 1 stops the game: -1 is outside the array.
    void Check(int index) => _ = items[index < count ? index : -1];

    /// <summary>Empties the list. The capacity does not change.</summary>
    public void Clear() => count = 0;
}
