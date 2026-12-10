// SPDX-License-Identifier: MPL-2.0
'use strict';
// Student-facing explanations of the SnesCS compiler error codes (SNES010 to SNES018).
// Keep them in sync with the "Compilation errors" section of docs/sdk/build.md; test/sdk.js checks the codes and the links.

const DOC = 'https://github.com/Animapix/SnesCS/blob/main/docs/sdk/';

const explanations = {
  SNES010: {
    title: '.NET function not available on the Super NES',
    short: 'This function comes from .NET, which does not exist on the console. The SnesCS SDK provides its own tools.',
    why: 'When your game runs on a PC, .NET provides thousands of ready-made functions: `Console.WriteLine`, `Math.Abs`, `File.ReadAllText`… None of them exist on the Super NES. The cartridge only contains your code and the SnesCS SDK.',
    fix: [
      'To show something on screen, use `Text` or `Tilemap` instead of `Console`.',
      'For a simple calculation such as `Math.Abs`, `Math.Min` or `Math.Max`, write it yourself with an `if`.',
    ],
    example: '// Instead of\nx = Math.Abs(dx);\n\n// write\nx = dx < 0 ? -dx : dx;',
    doc: 'build.md#compilation-errors',
  },
  SNES011: {
    title: 'Decimal number or integer too large',
    short: 'The Super NES only computes with whole numbers. Use `int`, and `Subpixel` for fine movement.',
    why: 'The Super NES processor cannot compute with decimal numbers (`float`, `double`, `decimal`). It also struggles with 64-bit integers (`long`, `ulong`). Games of that era cheated: they counted in small whole units.',
    fix: [
      'Replace `float` or `double` with `int`.',
      'For movement slower than one pixel per frame, count in subpixels with `Subpixel`: 256 units make one pixel.',
      'Replace `long` with `int`, which already goes beyond 2 billion.',
    ],
    example: '// Instead of\nfloat x = 10f;\nx += 0.5f;\n\n// write\nint x = Subpixel.FromPixels(10);\nx = Subpixel.Add(x, Subpixel.One / 2);\n// and to draw: Subpixel.ToPixels(x)',
    doc: 'gameplay.md#subpixel',
  },
  SNES012: {
    title: 'Type not available',
    short: 'This type does not exist in the SnesCS profile. Use an array, FixedList, a class, a struct or an SDK tool.',
    why: 'SnesCS accepts a subset of C#: `int`, `bool`, `byte`, `ushort`, `string` (text written in the code), arrays, your own classes, structs and generic classes, and the SDK collections. .NET collections such as `List<T>` or `Dictionary`, `Random`, `char`, `short` and interfaces are not available.',
    fix: [
      'Instead of `List<T>`, use `FixedList<T>`, a list with a fixed capacity created at load time. `IndexPool` can track free slots in an array.',
      'Instead of `System.Random`, use `GameRandom`.',
      'Instead of `short`, use `int`.',
      'Instead of an interface, use a base class with `virtual` methods.',
    ],
    example: '// Instead of\nvar enemies = new List<Enemy>();\n\n// write\nvar enemies = new FixedList<Enemy>(16);',
    doc: 'collections.md#fixedlist',
  },
  SNES013: {
    title: 'Lambda or delegate',
    short: 'Lambdas (`=>` inside an expression), `Func`, `Action` and events are not available. Call a method directly.',
    why: 'A lambda is a small function stored in a variable. To make it work, .NET creates hidden objects that the Super NES cannot handle.',
    fix: [
      'Write a normal method and call it directly.',
      'To choose between several behaviors, use a `switch`, or a base class with `virtual` methods.',
    ],
    example: '// Instead of\nFunc<int, int> next = v => v + 1;\nx = next(x);\n\n// write\nstatic int Next(int v) => v + 1;\nx = Next(x);',
    doc: 'build.md#compilation-errors',
  },
  SNES014: {
    title: 'try, catch, finally or using',
    short: 'The Super NES does not handle exceptions. Check error cases with `if` before they happen.',
    why: 'Exceptions need a lot of hidden machinery to travel from one method to another. The console has none of it, so there is no `try`, `catch`, `finally`, and no `using` on an object. A `foreach` over a .NET collection creates a hidden one too.',
    fix: [
      'Test the error cases before doing the operation: a zero divisor, an index outside the array…',
      'Use the `bool` result of SDK methods, such as `Sram.Load`, to know whether something failed.',
    ],
    example: '// Instead of\ntry { x = 10 / y; } catch { x = 0; }\n\n// write\nx = y != 0 ? 10 / y : 0;',
    doc: 'build.md#compilation-errors',
  },
  SNES015: {
    title: 'Method that calls itself',
    short: 'Recursion is not available. Replace it with a loop.',
    why: 'To save memory, SnesCS gives each method a single fixed area for its variables. If a method calls itself, directly or through other methods, the second call would overwrite the variables of the first one.',
    fix: [
      'Turn the calculation into a `for` or `while` loop.',
      'To walk through an area, such as a map flood fill, keep the list of cells to visit in an array.',
    ],
    example: '// Instead of\nstatic int Fact(int n) => n <= 1 ? 1 : n * Fact(n - 1);\n\n// write\nstatic int Fact(int n)\n{\n    int result = 1;\n    for (int i = 2; i <= n; i++) result *= i;\n    return result;\n}',
    doc: 'build.md#compilation-errors',
  },
  SNES016: {
    title: 'Text built while the game runs',
    short: 'You cannot build text with `+`, `$"…"` or `ToString()`. Display numbers with `WriteNumber`.',
    why: 'The texts of your game are stored in the cartridge at compile time. Building new text during play, such as `"Lives: " + lives`, would create strings in memory every frame. The Super NES has neither the memory nor the time for that.',
    fix: [
      'Write the fixed part of the text once, then the number next to it with `WriteNumber`.',
      'If you need the digits in an array, use `Text.FormatNumber`.',
    ],
    example: '// Instead of\nmap.WriteText(1, 1, "Lives: " + lives);\n\n// write\nmap.WriteText(1, 1, "Lives:");\nmap.WriteNumber(8, 1, lives, 2);',
    doc: 'text.md#number-display',
  },
  SNES017: {
    title: 'C# operation not available',
    short: 'This operation has no equivalent in the SnesCS profile. Try writing it more simply.',
    why: 'The C# compiler turns each line into small operations. The SnesCS compiler then translates these operations for the Super NES processor, but it does not know all of them. The `IL_…` position at the end of the message shows the rejected operation.',
    fix: [
      'Split the line into several simpler steps, with `int` variables.',
      'If the line looks simple anyway, report it: the SDK may be missing a feature.',
    ],
    doc: 'build.md#compilation-errors',
  },
  SNES018: {
    title: 'Game entry point',
    short: 'The game must start in `static void Main()`, without parameters.',
    why: 'On the Super NES, nobody starts the game with arguments or reads a return value. The console starts the cartridge, which never really stops.',
    fix: [
      'Write `static void Main()` without `string[] args` and without an `int` return.',
      'Do not make it `async`.',
    ],
    example: 'static class Game\n{\n    static void Main()\n    {\n        // loading, then the game loop\n    }\n}',
    doc: 'build.md#compilation-errors',
  },
};

function codeOf(diagnostic) {
  const code = diagnostic && diagnostic.code;
  const text = typeof code === 'object' && code !== null ? code.value : code;
  return typeof text === 'string' || typeof text === 'number' ? String(text) : '';
}

function explanationFor(diagnostic) {
  return explanations[codeOf(diagnostic)] || null;
}

/** Full explanation as Markdown, for the explanation panel. */
function toMarkdown(code, explanation, message) {
  const lines = [`# ${code}: ${explanation.title}`, ''];
  if (message) lines.push(`> ${message}`, '');
  lines.push('## Why?', '', explanation.why, '', '## How to fix it', '');
  for (const item of explanation.fix) lines.push(`- ${item}`);
  if (explanation.example) lines.push('', '## Example', '', '```csharp', explanation.example, '```');
  lines.push('', `[SDK documentation](${DOC}${explanation.doc})`);
  return lines.join('\n');
}

module.exports = { explanations, explanationFor, codeOf, toMarkdown, DOC };
