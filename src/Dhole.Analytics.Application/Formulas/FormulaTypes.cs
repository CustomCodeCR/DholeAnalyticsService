namespace Dhole.Analytics.Application.Formulas;

public enum FormulaKind { Null, Number, Boolean, Text, Instant }
public enum FormulaMode { Record, Aggregate }
public sealed record FormulaType(FormulaKind Kind, string? Unit = null)
{
    public static readonly FormulaType Null = new(FormulaKind.Null);
    public static readonly FormulaType Number = new(FormulaKind.Number);
    public static readonly FormulaType Boolean = new(FormulaKind.Boolean);
    public static readonly FormulaType Text = new(FormulaKind.Text);
    public static readonly FormulaType Instant = new(FormulaKind.Instant);
}
public sealed record FormulaLimits(int MaxCharacters = 4096, int MaxNodes = 256,
    int MaxDepth = 32, int MaxRows = 10000, long MaxOperations = 2_000_000);
public sealed class FormulaException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
public sealed class CompiledFormula
{
    private readonly Func<IReadOnlyList<IReadOnlyDictionary<string, object?>>, CancellationToken, object?> evaluator;
    public FormulaMode Mode { get; }
    public FormulaType ResultType { get; }
    public IReadOnlyList<string> Dependencies { get; }

    internal CompiledFormula(FormulaMode mode, FormulaType resultType, IReadOnlyList<string> dependencies,
        Func<IReadOnlyList<IReadOnlyDictionary<string, object?>>, CancellationToken, object?> evaluator)
    {
        Mode = mode; ResultType = resultType; Dependencies = dependencies; this.evaluator = evaluator;
    }
    public object? EvaluateRecord(IReadOnlyDictionary<string, object?> row, CancellationToken ct = default)
    {
        if (Mode != FormulaMode.Record) throw new FormulaException("formula.context");
        return evaluator([row], ct);
    }
    public object? EvaluateAggregate(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, CancellationToken ct = default)
    {
        if (Mode != FormulaMode.Aggregate) throw new FormulaException("formula.context");
        return evaluator(rows, ct);
    }
}
