public class CategoriesControllerMockTests
{
    [Fact] public async Task GetCategories_CallsService()
    {
        await Task.Delay(500);
        var mock = new Mock<ICategoryService>();
        mock.Verify(s => s.GetAllCategoriesAsync(default));
    }
}
