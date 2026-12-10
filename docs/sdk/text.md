# Text

[SDK reference](../SDK.md) · Text windows, dialogues and number display.

## Text

- `void Write(int tilemap, int column, int row, string text)` — Writes text with the project's character set in a 32 × 32 tile video map. tilemap is its VRAM address in words. column and row go from 0 to 31. Tile 0 of the font must be the space. Writing stops at the right edge. A position outside the map is ignored. Load the font and write during blanking.

### Text windows

`Tilemap.WriteWindow(column, row, width, height, text)` replaces the content of a rectangle using the font loaded by `Tilemap.LoadFont`. Coordinates and dimensions are expressed in 8 × 8 pixel characters. The rectangle must have a positive width and height and fit on a single page of 32 × 32 characters.

Words wrap at spaces. A word wider than the window is split over several lines. LF (`\n`) and CRLF (`\r\n`) force a line break. Text beyond the last line is truncated. Unused cells are filled with spaces at each call, and an empty string clears the whole window.

The method returns `true` after writing, even if the text was truncated. If the font is not loaded or the rectangle is invalid, it returns `false` before any VRAM write.

Call the method during forced blanking, when the message changes. The text stays on screen between calls. On a 20 × 3 character window in Standard PAL, Mesen measured **1.44 ms** to write the test message over three lines and **0.70 ms** to replace it with seven characters, clearing included.

#### Pagination

`Tilemap.WriteWindowPage(column, row, width, height, text, offset = 0)` shows a page during forced blanking, with the same rules for dimensions, line breaks and clearing as `WriteWindow`. Leave out `offset` to start at the beginning of the message. The game chooses when to show the next page.

| Return value | Meaning |
|---|---|
| Positive | Byte position of the next character to show. Pass this value and the same text to the next call. |
| `0` | The last page is shown. A new call with zero starts the message again. |
| `-1` | Missing font, invalid rectangle or position outside the text. VRAM is left untouched. |

#### Fonts, accents and special characters

The default character set covers printable ASCII. To customize it, put a UTF-8 file named `font.charset` next to the `.csproj`. List 96 distinct characters in the order of the 8 × 8 tiles of the PNG passed to `LoadFont`, from left to right and top to bottom. Line breaks separate the rows of the file. Spaces are significant. Keep the space, `#`, `-`, the digits and `?` at their ASCII positions (tile index = ASCII code minus 32) for clearing, number display and the replacement of missing characters.

In the C# code, write the messages directly, accents included. The compiler normalizes accents (NFC) and encodes each character in one cell. Any missing character is shown with the `?` tile. LF and CRLF stay layout commands. The positions returned by pagination are positions in this encoded text. Pass them unchanged to the method.

`Text.GetGlyphId(text)` gives the index of the first tile in the sheet (from 0 to 95). An empty string, a line break or a missing character gives the index of `?` (31). The same character set applies to `WriteText`, `WriteWindow`, `WriteWindowPage` and `Text.Write`. All the fonts loaded by one game must follow this order.

The [accented test character set](../../Tests/Graphics/latin.charset) and its [glyph sheet](../../Tests/Graphics/latin-font.png) are a pair to copy or adapt. Each accent and symbol takes one of the 96 available places.

#### Message catalog in ROM

A catalog is a UTF-8 file whose name ends with `.messages.json`. The top level of the JSON maps each language to an object of translations. Each translation maps an identifier to a string. The languages must define the same identifiers, in the order of their choice. Names are case-sensitive. Use simple identifiers for languages and messages, for example `en` and `DoorLocked`. Resource suffixes are reserved for the compiler.

| Call | Behavior |
|---|---|
| `new MessageCatalog(file, language)` | Opens a catalog compiled into ROM, by its path relative to the project. An unknown initial language leaves the catalog without a selection. |
| `catalog.SetLanguage(language)` | Selects a language for this instance. A missing language returns `false` and keeps the previous selection. |
| `catalog.Get(identifier)` | Returns the string in ROM. A missing identifier or an empty selection returns an empty string. |

The compiler prepares the translations with the character set of the project's font. The console performs a binary search in the selected table. The call to `Get` does not copy the text and does not allocate memory on the heap. Keep the string while its pages are being read. After a language change, get the new translation and start again at position zero. The [story.messages.json](../../Tests/Graphics/story.messages.json) file shows the format.

