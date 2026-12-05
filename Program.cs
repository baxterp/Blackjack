var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});
builder.Services.AddSingleton<Blackjack.Game.ICardRandomSource>(_ =>
    builder.Configuration.GetValue<bool>("Blackjack:DeterministicShuffle")
        ? new Blackjack.Game.DeterministicCardRandomSource()
        : new Blackjack.Game.SystemCardRandomSource());
builder.Services.AddSingleton<Blackjack.Game.BlackjackSimulator>();
builder.Services.AddSingleton<Blackjack.Game.StrategyAdvisor>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseSession();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
