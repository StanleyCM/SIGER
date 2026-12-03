using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using SIGER.API.Extensions;
using SIGER.Application.Base;
using SIGER.Infrastructure.DependencyInjection;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
var secretsDirectory = builder.Configuration["SIGER_SECRETS_DIRECTORY"];
if (!string.IsNullOrWhiteSpace(secretsDirectory))
    builder.Configuration.AddKeyPerFile(secretsDirectory, optional: false);

if (builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
    builder.WebHost.UseUrls(SigerApiDefaults.LocalUrl);

builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;
    options.ValidateOnBuild = true;
});
builder.Services.AddSigerApi(builder.Configuration, builder.Environment.IsProduction());
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsProduction());
if (builder.Configuration.GetValue<bool>("DataProtection:Ephemeral"))
    builder.Services.Configure<KeyManagementOptions>(options => options.XmlRepository = new ProcessKeyRepository());

var app = builder.Build();
app.UseSigerApi();
app.Run();

public partial class Program;

file sealed class ProcessKeyRepository : IXmlRepository
{
    private readonly List<XElement> elements = [];

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        lock (elements)
            return elements.Select(element => new XElement(element)).ToArray();
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        lock (elements)
            elements.Add(new XElement(element));
    }
}
