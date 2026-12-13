using System.Globalization;
using System.Text.Json;

namespace Vynx;

internal sealed class VynxRuntime
{
    private readonly string? _environmentPath;
    private readonly string _workingDirectory;
    private readonly string[] _arguments;
    private readonly Dictionary<string, ModuleValue> _moduleCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Scope _root;
    private int _loopDepth;

    public VynxRuntime(string? environmentPath, string workingDirectory, string[] arguments)
    {
        _environmentPath = environmentPath is null ? null : Path.GetFullPath(environmentPath);
        _workingDirectory = workingDirectory;
        _arguments = arguments;
        _root = new Scope(null, workingDirectory);
        AddBuiltins(_root);
        _root.Define("args", arguments.Cast<object?>().ToList());
    }

    public void Execute(IReadOnlyList<VynxStatement> statements) => ExecuteBlock(statements, _root);

    private void ExecuteBlock(IReadOnlyList<VynxStatement> statements, Scope scope)
    {
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case LetStatement let:
                    if (let.IsSet) scope.Assign(let.Name, Evaluate(let.Value, scope));
                    else if (let.IsImplicit) scope.SetLocal(let.Name, Evaluate(let.Value, scope));
                    else scope.Define(let.Name, Evaluate(let.Value, scope));
                    break;
                case SayStatement say:
                    Console.WriteLine(Format(Evaluate(say.Value, scope)));
                    break;
                case AskStatement ask:
                    Console.Write(Format(Evaluate(ask.Prompt, scope)));
                    var input = Console.ReadLine() ?? "";
                    scope.Define(ask.Name, ConvertInput(input, ask.Type));
                    break;
                case UseStatement use:
                {
                    var module = LoadModule(use.Module, scope);
                    scope.Define(use.Alias ?? use.Member ?? use.Module.Split('.').Last(), use.Member is null ? module : GetMember(module, use.Member));
                    break;
                }
                case RepeatStatement repeat:
                    var count = checked((int)Math.Truncate(ToNumber(Evaluate(repeat.Count, scope))));
                    if (count < 0 || count > 1_000_000) throw new VynxException("repeat count must be between 0 and 1000000");
                    _loopDepth++;
                    try
                    {
                        for (var i = 0; i < count; i++)
                        {
                            scope.SetLocal("_vx_i", (double)i);
                            try { ExecuteBlock(repeat.Body, scope); }
                            catch (ContinueSignal) { }
                            catch (BreakSignal) { break; }
                        }
                    }
                    finally { _loopDepth--; }
                    break;
                case ForStatement forLoop:
                {
                    var items = Evaluate(forLoop.Values, scope) as List<object?>
                        ?? throw new VynxException("for loop expects a list or range");
                    _loopDepth++;
                    try
                    {
                        foreach (var item in items)
                        {
                            scope.SetLocal(forLoop.Name, item);
                            try { ExecuteBlock(forLoop.Body, scope); }
                            catch (ContinueSignal) { }
                            catch (BreakSignal) { break; }
                        }
                    }
                    finally { _loopDepth--; }
                    break;
                }
                case WhileStatement whileLoop:
                {
                    _loopDepth++;
                    try
                    {
                        var iterations = 0;
                        while (IsTruthy(Evaluate(whileLoop.Condition, scope)))
                        {
                            if (++iterations > 1_000_000) throw new VynxException("while loop exceeded 1000000 iterations");
                            try { ExecuteBlock(whileLoop.Body, scope); }
                            catch (ContinueSignal) { }
                            catch (BreakSignal) { break; }
                        }
                    }
                    finally { _loopDepth--; }
                    break;
                }
                case IfStatement conditional:
                    ExecuteBlock(IsTruthy(Evaluate(conditional.Condition, scope)) ? conditional.Then : conditional.Else, scope);
                    break;
                case FunctionStatement function:
                    scope.Define(function.Name, new UserFunction(function.Kind, function.Name, function.Parameters, function.Body, scope));
                    break;
                case ReturnStatement ret:
                    throw new ReturnSignal(ret.Value is null ? null : Evaluate(ret.Value, scope));
                case BreakStatement:
                    if (_loopDepth == 0) throw new VynxException("break can only be used inside a loop");
                    throw new BreakSignal();
                case ContinueStatement:
                    if (_loopDepth == 0) throw new VynxException("continue can only be used inside a loop");
                    throw new ContinueSignal();
                case PassStatement:
                    break;
                case ExpressionStatement expression:
                    _ = Evaluate(expression.Value, scope);
                    break;
                default:
                    throw new VynxException("unsupported statement");
            }
        }
    }

    private object? Evaluate(VynxExpression expression, Scope scope) => expression switch
    {
        LiteralExpression literal => literal.Value,
        NameExpression name => scope.Get(name.Name),
        UnaryExpression unary => EvaluateUnary(unary, scope),
        BinaryExpression binary => EvaluateBinary(binary, scope),
        MemberExpression member => GetMember(Evaluate(member.Target, scope), member.Name),
        IndexExpression index => GetIndex(Evaluate(index.Target, scope), Evaluate(index.Index, scope)),
        ListExpression list => list.Items.Select(x => Evaluate(x, scope)).ToList(),
        DictionaryExpression dictionary => dictionary.Items.ToDictionary(x => Format(Evaluate(x.Key, scope)), x => Evaluate(x.Value, scope), StringComparer.Ordinal),
        CallExpression call => Call(Evaluate(call.Target, scope), call.Arguments.Select(x => Evaluate(x, scope)).ToArray()),
        NamedCallExpression call => EvaluateNamedCall(call, scope),
        _ => throw new VynxException("unsupported expression")
    };

    private object? EvaluateNamedCall(NamedCallExpression call, Scope scope)
    {
        var positional = new List<object?>();
        var named = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var argument in call.Arguments)
        {
            var value = Evaluate(argument.Value, scope);
            if (argument.Name is null) positional.Add(value);
            else if (!named.TryAdd(argument.Name, value)) throw new VynxException($"argument '{argument.Name}' was supplied more than once");
        }
        return Call(Evaluate(call.Target, scope), positional, named);
    }

    private object? EvaluateUnary(UnaryExpression expression, Scope scope)
    {
        var value = Evaluate(expression.Value, scope);
        return expression.Operator switch
        {
            "not" => !IsTruthy(value),
            "+" => ToNumber(value),
            "-" => -ToNumber(value),
            _ => throw new VynxException($"unknown unary operator '{expression.Operator}'")
        };
    }

    private object? EvaluateBinary(BinaryExpression expression, Scope scope)
    {
        var left = Evaluate(expression.Left, scope);
        if (expression.Operator == "and") return IsTruthy(left) && IsTruthy(Evaluate(expression.Right, scope));
        if (expression.Operator == "or") return IsTruthy(left) || IsTruthy(Evaluate(expression.Right, scope));
        var right = Evaluate(expression.Right, scope);
        if (expression.Operator == "+" && (left is string || right is string)) return Format(left) + Format(right);
        return expression.Operator switch
        {
            "+" => ToNumber(left) + ToNumber(right),
            "-" => ToNumber(left) - ToNumber(right),
            "*" => ToNumber(left) * ToNumber(right),
            "/" => Divide(ToNumber(left), ToNumber(right)),
            "//" => Math.Floor(Divide(ToNumber(left), ToNumber(right))),
            "%" => ToNumber(left) % ToNumber(right),
            "**" => Math.Pow(ToNumber(left), ToNumber(right)),
            "==" => Equals(left, right),
            "!=" => !Equals(left, right),
            "<" => Compare(left, right) < 0,
            "<=" => Compare(left, right) <= 0,
            ">" => Compare(left, right) > 0,
            ">=" => Compare(left, right) >= 0,
            _ => throw new VynxException($"unknown operator '{expression.Operator}'")
        };
    }

    private object? Call(object? target, IReadOnlyList<object?> arguments) => Call(target, arguments, new Dictionary<string, object?>());

    private object? Call(object? target, IReadOnlyList<object?> arguments, IReadOnlyDictionary<string, object?> namedArguments)
    {
        return target switch
        {
            BuiltinFunction builtin when namedArguments.Count == 0 => builtin.Invoke(arguments),
            BuiltinFunction => throw new VynxException("this built-in does not accept named arguments"),
            NamedBuiltinFunction builtin => builtin.Invoke(arguments, namedArguments),
            UserFunction function => Invoke(function, arguments, namedArguments),
            _ => throw new VynxException("this value cannot be called")
        };
    }

    private object? Invoke(UserFunction function, IReadOnlyList<object?> arguments, IReadOnlyDictionary<string, object?>? namedArguments = null)
    {
        namedArguments ??= new Dictionary<string, object?>();
        if (arguments.Count > function.Parameters.Count)
            throw new VynxException($"{function.Kind} '{function.Name}' expects {function.Parameters.Count} argument(s), received {arguments.Count}");
        var local = new Scope(function.Closure, function.Closure.BaseDirectory);
        for (var i = 0; i < function.Parameters.Count; i++)
        {
            var parameter = function.Parameters[i];
            if (i < arguments.Count)
            {
                if (namedArguments.ContainsKey(parameter)) throw new VynxException($"argument '{parameter}' was supplied more than once");
                local.Define(parameter, arguments[i]);
            }
            else if (namedArguments.TryGetValue(parameter, out var value)) local.Define(parameter, value);
            else throw new VynxException($"{function.Kind} '{function.Name}' is missing argument '{parameter}'");
        }
        foreach (var name in namedArguments.Keys)
            if (!function.Parameters.Contains(name, StringComparer.Ordinal)) throw new VynxException($"{function.Kind} '{function.Name}' has no parameter '{name}'");
        try
        {
            ExecuteBlock(function.Body, local);
            return null;
        }
        catch (ReturnSignal signal)
        {
            return signal.Value;
        }
    }

    private object? LoadModule(string name, Scope scope)
    {
        if (_moduleCache.TryGetValue(name, out var cached)) return cached;
        var builtin = CreateBuiltinModule(name);
        if (builtin is not null)
        {
            _moduleCache[name] = builtin;
            return builtin;
        }

        var relative = name.Replace('.', Path.DirectorySeparatorChar);
        var candidates = new List<string>();
        if (_environmentPath is not null)
        {
            var packageRoot = Path.Combine(_environmentPath, "packages", relative);
            candidates.Add(Path.Combine(packageRoot, "main.vx"));
            candidates.Add(Path.Combine(packageRoot, "index.vx"));
            var manifest = Path.Combine(packageRoot, "Vynx.Package.json");
            if (File.Exists(manifest))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                if (doc.RootElement.TryGetProperty("entry", out var entry))
                    candidates.Insert(0, Path.Combine(packageRoot, entry.GetString() ?? "main.vx"));
            }
        }
        candidates.Add(Path.Combine(scope.BaseDirectory, relative + ".vx"));
        var file = candidates.FirstOrDefault(File.Exists);
        if (file is null) throw new VynxException($"module '{name}' was not found");

        var module = new ModuleValue();
        _moduleCache[name] = module;
        var source = File.ReadAllText(file);
        var program = new VynxParser(source, file).Parse();
        var moduleScope = new Scope(_root, Path.GetDirectoryName(file)!);
        ExecuteBlock(program, moduleScope);
        foreach (var pair in moduleScope.LocalValues())
            if (!pair.Key.StartsWith('_')) module.Set(pair.Key, pair.Value);
        return module;
    }

    private ModuleValue? CreateBuiltinModule(string name)
    {
        var module = new ModuleValue();
        switch (name)
        {
            case "math":
                module.Set("pi", Math.PI);
                module.Set("e", Math.E);
                module.Set("sqrt", Fn(a => Math.Sqrt(Num(a, 0))));
                module.Set("sin", Fn(a => Math.Sin(Num(a, 0))));
                module.Set("cos", Fn(a => Math.Cos(Num(a, 0))));
                module.Set("tan", Fn(a => Math.Tan(Num(a, 0))));
                module.Set("floor", Fn(a => Math.Floor(Num(a, 0))));
                module.Set("ceil", Fn(a => Math.Ceiling(Num(a, 0))));
                module.Set("round", Fn(a => Math.Round(Num(a, 0))));
                module.Set("pow", Fn(a => Math.Pow(Num(a, 0), Num(a, 1))));
                module.Set("abs", Fn(a => Math.Abs(Num(a, 0))));
                return module;
            case "text":
                module.Set("upper", Fn(a => Str(a, 0).ToUpperInvariant()));
                module.Set("lower", Fn(a => Str(a, 0).ToLowerInvariant()));
                module.Set("trim", Fn(a => Str(a, 0).Trim()));
                module.Set("split", Fn(a => Str(a, 0).Split(a.Count > 1 ? Str(a, 1) : " ").Cast<object?>().ToList()));
                module.Set("join", Fn(a => string.Join(a.Count > 1 ? Str(a, 1) : "", AsList(a, 0).Select(Format))));
                module.Set("contains", Fn(a => Str(a, 0).Contains(Str(a, 1), StringComparison.Ordinal)));
                return module;
            case "random":
                module.Set("number", Fn(a => Random.Shared.NextDouble()));
                module.Set("int", Fn(a => (double)Random.Shared.Next(checked((int)Num(a, 0)), checked((int)Num(a, 1)) + 1)));
                module.Set("choice", Fn(a => { var values = AsList(a, 0); if (values.Count == 0) throw new VynxException("choice needs a non-empty list"); return values[Random.Shared.Next(values.Count)]; }));
                return module;
            case "time":
                module.Set("now", Fn(_ => DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture)));
                module.Set("unix", Fn(_ => (double)DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
                module.Set("sleep", Fn(a => { Thread.Sleep(TimeSpan.FromSeconds(Math.Clamp(Num(a, 0), 0, 3600))); return null; }));
                return module;
            case "json":
                module.Set("stringify", Fn(a => JsonSerializer.Serialize(a.Count == 0 ? null : a[0])));
                module.Set("parse", Fn(a => JsonSerializer.Deserialize<object>(Str(a, 0))));
                return module;
            case "save_thread_result":
                if (_environmentPath is null || !ProjectEnvironment.IsInstalled(_environmentPath, "save-thread-result")) return null;
                module.Set("ThreadWithResult", new NamedBuiltinFunction((positional, named) =>
                {
                    var target = GetNamedOrPositional(positional, named, "target", 0);
                    var rawArgs = GetOptionalNamedOrPositional(positional, named, "args", 1);
                    var rawKwargs = GetOptionalNamedOrPositional(positional, named, "kwargs", 2);
                    var group = GetOptionalNamedOrPositional(positional, named, "group", -1);
                    var nameValue = GetOptionalNamedOrPositional(positional, named, "name", -1);
                    var daemonValue = GetOptionalNamedOrPositional(positional, named, "daemon", -1);
                    if (group is not null) throw new VynxException("ThreadWithResult group must be null");
                    var argsValue = rawArgs is null ? [] : rawArgs as List<object?> ?? throw new VynxException("ThreadWithResult args must be a list or tuple");
                    var kwargsValue = rawKwargs is null ? new Dictionary<string, object?>() : rawKwargs as Dictionary<string, object?> ?? throw new VynxException("ThreadWithResult kwargs must be a dictionary");
                    if (positional.Count > 3) throw new VynxException("ThreadWithResult accepts target, args, and kwargs");
                    foreach (var key in named.Keys)
                        if (key is not "target" and not "args" and not "kwargs" and not "group" and not "name" and not "daemon")
                            throw new VynxException($"ThreadWithResult has no argument '{key}'");
                    var daemon = daemonValue is null ? false : daemonValue is bool flag ? flag : throw new VynxException("ThreadWithResult daemon must be true or false");
                    var name = nameValue is null ? null : Format(nameValue);
                    return new ThreadResultValue(() => target is null ? null : Call(target, argsValue, kwargsValue), name, daemon);
                }));
                return module;
            default:
                return null;
        }
    }

    private static void AddBuiltins(Scope scope)
    {
        scope.Define("input", Fn(a => { if (a.Count > 0) Console.Write(Format(a[0])); return Console.ReadLine() ?? ""; }));
        scope.Define("print", Fn(a => { Console.WriteLine(string.Join(" ", a.Select(Format))); return null; }));
        scope.Define("getattr", Fn(a =>
        {
            if (a.Count < 2) throw new VynxException("getattr expects an object and member name");
            try { return GetMember(a[0], Format(a[1])); }
            catch (VynxException) { if (a.Count > 2) return a[2]; throw; }
        }));
        scope.Define("len", Fn(a => a[0] switch { string s => (double)s.Length, List<object?> l => (double)l.Count, ModuleValue m => (double)m.Count, _ => throw new VynxException("len expects text, a list, or a module") }));
        scope.Define("str", Fn(a => Format(a[0])));
        scope.Define("number", Fn(a => ToNumber(a[0])));
        scope.Define("int", Fn(a => Math.Truncate(ToNumber(a[0]))));
        scope.Define("float", Fn(a => ToNumber(a[0])));
        scope.Define("range", Fn(a =>
        {
            var start = a.Count > 1 ? checked((int)ToNumber(a[0])) : 0;
            var end = checked((int)ToNumber(a.Count > 1 ? a[1] : a[0]));
            var step = a.Count > 2 ? checked((int)ToNumber(a[2])) : 1;
            if (step == 0) throw new VynxException("range step cannot be zero");
            var result = new List<object?>();
            for (var i = start; step > 0 ? i < end : i > end; i += step) result.Add((double)i);
            return result;
        }));
        scope.Define("abs", Fn(a => Math.Abs(ToNumber(a[0]))));
        scope.Define("round", Fn(a => Math.Round(ToNumber(a[0]))));
        scope.Define("min", Fn(a => a.Select(ToNumber).Min()));
        scope.Define("max", Fn(a => a.Select(ToNumber).Max()));
    }

    private static BuiltinFunction Fn(Func<IReadOnlyList<object?>, object?> action) => new(action);
    private static double Num(IReadOnlyList<object?> args, int index) => ToNumber(args[index]);
    private static string Str(IReadOnlyList<object?> args, int index) => Format(args[index]);
    private static List<object?> AsList(IReadOnlyList<object?> args, int index) => args[index] as List<object?> ?? throw new VynxException("expected a list");

    private static object? GetMember(object? target, string name) => target switch
    {
        ModuleValue module => module.Get(name),
        ThreadResultValue thread => thread.GetMember(name),
        Dictionary<string, object?> dictionary when dictionary.TryGetValue(name, out var value) => value,
        _ => throw new VynxException($"value has no member '{name}'")
    };

    private static object? GetIndex(object? target, object? index) => target switch
    {
        List<object?> list => list[checked((int)ToNumber(index))],
        string text => text[checked((int)ToNumber(index))].ToString(),
        ModuleValue module => module.Get(Format(index)),
        _ => throw new VynxException("value cannot be indexed")
    };

    private static object? ConvertInput(string input, string? type) => type switch
    {
        null or "text" or "string" => input,
        "int" or "integer" => double.Parse(input, CultureInfo.InvariantCulture),
        "number" or "float" => double.Parse(input, CultureInfo.InvariantCulture),
        _ => input
    };

    private static double Divide(double left, double right) => right == 0 ? throw new VynxException("division by zero") : left / right;

    private static object? GetNamedOrPositional(IReadOnlyList<object?> positional, IReadOnlyDictionary<string, object?> named, string name, int index)
    {
        if (named.TryGetValue(name, out var value))
        {
            if (index >= 0 && positional.Count > index) throw new VynxException($"argument '{name}' was supplied more than once");
            return value;
        }
        return positional.Count > index ? positional[index] : null;
    }

    private static object? GetOptionalNamedOrPositional(IReadOnlyList<object?> positional, IReadOnlyDictionary<string, object?> named, string name, int index)
        => GetNamedOrPositional(positional, named, name, index);

    private static int Compare(object? left, object? right)
    {
        if (left is string ls && right is string rs) return string.CompareOrdinal(ls, rs);
        return ToNumber(left).CompareTo(ToNumber(right));
    }

    private static double ToNumber(object? value) => value switch
    {
        double number => number,
        int integer => integer,
        long integer => integer,
        bool boolean => boolean ? 1 : 0,
        string text when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) => result,
        _ => throw new VynxException($"'{Format(value)}' is not a number")
    };

    private static bool IsTruthy(object? value) => value switch
    {
        null => false,
        bool boolean => boolean,
        double number => number != 0,
        int number => number != 0,
        string text => text.Length > 0,
        List<object?> list => list.Count > 0,
        _ => true
    };

    private static string Format(object? value) => value switch
    {
        null => "null",
        bool boolean => boolean ? "true" : "false",
        double number => number.ToString("G", CultureInfo.InvariantCulture),
        List<object?> list => "[" + string.Join(", ", list.Select(Format)) + "]",
        ModuleValue => "<module>",
        UserFunction function => $"<{function.Kind} {function.Name}>",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
    };
}

