using System.Globalization;

namespace Dhole.Analytics.Application.Formulas;

// Pure interpreter. No SQL, C#, JavaScript, reflection or external calls from user formulas.
public static class FormulaEngine
{
    private sealed class Budget(FormulaLimits limits, CancellationToken ct)
    {
        private long operations;
        public void Tick()
        {
            ct.ThrowIfCancellationRequested();
            if (++operations > limits.MaxOperations) throw new FormulaException("formula.budget");
        }
    }
    private sealed record Frame(IReadOnlyDictionary<string, object?>? Row,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows, Budget Budget);
    private sealed record Bound(FormulaType Type, Func<Frame, object?> Evaluate, bool ZeroLiteral = false);
    private static readonly HashSet<string> Aggregates = new(StringComparer.Ordinal)
    { "SUM", "AVG", "COUNT", "COUNT_DISTINCT", "COUNT_IF", "SUM_IF", "AVG_IF", "MIN_IF", "MAX_IF", "MIN", "MAX", "MEDIAN", "PERCENTILE" };

    public static CompiledFormula Compile(string expression, IReadOnlyDictionary<string, FormulaType> authorizedFields,
        FormulaMode mode, FormulaLimits? configuredLimits = null)
    {
        var limits = configuredLimits ?? new FormulaLimits();
        if (!Enum.IsDefined(mode) || limits.MaxCharacters < 1 || limits.MaxNodes < 1 ||
            limits.MaxDepth < 1 || limits.MaxRows < 1 || limits.MaxOperations < 1)
            throw new FormulaException("formula.limits");
        if (string.IsNullOrWhiteSpace(expression) || expression.Length > limits.MaxCharacters)
            throw new FormulaException("formula.length");
        return CompileAst(new FormulaParser(expression, limits).Parse(), authorizedFields, mode, limits);
    }

