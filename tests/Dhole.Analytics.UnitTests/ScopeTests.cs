using System.Security.Claims;
using Dhole.Analytics.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;
[TestClass] public class ScopeTests {
[TestMethod] public void AnonymousCannotRead()=>Assert.IsFalse(AnalyticsAuthorization.HasScope(new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim("scope","analytics.dashboard.view")})),"analytics.dashboard.view"));
[TestMethod] public void UnrelatedScopeDenied()=>Assert.IsFalse(AnalyticsAuthorization.HasScope(new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim("scope","pricing.view")},"jwt")),"analytics.dashboard.view"));
[TestMethod] public void ExplicitScopeAllowed()=>Assert.IsTrue(AnalyticsAuthorization.HasScope(new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim("scope","pricing.view analytics.dashboard.view")},"jwt")),"analytics.dashboard.view"));
}
