using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Vynx;

internal static partial class LegacyEngine
{
    [GeneratedRegex(@"(?m)^\s*(?:from\s+\w|import\s+\w|def\s+|class\s+|try\s*:|except\b|finally\s*:|with\s+|async\s+|await\b|yield\b|raise\b|assert\b|global\b|nonlocal\b|del\s+|lambda\b)", RegexOptions.CultureInvariant)]
    private static partial Regex CompatibilityStatement();

    [GeneratedRegex(@"(?m)^\s*use\s+([A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex UseStatement();

    [GeneratedRegex(@"(?m)^\s*[A-Za-z_]\w*\s*[+\-*/%]=", RegexOptions.CultureInvariant)]
    private static partial Regex AugmentedAssignment();

    public static bool NeedsLegacy(string source, string? environment = null, string? baseDirectory = null)
        => CompatibilityStatement().IsMatch(source)
            || AugmentedAssignment().IsMatch(source)
            || Regex.IsMatch(source, @"\b(?:and|or|not|is)\b", RegexOptions.CultureInvariant)
            || UseStatement().Matches(source).Cast<Match>().Any(match =>
                !IsNativeModule(match.Groups[1].Value, environment, baseDirectory));

    private static bool IsNativeModule(string name, string? environment, string? baseDirectory)
    {
        if (name is "math" or "text" or "random" or "time" or "json") return true;
        var relative = name.Replace('.', Path.DirectorySeparatorChar);
        if (environment is not null)
        {
            var package = Path.Combine(ProjectEnvironment.PackagesPath(environment), relative);
            if (File.Exists(Path.Combine(package, "Vynx.Package.json"))
                || File.Exists(Path.Combine(package, "main.vx"))
                || File.Exists(Path.Combine(package, "index.vx"))) return true;
        }
        return baseDirectory is not null && File.Exists(Path.Combine(baseDirectory, relative + ".vx"));
    }

    public static bool IsAvailable => File.Exists(RuntimeExecutable());

    public static bool HasPythonEnvironment(string? environment)
    {
        if (string.IsNullOrWhiteSpace(environment)) return false;
        var root = ProjectEnvironment.Resolve(environment);
        return File.Exists(Path.Combine(root, "Scripts", "python.exe"))
            || File.Exists(Path.Combine(root, "bin", "python"));
    }

    public static int RunFile(string sourceFile, string? environment, IReadOnlyList<string> scriptArgs)
    {
        var start = Start("vynx_legacy.py", environment);
        start.ArgumentList.Add("run");
        start.ArgumentList.Add(Path.GetFullPath(sourceFile));
        foreach (var arg in scriptArgs) start.ArgumentList.Add(arg);
        return Run(start, environment, Path.GetDirectoryName(Path.GetFullPath(sourceFile)));
    }

    public static int RunCode(string source, string? environment, string workingDirectory)
    {
        var start = Start("vynx_legacy.py", environment);
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add(source);
        return Run(start, environment, workingDirectory);
    }

    public static int RunVix(IReadOnlyList<string> args, string environment)
    {
        var start = Start("vix_pypi.py", environment);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return Run(start, environment, Environment.CurrentDirectory);
    }

    public static int CheckFile(string sourceFile)
    {
        var start = Start("vynx_legacy.py");
        start.ArgumentList.Add("check");
        start.ArgumentList.Add(Path.GetFullPath(sourceFile));
        return Run(start, null, Path.GetDirectoryName(Path.GetFullPath(sourceFile)));
    }

    private static ProcessStartInfo Start(string script, string? environment = null)
    {
        var runtime = HasPythonEnvironment(environment)
            ? Path.Combine(ProjectEnvironment.Resolve(environment), OperatingSystem.IsWindows() ? "Scripts/python.exe" : "bin/python")
            : RuntimeExecutable();
        var source = Path.Combine(AppContext.BaseDirectory, "internal", script);
        if (!File.Exists(runtime)) throw new VynxException($"compatibility engine is missing: {runtime}");
        if (!File.Exists(source)) throw new VynxException($"compatibility source is missing: {source}");
        var start = new ProcessStartInfo(runtime) { UseShellExecute = false };
        start.ArgumentList.Add(source);
        return start;
    }

    private static int Run(ProcessStartInfo start, string? environment, string? workingDirectory)
    {
        start.WorkingDirectory = Directory.Exists(workingDirectory) ? workingDirectory! : Environment.CurrentDirectory;
        var existingEnvironment = HasPythonEnvironment(environment);
        start.Environment["VYNX_USE_ENV_PIP"] = existingEnvironment ? "1" : "";
        start.Environment["VYNX_SITE_PACKAGES"] = environment is null || existingEnvironment
            ? ""
            : ProjectEnvironment.SitePackagesPath(environment);
        start.Environment["VYNX_NATIVE_PACKAGES"] = environment is not null && ProjectEnvironment.Exists(environment)
            ? ProjectEnvironment.PackagesPath(environment)
            : "";
        using var process = Process.Start(start) ?? throw new VynxException("could not start the compatibility engine");
        process.WaitForExit();
        return process.ExitCode;
    }

    private static string RuntimeExecutable() => Path.Combine(AppContext.BaseDirectory, "internal", "runtime", "python.exe");
}
