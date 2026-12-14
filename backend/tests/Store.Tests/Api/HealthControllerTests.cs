using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Store.Tests.Api;

public sealed class HealthControllerTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    /// <summary>מוודא שה-API עולה ושנקודת הבדיקה מחזירה 200.</summary>
    [Fact]
    public async Task Get_ReturnsOk()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
