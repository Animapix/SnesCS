# Collections

[SDK reference](../SDK.md) · Fixed-capacity lists and slot pools.

## FixedList

`FixedList<T>` is a list whose capacity is set when it is created: the enemies of a level, the shots on screen, the particles of an explosion. The elements follow each other in one array, allocated once on the heap, so adding or removing an element never allocates memory.

```csharp
struct Shot { public int X, Y; }

var shots = new FixedList<Shot>(16);     // room for 16 shots, empty at first
if (!shots.Add(new Shot { X = 120, Y = 200 })) { /* full: drop the shot */ }

for (int i = 0; i < shots.Count; i++)
{
    shots[i].Y -= 4;                     // changes the shot in the list
    if (shots[i].Y < 0) { shots.RemoveAtSwapBack(i); i--; }
}
```

| Call | Behavior |
|---|---|
| `new FixedList<T>(capacity)` | Creates an empty list for up to `capacity` elements. `T` can be a struct, a class, `int`, `bool`, `byte` or `ushort`. |
| `Count`, `Capacity`, `IsFull` | The number of elements, the capacity, and `Count == Capacity`. |
| `list[i]` | The element at index `i`, from `0` to `Count - 1`. It is a reference: for a struct, `list[i].X += 1` and `ref var shot = ref list[i]` change the element in the list. Any other index stops the game, like an index outside an array. |
| `Add(item)` | Adds the element at the end. Returns `false` without adding anything when the list is full. |
| `RemoveAt(i)` | Removes the element; the following ones move back by one place, so the order is kept. |
| `RemoveAtSwapBack(i)` | Removes the element and puts the last one in its place: faster, for lists whose order does not matter. |
| `Clear()` | Empties the list. The capacity does not change. |

A list takes 8 bytes for the object plus its array: 92 bytes of heap for 10 two-field structs. The compiler reads `list[i]` without a call: it checks the list and the index against `Count`, then goes straight to the element, and keeps its address for the fields that follow, until the index changes or a method is called. Measured in Mesen PAL, 100 `list[i].X += dx; list[i].Y += dy;` take 6.27 ms, against 5.84 ms for an array of structs; with `ref var e = ref list[i]`, 7.20 ms. `RemoveAt` copies the elements that follow, `RemoveAtSwapBack` copies one element.

## IndexPool

`IndexPool` hands out integer indices to access reusable slots. The game chooses what each slot contains and allocates its arrays or objects separately. The same index can thus refer to a position, a speed and a state in three separate arrays.

| Call | Behavior |
|---|---|
| `new IndexPool(capacity)` | Allocates the table at creation. A positive capacity gives indices from `0` to `capacity - 1`. A zero or negative capacity creates an empty pool. The capacity is fixed. |
| `Acquire()` | Returns an available index. New indices are handed out in increasing order. Released indices come first, starting with the last one released. When the pool is full or has no capacity, returns `-1` and keeps its state. Index `0` is valid. |
| `Release(id)` | Makes the index available at once for a new acquisition in this pool. An index out of range, never handed out or already free is ignored. |

### Life cycle

Create the pool and the associated data at load time. At each acquisition, check `id >= 0` before indexing the arrays. Initialize the slot's data, because it may come from its previous occupant. If `Acquire()` returns `-1`, the game chooses to postpone or drop the request.

On removal, finish using the slot, then call `Release(id)`. The data stays in memory. The game manages the list of elements to update or draw itself. Each pool is independent. An index is a plain integer, valid only for the pool that handed it out and until it is released. After it is handed out again, a former holder that calls `Release(id)` again would free the new occupant.

### Memory and time cost

On the current SNES target, a pool of positive capacity N takes **16 fixed bytes, plus the slot table** on the WRAM heap. The object takes 12 bytes and the header of its single allocated array 4 bytes. Up to 255 slots included, each slot takes one byte and the table size is rounded up to the next even number. From 256 slots, the table takes 2 × N bytes. An empty pool takes 16 bytes. Add the cost of the game's data separately. The capacity must fit in the heap available at creation. As with the other SDK arrays, a heap overflow triggers the safety stop.

Creation initializes the array in O(N). Then `Acquire()` and `Release(id)` perform a bounded number of operations in O(1), whatever the number of occupied slots. They make no allocation. The compiler reads the links on 8 or 16 bits depending on the capacity and passes references and indices to the 65816 routines in registers. The API keeps C# indices of type `int`.

Mesen measurements in a Standard PAL ROM. A single slot is free, at the last index. Each series performs 16 successive acquisitions and releases of the same slot. The figures below give the average time per pair in the median series of eight series, loop and instrumentation included.

| Capacity | Pool WRAM heap | Pool, acquire and release | Search from index 0 in a `byte[]`, then release |
|---:|---:|---:|---:|
| 12 | 28 bytes | 0.11 ms | 1.08 ms |
| 64 | 80 bytes | 0.11 ms | 5.08 ms |
| 300 | 616 bytes | 0.12 ms | 23.25 ms |

The linear search is measured here in an unfavorable case. It can find a slot at the first index in a sparsely filled table and needs less memory for its markers. The pool mainly brings a predictable cost at high occupancy. When objects are created repeatedly, it also lets the game reuse their data **if the game preallocates them**. The SDK's SNES heap does not reclaim abandoned objects. The pool does not speed up the movement, collisions or drawing of the active elements.
