namespace Dhole.Analytics.Application;
public static class AnalyticsAuthorization {
 public static bool HasScope(System.Security.Claims.ClaimsPrincipal user, string scope) => user.Identity?.IsAuthenticated == true && user.Claims.Where(c => c.Type is "scope" or "scp" or "scopes").SelectMany(c => c.Value.Split(new[]{' ', ',', ';'}, StringSplitOptions.RemoveEmptyEntries)).Contains(scope, StringComparer.Ordinal);
}
