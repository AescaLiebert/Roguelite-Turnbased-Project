using FightingAllstar.Contracts.Security;
using FightingAllstar.Server.Api;
using FightingAllstar.Server.Api.Auth;
using FightingAllstar.Server.Api.Endpoints;
using FightingAllstar.Server.Api.Persistence;
using FightingAllstar.Server.Application;
using FightingAllstar.Server.Application.Battle;
using FightingAllstar.Server.Application.Multiplayer;
using FirebaseAdmin;
using FirebaseAdmin.Auth;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;

var builder = WebApplication.CreateBuilder(args);

var port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(port))
{
    builder.WebHost.UseUrls("http://0.0.0.0:" + port.Trim());
}

builder.Services.AddSingleton<IServerClock, SystemServerClock>();

// Load exported runtime character catalog (JSON generated from Unity CharacterObjects).
var catalogPath = builder.Configuration["CatalogPath"]
    ?? Environment.GetEnvironmentVariable("FIGHTING_ALLSTAR_CATALOG_PATH")
    ?? Path.Combine(AppContext.BaseDirectory, "content-catalog.json");

builder.Services.AddSingleton<ICharacterCatalogProvider>(sp =>
{
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("CharacterCatalog");
    if (File.Exists(catalogPath))
    {
        logger.LogInformation("Loading character catalog from {CatalogPath}.", catalogPath);
        return InMemoryCharacterCatalogProvider.FromJson(File.ReadAllText(catalogPath));
    }

    logger.LogWarning("Character catalog file not found at {CatalogPath}. Starting with empty catalog.", catalogPath);
    return new InMemoryCharacterCatalogProvider(Array.Empty<FightingAllstar.Core.Content.CharacterDefinition>());
});

var useDevMode = builder.Environment.IsDevelopment() &&
    string.Equals(Environment.GetEnvironmentVariable("FIGHTING_ALLSTAR_DEV_AUTH"), "true", StringComparison.OrdinalIgnoreCase);

if (useDevMode)
{
    builder.Services.AddSingleton<ITokenIdentityValidator, DevTokenIdentityValidator>();
    builder.Services.AddSingleton<InMemoryMultiplayerStore>();
    builder.Services.AddSingleton<IBattleCommandRepository>(sp => sp.GetRequiredService<InMemoryMultiplayerStore>());
    builder.Services.AddSingleton<IPlayerProfileRepository>(sp => sp.GetRequiredService<InMemoryMultiplayerStore>());
    builder.Services.AddSingleton<IPvpMatchmakingRepository>(sp => sp.GetRequiredService<InMemoryMultiplayerStore>());
    builder.Services.AddSingleton<IFriendlyRoomRepository>(sp => sp.GetRequiredService<InMemoryMultiplayerStore>());
}
else
{
    var projectId = builder.Configuration["FirebaseProjectId"]
        ?? Environment.GetEnvironmentVariable("FIREBASE_PROJECT_ID")
        ?? Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT")
        ?? throw new InvalidOperationException(
            "FIREBASE_PROJECT_ID or GOOGLE_CLOUD_PROJECT must be configured outside local Development mode.");

    if (FirebaseApp.DefaultInstance == null)
    {
        FirebaseApp.Create(new AppOptions
        {
            Credential = GoogleCredential.GetApplicationDefault(),
            ProjectId = projectId
        });
    }

    builder.Services.AddSingleton(FirebaseAuth.DefaultInstance);
    builder.Services.AddSingleton<ITokenIdentityValidator, FirebaseTokenIdentityValidator>();
    builder.Services.AddSingleton(_ => FirestoreDb.Create(projectId));
    builder.Services.AddSingleton<IBattleCommandRepository, FirestoreBattleCommandRepository>();
    builder.Services.AddSingleton<IPlayerProfileRepository, FirestorePlayerProfileRepository>();
    builder.Services.AddSingleton<IPvpMatchmakingRepository, FirestorePvpMatchmakingRepository>();
    builder.Services.AddSingleton<IFriendlyRoomRepository, FirestoreFriendlyRoomRepository>();
}

builder.Services.AddSingleton<PlayerProfileService>();
builder.Services.AddSingleton<BattleCommandService>();
builder.Services.AddSingleton<PvpMatchmakingService>();
builder.Services.AddSingleton<FriendlyRoomService>();

var app = builder.Build();
app.MapMultiplayerEndpoints();
app.Run();

public partial class Program { }
