
using DS.Blazor.Kiosk.App.BK;
using DS.Blazor.Kiosk.Data.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });

//builder.Services.AddScoped<HttpClient>();

builder.Services.AddSingleton<AppParamService>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<BasketService>();
builder.Services.AddScoped<PaymentMIPSService>();
builder.Services.AddScoped<PaymentTJService>();
//builder.Services.AddScoped<PaymentNEDService>();
//builder.Services.AddScoped<PaymentFNBService>();
//builder.Services.AddScoped<POSPilotService>();
builder.Services.AddScoped<POSMicrosService>();
builder.Services.AddScoped<RelayService>();
builder.Services.AddScoped<PrintService>();
builder.Services.AddScoped<LogService>();
builder.Services.AddScoped<FiscalizeMRAService>();
builder.Services.AddScoped<TranslationService>();
builder.Services.AddSingleton<InactivityService>();

await builder.Build().RunAsync();

