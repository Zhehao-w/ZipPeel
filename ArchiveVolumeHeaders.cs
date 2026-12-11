using System;
using System.IO;
using System.Text;
using System.Threading;

namespace ZipPeel
{
    internal enum RarVolumeKind { Other, Single, Volume, Encrypted }

    internal static class ArchiveVolumeHeaders
    {
        private const int ZipEndSize = 22;
        private const int Zip64LocatorSize = 20;

        internal static bool HasZipSplitMarker(string path)
        {
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
                return file.Length >= 4 && reader.ReadUInt32() == 0x08074B50;
        }

        internal static int? ZipLastDisk(string path)
        {
            using (var file = File.OpenRead(path))
            using (var reader = new BinaryReader(file))
            {
                byte[] tail = ReadZipTail(reader);
                int end = FindZipEnd(tail);
                if (end < 0)
                    return null;

                int disk = BitConverter.ToUInt16(tail, end + 4);
                if (disk == ushort.MaxValue && end >= Zip64LocatorSize &&
                    BitConverter.ToUInt32(tail, end - Zip64LocatorSize) == 0x07064B50)
                {
                    uint count = BitConverter.ToUInt32(tail, end - 4);
                    if (count > 0 && count <= int.MaxValue)
                        return (int)count - 1;
                }
                return disk;
            }
        }

        // Consult central-directory flags without reading or decompressing the entries.
        internal static bool? ZipRequiresPassword(Stream file, CancellationToken cancellation)
        {
            using (var reader = new BinaryReader(file, Encoding.UTF8, true))
            {
                byte[] tail = ReadZipTail(reader);
                int end = FindZipEnd(tail);
                if (end < 0)
                    return null;

                ulong records = BitConverter.ToUInt16(tail, end + 10);
                ulong size = BitConverter.ToUInt32(tail, end + 12);
                ulong offset = BitConverter.ToUInt32(tail, end + 16);
                long directoryLimit = file.Length - tail.Length + end;
                int locator = end - Zip64LocatorSize;
                if (locator >= 0 && BitConverter.ToUInt32(tail, locator) == 0x07064B50)
                {
                    const int zip64EndSize = 56;
                    ulong zip64End = BitConverter.ToUInt64(tail, locator + 8);
                    if (directoryLimit < Zip64LocatorSize + zip64EndSize ||
                        zip64End > (ulong)(directoryLimit - Zip64LocatorSize - zip64EndSize) ||
                        BitConverter.ToUInt32(tail, locator + 4) != 0 || BitConverter.ToUInt32(tail, locator + 16) != 1)
                        return null;

                    file.Position = (long)zip64End;
                    byte[] record = reader.ReadBytes(zip64EndSize);
                    if (record.Length != zip64EndSize || BitConverter.ToUInt32(record, 0) != 0x06064B50 ||
                        BitConverter.ToUInt64(record, 16) != 0)
                        return null;
                    records = BitConverter.ToUInt64(record, 32);
                    size = BitConverter.ToUInt64(record, 40);
                    offset = BitConverter.ToUInt64(record, 48);
                    directoryLimit = (long)zip64End;
                }
                else if (BitConverter.ToUInt32(tail, end + 4) != 0 || records == ushort.MaxValue ||
                    size == uint.MaxValue || offset == uint.MaxValue)
                    return null;

                var header = new byte[46];
                if (offset > (ulong)directoryLimit || size > (ulong)directoryLimit - offset || records > size / (ulong)header.Length)
                    return null;

                file.Position = (long)offset;
                long directoryEnd = file.Position + (long)size;
                for (ulong i = 0; i < records; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (directoryEnd - file.Position < header.Length || reader.Read(header, 0, header.Length) != header.Length ||
                        BitConverter.ToUInt32(header, 0) != 0x02014B50)
                        return null;
                    if ((BitConverter.ToUInt16(header, 8) & 1) != 0)
                        return true;
                    file.Seek(BitConverter.ToUInt16(header, 28) + BitConverter.ToUInt16(header, 30) +
                        BitConverter.ToUInt16(header, 32), SeekOrigin.Current);
                }
                return file.Position <= directoryEnd ? (bool?)false : null;
            }
        }

