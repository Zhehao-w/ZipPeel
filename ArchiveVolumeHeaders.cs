using System;
using System.IO;

namespace ZipPeel
{
    internal enum RarVolumeKind { Other, Single, Volume, Encrypted }

    internal static class ArchiveVolumeHeaders
    {
        internal static bool HasZipSplitMarker(string path)
        {
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
                return file.Length >= 4 && reader.ReadUInt32() == 0x08074B50;
        }

        internal static int? ZipLastDisk(string path)
        {
            const int endSize = 22;
            const int locatorSize = 20;
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                int length = (int)Math.Min(file.Length, endSize + locatorSize + ushort.MaxValue);
                file.Seek(-length, SeekOrigin.End);
                byte[] tail = reader.ReadBytes(length);
                for (int i = tail.Length - endSize; i >= 0; i--)
                {
                    if (BitConverter.ToUInt32(tail, i) != 0x06054B50 || i + endSize + BitConverter.ToUInt16(tail, i + 20) != tail.Length)
                        continue;

                    int disk = BitConverter.ToUInt16(tail, i + 4);
                    if (disk == ushort.MaxValue && i >= locatorSize && BitConverter.ToUInt32(tail, i - locatorSize) == 0x07064B50)
                    {
                        uint count = BitConverter.ToUInt32(tail, i - 4);
                        if (count > 0 && count <= int.MaxValue)
                            return (int)count - 1;
                    }
                    return disk;
                }
            }
            return null;
        }

        internal static decimal? SevenZipArchiveSize(string path)
        {
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                if (file.Length < 32)
                    return null;
                // The 7z start header gives the next header's offset from byte 32 and its length.
                file.Position = 12;
                return 32m + reader.ReadUInt64() + reader.ReadUInt64();
            }
        }

        internal static RarVolumeKind ReadRarVolume(string path)
        {
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                try
                {
                    if (reader.ReadUInt32() != 0x21726152 || reader.ReadUInt16() != 0x071A)
                        return RarVolumeKind.Other;

                    byte version = reader.ReadByte();
                    if (version == 0)
                    {
                        reader.ReadUInt16(); // Header CRC.
                        if (reader.ReadByte() != 0x73)
                            return RarVolumeKind.Other;
                        return (reader.ReadUInt16() & 1) != 0 ? RarVolumeKind.Volume : RarVolumeKind.Single;
                    }

                    if (version != 1 || reader.ReadByte() != 0)
                        return RarVolumeKind.Other;
                    reader.ReadUInt32(); // Header CRC.
                    ReadVInt(reader); // Header size.
                    ulong type = ReadVInt(reader);
                    if (type == 4)
                        return RarVolumeKind.Encrypted;
                    if (type != 1)
                        return RarVolumeKind.Other;

                    ulong flags = ReadVInt(reader);
                    if ((flags & 1) != 0)
                        ReadVInt(reader); // Extra area size.
                    if ((flags & 2) != 0)
                        ReadVInt(reader); // Data area size.
                    return (ReadVInt(reader) & 1) != 0 ? RarVolumeKind.Volume : RarVolumeKind.Single;
                }
                catch (EndOfStreamException) { return RarVolumeKind.Other; }
                catch (InvalidDataException) { return RarVolumeKind.Other; }
            }
        }

        private static ulong ReadVInt(BinaryReader reader)
        {
            ulong value = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                byte next = reader.ReadByte();
                if (shift == 63 && next > 1)
                    break;
                value |= (ulong)(next & 0x7F) << shift;
                if ((next & 0x80) == 0)
                    return value;
            }
            throw new InvalidDataException("Invalid RAR integer");
        }
    }
}
