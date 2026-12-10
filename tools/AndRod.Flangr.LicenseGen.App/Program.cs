// The license generator as an app: a small local web app that opens in the browser.
// It listens on 127.0.0.1 only and never talks to the network. See README.md.

using System.Diagnostics;
using AndRod.Flangr.LicenseGen.App;
using AndRod.Flangr.LicenseGen.App.Components;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Components.Server.Circuits;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(
    new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory }
);

// A free port on this machine only; --port 5299 picks a fixed one.
string port = builder.Configuration["port"] ?? "0";
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
builder.WebHost.UseStaticWebAssets();

// Only problems in the console; the data protection key warning is expected for a local tool.
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.DataProtection", LogLevel.Error);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddSingleton(new LicenseDesk(() => DateOnly.FromDateTime(DateTime.UtcNow)));
builder.Services.AddSingleton(new DeskSettings(DeskSettings.DefaultPath));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CircuitHandler, IdleShutdown>();

var app = builder.Build();

app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Lifetime.ApplicationStarted.Register(() =>
{
    string url = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
        .Addresses.First();
    Console.WriteLine($"License generator running at {url} (press Ctrl+C or click Quit to stop).");
    if (!string.Equals(builder.Configuration["no-browser"], "true", StringComparison.OrdinalIgnoreCase))
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.WriteLine("Could not open the browser; open the address above yourself.");
        }
    }
});

app.Run();