In the Standard PAL test in Mesen (two languages, two identifiers), getting a message takes 0.174 to 0.208 ms, marker cost subtracted and display excluded. This measurement concerns this small catalog. The number of comparisons grows logarithmically with the number of identifiers. Moving to the next page reuses the string already obtained.

#### Progressive reveal

`Text.LayoutPage(glyphs, width, height, text, offset)` prepares a page in a reusable `byte` array, one glyph identifier per cell, line by line. Dimensions go from 1 to 32. The line break rules and the return value are those of `WriteWindowPage`. A buffer that is too small or invalid parameters give `-1` before any write. Preparation happens once per page. A 20 × 3 cell window uses 60 bytes of data in the buffer. Keep the start position of the page so it can be revealed entirely, then use the returned position to move on.

`map.WriteGlyph(column, row, glyph)` writes one cell with the loaded font, during VBlank or forced blanking. The glyph goes from 0 to 95. An invalid position or index is ignored. A window cleared beforehand lets you skip the spaces. The game chooses the pace in frames and can reveal the full page at once with `WriteWindowPage` using its start position.

In the 20 × 3 cell Standard PAL test, Mesen measures about 0.158 ms to read an index from the buffer, compute the column and write the glyph. This measurement excludes page preparation, controller reading and delay handling.

#### Interactive choice, font change and budget

The [DialogueChoice](../../Tests/Graphics/DialogueChoice.cs.txt) example uses the controller's press edge to separate reveal, page change and confirmation. The choice stays a game state. Reloading a sheet of 96 glyphs with `LoadFont` during forced blanking replaces their patterns in VRAM. If both sheets follow the same `font.charset`, the indices already shown, the text prepared in RAM and the pagination position stay valid.

Measurements on an earlier version of the Standard PAL test ROM, with a catalog of the same size, in Mesen:

| Resource or operation | Scope | Result |
|---|---|---:|
| Catalog in ROM | 2 languages × 5 identifiers. Tables and header: 136 bytes; 16 descriptors of distinct strings: 448; terminated UTF-8 strings: 256; extra glyph encodings: 83. Count of the compiled format, shared strings counted once. | 923 bytes |
| Catalog object in WRAM | Change of the heap pointer during construction | 8 bytes |
| Page buffer in WRAM | 20 × 3 cell array, 60 useful bytes and a 4-byte header | 64 bytes |
| Active font in VRAM | 96 tiles of 8 × 8 pixels at 4 bits per pixel, palette excluded | 3,072 bytes |
| Prepare one line in WRAM | `Text.LayoutPage`, 20 × 1, one full line with an accented character | 9,408 master cycles, about 0.44 ms (compared with 112,456 cycles with the generic C# loop) |
| Write the same line directly in VRAM | `WriteWindowPage`, forced blanking | 14,826 master cycles, about 0.70 ms |

On the first full page of the same window (20 × 3), preparation alone goes from 287,632 to 20,728 master cycles, that is about 13.52 ms then 0.97 ms. Both line times are measured separately, marker cost subtracted. The buffer is prepared when the page changes. The heap stays stable during the walk-through after the catalog and the buffer are created. The 72 bytes measured for these two allocations exclude the stack, the compiler frames and the other objects of the game. The ROM total of 923 bytes excludes the code, the fonts and the cartridge padding.

### Number display

- `Tilemap.WriteNumber(int column, int row, int value, int width, bool zeroPad = false)` writes a signed integer in a fixed field with the font loaded by `LoadFont`. For this display, the font must contain the space, the digits 0 to 9, the minus sign and the # character at their ASCII positions. The field must fit on a single 32-column page. Call the method during forced blanking or VBlank. In Standard PAL in Mesen, writing `99` in a four-character field took about 0.37 ms with the native routine, compared with 1.03 ms with its first version. Check the VBlank budget if several fields change in the same frame.
- `Text.FormatNumber(byte[] destination, int offset, int value, int width, bool zeroPad = false)` writes the same field in ASCII into a buffer provided by the game, without a terminator. This method lets you choose where to display it.

The field is right-aligned. By default, spaces replace the unused characters. With `zeroPad`, zeros follow the sign, if any. If the number is wider than the field, the field is filled with `#` and the method returns `false`. A destination out of bounds returns `false` without changing the field. Both methods cover `int.MinValue` and `int.MaxValue` and allocate no memory on the heap.