        private static byte[] ReadZipTail(BinaryReader reader)
        {
            var file = reader.BaseStream;
            int length = (int)Math.Min(file.Length, ZipEndSize + Zip64LocatorSize + ushort.MaxValue);
            file.Seek(-length, SeekOrigin.End);
            return reader.ReadBytes(length);
        }

        private static int FindZipEnd(byte[] tail)
        {
            for (int i = tail.Length - ZipEndSize; i >= 0; i--)
                if (BitConverter.ToUInt32(tail, i) == 0x06054B50 &&
                    i + ZipEndSize + BitConverter.ToUInt16(tail, i + 20) == tail.Length)
                    return i;
            return -1;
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
                    int version = ReadRarVersion(reader);
                    if (version == 0)
                    {
                        reader.ReadUInt16(); // Header CRC.
                        if (reader.ReadByte() != 0x73)
                            return RarVolumeKind.Other;
                        return (reader.ReadUInt16() & 1) != 0 ? RarVolumeKind.Volume : RarVolumeKind.Single;
                    }

                    if (version != 1)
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

        internal static ArchiveListing ReadRarListing(ArchiveInput input, Stream firstVolume, CancellationToken cancellation)
        {
            bool encrypted = false;
            try
            {
                long? total = ReadRarUncompressedSize(firstVolume, ref encrypted, cancellation);
                if (total.HasValue && input.IsSplit)
                {
                    foreach (string path in input.Volumes)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (string.Equals(path, input.Entry, StringComparison.OrdinalIgnoreCase))
                            continue;
                        using (var volume = File.OpenRead(path))
                            total = checked(total + ReadRarUncompressedSize(volume, ref encrypted, cancellation));
                        if (!total.HasValue)
                            break;
                    }
                }
                return new ArchiveListing { Size = total, Encrypted = encrypted };
            }
            catch (IOException) { }
            catch (InvalidDataException) { }
            catch (OverflowException) { }
            catch (UnauthorizedAccessException) { }
            return new ArchiveListing { Encrypted = encrypted };
        }

        private static int ReadRarVersion(BinaryReader reader)
        {
            if (reader.ReadUInt32() != 0x21726152 || reader.ReadUInt16() != 0x071A)
                return -1;
            int version = reader.ReadByte();
            return version == 0 || (version == 1 && reader.ReadByte() == 0) ? version : -1;
        }

        private static long? ReadRarUncompressedSize(Stream file, ref bool encrypted, CancellationToken cancellation)
        {
            file.Position = 0;
            using (var reader = new BinaryReader(file, Encoding.UTF8, true))
            {
                switch (ReadRarVersion(reader))
                {
                    case 0: return ReadRar4Sizes(reader, ref encrypted, cancellation);
                    case 1: return ReadRar5Sizes(reader, ref encrypted, cancellation);
                    default: return null;
                }
            }
        }

