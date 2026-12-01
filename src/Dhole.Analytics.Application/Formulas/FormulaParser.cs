using System.Globalization;
using System.Text;

namespace Dhole.Analytics.Application.Formulas;

internal abstract record Expr;
internal sealed record LiteralExpr(object? Value, FormulaType Type) : Expr;
internal sealed record FieldExpr(string Key) : Expr;
internal sealed record UnaryExpr(string Operator, Expr Operand) : Expr;
internal sealed record BinaryExpr(string Operator, Expr Left, Expr Right) : Expr;
internal sealed record CallExpr(string Name, IReadOnlyList<Expr> Arguments) : Expr;

internal sealed class FormulaParser(string source, FormulaLimits limits)
{
    private enum TokenKind { End, Number, String, Identifier, Operator, Open, Close, Comma }
    private readonly record struct Token(TokenKind Kind, string Text);
    private int position, nodes;
    private Token current;
    private static bool IsStart(char c) => char.IsAsciiLetter(c) || c == '_';
    private static bool IsPart(char c) => IsStart(c) || char.IsAsciiDigit(c) || c == '.';
    private static FormulaException Syntax() => new("formula.syntax");

    private Token Read()
    {
        while (position < source.Length && char.IsWhiteSpace(source[position])) position++;
        if (position == source.Length) return new(TokenKind.End, "");
        var start = position;
        var c = source[position++];
        if (char.IsAsciiDigit(c) || c == '.' && position < source.Length && char.IsAsciiDigit(source[position]))
        {
            while (position < source.Length && (char.IsAsciiDigit(source[position]) || source[position] == '.')) position++;
            return new(TokenKind.Number, source[start..position]);
        }
        if (IsStart(c))
        {
            while (position < source.Length && IsPart(source[position])) position++;
            var text = source[start..position];
            return text.ToUpperInvariant() is "AND" or "OR" or "NOT"
                ? new(TokenKind.Operator, text.ToUpperInvariant()) : new(TokenKind.Identifier, text);
        }
        if (c == '\'')
        {
            var text = new StringBuilder();
            while (position < source.Length)
            {
                var next = source[position++];
                if (next != '\'') { text.Append(next); continue; }
                if (position < source.Length && source[position] == '\'') { position++; text.Append('\''); continue; }
                return new(TokenKind.String, text.ToString());
            }
            throw Syntax();
        }
        if (c == '(') return new(TokenKind.Open, "(");
        if (c == ')') return new(TokenKind.Close, ")");
        if (c == ',') return new(TokenKind.Comma, ",");
        if ("+-*/=<>!".Contains(c))
        {
            if (position < source.Length && ((c is '<' or '>' or '!') && source[position] == '=' ||
                c == '<' && source[position] == '>')) position++;
            return new(TokenKind.Operator, source[start..position]);
        }
        throw Syntax();
    }
    private Token Take() { var old = current; current = Read(); return old; }
    private T Node<T>(T node) where T : Expr
    {
        if (++nodes > limits.MaxNodes) throw new FormulaException("formula.complexity");
        return node;
    }
    private void CheckDepth(int depth)
    {
        if (depth > limits.MaxDepth) throw new FormulaException("formula.complexity");
    }
    private static int Precedence(string op) => op switch
    {
        "OR" => 1, "AND" => 2, "=" or "!=" or "<>" or "<" or "<=" or ">" or ">=" => 3,
        "+" or "-" => 4, "*" or "/" => 5, _ => 0
    };
    public Expr Parse()
    {
        current = Read();
        var expr = Expression(1, 1);
        if (current.Kind != TokenKind.End) throw Syntax();
        return expr;
    }
    private Expr Expression(int min, int depth)
    {
        CheckDepth(depth);
        var left = Prefix(depth);
        while (current.Kind == TokenKind.Operator && Precedence(current.Text) >= min)
        {
            var op = Take().Text;
            var right = Expression(Precedence(op) + 1, depth + 1);
            left = Node(new BinaryExpr(op, left, right));
        }
        return left;
    }
    private Expr Prefix(int depth)
    {
        CheckDepth(depth);
        if (current.Kind == TokenKind.Operator && current.Text is "+" or "-" or "NOT")
        {
            var op = Take().Text;
            // NOT binds to a comparison, but not to AND/OR.
            return Node(new UnaryExpr(op, Expression(op == "NOT" ? 3 : 6, depth + 1)));
        }
        var token = Take();
        if (token.Kind == TokenKind.Open)
        {
            var value = Expression(1, depth + 1);
            if (Take().Kind != TokenKind.Close) throw Syntax();
            return value;
        }
        if (token.Kind == TokenKind.Number)
        {
            if (!decimal.TryParse(token.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                throw new FormulaException("formula.number");
            return Node(new LiteralExpr(number, FormulaType.Number));
        }
        if (token.Kind == TokenKind.String) return Node(new LiteralExpr(token.Text, FormulaType.Text));
        if (token.Kind != TokenKind.Identifier) throw Syntax();
        var name = token.Text.ToUpperInvariant();
        if (current.Kind != TokenKind.Open)
        {
            return name switch
            {
                "NULL" => Node(new LiteralExpr(null, FormulaType.Null)),
                "TRUE" => Node(new LiteralExpr(true, FormulaType.Boolean)),
                "FALSE" => Node(new LiteralExpr(false, FormulaType.Boolean)),
                _ => Node(new FieldExpr(token.Text))
            };
        }
        Take();
        var args = new List<Expr>();
        if (current.Kind != TokenKind.Close)
        {
            while (true)
            {
                args.Add(Expression(1, depth + 1));
                if (current.Kind != TokenKind.Comma) break;
                Take();
            }
        }
        if (Take().Kind != TokenKind.Close) throw Syntax();
        return Node(new CallExpr(name, args));
    }
}
