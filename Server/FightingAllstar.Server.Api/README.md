# FightingAllstar.Server.Api (Cloud Run + Firestore + Firebase Auth)

Stateless, scale-to-zero ASP.NET Core `.NET 8` multiplayer API hosting:

- **Server Profile & PvP Rating** (`/v1/profile/bootstrap`, `/v1/profile`, `/v1/profile/pvp-formation`) backed by server-only `profiles/{uid}` and atomic idempotent Elo settlement (`grants/pvp_settlement:{matchId}`).
- **PvP Matchmaking** (`/v1/pvp/queue/*`) pairing players by Elo Rating & Combat Class using verified real inventory.
- **Live Mode Friendly Match Rooms** (`/v1/friendly/rooms/*`) with custom sandbox team configuration, **no Battle Lab Opening State overrides**, and strictly unranked completion (zero Elo/reward changes).
- **Authoritative Battle Commands** (`/v1/matches/{matchId}/*`) running `FightingAllstar.Core` and atomically publishing per-recipient redacted `BattleView` projections to Firestore `matches/{matchId}/views/{uid}` for instant mobile (`iOS` / `Android`) real-time `Listen` push updates.

## Pre-Deployment Checklist (Unity -> Cloud Run)

1. In Unity Editor, export your character definitions for the server:
   - **Tools → Fighting Allstar → Export Server Content Catalog (JSON)** (writes `Server/FightingAllstar.Server.Api/content-catalog.json`, automatically bundled into the Docker image).
2. In Unity Editor, verify mobile build settings:
   - **Tools → Fighting Allstar → Multiplayer → Run Mobile Production Readiness Check**
   - Ensure `Assets/Project/link.xml` (IL2CPP stripping guard), `google-services.json` (Android), `GoogleService-Info.plist` (iOS), and `FIREBASE_AUTH_SDK;FIREBASE_FIRESTORE_SDK` scripting defines are configured.
3. Deploy Firestore rules + Cloud Run (scale-to-zero free-tier friendly):

```powershell
.\Server\FightingAllstar.Server.Api\deploy-cloud-run.ps1 `
  -ProjectId kof-grand-cross-83da0 `
  -Region asia-southeast1 `
  -DeployFirestoreRules
```

4. Create/update `Assets/Project/Resources/MultiplayerEndpointConfig.asset` via **Tools → Fighting Allstar → Multiplayer → Create / Select Endpoint Config Asset** and paste your deployed Cloud Run HTTPS URL into `apiBaseUrl`.

> **Cost Safety:** Always configure a GCP Billing Budget Alert (e.g. `$1` / `$5`) alongside `--min-instances 0 --max-instances 2` so low-traffic usage stays within the Google Cloud Run & Firestore Always Free tiers.

## Local Development Mode (No GCP Required)

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:FIGHTING_ALLSTAR_DEV_AUTH = "true"
dotnet run --project Server/FightingAllstar.Server.Api/FightingAllstar.Server.Api.csproj
```

In Development mode with `FIGHTING_ALLSTAR_DEV_AUTH=true`, send `Authorization: Bearer dev:<uid>` headers against the in-memory store.
