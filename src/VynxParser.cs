using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vynx;

internal abstract record VynxStatement;
internal sealed record BlockStatement(IReadOnlyList<VynxStatement> Body) : VynxStatement;
internal sealed record LetStatement(string Name, VynxExpression Value, bool IsSet) : VynxStatement;
internal sealed record SayStatement(VynxExpression Value) : VynxStatement;
internal sealed record AskStatement(string Name, VynxExpression Prompt, string? Type) : VynxStatement;
internal sealed record UseStatement(string Module) : VynxStatement;
internal sealed record RepeatStatement(VynxExpression Count, IReadOnlyList<VynxStatement> Body) : VynxStatement;
internal sealed record IfStatement(VynxExpression Condition, IReadOnlyList<VynxStatement> Then, IReadOnlyList<VynxStatement> Else) : VynxStatement;
internal sealed record FunctionStatement(string Kind, string Name, IReadOnlyList<string> Parameters, IReadOnlyList<VynxStatement> Body) : VynxStatement;
internal sealed record ReturnStatement(VynxExpression? Value) : VynxStatement;
internal sealed record ExpressionStatement(VynxExpression Value) : VynxStatement;

internal abstract record VynxExpression;
internal sealed record LiteralExpression(object? Value) : VynxExpression;
internal sealed record NameExpression(string Name) : VynxExpression;
internal sealed record UnaryExpression(string Operator, VynxExpression Value) : VynxExpression;
internal sealed record BinaryExpression(VynxExpression Left, string Operator, VynxExpression Right) : VynxExpression;
internal sealed record CallExpression(VynxExpression Target, IReadOnlyList<VynxExpression> Arguments) : VynxExpression;
internal sealed record MemberExpression(VynxExpression Target, string Name) : VynxExpression;
internal sealed record IndexExpression(VynxExpression Target, VynxExpression Index) : VynxExpression;
internal sealed record ListExpression(IReadOnlyList<VynxExpression> Items) : VynxExpression;

internal sealed class VynxParser
{
    private sealed record Line(int Number, int Indent, string Text);
    private readonly string _file;
    private readonly List<Line> _lines = [];
    private int _index;

