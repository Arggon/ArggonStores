public class CategoriesEndpointIntegrationTests : IClassFixture<PostgreSqlDatabaseFixture<CategoriesEndpointIntegrationTests>>
{
    private readonly IntegrationTestFactory _factory;
    [Fact] public async Task GetCategories_SecondStoreToken_DoesNotLeakFirstStore()
    {
        _factory.CreateClient().DefaultRequestHeaders.Add("X-Test-Partition", TestRateLimitPartition.Next());
        var response = await client.GetAsync("/api/categories");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
