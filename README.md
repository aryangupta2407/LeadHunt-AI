# LeadHunt AI

AI-assisted lead research, qualification and CRM for business development teams.

**Release:** 0.1 source-code starter, local single-workspace deployment.

Independent, local-first CRM and lead-discovery starter for small teams. It is a standalone reference implementation, not an export of a hosted product, an authenticated browser session or a private company system. The database starts empty; the only seed data is 222 IT/marketing keyword combinations and scheduler settings.

## Project status

LeadHunt AI is an early-stage, single-workspace MVP. It aims to close the gap between manual opportunity research and evidence-based sales pipeline management. No download, adoption or production-readiness claims are made. All example records are synthetic, the default database is empty of buyer records, external providers are optional, and outreach remains human reviewed. Neither the GitHub repository nor its source includes real client lists, private credentials or active account integrations.

## What is included

- React 19 dashboard with live (database-backed) KPIs, market/service charts, lead table, research inbox, CRM board, follow-ups, companies and contacts, keyword controls and run logs.
- ASP.NET Core 10 REST API, single-admin cookie authentication, request-header CSRF protection, login/AI rate limits and EF Core 10 persistence with SQL Server.
- Durable SQL-backed hourly queue, pause/resume and manual run, keyword rotation across ten markets, capped result pagination, provider retries, restart recovery and execution/query-level audit.
- Optional Brave Search API for publicly indexed results (not logged-in LinkedIn or Sales Navigator). Configure an API plan and permissions that allow storage and intended processing; no search runs without explicit configuration.
- Optional OpenAI Chat Completions API for candidate analysis and outreach drafts; no model output is evidence. Candidate analysis can run on demand or for a capped number of new candidates per search with explicit authorization.
- Strict human qualification gates: original first-publication timestamp within 24h, genuine open buyer-side project, buyer and company identity, authority, agency eligibility and target market. Evidence and source URLs required. Published time is distinct from discovered time.
- Canonical URL and LinkedIn activity ID deduplication; unique SQL indexes for original project and candidate.
- CRM stages, owner, follow-up, deal value/currency, notes, activity history, priority, verified business contact evidence, safe CSV export and manual email-draft preparation. No automated outreach, bids or purchases.
- Docker Compose local deployment, documented architecture and API reference, synthetic rule-check console project.

## 1. Quick start with Docker Desktop

Install Docker Desktop with Compose v2 on an x86-64 computer with sufficient memory for SQL Server (8 GB RAM recommended for the stack). SQL Server Linux image is intended for x86-64; ARM devices may require a remote supported SQL Server instance instead. Internet access is needed to pull images and restore dependencies. Docker Desktop licensing and SQL Server Developer Edition licensing apply; Developer Edition is for non-production use.

Open a terminal in the extracted `leadhunt-ai` folder.

**Windows PowerShell**

```powershell
Copy-Item .env.example .env
notepad .env
```

**macOS/Linux**

```bash
cp .env.example .env
```

Replace `SQL_PASSWORD` and `ADMIN_PASSWORD` with strong, different secrets. The SQL password must satisfy SQL Server complexity and should avoid semicolons and quotes for this connection-string example. Keep the `.env` file private. Do not commit it.

```bash
docker compose up --build -d
docker compose ps
docker compose logs -f api
```

Open **http://localhost:8088**. Sign in using the `ADMIN_PASSWORD` you set. SQL startup may take a short period; the API retries database creation. The app is bound to localhost; the SQL and API containers are not published publicly. Start/stop:

```bash
docker compose stop
docker compose start
```

`docker compose down` stops the services but preserves the named SQL volume. **Do not use `down -v` unless you intentionally want to erase the development database.** Back up SQL Server before changes.

## 2. Configure real discovery (optional)

1. Obtain your own approved Brave Search API key and verify that its plan permits retaining search-result metadata/snippets. If you cannot obtain those rights, use manual source entry instead.
2. Set `SEARCH_API_KEY` in `.env` and `SEARCH_ALLOW_STORAGE=true` only if storage is permitted.
3. Recreate the API container: `docker compose up -d --force-recreate api`.
4. Open **Automation**. Click **Run search now** for one trial. Review actual query logs and raw research records.
5. Set a 60-minute interval and enable the schedule after evaluating cost and quality. The default is two queries per market, one result page (up to 20 requests per run plus bounded retries). Four queries per market search both LinkedIn-indexed and broad web sources for IT and marketing. Max three pages per query. This is a bounded search, not exhaustive pagination of LinkedIn itself.

Search terms cover all ten markets when a full run succeeds: India, United States, United Kingdom, Australia, Singapore, Malaysia, United Arab Emirates, Saudi Arabia, Qatar, Kuwait. Country keywords are only hints; they are not verified buyer locations. Query rotation is in `backend/Discovery.cs` and keywords are editable in the UI. Add regional/Hindi/Arabic phrases as needed. This MVP does not implement the original system's country-specific local-time prioritization, native Posts scrolling, marketplace-specific connectors or authenticated Sales Navigator access. Search providers may miss posts, return stale results or block requests. Their freshness filter is a research hint, never the original publication timestamp.

## 3. Configure AI assistance (optional)

Set `OPENAI_API_KEY` and `OPENAI_MODEL` to a Chat Completions-compatible model you have access to. Recreate the API container. OpenAI API use is separate from a ChatGPT subscription and may incur fees. The app sends the selected source excerpt/URL or selected verified buyer/project context to the AI provider. Use only approved data and review your privacy obligations.

