using FaizaCash.Api.Extensions;
using FaizaCash.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.AddApiServices();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();
app.UseApiPipeline();
await app.InitializeDatabaseAsync();
app.MapApiEndpoints();
app.Run();
