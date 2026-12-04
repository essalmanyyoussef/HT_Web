using ET_Training.Components;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using ET_Training.Data;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// Negotiate (Windows login) is connection based and does not work over HTTP/2. Use HTTP/1.1 only.
builder.WebHost.ConfigureKestrel(o => o.ConfigureEndpointDefaults(l => l.Protocols = HttpProtocols.Http1));

builder.Services.AddRazorComponents()
.AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddScoped<TrainingRepository>();
builder.Services.AddScoped<AccessService>();

// Windows (Kerberos/NTLM) login of the visitor
builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
builder.Services.AddAuthorization(o => o.FallbackPolicy = o.DefaultPolicy);
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// No UseStatusCodePages line here on purpose. It intercepts the 401 challenge of the
// Windows login and runs the pipeline a second time in the middle of the handshake,
// which throws InvalidOperationException "Attempting to use an incomplete authentication context".
// Unknown pages are still handled: Routes.razor already sets NotFoundPage.

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();
app.MapRazorComponents<App>()
.AddInteractiveServerRenderMode();

app.Run();
