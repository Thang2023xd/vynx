using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vynx;

internal sealed record PackageManifest(string Name, string Version, string Entry);
internal sealed record InstalledPackage(string Name, string Version);

internal static class ProjectEnvironment
{
    private const string MetadataFile = "vynx.env.json";
    private const string PackageManifestFile = "Vynx.Package.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string Resolve(string? path) => Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? ".vynxvm" : path);

    public static void Create(string path, bool clear = false)
    {
        var root = Resolve(path);
        if (clear && Directory.Exists(root)) Directory.Delete(root, recursive: true);
        if (Directory.Exists(root) && !File.Exists(Path.Combine(root, MetadataFile)) && Directory.EnumerateFileSystemEntries(root).Any())
            throw new VynxException($"folder is not a Vynx environment: {root}; choose an empty folder or use --clear");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "packages"));
        var metadata = Path.Combine(root, MetadataFile);
        if (!File.Exists(metadata))
        {
            File.WriteAllText(metadata, JsonSerializer.Serialize(new { format = 1, created = DateTimeOffset.UtcNow }, JsonOptions));
            WriteLock(root);
        }
        Console.WriteLine($"VenxVM: environment ready at {root}");
    }

    public static bool Exists(string path)
    {
        var root = Resolve(path);
        return File.Exists(Path.Combine(root, MetadataFile)) && Directory.Exists(Path.Combine(root, "packages"));
    }

    public static string PackagesPath(string path) => Path.Combine(Resolve(path), "packages");

    public static bool IsInstalled(string envPath, string packageName)
    {
        if (!Exists(envPath)) return false;
        var normalized = packageName.Replace('_', '-');
        return Directory.EnumerateDirectories(Path.Combine(Resolve(envPath), "packages"))
            .Select(path => ReadManifest(path, allowImplicit: false))
            .Any(package => string.Equals(package.Name, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<InstalledPackage> List(string envPath)
    {
        var root = Resolve(envPath);
        EnsureExists(root);
        var result = new List<InstalledPackage>();
        foreach (var directory in Directory.EnumerateDirectories(Path.Combine(root, "packages")))
        {
            var manifest = ReadManifest(directory, allowImplicit: false);
            result.Add(new InstalledPackage(manifest.Name, manifest.Version));
        }
        return result.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static void Install(string envPath, string source)
    {
        var root = Resolve(envPath);
        if (!Exists(root)) Create(root);
        var packageSource = source;
        string? downloadedFile = null;
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http")
        {
            if (!uri.AbsolutePath.EndsWith(".vxpkg", StringComparison.OrdinalIgnoreCase))
                throw new VynxException("package URLs must point to a .vxpkg file");
            downloadedFile = Path.Combine(Path.GetTempPath(), $"vynx-{Guid.NewGuid():N}.vxpkg");
            using var client = new HttpClient();
            var bytes = client.GetByteArrayAsync(uri).GetAwaiter().GetResult();
            File.WriteAllBytes(downloadedFile, bytes);
            packageSource = downloadedFile;
        }

        var work = Path.Combine(Path.GetTempPath(), "vynx-package-" + Guid.NewGuid().ToString("N"));
        var staged = Path.Combine(work, "package");
        Directory.CreateDirectory(staged);
        try
        {
            if (IsBundledPackage(packageSource))
            {
                var bundledManifest = new PackageManifest("save-thread-result", "0.1.1-vynx.1", "main.vx");
                File.WriteAllText(Path.Combine(staged, PackageManifestFile), JsonSerializer.Serialize(bundledManifest, JsonOptions));
                File.WriteAllText(Path.Combine(staged, "main.vx"), "# Native thread result support is built into the Vynx runtime.\n");
            }
            else if (Directory.Exists(packageSource)) CopyDirectory(packageSource, staged);
            else if (File.Exists(packageSource) && packageSource.EndsWith(".vxpkg", StringComparison.OrdinalIgnoreCase)) ExtractPackage(packageSource, staged);
            else throw new VynxException($"package source not found or unsupported: {source}");

            var manifest = ReadManifest(staged, allowImplicit: true);
            ValidatePackage(staged, manifest);
            var destination = Path.Combine(root, "packages", manifest.Name);
            EnsureInside(Path.Combine(root, "packages"), destination);
            if (Directory.Exists(destination)) Directory.Delete(destination, recursive: true);
            Directory.Move(staged, destination);
            WriteLock(root);
            Console.WriteLine($"Vix: installed {manifest.Name} {manifest.Version}");
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
            if (downloadedFile is not null && File.Exists(downloadedFile)) File.Delete(downloadedFile);
        }
    }

    public static void Remove(string envPath, string packageName)
    {
        var root = Resolve(envPath);
        EnsureExists(root);
        ValidateName(packageName);
        var directory = Path.Combine(root, "packages", packageName);
        if (!Directory.Exists(directory)) throw new VynxException($"package '{packageName}' is not installed");
        Directory.Delete(directory, recursive: true);
        WriteLock(root);
        Console.WriteLine($"Vix: removed {packageName}");
    }

    public static void Pack(string sourceDirectory, string outputFile)
    {
        var source = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(source)) throw new VynxException($"package folder not found: {sourceDirectory}");
        var work = Path.Combine(Path.GetTempPath(), "vynx-pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var copy = Path.Combine(work, "package");
        try
        {
            CopyDirectory(source, copy);
            var manifestPath = Path.Combine(copy, PackageManifestFile);
            if (!File.Exists(manifestPath))
            {
                var name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                var manifest = new PackageManifest(name, "1.0.0", "main.vx");
                File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions));
            }
            var parsed = ReadManifest(copy, allowImplicit: false);
            ValidatePackage(copy, parsed);
            var output = Path.GetFullPath(outputFile);
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            if (File.Exists(output)) File.Delete(output);
            ZipFile.CreateFromDirectory(copy, output, CompressionLevel.Optimal, includeBaseDirectory: false);
            Console.WriteLine($"Vix: packed {parsed.Name} {parsed.Version} -> {output}");
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }

    private static void EnsureExists(string path)
    {
        if (!Exists(path)) throw new VynxException($"environment not found: {path}; run 'vynx vm create' first");
    }

    private static PackageManifest ReadManifest(string directory, bool allowImplicit)
    {
        var path = Path.Combine(directory, PackageManifestFile);
        if (File.Exists(path))
        {
            var manifest = JsonSerializer.Deserialize<PackageManifest>(File.ReadAllText(path), JsonOptions);
            if (manifest is null) throw new VynxException($"invalid package manifest: {path}");
            return manifest;
        }
        if (allowImplicit && File.Exists(Path.Combine(directory, "main.vx")))
        {
            var name = Path.GetFileName(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return new PackageManifest(name, "1.0.0", "main.vx");
        }
        throw new VynxException($"package is missing {PackageManifestFile}");
    }

    private static void ValidatePackage(string directory, PackageManifest manifest)
    {
        ValidateName(manifest.Name);
        if (string.IsNullOrWhiteSpace(manifest.Version) || manifest.Version.Length > 64) throw new VynxException("package version is invalid");
        var entry = Path.GetFullPath(Path.Combine(directory, manifest.Entry));
        EnsureInside(directory, entry);
        if (!File.Exists(entry) || !entry.EndsWith(".vx", StringComparison.OrdinalIgnoreCase))
            throw new VynxException($"package entry must be an existing .vx file: {manifest.Entry}");
        if (!File.Exists(Path.Combine(directory, PackageManifestFile)))
            File.WriteAllText(Path.Combine(directory, PackageManifestFile), JsonSerializer.Serialize(manifest, JsonOptions));
    }

    private static void ValidateName(string name)
    {
        if (!Regex.IsMatch(name, @"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$")) throw new VynxException($"invalid package name '{name}'");
    }

    private static bool IsBundledPackage(string source)
    {
        var name = source.Trim();
        var versionSeparator = name.IndexOf("==", StringComparison.Ordinal);
        if (versionSeparator >= 0)
        {
            if (!name[..versionSeparator].Replace('_', '-').Equals("save-thread-result", StringComparison.OrdinalIgnoreCase)) return false;
            var requestedVersion = name[(versionSeparator + 2)..];
            if (requestedVersion is not "0.1.1.post1" and not "0.1.1-vynx.1")
                throw new VynxException($"save-thread-result compatibility package version '{requestedVersion}' is unavailable");
            name = name[..versionSeparator];
        }
        return name.Equals("save-thread-result", StringComparison.OrdinalIgnoreCase)
            || name.Equals("save_thread_result", StringComparison.OrdinalIgnoreCase);
    }

    private static void ExtractPackage(string archive, string destination)
    {
        using var zip = ZipFile.OpenRead(archive);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            var full = Path.GetFullPath(Path.Combine(destination, entry.FullName));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new VynxException("package archive contains an invalid path");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(full);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            entry.ExtractToFile(full, overwrite: true);
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        foreach (var child in Directory.EnumerateDirectories(source))
            CopyDirectory(child, Path.Combine(destination, Path.GetFileName(child)));
    }

    private static void EnsureInside(string root, string candidate)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedCandidate = Path.GetFullPath(candidate);
        if (!normalizedCandidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            throw new VynxException("path leaves its allowed folder");
    }

    private static void WriteLock(string root)
    {
        var packages = Directory.EnumerateDirectories(Path.Combine(root, "packages"))
            .Select(path => ReadManifest(path, allowImplicit: false))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        File.WriteAllText(Path.Combine(root, "vynx.lock"), JsonSerializer.Serialize(packages, JsonOptions));
    }
}

internal static class VmCli
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help")
        {
            Console.WriteLine("Usage: vynx vm <create|info|run|install>");
            return 0;
        }
        switch (args[0])
        {
            case "create":
                ProjectEnvironment.Create(args.Length > 1 ? args[1] : ".vynxvm", args.Contains("--clear"));
                return 0;
            case "info":
            {
                var path = ProjectEnvironment.Resolve(args.Length > 1 ? args[1] : ".vynxvm");
                var ready = ProjectEnvironment.Exists(path);
                Console.WriteLine(ready ? $"VenxVM: ready ({path})" : "VenxVM: not found");
                return ready ? 0 : 1;
            }
            case "install":
                if (args.Length < 3) throw new VynxException("Usage: vynx vm install <environment> <package-source>");
                foreach (var source in args.Skip(2)) ProjectEnvironment.Install(args[1], source);
                return 0;
            case "run":
                if (args.Length < 3) throw new VynxException("Usage: vynx vm run <environment> <file.vx> [arguments]");
                if (!ProjectEnvironment.Exists(args[1])) throw new VynxException("environment not found; run 'vynx vm create' first");
                return Program.RunFile(args[2], args[1], args.Skip(3).ToArray());
            default:
                throw new VynxException($"unknown vm command '{args[0]}'");
        }
    }
}

internal static class VixCli
{
    public static int Run(string[] args)
    {
        var values = args.ToList();
        var envPath = Environment.GetEnvironmentVariable("VYNX_ENV") ?? ".vynxvm";
        var envFlag = values.IndexOf("--env");
        if (envFlag >= 0)
        {
            if (envFlag + 1 >= values.Count) throw new VynxException("--env requires a path");
            envPath = values[envFlag + 1];
            values.RemoveRange(envFlag, 2);
        }
        if (values.Count == 0 || values[0] is "help" or "--help")
        {
            Console.WriteLine("Vix - Vynx package manager");
            Console.WriteLine("Usage: vix [--env PATH] <install|list|uninstall|pack>");
            Console.WriteLine("Install from the built-in catalog, a folder, a .vxpkg archive, or an HTTPS URL.");
            Console.WriteLine("Bundled compatibility package: save-thread-result");
            return 0;
        }
        if (!ProjectEnvironment.Exists(envPath)) ProjectEnvironment.Create(envPath);
        switch (values[0])
        {
            case "install":
                if (values.Count < 2) throw new VynxException("Usage: vix install <folder|file.vxpkg|https-url>");
                foreach (var source in values.Skip(1)) ProjectEnvironment.Install(envPath, source);
                return 0;
            case "list":
                var packages = ProjectEnvironment.List(envPath);
                if (packages.Count == 0) Console.WriteLine("No Vynx packages installed.");
                foreach (var package in packages) Console.WriteLine($"{package.Name} {package.Version}");
                return 0;
            case "remove":
            case "uninstall":
                if (values.Count < 2) throw new VynxException("Usage: vix remove <package-name>");
                foreach (var name in values.Skip(1)) ProjectEnvironment.Remove(envPath, name);
                return 0;
            case "pack":
                if (values.Count < 2) throw new VynxException("Usage: vix pack <package-folder> [-o output.vxpkg]");
                var sourceDirectory = values[1];
                var outputIndex = values.IndexOf("-o");
                var output = outputIndex >= 0 && outputIndex + 1 < values.Count
                    ? values[outputIndex + 1]
                    : Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceDirectory))) + ".vxpkg";
                ProjectEnvironment.Pack(sourceDirectory, output);
                return 0;
            default:
                throw new VynxException($"unknown Vix command '{values[0]}'");
        }
    }
}