    // Used only by trusted in-process planners after parsing and validating the original expression.
    internal static CompiledFormula CompileAst(Expr expr, IReadOnlyDictionary<string, FormulaType> authorizedFields,
        FormulaMode mode, FormulaLimits limits)
    {
        // Exact field keys only. Never rely on a caller dictionary's permissive comparer.
        var fields = new Dictionary<string, FormulaType>(authorizedFields, StringComparer.Ordinal);
        var dependencies = new HashSet<string>(StringComparer.Ordinal);

        static Bound Wrap(FormulaType type, Func<Frame, object?> eval, bool zero = false) =>
            new(type, frame => { frame.Budget.Tick(); return eval(frame); }, zero);
        static void Require(Bound value, FormulaKind kind)
        {
            if (value.Type.Kind != kind && value.Type.Kind != FormulaKind.Null)
                throw new FormulaException("formula.type");
        }
        static FormulaType Merge(Bound a, Bound b)
        {
            if (a.Type.Kind == FormulaKind.Null) return b.Type;
            if (b.Type.Kind == FormulaKind.Null) return a.Type;
            if (a.Type == b.Type) return a.Type;
            if (a.Type.Kind == FormulaKind.Number && b.Type.Kind == FormulaKind.Number)
            {
                if (a.ZeroLiteral && a.Type.Unit is null) return b.Type;
                if (b.ZeroLiteral && b.Type.Unit is null) return a.Type;
                throw new FormulaException("formula.unit");
            }
            throw new FormulaException("formula.type");
        }
        static FormulaType Product(Bound a, Bound b, bool divide)
        {
            Require(a, FormulaKind.Number); Require(b, FormulaKind.Number);
            var x = a.Type.Unit; var y = b.Type.Unit;
            if (divide && y is not null)
            {
                if (x == y) return FormulaType.Number;
                throw new FormulaException("formula.unit");
            }
            if (!divide && x is not null && y is not null) throw new FormulaException("formula.unit");
            return new(FormulaKind.Number, x ?? y);
        }
        static object? FieldValue(FormulaType type, object? value)
        {
            if (value is null) return null;
            return type.Kind switch
            {
                FormulaKind.Number when value is decimal d => d,
                FormulaKind.Number when value is int i => (decimal)i,
                FormulaKind.Number when value is long n => (decimal)n,
                FormulaKind.Boolean when value is bool b => b,
                FormulaKind.Text when value is string s => s,
                FormulaKind.Instant when value is DateTimeOffset dt => dt.ToUniversalTime(),
                FormulaKind.Instant when value is DateTime utc && utc.Kind == DateTimeKind.Utc => new DateTimeOffset(utc),
                _ => throw new FormulaException("formula.field.type")
            };
        }
        static decimal? Number(object? value) => value is null ? null : (decimal)value;
        static bool? Boolean(object? value) => value is null ? null : (bool)value;
        static int Compare(object a, object b) => a switch
        {
            decimal number => number.CompareTo((decimal)b),
            string text => StringComparer.Ordinal.Compare(text, (string)b),
            bool boolean => boolean.CompareTo((bool)b),
            DateTimeOffset instant => instant.CompareTo((DateTimeOffset)b),
            _ => throw new FormulaException("formula.type")
        };
        static void Arity(IReadOnlyList<Bound> args, int min, int max)
        {
            if (args.Count < min || args.Count > max) throw new FormulaException("formula.arity");
        }
        static object? Divide(Bound a, Bound b, Frame frame, bool safe)
        {
            var x = Number(a.Evaluate(frame)); var y = Number(b.Evaluate(frame));
            if (x is null || y is null) return null;
            if (y == 0m)
            {
                if (safe) return null;
                throw new FormulaException("formula.divide-by-zero");
            }
            return x.Value / y.Value;
        }

        Bound Bind(Expr node, FormulaMode context, int depth)
        {
            if (depth > limits.MaxDepth) throw new FormulaException("formula.complexity");
            switch (node)
            {
                case LiteralExpr literal:
                    return Wrap(literal.Type, _ => literal.Value, literal.Value is decimal zero && zero == 0);
                case FieldExpr field:
                    if (context != FormulaMode.Record) throw new FormulaException("formula.aggregate.field");
                    if (!fields.TryGetValue(field.Key, out var type) || type is null ||
                        !Enum.IsDefined(type.Kind) || type.Kind == FormulaKind.Null ||
                        (type.Kind != FormulaKind.Number && type.Unit is not null))
                        throw new FormulaException("formula.field.forbidden");
                    dependencies.Add(field.Key);
                    return Wrap(type, frame => frame.Row is not null && frame.Row.TryGetValue(field.Key, out var value)
                        ? FieldValue(type, value) : throw new FormulaException("formula.field.missing"));
                case UnaryExpr unary:
                {
                    var operand = Bind(unary.Operand, context, depth + 1);
                    if (unary.Operator == "NOT")
                    {
                        Require(operand, FormulaKind.Boolean);
                        return Wrap(FormulaType.Boolean, f => Boolean(operand.Evaluate(f)) is { } b ? !b : null);
                    }
                    Require(operand, FormulaKind.Number);
                    return Wrap(new(FormulaKind.Number, operand.Type.Unit),
                        f => Number(operand.Evaluate(f)) is { } n ? unary.Operator == "-" ? -n : n : null, operand.ZeroLiteral);
                }
                case BinaryExpr binary:
                {
                    var a = Bind(binary.Left, context, depth + 1); var b = Bind(binary.Right, context, depth + 1);
                    var op = binary.Operator;
                    if (op is "AND" or "OR")
                    {
                        Require(a, FormulaKind.Boolean); Require(b, FormulaKind.Boolean);
                        return Wrap(FormulaType.Boolean, f =>
                        {
                            var x = Boolean(a.Evaluate(f));
                            if (op == "AND" && x == false || op == "OR" && x == true) return x;
                            var y = Boolean(b.Evaluate(f));
                            if (op == "AND" && y == false) return false;
                            if (op == "OR" && y == true) return true;
                            return x is null || y is null ? null : x;
                        });
                    }
                    if (op is "+" or "-" or "*" or "/")
                    {
                        Require(a, FormulaKind.Number); Require(b, FormulaKind.Number);
                        var output = op is "+" or "-" ? Merge(a, b) : Product(a, b, op == "/");
                        if (output.Kind == FormulaKind.Null) output = FormulaType.Number;
                        return Wrap(output, f =>
                        {
                            if (op == "/") return Divide(a, b, f, false);
                            var x = Number(a.Evaluate(f)); var y = Number(b.Evaluate(f));
                            return x is null || y is null ? null : op switch
                            { "+" => x.Value + y.Value, "-" => x.Value - y.Value, _ => x.Value * y.Value };
                        });
                    }
                    var comparable = Merge(a, b);
                    if (comparable.Kind == FormulaKind.Boolean && op is not ("=" or "!=" or "<>"))
                        throw new FormulaException("formula.type");
                    return Wrap(FormulaType.Boolean, f =>
                    {
                        var x = a.Evaluate(f); var y = b.Evaluate(f);
                        if (x is null || y is null) return null;
                        var c = Compare(x, y);
                        return op switch
                        {
                            "=" => c == 0, "!=" or "<>" => c != 0, "<" => c < 0,
                            "<=" => c <= 0, ">" => c > 0, ">=" => c >= 0,
                            _ => throw new FormulaException("formula.operator")
                        };
                    });
                }
                case CallExpr call:
                {
                    if (Aggregates.Contains(call.Name))
                    {
                        if (context != FormulaMode.Aggregate) throw new FormulaException("formula.aggregate.context");
                        var args = call.Arguments.Select(x => Bind(x, FormulaMode.Record, depth + 1)).ToArray();
                        if (call.Name == "COUNT") Arity(args, 0, 1);
                        else if (call.Name is "PERCENTILE" or "SUM_IF" or "AVG_IF" or "MIN_IF" or "MAX_IF") Arity(args, 2, 2);
                        else Arity(args, 1, 1);
                        if (call.Name == "COUNT_IF") Require(args[0], FormulaKind.Boolean);
                        if (call.Name is "SUM_IF" or "AVG_IF" or "MIN_IF" or "MAX_IF") Require(args[1], FormulaKind.Boolean);
                        if (call.Name is "SUM" or "SUM_IF" or "AVG" or "AVG_IF" or "MIN" or "MIN_IF" or "MAX" or "MAX_IF" or "MEDIAN" or "PERCENTILE") Require(args[0], FormulaKind.Number);
                        decimal fraction = 0.5m;
                        if (call.Name == "PERCENTILE")
                        {
                            if (call.Arguments[1] is not LiteralExpr { Value: decimal p } || p < 0 || p > 1)
                                throw new FormulaException("formula.percentile");
                            fraction = p;
                        }
                        var resultType = call.Name is "COUNT" or "COUNT_DISTINCT" or "COUNT_IF"
                            ? FormulaType.Number : new(FormulaKind.Number, args[0].Type.Unit);
                        return Wrap(resultType, f =>
                        {
                            if (call.Name == "COUNT" && args.Length == 0) return (decimal)f.Rows.Count;
                            var values = new List<object>();
                            foreach (var row in f.Rows)
                            {
                                f.Budget.Tick();
                                if((call.Name is "SUM_IF" or "AVG_IF" or "MIN_IF" or "MAX_IF")&&args[1].Evaluate(new(row, [], f.Budget)) is not true)continue;
                                var value = args[0].Evaluate(new(row, [], f.Budget));
                                if (value is not null) values.Add(value);
                            }
                            if (call.Name == "COUNT") return (decimal)values.Count;
                            if (call.Name == "COUNT_DISTINCT") return (decimal)values.Distinct().Count();
                            if (call.Name == "COUNT_IF") return (decimal)values.Count(x => x is true);
                            if (values.Count == 0) return null;
                            var numbers = values.Cast<decimal>().ToArray();
                            if (call.Name is "SUM" or "SUM_IF") return numbers.Sum();
                            if (call.Name is "AVG" or "AVG_IF") return numbers.Average();
                            if (call.Name is "MIN" or "MIN_IF") return numbers.Min();
                            if (call.Name is "MAX" or "MAX_IF") return numbers.Max();
                            Array.Sort(numbers);
                            var rank = fraction * (numbers.Length - 1);
                            var low = (int)decimal.Floor(rank); var high = (int)decimal.Ceiling(rank);
                            return numbers[low] + (numbers[high] - numbers[low]) * (rank - low);
                        });
                    }
                    var operands = call.Arguments.Select(x => Bind(x, context, depth + 1)).ToArray();
                    switch (call.Name)
                    {
                        case "IF":
                            Arity(operands, 3, 3); Require(operands[0], FormulaKind.Boolean);
                            return Wrap(Merge(operands[1], operands[2]), f => Boolean(operands[0].Evaluate(f)) switch
                            { true => operands[1].Evaluate(f), false => operands[2].Evaluate(f), _ => null });
                        case "COALESCE":
                        {
                            Arity(operands, 2, limits.MaxNodes);
                            var common = operands.Aggregate((a, b) => new Bound(Merge(a, b), _ => null));
                            return Wrap(common.Type, f =>
                            {
                                foreach (var arg in operands) if (arg.Evaluate(f) is { } value) return value;
                                return null;
                            });
                        }
                        case "SAFE_DIVIDE":
                            Arity(operands, 2, 2);
                            return Wrap(Product(operands[0], operands[1], true), f => Divide(operands[0], operands[1], f, true));
                        case "ABS":
                            Arity(operands, 1, 1); Require(operands[0], FormulaKind.Number);
                            return Wrap(new(FormulaKind.Number, operands[0].Type.Unit),
                                f => Number(operands[0].Evaluate(f)) is { } n ? Math.Abs(n) : null);
                        case "ROUND":
                            Arity(operands, 2, 2); Require(operands[0], FormulaKind.Number);
                            if (call.Arguments[1] is not LiteralExpr { Value: decimal digits } || digits < 0 || digits > 28 || digits != decimal.Truncate(digits))
                                throw new FormulaException("formula.round.precision");
                            return Wrap(new(FormulaKind.Number, operands[0].Type.Unit),
                                f => Number(operands[0].Evaluate(f)) is { } n ? decimal.Round(n, (int)digits, MidpointRounding.AwayFromZero) : null);
                        case "QUANTITY":
                        {
                            Arity(operands, 2, 2);
                            // Explicit unit annotation of a numeric literal, never a cast of field values.
                            if (call.Arguments[0] is not LiteralExpr { Value: decimal } &&
                                call.Arguments[0] is not UnaryExpr { Operator: "+" or "-", Operand: LiteralExpr { Value: decimal } })
                                throw new FormulaException("formula.quantity.literal");
                            if (call.Arguments[1] is not LiteralExpr { Value: string quantityUnit } ||
                                string.IsNullOrWhiteSpace(quantityUnit) || quantityUnit.Length > 32 ||
                                !fields.Values.Any(t => t.Kind == FormulaKind.Number && t.Unit == quantityUnit) &&
                                quantityUnit is not ("minutes" or "hours" or "days"))
                                throw new FormulaException("formula.unit");
                            return Wrap(new(FormulaKind.Number, quantityUnit), f => operands[0].Evaluate(f));
                        }
                        case "DATE":
                        {
                            Arity(operands, 1, 1);
                            if (call.Arguments[0] is not LiteralExpr { Value: string dateText } ||
                                !DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                                date == DateOnly.MaxValue)
                                throw new FormulaException("formula.date.literal");
                            var midnight = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-6)).ToUniversalTime();
                            return Wrap(FormulaType.Instant, _ => midnight);
                        }
                        case "LOCAL_DATE":
                        {
                            Arity(operands, 1, 1); Require(operands[0], FormulaKind.Instant);
                            return Wrap(FormulaType.Instant, f => operands[0].Evaluate(f) is DateTimeOffset instant
                                ? new DateTimeOffset(instant.ToOffset(TimeSpan.FromHours(-6)).Date, TimeSpan.FromHours(-6)).ToUniversalTime()
                                : null);
                        }
                        case "DATEDIFF":
                        {
                            Arity(operands, 3, 3); Require(operands[0], FormulaKind.Instant); Require(operands[1], FormulaKind.Instant);
                            if (call.Arguments[2] is not LiteralExpr { Value: string unit } || unit is not ("minutes" or "hours" or "days"))
                                throw new FormulaException("formula.date.unit");
                            var divisor = unit switch { "minutes" => TimeSpan.TicksPerMinute, "hours" => TimeSpan.TicksPerHour, _ => TimeSpan.TicksPerDay };
                            return Wrap(new(FormulaKind.Number, unit), f =>
                                operands[0].Evaluate(f) is DateTimeOffset start && operands[1].Evaluate(f) is DateTimeOffset end
                                    ? (decimal)(end - start).Ticks / divisor : null);
                        }
                        default: throw new FormulaException("formula.function.unsupported");
                    }
                }
                default: throw new FormulaException("formula.syntax");
            }
        }

        var root = Bind(expr, mode, 1);
        return new(mode, root.Type, Array.AsReadOnly(dependencies.OrderBy(x => x, StringComparer.Ordinal).ToArray()), (rows, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            if (rows is null || rows.Count > limits.MaxRows || mode == FormulaMode.Record && rows.Count != 1)
                throw new FormulaException("formula.row-limit");
            try { return root.Evaluate(new(mode == FormulaMode.Record ? rows[0] : null, rows, new Budget(limits, ct))); }
            catch (OverflowException) { throw new FormulaException("formula.overflow"); }
        });
    }
}
