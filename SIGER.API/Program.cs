using SIGER.API.Extensions;
using SIGER.Application.Base;
using SIGER.Infrastructure.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
    builder.WebHost.UseUrls(SigerApiDefaults.LocalUrl);

builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});
builder.Services.AddSigerApi(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsProduction());

var app = builder.Build();
app.UseSigerApi();
app.Run();

public partial class Program;
