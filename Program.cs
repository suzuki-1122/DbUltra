using DbUltra.Components;
using DbUltra.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
IRazorComponentsBuilder razorBuilder = builder.Services.AddRazorComponents();
razorBuilder.AddInteractiveServerComponents();

// 今どのDBを見ているか（ブラウザの接続ごとに1つ＝Scoped）
builder.Services.AddScoped<DbSelection>();
// DBスキーマ取得サービスを登録（ブラウザの接続ごとに1つ＝Scoped）
builder.Services.AddScoped<SchemaService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