internal sealed class Scope(Scope? parent, string baseDirectory)
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    public string BaseDirectory { get; } = baseDirectory;

    public void Define(string name, object? value) => _values[name] = value;

    public void SetLocal(string name, object? value) => _values[name] = value;

    public void Assign(string name, object? value)
    {
        if (_values.ContainsKey(name)) { _values[name] = value; return; }
        if (parent is not null) { parent.Assign(name, value); return; }
        throw new VynxException($"name '{name}' is not defined");
    }

    public object? Get(string name)
    {
        if (_values.TryGetValue(name, out var value)) return value;
        if (parent is not null) return parent.Get(name);
        throw new VynxException($"name '{name}' is not defined");
    }

    public IReadOnlyDictionary<string, object?> LocalValues() => _values;
}

internal sealed class ModuleValue
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);
    public int Count => _values.Count;
    public void Set(string name, object? value) => _values[name] = value;
    public object? Get(string name) => _values.TryGetValue(name, out var value) ? value : throw new VynxException($"module has no member '{name}'");
}

internal sealed class BuiltinFunction(Func<IReadOnlyList<object?>, object?> invoke)
{
    public object? Invoke(IReadOnlyList<object?> arguments) => invoke(arguments);
}

internal sealed class NamedBuiltinFunction(Func<IReadOnlyList<object?>, IReadOnlyDictionary<string, object?>, object?> invoke)
{
    public object? Invoke(IReadOnlyList<object?> positional, IReadOnlyDictionary<string, object?> named) => invoke(positional, named);
}

