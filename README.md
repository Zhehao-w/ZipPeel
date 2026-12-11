# ZipPeel

A portable Windows utility that opens nested ZIP, RAR, and 7z archives one layer at a time. It can follow split archives inside another archive and stop as soon as a layer contains multiple unrelated files.

**[Download ZipPeel.exe](https://github.com/Zhehao-w/ZipPeel/raw/refs/heads/main/ZipPeel.exe)** · [简体中文使用说明](使用说明.md)

## Quick start

1. Run `ZipPeel.exe` on Windows 11 x64. If the archive has a password, enter it in **初始密码**. Passwords show as you type. Click the eye icon to hide them.
2. Leave **解压工具** on **自动选择** to prefer Bandizip, or pick one of the tools ZipPeel detects. A manual selection applies to every layer in the run.
3. Drop one or more files onto the dashed area, or click it to select them. ZipPeel processes them one at a time in the displayed order. Selecting several parts of one split archive adds a single item.

If the selected tool reports a missing or wrong password, ZipPeel retries that layer until it succeeds or you cancel. If a tool reports an encrypted archive it cannot open or decode, ZipPeel offers a retry and explains that a wrong password or damage may be responsible. Skipping a password prompt or encountering an extraction error leaves the remaining items in the batch running.

ZipPeel keeps confirmed passwords in memory for the current session. The first archive in a batch starts with the initial password when set. Later archives start with the most recently confirmed password. ZipPeel tries the other confirmed passwords and the initial password before opening a password prompt. Passwords entered at a prompt leave the initial password field unchanged.

Select an item in the batch list to see its progress, layer history, and result path. Use **打开** to open a result folder or **复制** to copy its path. After a batch, successful items with source files are checked by default. Use **删除源文件** in the result area to move the checked source archives and their volumes to the Recycle Bin after confirmation.

Click **停止** to interrupt extraction. ZipPeel removes the incomplete output of the current layer and keeps the current archive and all completed output. In a batch, remaining items are marked as unprocessed. A batch password prompt also offers **停止全部**.

ZipPeel attempts to extract any file you drop or pick, including ZIP-based files such as `.docx` and `.jar`. It corrects a recognized ZIP, RAR, or 7z extension in place. For unrecognized formats, it passes the original filename to the extraction tool and displays any error the tool reports.

## Extraction tools

Automatic mode tries these tools in order, based on what is installed and what can open the current layer.

| Tool | Formats |
| --- | --- |
| [Bandizip](https://www.bandisoft.com/bandizip/) (`bz.exe` or `bc.exe`) | ZIP, RAR, 7z, and supported split sets |
| [7-Zip](https://www.7-zip.org/) (`7z.exe` or `7zz.exe`) | ZIP, RAR, 7z, and supported split sets. The standalone `7za.exe` handles ZIP and 7z. |
| [WinRAR](https://www.rarlab.com/) (`Rar.exe`) | RAR, including split sets |
| Windows ZIP (system `tar.exe`) | Single-file ZIP |

Use Bandizip or 7-Zip for ZIP archives with duplicate output filenames or legacy filename encodings.

## Split archives

Keep all parts in the same folder. Drop or select any part in a supported set.

ZipPeel recognizes a 7z first volume with a trailing suffix such as `archive.7z.001.dll`. Once it finds the complete set, it restores the `.001` filename before extraction.

| Format | Common names |
| --- | --- |
| Split ZIP | `archive.zip` with `archive.z01`, `archive.z02`, … |
| Numbered ZIP or 7z | `archive.zip.001`, `archive.zip.002`, … or `archive.7z.001`, `archive.7z.002`, … |
| Split RAR | `archive.part1.rar`, `archive.part2.rar`, … or `archive.rar` with `archive.r00`, `archive.r01`, … |

## Files and folders

- **When it continues.** A layer must contain a single archive or one complete split set. Ordinary directories may surround it. With a split set, accompanying `.txt` and `.png` files stay in that layer while ZipPeel continues. An extra file alongside a single archive ends automatic peeling, as does a ZIP-based document or app.
- **What it keeps.** ZipPeel preserves the original archive or split set by default. For one successful archive, use **删除源文件** to move the original to the Recycle Bin after confirmation. The extracted files stay in place. ZipPeel permanently deletes generated intermediate archives as soon as their extraction succeeds. If extraction fails, it keeps the current archive and cleans up the failed attempt’s output.
- **Where it writes.** Each layer extracts into a folder beside its archive. If that name is already in use, the folder gets a suffix such as ` (2)`. ZipPeel may rename a single archive in place to correct its extension. Split-volume filenames are preserved.

## Build from source

Run this command in PowerShell from the repository root on Windows 11 x64.

```powershell
.\build.ps1
```

The script uses the Windows .NET Framework C# compiler and writes `ZipPeel.exe` in the repository root. To build to a different filename, pass `-OutputName ZipPeel-dev.exe`.
