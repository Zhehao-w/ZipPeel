# ZipPeel

A portable Windows utility that opens nested ZIP, RAR, and 7z archives one layer at a time using Bandizip. It can follow split archives inside another archive and stop as soon as a layer contains multiple unrelated files.

**[Download ZipPeel.exe](https://github.com/Zhehao-w/ZipPeel/raw/refs/heads/main/ZipPeel.exe)** · [简体中文使用说明](使用说明.md)

## Quick start

1. Install the desktop edition of [Bandizip](https://www.bandisoft.com/bandizip/) on Windows 11 x64. ZipPeel uses `bz.exe` or the older `bc.exe`.
2. Run `ZipPeel.exe`. If the archive has a password, enter it in **初始密码**. Passwords show as you type. Turn off **显示密码** to hide them.
3. Drop a file onto the dashed area, or click the area to choose a file. ZipPeel opens the final folder when it finishes.

If a layer needs a different password, ZipPeel prompts you and retries that layer. The progress bar and layer history show where it stopped or finished.

## Split archives

Keep all parts in the same folder. Drop or select any part in a supported set.

| Format | Common names |
| --- | --- |
| Split ZIP | `archive.zip` with `archive.z01`, `archive.z02`, … |
| Numbered ZIP or 7z | `archive.zip.001`, `archive.zip.002`, … or `archive.7z.001`, `archive.7z.002`, … |
| Split RAR | `archive.part1.rar`, `archive.part2.rar`, … or `archive.rar` with `archive.r00`, `archive.r01`, … |

## Files and folders

- **When it continues.** A layer must contain a single archive or one complete split set. Ordinary directories may surround it. An extra file, such as a README alongside an inner archive, ends the run with that layer’s contents intact.
- **What it keeps.** ZipPeel preserves the original archive or split set and the final output. It permanently deletes generated intermediate archives as soon as their extraction succeeds, bypassing the Recycle Bin. If extraction fails, it keeps the current archive and cleans up the failed attempt’s output.
- **Where it writes.** Each layer extracts into a folder beside its archive. If that name is already in use, the folder gets a suffix such as ` (2)`. ZipPeel may rename a single archive in place to correct its extension. Split-volume filenames are preserved.

## Build from source

Run this command in PowerShell from the repository root on Windows 11 x64.

```powershell
.\build.ps1
```

The script uses the Windows .NET Framework C# compiler and writes `ZipPeel.exe` in the repository root. To build to a different filename, pass `-OutputName ZipPeel-dev.exe`.
