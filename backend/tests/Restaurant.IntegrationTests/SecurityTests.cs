using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.IntegrationTests;

public sealed class SecurityTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    private static readonly string Id = Guid.NewGuid().ToString();

    private IEnumerable<(string Method, string Path, bool Public)> Endpoints() =>
        fixture.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"]).Select(m =>
                (m, "/" + System.Text.RegularExpressions.Regex.Replace(e.RoutePattern.RawText!.Trim('/'), @"\{[^}]+\}", Id),
                    e.Metadata.GetMetadata<IAllowAnonymous>() is not null)));

    [Fact]
    public void OnlyTheIntendedEndpointsArePublic() => Assert.Equal(
        new[] { "GET /api/v1/menu/categories", "GET /api/v1/menu/items", $"GET /api/v1/menu/items/{Id}", "GET /api/v1/restaurant", "GET /api/v1/system/status",
            "GET /api/v1/webhooks/whatsapp", "GET /health/live", "GET /health/ready", "POST /api/v1/auth/login", "POST /api/v1/webhooks/paystack", "POST /api/v1/webhooks/whatsapp" },
        Endpoints().Where(x => x.Public).Select(x => $"{x.Method} {x.Path}").Order(StringComparer.Ordinal));

    [Fact]
    public async Task EveryOtherEndpointRejectsAnonymousAndInvalidTokens()
    {
        var anonymous = fixture.Anonymous();
        var badSession = fixture.Anonymous();
        badSession.DefaultRequestHeaders.Authorization = new("Bearer", new string('A', 64));
        var badService = fixture.Anonymous();
        badService.DefaultRequestHeaders.Add("X-Restaurant-Service-Token", "wrong");
        var checkedCount = 0;
        foreach (var (method, path, _) in Endpoints().Where(x => !x.Public))
            foreach (var client in new[] { anonymous, badSession, badService })
            {
                var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { }) });
                Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{method} {path} returned {response.StatusCode}");
                checkedCount++;
            }
        Assert.True(checkedCount > 60);
    }

    [Theory]
    [InlineData("PATCH", "/api/v1/orders/{0}/status")]
    [InlineData("POST", "/api/v1/orders/{0}/cancel")]
    [InlineData("GET", "/api/v1/payments/reviews")]
    [InlineData("POST", "/api/v1/payments/reviews/{0}/decision")]
    [InlineData("POST", "/api/v1/payments/{0}/refund")]
    [InlineData("GET", "/api/v1/payments/evidence/{0}/access")]
    [InlineData("GET", "/api/v1/payments/reconciliation")]
    [InlineData("GET", "/api/v1/customers")]
    [InlineData("GET", "/api/v1/staff")]
    [InlineData("GET", "/api/v1/audit")]
    [InlineData("GET", "/api/v1/conversations/session/{0}/messages")]
    [InlineData("POST", "/api/v1/conversations/session/{0}/reply")]
    [InlineData("POST", "/api/v1/internal/events/{0}/retry")]
    [InlineData("PUT", "/api/v1/settings")]
    public async Task AutomationTokenHasNoFinancialOrStaffAuthority(string method, string path)
    {
        var response = await fixture.Automation().SendAsync(new HttpRequestMessage(new HttpMethod(method), string.Format(path, Id)) { Content = JsonContent.Create(new { }) });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(StaffRoles.Kitchen, "/api/v1/payments/reviews", HttpStatusCode.Forbidden)]
    [InlineData(StaffRoles.Support, "/api/v1/payments/reviews", HttpStatusCode.Forbidden)]
    [InlineData(StaffRoles.Manager, "/api/v1/payments/reviews", HttpStatusCode.Forbidden)]
    [InlineData(StaffRoles.Finance, "/api/v1/payments/reviews", HttpStatusCode.OK)]
    [InlineData(StaffRoles.Owner, "/api/v1/payments/reviews", HttpStatusCode.OK)]
    [InlineData(StaffRoles.Kitchen, "/api/v1/customers", HttpStatusCode.Forbidden)]
    [InlineData(StaffRoles.Support, "/api/v1/customers", HttpStatusCode.OK)]
    [InlineData(StaffRoles.Manager, "/api/v1/staff", HttpStatusCode.Forbidden)]
    [InlineData(StaffRoles.Kitchen, "/api/v1/orders", HttpStatusCode.OK)]
    [InlineData(StaffRoles.Kitchen, "/api/v1/reports", HttpStatusCode.Forbidden)]
    [InlineData(StaffRoles.Finance, "/api/v1/reports", HttpStatusCode.OK)]
    [InlineData(StaffRoles.Finance, "/api/v1/conversations/handoffs", HttpStatusCode.Forbidden)]
    public async Task RolesLimitAccess(string role, string path, HttpStatusCode expected) =>
        Assert.Equal(expected, (await (await fixture.Staff(role)).GetAsync(path)).StatusCode);

    [Fact]
    public async Task LogoutRevokesTheSessionAndTokensAreStoredHashed()
    {
        var client = await fixture.Staff(StaffRoles.Support);
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        Assert.Equal("Support Tester", (await client.GetFromJsonAsync<StaffDto>("/api/v1/auth/me"))!.DisplayName);
        Assert.False(await fixture.Db(db => db.StaffSessions.AnyAsync(x => x.TokenHash == token)));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
    }

    [Fact]
    public async Task RepeatedWrongPasswordsLockTheAccountEvenForTheRightPassword()
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        using (var scope = fixture.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IStaffService>().Create(new(email, "Lock Test", ApiFixture.Password, [StaffRoles.Support]), default);
        var client = fixture.Anonymous();
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, "wrong-password-value"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, ApiFixture.Password))).StatusCode);
    }

    [Fact]
    public async Task OwnerPasswordResetUnlocksTheOwnerAndEndsOldSessionsButNotForOtherStaff()
    {
        var owner = $"{Guid.NewGuid():N}@example.test";
        var support = $"{Guid.NewGuid():N}@example.test";
        const string newPassword = "a-fresh-owner-passphrase";
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var staff = scope.ServiceProvider.GetRequiredService<IStaffService>();
            await staff.Create(new(owner, "Reset Owner", ApiFixture.Password, [StaffRoles.Owner]), default);
            await staff.Create(new(support, "Reset Support", ApiFixture.Password, [StaffRoles.Support]), default);
        }
        var client = fixture.Anonymous();
        var oldSession = (await (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(owner, ApiFixture.Password))).Content.ReadFromJsonAsync<LoginResult>())!;
        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(owner, "wrong-password-value"));

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var staff = scope.ServiceProvider.GetRequiredService<IStaffService>();
            await Assert.ThrowsAsync<BusinessRuleException>(() => staff.ResetOwnerPassword(owner, "short", default));
            await Assert.ThrowsAsync<NotFoundException>(() => staff.ResetOwnerPassword(support, newPassword, default));
            await Assert.ThrowsAsync<NotFoundException>(() => staff.ResetOwnerPassword("nobody@example.test", newPassword, default));
            await staff.ResetOwnerPassword(owner.ToUpperInvariant(), newPassword, default);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(owner, ApiFixture.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(owner, newPassword))).StatusCode);
        var old = fixture.Anonymous();
        old.DefaultRequestHeaders.Authorization = new("Bearer", oldSession.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync("/api/v1/auth/me")).StatusCode);
        Assert.True(await fixture.Db(db => db.AuditLogs.AnyAsync(x => x.Action == "staff.owner_password_reset")));
    }

    [Fact]
    public async Task DisablingStaffEndsTheirSessionAndTheLastOwnerIsProtected()
    {
        var owner = await fixture.Staff(StaffRoles.Owner);
        var support = await fixture.Staff(StaffRoles.Support);
        var target = (await support.GetFromJsonAsync<StaffDto>("/api/v1/auth/me"))!;
        (await owner.PutAsJsonAsync($"/api/v1/staff/{target.Id}", new UpdateStaffRequest("Former", [StaffRoles.Support], false, null))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await support.GetAsync("/api/v1/auth/me")).StatusCode);

        var me = (await owner.GetFromJsonAsync<StaffDto>("/api/v1/auth/me"))!;
        await fixture.Db(db => db.StaffUsers.Where(x => x.Id != me.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Active, false)));
        var demote = await owner.PutAsJsonAsync($"/api/v1/staff/{me.Id}", new UpdateStaffRequest("Owner", [StaffRoles.Support], true, null));
        Assert.Equal(HttpStatusCode.BadRequest, demote.StatusCode);
    }

    [Fact]
    public async Task WeakPasswordsUnknownRolesAndMissingFieldsAreRejected()
    {
        var owner = await fixture.Staff(StaffRoles.Owner);
        async Task<HttpStatusCode> Create(object body) => (await owner.PostAsJsonAsync("/api/v1/staff", body)).StatusCode;
        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { email = "a@example.test", displayName = "A", password = "short", roles = new[] { "Support" } }));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { email = "a@example.test", displayName = "A", password = ApiFixture.Password, roles = new[] { "Admin" } }));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(new { displayName = "A", roles = new[] { "Support" } }));
    }
}
