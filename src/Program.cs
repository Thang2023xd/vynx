using System.Diagnostics;
using System.Text;

namespace Vynx;

internal static class Program
{
    private const string Version = "0.6.0";

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var isVix = string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "vix", StringComparison.OrdinalIgnoreCase);
        try
        {
            if (isVix) return VixCli.Run(args);
            if (args.Length == 0) return Repl();
            if (args[0] is "--version" or "-V")
            {
                Console.WriteLine($"Vynx {Version}");
                return 0;
            }
            if (args[0] is "--help" or "-h" or "help")
            {
                PrintHelp();
                return 0;
            }
            if (args[0] is "-c" or "--command")
            {
                if (args.Length < 2) throw new VynxException("Give code after -c.");
                return RunSource(string.Join(' ', args.Skip(1)), "<command>", null);
            }
            if (args[0] == "run")
            {
                if (args.Length < 2) throw new VynxException("Usage: vynx run <file.vx>");
                return RunFile(args[1], null, args.Skip(2).ToArray());
            }
            if (args[0] == "check")
            {
                if (args.Length != 2) throw new VynxException("Usage: vynx check <file.vx>");
                var source = File.ReadAllText(args[1], Encoding.UTF8);
                _ = new VynxParser(source, args[1]).Parse();
                Console.WriteLine($"Vynx: syntax is valid ({args[1]})");
                return 0;
            }
            if (args[0] == "vm") return VmCli.Run(args.Skip(1).ToArray());
            if (args[0] == "vix") return VixCli.Run(args.Skip(1).ToArray());
            if (args[0] == "agent")
            {
                Console.WriteLine("Vynx is ready for AI-authored agent programs. Use 'vynx run <file.vx>'.");
                return 0;
            }
            throw new VynxException($"Unknown command '{args[0]}'. Use 'vynx --help'.");
        }
        catch (VynxException ex)
        {
            Console.Error.WriteLine($"Vynx: {ex.Message}");
            return 2;
        }
        catch (ReturnSignal)
        {
            Console.Error.WriteLine("Vynx: return can only be used inside a function, agent, or tool.");
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Vynx: {ex.Message}");
            return 1;
        }
    }

    internal static int RunFile(string fileName, string? envPath, string[]? scriptArgs = null)
    {
        var path = Path.GetFullPath(fileName);
        if (!File.Exists(path)) throw new VynxException($"File not found: {path}");
        var source = File.ReadAllText(path, Encoding.UTF8);
        var activeEnvironment = envPath ?? (ProjectEnvironment.Exists(".vynxvm") ? ".vynxvm" : null);
        return RunSource(source, path, activeEnvironment, scriptArgs);
    }

    internal static int RunSource(string source, string fileName, string? envPath, string[]? scriptArgs = null)
    {
        var program = new VynxParser(source, fileName).Parse();
        var runtime = new VynxRuntime(envPath, Path.GetDirectoryName(Path.GetFullPath(fileName)) ?? Environment.CurrentDirectory, scriptArgs ?? []);
        runtime.Execute(program);
        return 0;
    }

    private static int Repl()
    {
        Console.WriteLine($"Vynx {Version} | AI agent language");
        Console.WriteLine("Enter a statement, or type exit to leave.");
        var runtime = new VynxRuntime(null, Environment.CurrentDirectory, []);
        while (true)
        {
            Console.Write("vx> ");
            var line = Console.ReadLine();
            if (line is null || line.Trim() is "exit" or "quit") return 0;
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                runtime.Execute(new VynxParser(line, "<repl>").Parse());
            }
            catch (VynxException ex)
            {
                Console.Error.WriteLine($"Vynx: {ex.Message}");
            }
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Vynx - programming language for AI-authored agent programs");
        Console.WriteLine("Usage:");
        Console.WriteLine("  vynx                         Start the interactive prompt");
        Console.WriteLine("  vynx run <file.vx>           Run a source file");
        Console.WriteLine("  vynx check <file.vx>         Check source syntax");
        Console.WriteLine("  vynx -c <code>               Run inline Vynx code");
        Console.WriteLine("  vynx vm <command>            Manage a project environment");
        Console.WriteLine("  vynx vix <command>           Manage Vynx-native packages");
    }
}

internal sealed class VynxException(string message) : Exception(message);