internal sealed record UserFunction(string Kind, string Name, IReadOnlyList<string> Parameters, IReadOnlyList<VynxStatement> Body, Scope Closure);
internal sealed class ReturnSignal(object? value) : Exception { public object? Value { get; } = value; }
internal sealed class BreakSignal : Exception;
internal sealed class ContinueSignal : Exception;

internal sealed class ThreadResultValue(Func<object?> action, string? name, bool daemon)
{
    private Thread? _thread;
    private object? _result;
    private Exception? _exception;

    public object? Result => _thread is { IsAlive: false } && _exception is null ? _result : null;
    public bool IsAlive => _thread?.IsAlive ?? false;
    public string? Name { get; } = name;
    public bool Daemon { get; } = daemon;

    public void Start()
    {
        if (_thread is not null) throw new VynxException("thread can only be started once");
        _thread = new Thread(() =>
        {
            try { _result = action(); }
            catch (Exception ex) { _exception = ex; }
        }) { IsBackground = Daemon };
        if (!string.IsNullOrWhiteSpace(Name)) _thread.Name = Name;
        _thread.Start();
    }

    public void Join(double? timeoutSeconds = null)
    {
        if (_thread is null) throw new VynxException("thread has not been started");
        if (timeoutSeconds is null) _thread.Join();
        else _thread.Join(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds.Value, 0, int.MaxValue / 1000d)));
    }

    public object? GetMember(string name) => name switch
    {
        "result" => Result,
        "exception" => _exception?.Message,
        "name" => _thread?.Name ?? Name,
        "daemon" => Daemon,
        "group" => null,
        "ident" => _thread?.ManagedThreadId,
        "is_alive" => (BuiltinFunction)new(args => IsAlive),
        "start" => (BuiltinFunction)new(args => { Start(); return null; }),
        "join" => (BuiltinFunction)new(args => { Join(args.Count > 0 ? Convert.ToDouble(args[0], CultureInfo.InvariantCulture) : null); return null; }),
        _ => throw new VynxException($"thread has no member '{name}'")
    };
}
