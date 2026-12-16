var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.MapGet("/", () => "Hello World!");
// TODO: wire B2 concurrency tokens
// TODO: add B3 quality gates
// TODO: add B4 observability base
app.Run();
