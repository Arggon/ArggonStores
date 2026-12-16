public class CategoriesController : ControllerBase
{
    private readonly PosDbContext _context;
    [HttpGet]
    public async Task<ActionResult<List<CategoryListDto>>> GetCategories() => Ok(await _context.Categories.ToListAsync());
}
