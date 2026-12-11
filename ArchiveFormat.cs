using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace ZipPeel
{
    internal static class ArchiveFormat
    {
        internal static string GetExtension(string path, bool includeZipContainers = false)
        {
            using (var file = File.OpenRead(path))
            {
                var header = new byte[8];
                int count = file.Read(header, 0, header.Length);
                if (count >= 6 && header[0] == 0x37 && header[1] == 0x7A &&
                    header[2] == 0xBC && header[3] == 0xAF && header[4] == 0x27 && header[5] == 0x1C)
                    return ".7z";

                if (count >= 7 && header[0] == 'R' && header[1] == 'a' && header[2] == 'r' &&
                    header[3] == '!' && header[4] == 0x1A && header[5] == 0x07 &&
                    (header[6] == 0 || (count == 8 && header[6] == 1 && header[7] == 0)))
                    return ".rar";

                bool zip = count >= 4 && header[0] == 'P' && header[1] == 'K' &&
                    ((header[2] == 3 && header[3] == 4) || (header[2] == 5 && header[3] == 6) ||
                     (header[2] == 7 && header[3] == 8));
                if (!zip)
                    return null;
                if (includeZipContainers)
                    return ".zip";

                file.Position = 0;
                return IsDocumentOrApp(file, Path.GetExtension(path)) ? null : ".zip";
            }
        }

        internal static long? GetZipUncompressedSize(Stream file, bool forWindowsZip, CancellationToken cancellation)
        {
            if (forWindowsZip)
                return GetWindowsZipUncompressedSize(file, cancellation);
            try
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Read, true))
                {
                    long size = 0;
                    foreach (var entry in zip.Entries)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (entry.Name.Length > 0)
                            size = checked(size + entry.Length);
                    }
                    return size;
                }
            }
            catch (InvalidDataException) { return null; }
            catch (IOException) { return null; }
            catch (OverflowException) { return null; }
        }

        private static long GetWindowsZipUncompressedSize(Stream file, CancellationToken cancellation)
        {
            // Windows tar's keep-existing mode can skip duplicate members and still exit successfully.
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read, true))
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long size = 0;
                foreach (var entry in zip.Entries)
                {
                    cancellation.ThrowIfCancellationRequested();
                    string name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith("/", StringComparison.Ordinal))
                        continue;
                    var segments = name.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                    string path = string.Join("/", segments.Where(segment => segment != ".").Select(segment => segment.TrimEnd(' ', '.')));
                    if (!names.Add(path))
                        throw new InvalidDataException("ZIP 中有重名文件。请改用 Bandizip 或 7-Zip 解压。");
                    size = checked(size + entry.Length);
                }
                return size;
            }
        }

        private static bool IsDocumentOrApp(Stream file, string extension)
        {
            try
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Read, true))
                {
                    if (zip.GetEntry("[Content_Types].xml") != null && zip.GetEntry("_rels/.rels") != null)
                        return true;
                    if (zip.GetEntry("META-INF/MANIFEST.MF") != null || zip.GetEntry("AndroidManifest.xml") != null)
                        return true;

                    var mime = zip.GetEntry("mimetype");
                    if (mime != null && mime.Length > 0 && mime.Length <= 128)
                    {
                        using (var content = mime.Open())
                        using (var reader = new BinaryReader(content, Encoding.ASCII))
                        {
                            string value = Encoding.ASCII.GetString(reader.ReadBytes((int)mime.Length));
                            if (value == "application/epub+zip" || value == "application/x-krita" ||
                                value == "image/openraster" || value.StartsWith("application/vnd.oasis.opendocument.", StringComparison.Ordinal))
                                return true;
                        }
                    }

                    extension = extension.ToLowerInvariant();
                    switch (extension)
                    {
                        case ".jar":
                            return zip.Entries.Any(e => e.FullName.EndsWith(".class", StringComparison.Ordinal));
                        case ".war":
                        case ".ear":
                            return zip.Entries.Any(e => e.FullName.StartsWith("WEB-INF/", StringComparison.Ordinal) ||
                                                        e.FullName.StartsWith("META-INF/", StringComparison.Ordinal));
                        case ".aab":
                            return zip.GetEntry("BundleConfig.pb") != null;
                        case ".ipa":
                            return zip.Entries.Any(e => e.FullName.StartsWith("Payload/", StringComparison.Ordinal) &&
                                                        e.FullName.EndsWith(".app/Info.plist", StringComparison.Ordinal));
                        case ".xpi":
                            return zip.GetEntry("manifest.json") != null || zip.GetEntry("install.rdf") != null;
                        case ".whl":
                            return zip.Entries.Any(e => e.FullName.EndsWith(".dist-info/WHEEL", StringComparison.Ordinal));
                        default:
                            return false;
                    }
                }
            }
            catch (InvalidDataException)
            {
                // A ZIP signature with damaged metadata is still passed to Bandizip for diagnosis.
                return false;
            }
        }
    }
}