        private static long? ReadRar4Sizes(BinaryReader reader, ref bool encrypted, CancellationToken cancellation)
        {
            const byte Main = 0x73, File = 0x74, Service = 0x7A, End = 0x7B;
            const int EncryptedHeaders = 0x80, EncryptedFile = 0x04, Large = 0x100, HasData = 0x8000, SplitAfter = 0x02, Directory = 0xE0;
            Stream stream = reader.BaseStream;
            long total = 0;
            bool hasMain = false;
            while (stream.Position < stream.Length)
            {
                cancellation.ThrowIfCancellationRequested();
                long start = stream.Position;
                reader.ReadUInt16(); // Header CRC.
                byte type = reader.ReadByte();
                ushort flags = reader.ReadUInt16();
                ushort size = reader.ReadUInt16();
                if (size < 7 || size > stream.Length - start)
                    return null;
                if (!hasMain)
                {
                    if (type != Main || size < 13)
                        return null;
                    if ((flags & EncryptedHeaders) != 0)
                    {
                        encrypted = true;
                        return null;
                    }
                }
                hasMain = true;
                if (type == End)
                    return total;

                ulong packedSize = 0;
                if (type == File || type == Service)
                {
                    bool large = (flags & Large) != 0;
                    if (size < (large ? 40 : 32))
                        return null;
                    if (type == File && (flags & EncryptedFile) != 0)
                        encrypted = true;
                    packedSize = reader.ReadUInt32();
                    ulong unpackedSize = reader.ReadUInt32();
                    if (large)
                    {
                        stream.Position = start + 32;
                        packedSize |= (ulong)reader.ReadUInt32() << 32;
                        unpackedSize |= (ulong)reader.ReadUInt32() << 32;
                    }
                    // Count a split member only once, from its final volume.
                    if (type == File && (flags & Directory) != Directory && (flags & SplitAfter) == 0)
                    {
                        if (!large && unpackedSize == uint.MaxValue)
                            return null;
                        total = checked(total + (long)unpackedSize);
                    }
                }
                else if ((flags & HasData) != 0 || type == 0x77 || type == 0x78)
                {
                    if (size < 11)
                        return null;
                    packedSize = reader.ReadUInt32();
                }

                long data = start + size;
                if (packedSize > (ulong)(stream.Length - data))
                    return null;
                stream.Position = data + (long)packedSize;
            }
            return hasMain ? (long?)total : null;
        }

        private static long? ReadRar5Sizes(BinaryReader reader, ref bool encrypted, CancellationToken cancellation)
        {
            const ulong Main = 1, File = 2, Encryption = 4, End = 5;
            const ulong HasExtra = 1, HasData = 2, SplitAfter = 0x10, Directory = 1, UnknownSize = 8;
            Stream stream = reader.BaseStream;
            long total = 0;
            bool hasMain = false;
            while (stream.Position < stream.Length)
            {
                cancellation.ThrowIfCancellationRequested();
                reader.ReadUInt32(); // Header CRC.
                ulong size = ReadVInt(reader);
                if (size < 2 || size > (ulong)(stream.Length - stream.Position))
                    return null;
                long data = stream.Position + (long)size;
                ulong type = ReadVInt(reader);
                if (!hasMain && type == Encryption)
                {
                    encrypted = true;
                    return null;
                }
                if (!hasMain && type != Main)
                    return null;
                hasMain = true;
                ulong flags = ReadVInt(reader);
                ulong extra = (flags & HasExtra) != 0 ? ReadVInt(reader) : 0;
                ulong packedSize = (flags & HasData) != 0 ? ReadVInt(reader) : 0;
                if (type == File && (flags & SplitAfter) == 0)
                {
                    ulong fileFlags = ReadVInt(reader);
                    ulong unpackedSize = ReadVInt(reader);
                    if ((fileFlags & Directory) == 0)
                    {
                        if ((fileFlags & UnknownSize) != 0)
                            return null;
                        total = checked(total + (long)unpackedSize);
                    }
                }
                if (stream.Position > data || extra > (ulong)(data - stream.Position) ||
                    packedSize > (ulong)(stream.Length - data))
                    return null;
                if (!encrypted && type == File && extra > 0)
                    encrypted = HasRar5EncryptionExtra(reader, data - (long)extra, data);
                if (type == End)
                    return total;
                stream.Position = data + (long)packedSize;
            }
            return null;
        }

        private static bool HasRar5EncryptionExtra(BinaryReader reader, long start, long end)
        {
            const ulong FileEncryptionRecord = 1;
            Stream stream = reader.BaseStream;
            stream.Position = start;
            while (stream.Position < end)
            {
                ulong size = ReadVInt(reader);
                if (stream.Position > end || size == 0 || size > (ulong)(end - stream.Position))
                    return false;
                long next = stream.Position + (long)size;
                ulong type = ReadVInt(reader);
                if (stream.Position > next)
                    return false;
                if (type == FileEncryptionRecord)
                    return true;
                stream.Position = next;
            }
            return false;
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