    public VynxParser(string source, string file)
    {
        _file = file;
        var rawLines = source.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < rawLines.Length; i++)
        {
            var raw = StripComment(rawLines[i]);
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var indent = 0;
            foreach (var ch in raw)
            {
                if (ch == ' ') indent++;
                else if (ch == '\t') indent += 4;
                else break;
            }
            _lines.Add(new Line(i + 1, indent, raw.Trim()));
        }
    }

    public IReadOnlyList<VynxStatement> Parse()
    {
        if (_lines.Count == 0) return [];
        if (_lines[0].Indent != 0) Error(_lines[0], "the first statement cannot be indented");
        var body = ParseBlock(0);
        if (_index < _lines.Count) Error(_lines[_index], "unexpected indentation");
        return body;
    }

    private List<VynxStatement> ParseBlock(int indent)
    {
        var body = new List<VynxStatement>();
        while (_index < _lines.Count)
        {
            var line = _lines[_index];
            if (line.Indent < indent || (line.Indent == indent && line.Text == "else:")) break;
            if (line.Indent > indent) Error(line, "unexpected indentation");
            _index++;
            body.Add(ParseStatement(line, indent));
        }
        return body;
    }

    private VynxStatement ParseStatement(Line line, int indent)
    {
        var text = line.Text;
        var repeat = Regex.Match(text, @"^repeat\s+(.+?)\s+times\s*:$");
        if (repeat.Success)
            return new RepeatStatement(Expression(repeat.Groups[1].Value, line), ParseChildBlock(line));

        var function = Regex.Match(text, @"^(func|agent|tool)\s+([A-Za-z_]\w*)\s*\((.*?)\)\s*:$");
        if (function.Success)
        {
            var parameters = function.Groups[3].Value.Trim().Length == 0
                ? []
                : function.Groups[3].Value.Split(',').Select(x => x.Trim()).ToArray();
            if (parameters.Any(x => !Regex.IsMatch(x, @"^[A-Za-z_]\w*$"))) Error(line, "invalid parameter name");
            if (parameters.Distinct(StringComparer.Ordinal).Count() != parameters.Length) Error(line, "duplicate parameter name");
            return new FunctionStatement(function.Groups[1].Value, function.Groups[2].Value, parameters, ParseChildBlock(line));
        }

        if (text.StartsWith("if ", StringComparison.Ordinal) && text.EndsWith(':'))
        {
            var condition = Expression(text[3..^1], line);
            var thenBody = ParseChildBlock(line);
            List<VynxStatement> elseBody = [];
            if (_index < _lines.Count && _lines[_index].Indent == indent && _lines[_index].Text == "else:")
            {
                var elseLine = _lines[_index++];
                elseBody = ParseChildBlock(elseLine);
            }
            return new IfStatement(condition, thenBody, elseBody);
        }

        if (text.StartsWith("let ", StringComparison.Ordinal) || text.StartsWith("set ", StringComparison.Ordinal))
        {
            var assignment = Regex.Match(text, @"^(?:let|set)\s+([A-Za-z_]\w*)\s*=\s*(.+)$");
            if (!assignment.Success) Error(line, "expected 'let name = value'");
            return new LetStatement(assignment.Groups[1].Value, Expression(assignment.Groups[2].Value, line), text.StartsWith("set ", StringComparison.Ordinal));
        }

        if (text.StartsWith("say ", StringComparison.Ordinal))
            return new SayStatement(Expression(text[4..], line));

        if (text.StartsWith("ask ", StringComparison.Ordinal))
        {
            var ask = Regex.Match(text, @"^ask\s+([A-Za-z_]\w*)\s*=\s*(.+?)(?:\s+as\s+(number|int|integer|float|text|string))?$");
            if (!ask.Success) Error(line, "expected 'ask name = prompt [as type]'");
            var type = ask.Groups[3].Success ? ask.Groups[3].Value : null;
            return new AskStatement(ask.Groups[1].Value, Expression(ask.Groups[2].Value, line), type);
        }

        if (text.StartsWith("use ", StringComparison.Ordinal))
        {
            var module = text[4..].Trim();
            if (!Regex.IsMatch(module, @"^[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*$")) Error(line, "invalid module name");
            return new UseStatement(module);
        }

        if (text == "return") return new ReturnStatement(null);
        if (text.StartsWith("return ", StringComparison.Ordinal)) return new ReturnStatement(Expression(text[7..], line));
        if (text.EndsWith(':')) Error(line, "unknown block statement");
        return new ExpressionStatement(Expression(text, line));
    }

    private List<VynxStatement> ParseChildBlock(Line parent)
    {
        if (_index >= _lines.Count || _lines[_index].Indent <= parent.Indent)
            Error(parent, "expected an indented block after ':'");
        return ParseBlock(_lines[_index].Indent);
    }

    private VynxExpression Expression(string text, Line line)
    {
        try { return new ExpressionParser(text).Parse(); }
        catch (VynxException ex) { Error(line, ex.Message); throw; }
    }

    private void Error(Line line, string message) => throw new VynxException($"{_file}:{line.Number}: {message}");

    private static string StripComment(string value)
    {
        char quote = '\0';
        var escaped = false;
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (escaped) { escaped = false; continue; }
            if (ch == '\\' && quote != '\0') { escaped = true; continue; }
            if (quote != '\0') { if (ch == quote) quote = '\0'; continue; }
            if (ch is '\'' or '"') { quote = ch; continue; }
            if (ch == '#') return value[..i];
        }
        return value;
    }
}

internal enum ExprTokenKind { End, Identifier, Number, String, Operator, LeftParen, RightParen, LeftBracket, RightBracket, Comma, Dot }
internal sealed record ExprToken(ExprTokenKind Kind, string Text, int Position);

internal sealed class ExpressionParser
{
    private readonly List<ExprToken> _tokens;
    private int _index;

    public ExpressionParser(string source) => _tokens = Tokenize(source);

    public VynxExpression Parse()
    {
        var value = ParseExpression(0);
        if (Current.Kind != ExprTokenKind.End) throw new VynxException($"unexpected token '{Current.Text}' in expression");
        return value;
    }

    private VynxExpression ParseExpression(int minimumBindingPower)
    {
        VynxExpression left;
        var token = Take();
        switch (token.Kind)
        {
            case ExprTokenKind.Number:
                left = new LiteralExpression(double.Parse(token.Text, CultureInfo.InvariantCulture));
                break;
            case ExprTokenKind.String:
                left = new LiteralExpression(token.Text);
                break;
            case ExprTokenKind.Identifier:
                left = token.Text switch
                {
                    "true" => new LiteralExpression(true),
                    "false" => new LiteralExpression(false),
                    "null" => new LiteralExpression(null),
                    "not" => new UnaryExpression("not", ParseExpression(7)),
                    _ => new NameExpression(token.Text)
                };
                break;
            case ExprTokenKind.Operator when token.Text is "-" or "+":
                left = new UnaryExpression(token.Text, ParseExpression(7));
                break;
            case ExprTokenKind.LeftParen:
                left = ParseExpression(0);
                Expect(ExprTokenKind.RightParen, ")");
                break;
            case ExprTokenKind.LeftBracket:
                left = ParseList();
                break;
            default:
                throw new VynxException($"expected a value at column {token.Position + 1}");
        }

        while (true)
        {
            if (Current.Kind == ExprTokenKind.LeftParen && 9 >= minimumBindingPower)
            {
                Take();
                var args = new List<VynxExpression>();
                if (Current.Kind != ExprTokenKind.RightParen)
                {
                    do
                    {
                        args.Add(ParseExpression(0));
                        if (Current.Kind != ExprTokenKind.Comma) break;
                        Take();
                    } while (Current.Kind != ExprTokenKind.RightParen);
                }
                Expect(ExprTokenKind.RightParen, ")");
                left = new CallExpression(left, args);
                continue;
            }
            if (Current.Kind == ExprTokenKind.Dot && 9 >= minimumBindingPower)
            {
                Take();
                var member = Expect(ExprTokenKind.Identifier, "member name");
                left = new MemberExpression(left, member.Text);
                continue;
            }
            if (Current.Kind == ExprTokenKind.LeftBracket && 9 >= minimumBindingPower)
            {
                Take();
                var index = ParseExpression(0);
                Expect(ExprTokenKind.RightBracket, "]");
                left = new IndexExpression(left, index);
                continue;
            }

            var op = Current.Text;
            var bindingPower = BindingPower(op, Current);
            if (bindingPower < minimumBindingPower) break;
            Take();
            var right = ParseExpression(bindingPower + (op == "**" ? 0 : 1));
            left = new BinaryExpression(left, op, right);
        }
        return left;
    }

