using System.Runtime.CompilerServices;
using System.Text.Json;
using Dhole.Analytics.Application.Formulas;

namespace Dhole.Analytics.Application.Studio;

/// <summary>Owner-authorized many-to-one lookup, preserving the fact grain.</summary>
public static class StudioJoin
{
    public sealed class Lookup
    {
        private readonly StudioRelationship relationship;
        private readonly Dictionary<Guid,JsonElement> index=new();
        internal Lookup(StudioRelationship relationship,IReadOnlyList<JsonElement> right,string rightIdentity,CancellationToken ct)
        {
            this.relationship=relationship;
            foreach(var row in right)
            {
                ct.ThrowIfCancellationRequested();
                if(!Identity(row,rightIdentity,out var id)||!index.TryAdd(id,row))throw new FormulaException("studio.relationship.cardinality");
            }
        }
        internal bool TryApply(JsonElement row,out JsonElement joined)
        {
            joined=row;
            if(!Identity(row,relationship.ForeignKey,out var id)||!index.TryGetValue(id,out var target))return false;
            var fields=row.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value,StringComparer.Ordinal);
            foreach(var key in relationship.Fields)
                if(target.TryGetProperty(key,out var value))fields.Add(relationship.Prefix+"_"+key,value);
            joined=JsonSerializer.SerializeToElement(fields);
            return true;
        }
    }
    public static Lookup CreateLookup(IReadOnlyList<JsonElement> right,StudioRelationship relationship,string rightIdentity,CancellationToken ct)
        =>new(relationship,right,rightIdentity,ct);

    public static IReadOnlyList<JsonElement> Apply(IReadOnlyList<JsonElement> left,IReadOnlyList<JsonElement> right,
        StudioRelationship relationship,string rightIdentity,CancellationToken ct,bool preserveUnmatched=false,Action<JsonElement>? onUnmatched=null)
    {
        var lookup=CreateLookup(right,relationship,rightIdentity,ct);
        var output=new List<JsonElement>();
        foreach(var row in left)
        {
            ct.ThrowIfCancellationRequested();
            if(lookup.TryApply(row,out var joined))output.Add(joined);
            else{onUnmatched?.Invoke(row);if(preserveUnmatched)output.Add(row);}
        }
        return output;
    }
    /// <summary>Count unmatched base records once even with multiple edges. Never fan out.</summary>
    public static async IAsyncEnumerable<JsonElement> ApplyStreaming(IAsyncEnumerable<JsonElement> source,
        IReadOnlyList<Lookup> lookups,bool preserveUnmatched,Action onUnmatched,[EnumeratorCancellation] CancellationToken ct)
    {
        await foreach(var row in source.WithCancellation(ct))
        {
            ct.ThrowIfCancellationRequested();
            var joined=row;var missed=false;
            foreach(var lookup in lookups)
            {
                if(lookup.TryApply(joined,out var next))joined=next;
                else{missed=true;if(!preserveUnmatched)break;}
            }
            if(missed)onUnmatched();
            if(!missed||preserveUnmatched)yield return joined;
        }
    }
    private static bool Identity(JsonElement row,string key,out Guid id)
    {
        id=Guid.Empty;
        return row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String&&Guid.TryParse(value.GetString(),out id)&&id!=Guid.Empty;
    }
}