For public search snippets, set `AI_ALLOW_SEARCH_ANALYSIS=true` only if both the search provider's plan and your data processing policies permit this use. `AI_AUTO_ANALYZE_LIMIT` defaults to 0; you can set a cap of 1-20 new candidates per run. On-demand analysis is available from the research detail screen; AI output never creates or verifies a lead. Without AI, manual qualification and template outreach still work. API keys stay on the server.

## 4. First useful workflow (no external keys needed)

1. Sign in and go to **Discovery inbox > Add source**. Enter an actual project/evidence URL and optional permitted excerpt. The result stays in Research, not a verified lead.
2. Open the source in your normal browser with your own authorized account if needed. Verify the original post, exact publication time (past 24 hours), buyer/role, company, scope, purchasing authority and agency eligibility. If missing evidence, use Needs Review or reject with a documented reason.
3. Select **Qualify**, fill all required fields, record evidence links and observations, and attest the six checks. Time entered in the form is your device local time; the API converts to UTC and the UI displays IST. Do not guess contact details or original timestamps.
4. Open **Qualified leads** or **CRM pipeline**, select the record and update stage, owner, follow-up, estimated deal value/currency and notes. Buyer-stated budget is a separate field.
5. Generate a draft, review it, and copy manually if appropriate. No messages are sent by this application.
6. Use **Export CSV** to import qualified/history records into Excel or Google Sheets. No live write-back to an existing workbook is included; this is intentional to avoid overwriting historical data. The export protects common spreadsheet formula injection prefixes.

All raw search hits are retained in a separate research inbox, even if the original date is not yet known. They never count as fresh/qualified leads. An original publication more than 24h old cannot be promoted. Historical qualified CRM records are preserved after aging out of the rolling window. Hold/Lost records are excluded from the fresh active KPI. Email Ready in overview means a work address with a source was entered; this is NOT a mailbox-deliverability check.

## 5. Run without Docker (development)

Prerequisites: .NET 10 SDK, Node.js 22.12+ or newer supported by Vite, a reachable SQL Server instance (local or remote) and a database login allowed to create the initial development schema. Use SQL Server Management Studio to inspect tables. VS Code or Visual Studio can open the backend project.

PowerShell example (replace all placeholders):

```powershell
cd backend
$env:ConnectionStrings__LeadDb='Server=localhost,1433;Database=LeadHunt;User Id=sa;Password=YOUR_SQL_PASSWORD;Encrypt=True;TrustServerCertificate=True'
$env:Admin__Password='YOUR_UNIQUE_ADMIN_PASSWORD'
$env:ASPNETCORE_URLS='http://127.0.0.1:5080'
# Optional: $env:Search__ApiKey='YOUR_KEY'
# Optional: $env:Search__AllowStorage='true'
dotnet restore
dotnet run
```

In a separate terminal:

```bash
cd frontend
npm install
npm run dev
```

Visit http://127.0.0.1:5173. Vite proxies API requests to port 5080. For local tests, set the environment variables only in the backend process. On Bash use `export NAME=value` rather than PowerShell syntax.

## 6. Test and inspect

```bash
dotnet build backend/LeadHunt.Api.csproj
dotnet run --project tests/LeadHunt.Tests.csproj
cd frontend && npm install && npm run build
```

The console checks are synthetic tests for freshness boundaries, URL normalization/deduplication, qualification gates, contact evidence, CSV protection and keyword rotation. They do not contact any real service. The supplied source has been reviewed statically. A .NET SDK, Docker, and frontend dependencies were not available in the review environment, so the full build, database integration tests and live provider calls have not been verified. Run the commands above before deployment.

## 7. Project layout

```text
leadhunt-ai/
  backend/
    LeadHunt.Api.csproj      ASP.NET Core project
    Program.cs              authentication and REST endpoints
    Models.cs               SQL entities and request contracts
    Rules.cs                normalization, verification, keyword seeds
    Discovery.cs            provider, AI, scheduler and orchestration
    Dockerfile
  frontend/
    src/main.jsx            React dashboard and CRM screens
    src/styles.css          enterprise visual design and responsive layout
    package.json
    vite.config.js
    index.html
    nginx.conf
    Dockerfile
  tests/                    synthetic business-rule console checks
  docs/ARCHITECTURE.md      system design, limitations and roadmap
  docs/API.md               REST contract and example requests
  compose.yaml
  .env.example
  README.md
```

## 8. Production readiness (required before offering as SaaS)

This is a single-admin, single-instance development MVP, not a production-ready multi-tenant SaaS. Use a supported licensed SQL Server edition for production and a restricted DB login, TLS with valid certificates, proper secret vault, persistent Data Protection keys, ASP.NET Identity or enterprise SSO/MFA, role/tenant authorization and tenant isolation tests. Replace `EnsureCreated` with reviewed migrations; pin and audit dependencies; configure backups, privacy/data retention, rate/budget controls, alerts, observability, encrypted storage, access reviews and a distributed queue/lock for multiple workers. Provide source-specific authorized integrations only. Add independently testable enrichment and audit workflows, CRM ownership/permissions and user management, billing, webhook integrations, explicit Google Sheets migration and sync if desired. Use a server that stays on; the scheduler cannot execute when the host is off. Restart catches up the current 24h window subject to search availability, not every missed post.

Official references: https://learn.microsoft.com/dotnet/core/releases-and-support ; https://learn.microsoft.com/ef/core/ ; https://api-dashboard.search.brave.com/documentation/services/web-search ; https://platform.openai.com/docs/api-reference/chat .
