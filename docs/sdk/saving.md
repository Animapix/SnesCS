# Saving

[SDK reference](../SDK.md) · Battery-backed saves.

## Saving to SRAM

The `LoROM-SRAM` and `HiROM-SRAM` profiles provide 8,192 bytes. Choose the profile with `<SnesCartridge>LoROM-SRAM</SnesCartridge>` in the project or `dotnet build -p:SnesCartridge=HiROM-SRAM`. `Sram.Capacity` gives the capacity of the compiled profile. On the other profiles, the capacity is zero and the operations return `false`. On real hardware, the cartridge must provide the SRAM and keep it powered when the console is off.

| Call | Contract |
|---|---|
| `Sram.Read(offset, data)` / `Sram.Write(offset, data)` | Copies exactly the length of the array starting at the byte offset. Checks the whole range before copying. |
| `Sram.Save(offset, version, data)` | Writes a record made of an eight-byte header and the content of the array. The version is an integer from 0 to 65,535 chosen by the game. |
| `Sram.Load(offset, version, data)` | Checks the signature, the exact version, the expected length and the CRC before filling the array. On failure, the array keeps its previous value. |

The header contains the bytes `53 56` in hexadecimal, followed by three 16-bit little-endian integers: version, length and CRC-16/CCITT-FALSE of the content (polynomial `0x1021`, initial value `0xFFFF`). The game chooses the layout of its data and the offsets of its slots. The first write invalidates the signature; the last one restores it. An interruption can make the single copy unusable. To keep the previous generation, use the two-copy methods below. In emulation, keep the battery file associated with the ROM between runs.

### Two-copy saves

`Sram.SaveWithBackup(offset, version, data)` writes to the inactive copy and validates its marker last. `Sram.LoadWithBackup(offset, version, data)` loads the most recent valid generation for this version and this length. If both copies fail the checks, it returns `false` and keeps the array. The first full save sets the recovery point. Losing the whole SRAM affects both copies.

Reserve **2 × (8 + array length)** contiguous bytes per slot. The maximum length at offset zero is 4,088 bytes. Keep a fixed length and version for each slot. To migrate a format, read the old one, then save the new one in a separate area. The single and double formats use different markers. The CRC covers the generation, the version, the length and the content.