    private VynxExpression ParseList()
    {
        var items = new List<VynxExpression>();
        if (Current.Kind != ExprTokenKind.RightBracket)
        {
            do
            {
                items.Add(ParseExpression(0));
                if (Current.Kind != ExprTokenKind.Comma) break;
                Take();
            } while (Current.Kind != ExprTokenKind.RightBracket);
        }
        Expect(ExprTokenKind.RightBracket, "]");
        return new ListExpression(items);
    }

    private static int BindingPower(string op, ExprToken token)
    {
        if (token.Kind == ExprTokenKind.Identifier && (op is "or" or "and")) return op == "or" ? 1 : 2;
        return op switch
        {
            "==" or "!=" or "<" or "<=" or ">" or ">=" => 3,
            "+" or "-" => 4,
            "*" or "/" or "//" or "%" => 5,
            "**" => 6,
            _ => -1
        };
    }

    private ExprToken Current => _tokens[_index];
    private ExprToken Take() => _tokens[_index++];
    private ExprToken Expect(ExprTokenKind kind, string label)
    {
        if (Current.Kind != kind) throw new VynxException($"expected '{label}' at column {Current.Position + 1}");
        return Take();
    }

    private static List<ExprToken> Tokenize(string source)
    {
        var tokens = new List<ExprToken>();
        for (var i = 0; i < source.Length;)
        {
            var ch = source[i];
            if (char.IsWhiteSpace(ch)) { i++; continue; }
            var start = i;
            if (char.IsLetter(ch) || ch == '_')
            {
                i++;
                while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) i++;
                tokens.Add(new ExprToken(ExprTokenKind.Identifier, source[start..i], start));
                continue;
            }
            if (char.IsDigit(ch))
            {
                i++;
                while (i < source.Length && (char.IsDigit(source[i]) || source[i] == '.')) i++;
                tokens.Add(new ExprToken(ExprTokenKind.Number, source[start..i], start));
                continue;
            }
            if (ch is '\'' or '"')
            {
                var quote = ch;
                var value = new StringBuilder();
                i++;
                var closed = false;
                while (i < source.Length)
                {
                    ch = source[i++];
                    if (ch == quote) { closed = true; break; }
                    if (ch == '\\' && i < source.Length)
                    {
                        var escaped = source[i++];
                        value.Append(escaped switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => escaped });
                    }
                    else value.Append(ch);
                }
                if (!closed) throw new VynxException($"unclosed string at column {start + 1}");
                tokens.Add(new ExprToken(ExprTokenKind.String, value.ToString(), start));
                continue;
            }
            if (i + 1 < source.Length)
            {
                var pair = source.Substring(i, 2);
                if (pair is "==" or "!=" or "<=" or ">=" or "//" or "**")
                {
                    tokens.Add(new ExprToken(ExprTokenKind.Operator, pair, i));
                    i += 2;
                    continue;
                }
            }
            var kind = ch switch
            {
                '(' => ExprTokenKind.LeftParen,
                ')' => ExprTokenKind.RightParen,
                '[' => ExprTokenKind.LeftBracket,
                ']' => ExprTokenKind.RightBracket,
                ',' => ExprTokenKind.Comma,
                '.' => ExprTokenKind.Dot,
                '+' or '-' or '*' or '/' or '%' or '<' or '>' => ExprTokenKind.Operator,
                _ => throw new VynxException($"unexpected character '{ch}' at column {i + 1}")
            };
            tokens.Add(new ExprToken(kind, ch.ToString(), i));
            i++;
        }
        tokens.Add(new ExprToken(ExprTokenKind.End, "", source.Length));
        return tokens;
    }
}
