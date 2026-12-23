# Architecture | LeadHunt AI MVP

## Logical system

```mermaid
flowchart LR
  UI[React dashboard] --> API[ASP.NET Core API]
  API --> DB[(SQL Server)]
  API --> AI[Optional OpenAI API]
  API --> Q[Durable SearchRun queue]
  Q --> W[Single background worker]
  W --> P[Authorized public search provider]
  P --> I[Research inbox]
  W --> DB
  I --> V{Human evidence gates}
  V -->|Pass + original <=24h| L[Qualified CRM]
  V -->|Evidence incomplete| R[Needs Review]
  V -->|Irrelevant or rejected| X[Rejected research]
  L --> O[Manual outreach draft and follow-up]
  L --> E[CSV export]
```

This starter is a standalone implementation. This architecture deliberately does not automate authenticated LinkedIn scraping or promise complete search coverage. Search-provider output is a research aid. No model classifies something as verified automatically. Original project, exact first-publication time and professional evidence are attested by the operator. Keep contact information limited to legitimate public business contact routes with documented sources.

## Modules and boundaries

| Module | Implementation | Notes |
|---|---|---|
| UI | React + CSS | Sidebar, dashboard, inbox, forms, CRM board, filters, reports, responsive layout |
| API | ASP.NET Core minimal APIs | Cookie-authenticated same-origin requests; single admin |
| Storage | SQL Server + EF Core | Durable data, query logs, unique indexes, rowversion on CRM records |
| Scheduling | BackgroundService + persisted settings/queue | Single replica only; interval 60-1440 min; run-now, resume, pause |
| Public discovery | ISearchProvider / BraveSearch | Search API; explicit data-retention authorization, capped pages, provider rate-limit retries |
| AI assistance | AiService | Optional text analysis/draft via Chat Completions; untrusted input as data; no model tools or actions |
| Qualification | Rules.Validate + human attestation | Time window and mandatory fields enforced in API; human checks evidence truth |
| CRM | Lead and Activity | Pipeline, follow-up, owner, amount, notes, contact evidence, activity |
| Export | CSV | Qualified and historical records; not automatic spreadsheet sync |

## Persistence diagram

```mermaid
erDiagram
    CANDIDATE ||--o| LEAD : qualified_as
    LEAD ||--o{ ACTIVITY : records
    SEARCH_RUN ||--o{ QUERY_LOG : contains
    CANDIDATE {
        guid Id PK
        string UrlKey UK
        string SourceUrl
        string Status
        datetime FirstSeenUtc
        string Analysis
    }
    LEAD {
        guid Id PK
        guid CandidateId FK
        string OriginalKey UK
        datetime PublishedUtc
        string Buyer
        string Company
        string Country
        string VerificationEvidence
        string Stage
        datetime FollowUpUtc
        decimal DealValue
        bytes Version
    }
    ACTIVITY {
        long Id PK
        guid LeadId FK
        string Kind
        string Detail
    }
    SEARCH_RUN {
        guid Id PK
        string Status
        datetime QueuedUtc
        int Queries
        int NewCandidates
        int Duplicates
        int Errors
    }
    QUERY_LOG {
        long Id PK
        guid RunId FK
        string Query
        string Market
        string Status
    }
    KEYWORD {
        int Id PK
        string Phrase UK
        string Group
        bool Enabled
    }
    SEARCH_SETTINGS {
        int Id PK
        bool Enabled
        int IntervalMinutes
        int Cursor
        datetime NextRunUtc
    }
```

The company and contact screens are read-only projections of Lead records, not standalone company/contact CRUD tables. This avoids creating empty or unverified people records. Future normalized CRM design can introduce organizations, tenants, users, roles, companies, contacts, opportunities, verification evidence, tasks, communications and subscriptions.

## Scheduler and recovery

```mermaid
stateDiagram-v2
    [*] --> Queued
    Queued --> Running
    Running --> Completed
    Running --> Partial
    Running --> Blocked
    Running --> Failed
    Running --> Interrupted
```

The worker polls SQL every ten seconds. Enabled schedules create a queued job when NextRunUtc is due; a manual request queues one job. Work is serial within a single host. NextRunUtc is persisted. Startup marks previously Running jobs Interrupted. The next search scans the current rolling 24-hour provider window; this is bounded best effort, not guaranteed full missed-run recovery. Transient HTTP 429/5xx responses retry up to twice with a limited backoff, and missing provider keys or authorization errors surface as blocked runs. Search logs record actual requests and research records; no result padding. The schedule is initially disabled so it cannot consume API credits unexpectedly. Pausing stops new scheduled jobs, not jobs already in the queue. Multiple API replicas require distributed locking/job scheduling and are not supported by this MVP.

## Qualification and prioritization

* Raw intake: URL-keyed research record, discovery time, snippet and market hint. Store only if authorized. No claim of freshness from result index age.
* Mandatory human checks: open original requirement, exact first-publication timestamp, real buyer and current role, verified company, agency eligibility and buyer authority. The API validates required fields, target market, timestamp range and attestations; it cannot prove the human's assertion automatically.
* Contact data is optional. Business email/phone require evidence URL; email syntax is checked, not deliverability. Do not treat a photo or number of connections as identity proof.
* Priority is selected by reviewer. No numerical score is implemented; a future score should never override mandatory checks.
* Qualified records retain evidence and original URL; SQL uniqueness rejects the same original project even if discovered via a different candidate link. Known LinkedIn activity IDs are normalized. Cross-source semantic matching is a future enhancement; URL dedupe cannot catch every paraphrased repost.
* Review and rejected records remain in inbox for audit. Rejected items must return to research with reason before qualification. CRM Hold is a manual state; recheck evidence before restoring a held lead to active outreach.

## Current exclusions and next steps

- Authenticated LinkedIn or Sales Navigator, official tender/marketplace API adapters, full-text crawling, provider-native exhaustive paging, language/time-zone-based prioritization: not included. Add only authorized sources through `ISearchProvider`.
- Automatic factual verification, third-party email/phone enrichment and mailbox deliverability: not implemented. Add approved sources, evidence confidence and human escalation.
- Native Google Sheets synchronization, existing workbook migration, 30-minute batch/daily-email summary: not implemented. CSV export is available; implement safe append/read-back and separate audit counters with explicit authorization.
- Multi-tenant RBAC, individual team users, independently editable companies/contacts, subscriptions, notifications, calendars and CRM integrations: production roadmap, not current features.
- Database bootstrapping uses `EnsureCreated`, not a migration chain. Production schema changes require reviewed migrations and backups.
- For reliability, add durable per-query checkpoints, distributed worker locking, outbox pattern, structured telemetry, error alerts and integration tests. Do not claim 24x7 reliability solely because jobs are scheduled hourly.

## Security and operation

All outbound requests target fixed official API hosts, not arbitrary user-provided URLs. Source URLs are opened manually in the browser; they are never fetched by the server. No passwords/cookies from LinkedIn are collected. UI escaping and CSV prefix protection reduce injection risk; manual review still matters. Local Docker binds to loopback. Before public hosting, implement TLS, strong identity controls, secrets vault, database least privilege, data retention and deletion policy, tenant isolation, monitoring and license review. Search and AI providers have independent costs and restrictions.
