using System.Text.Json;
using Dhole.Analytics.Application.Formulas;

namespace Dhole.Analytics.Application.Studio;

/// <summary>Many-to-one inner or left relationships. Both input sets must already have owner authorization.
/// Never expand the grain or silently match duplicate identities.</summary>
public static class StudioJoin
{
    public static IReadOnlyList<JsonElement> Apply(IReadOnlyList<JsonElement> left,IReadOnlyList<JsonElement> right,
        StudioRelationship relationship,string rightIdentity,CancellationToken ct,bool preserveUnmatched=false,Action<JsonElement>? onUnmatched=null)
    {
        var index=new Dictionary<Guid,JsonElement>();
        foreach(var row in right)
        {
            ct.ThrowIfCancellationRequested();
            if(!Identity(row,rightIdentity,out var id)||!index.TryAdd(id,row))throw new FormulaException("studio.relationship.cardinality");
        }
        var output=new List<JsonElement>();
        foreach(var row in left)
        {
            ct.ThrowIfCancellationRequested();
            if(!Identity(row,relationship.ForeignKey,out var id)||!index.TryGetValue(id,out var target))
            {
                onUnmatched?.Invoke(row);
                if(preserveUnmatched)output.Add(row);
                continue;
            }
            var fields=row.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value,StringComparer.Ordinal);
            foreach(var key in relationship.Fields)
                if(target.TryGetProperty(key,out var value))fields.Add(relationship.Prefix+"_"+key,value);
            output.Add(JsonSerializer.SerializeToElement(fields));
        }
        return output;
    }
    private static bool Identity(JsonElement row,string key,out Guid id)
    {
        id=Guid.Empty;
        return row.TryGetProperty(key,out var value)&&value.ValueKind==JsonValueKind.String&&Guid.TryParse(value.GetString(),out id)&&id!=Guid.Empty;
    }
}
