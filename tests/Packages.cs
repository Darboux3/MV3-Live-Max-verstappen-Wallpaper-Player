using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;

internal static class Packages
{
    private static void Check(bool result, string name)
    {
        if (!result) throw new InvalidDataException("Invalid " + name);
    }

    private static void CheckExe(ZipArchiveEntry entry)
    {
        using var stream = new MemoryStream();
        using (var source = entry.Open()) source.CopyTo(stream);
        stream.Position = 0;
        using var pe = new PEReader(stream, PEStreamOptions.LeaveOpen);
        var headers = pe.PEHeaders;
        Check(headers.CoffHeader.Machine == Machine.Amd64 &&
            headers.PEHeader?.Subsystem == Subsystem.WindowsGui &&
            headers.CorHeader?.EntryPointTokenOrRelativeVirtualAddress > 0, "x64 Windows GUI entry");
        Check(headers.PEHeader.ResourceTableDirectory.Size > 30000, "icon, version and manifest resources");
        var metadata = pe.GetMetadataReader();
        var assembly = metadata.GetAssemblyDefinition();
        Check(metadata.GetString(assembly.Name) == "MV3 Live" && assembly.Version == new Version(2, 1, 0, 0),
            "assembly name or version");
        var imports = metadata.AssemblyReferences.Select(r => metadata.GetString(metadata.GetAssemblyReference(r).Name)).ToArray();
        foreach (var name in new[] { "PresentationFramework", "System.Windows.Forms", "WindowsBase", "PresentationCore" })
            Check(imports.Contains(name), "assembly reference " + name);
        var exe = Encoding.UTF8.GetString(stream.ToArray());
        Check(exe.Contains("asInvoker") && exe.Contains("PerMonitorV2"), "Windows privilege / DPI manifest");
        Console.WriteLine("PASS MV3 Live 2.1.0 x64 GUI binary, CLR entry, desktop dependencies and manifest");
    }

    private static ZipArchiveEntry Require(ZipArchive archive, string path)
    {
        var item = archive.GetEntry(path);
        if (item == null || item.Length == 0) throw new FileNotFoundException(path);
        return item;
    }
    private static void CheckAsset(ZipArchive archive, string prefix, string root, string path)
    {
        using var packaged = Require(archive, prefix + path).Open();
        using var original = File.OpenRead(Path.Combine(root, "assets", path));
        Check(SHA256.HashData(packaged).SequenceEqual(SHA256.HashData(original)), "payload " + path);
    }

    public static void Verify(string root, bool mac)
    {
        string name = mac ? "macOS" : "Windows-x64";
        using var zip = ZipFile.OpenRead(Path.Combine(root, "dist", "MV3-Live-" + name + ".zip"));
        string prefix = mac ? "MV3 Live.app/Contents/" : "MV3 Live/";
        var files = zip.Entries.Where(e => e.Name.Length != 0).ToArray();
        Check(files.All(e => e.FullName.StartsWith(prefix, StringComparison.Ordinal)
            && !e.FullName.Contains("..") && !e.Name.StartsWith('.')), "archive paths");
        Check(files.Length == (mac ? 14 : 13), "archive file count");
        if (mac)
        {
            Require(zip, prefix + "MacOS/MV3Live");
            Require(zip, prefix + "_CodeSignature/CodeResources");
            using var plist = new StreamReader(Require(zip, prefix + "Info.plist").Open());
            var xml = plist.ReadToEnd();
            Check(xml.Contains("<string>MV3 Live</string>") && xml.Contains("<string>2.1.0</string>"), "macOS name/version");
            prefix += "Resources/";
            CheckAsset(zip, prefix, root, "MV3.icns");
        }
        else
        {
            CheckExe(Require(zip, prefix + "MV3 Live.exe"));
            using var config = new StreamReader(Require(zip, prefix + "MV3 Live.exe.config").Open());
            Check(config.ReadToEnd().Contains(".NETFramework,Version=v4.8"), "framework runtime version");
            Require(zip, prefix + "README.txt");
        }
        foreach (var id in new[] { "day", "night", "suzuka", "studio", "rb22" })
        {
            CheckAsset(zip, prefix, root, "Wallpapers/" + id + ".mp4");
            CheckAsset(zip, prefix, root, "Covers/" + id + ".jpg");
        }
        Console.WriteLine("PASS " + name + " ZIP contents including SHA-256 for all ten media assets");
    }
}
