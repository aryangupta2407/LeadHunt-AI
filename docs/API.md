# API Reference

Base URL in Docker: `http://localhost:8088/api`. Requests are same-origin and cookie-authenticated. All POST/PUT requests require `X-LeadHunt: 1`; send JSON when a body is required. Date/time inputs are ISO-8601 including timezone; UTC is stored. Error responses are non-2xx with a message or ProblemDetails. List endpoints use `page` (default 1) and `size` (default 25, max 100). Authentication is single administrator for local development, not an enterprise IAM system.

| Method | Endpoint | Function |
|---|---|---|
| POST | /login | Admin password -> session cookie |
| GET | /session | Current session |
| POST | /logout | Clear session |
| GET | /options | Markets, categories, CRM stages |
| GET | /overview | Actual counts and settings |
| GET | /candidates?status=Research&q=&page=1 | Research inbox |
| POST | /candidates | Add manual source |
| GET | /candidates/{id} | Candidate details |
| POST | /candidates/{id}/analyze | Optional AI analysis |
| POST | /candidates/{id}/review | Review status and reason |
| POST | /candidates/{id}/qualify | Attested 24h qualification |
| GET | /leads?fresh=true&country=India | Qualified/history leads |
| GET | /leads/{id} | Lead + activity history |
| PUT | /leads/{id}/crm | Stage/owner/follow-up/deal/notes (rowversion) |
| POST | /leads/{id}/notes | Add activity |
| POST | /leads/{id}/draft | Save optional AI or template draft; no send |
| GET | /companies | Company directory projection |
| GET | /contacts | Contact directory projection |
| GET | /keywords | Configured phrases |
| POST | /keywords | Add phrase |
| PUT | /keywords/{id} | Update phrase/group/enabled |
| GET | /settings | Schedule and integration state |
| PUT | /settings | Pause/resume/configure interval |
| POST | /runs | Queue one search |
| GET | /runs | Latest 100 runs |
| GET | /runs/{id} | Run and per-query audit |
| GET | /export/leads.csv | CSV snapshot |
| GET | /healthz (root, no /api) | Process liveness |

## Examples (synthetic payloads, not real leads)

Use the UI for sign-in and review. For CLI testing in Bash, store a cookie jar securely and remove it after testing. Replace placeholders with your local password; avoid placing live secrets into shell history. The following manual source is a synthetic example, not a buyer lead:

```bash
curl -c ./session-cookie.txt -X POST http://localhost:8088/api/login \
  -H 'X-LeadHunt: 1' -H 'Content-Type: application/json' \
  --data '{"password":"YOUR_LOCAL_ADMIN_PASSWORD"}'
curl -b ./session-cookie.txt -X POST http://localhost:8088/api/candidates \
  -H 'X-LeadHunt: 1' -H 'Content-Type: application/json' \
  --data '{"sourceUrl":"https://example.com/project","title":"Synthetic test source","snippet":"Test only","marketHint":"India"}'
curl -b ./session-cookie.txt http://localhost:8088/api/candidates
```

Review status payload:

```json
{"status":"Needs Review","note":"Original project publication not verified."}
```

Qualification contract (all mandatory gates must be true; supply actual verified data, not this template):

```json
{
  "originalUrl": "https://example.com/original-project",
  "publishedUtc": "REPLACE_WITH_ACTUAL_ISO_8601_PUBLICATION_TIME",
  "buyer": "REPLACE_WITH_VERIFIED_BUYER",
  "designation": "REPLACE_WITH_CURRENT_ROLE",
  "company": "REPLACE_WITH_VERIFIED_COMPANY",
  "country": "India",
  "city": "",
  "buyerProfile": "https://example.com/team/buyer",
  "companyUrl": "https://example.com",
  "companyProfile": "",
  "companySize": "",
  "category": "Web development",
  "requirement": "REPLACE_WITH_VERIFIED_SCOPE",
  "engagement": "Project",
  "access": "Free",
  "statedBudget": "",
  "workEmail": "",
  "businessPhone": "",
  "contactEvidence": "",
  "verificationEvidence": "REPLACE_WITH_OBSERVED_EVIDENCE_AND_LINKS",
  "priority": "Medium",
  "originalConfirmed": false,
  "openProject": false,
  "buyerVerified": false,
  "companyVerified": false,
  "authorityVerified": false,
  "agencyEligible": false
}
```

False gates are intentional placeholders. Do not set them true without actually inspecting evidence. The original publication must fall within the past 24h when submitted.

CRM update contract (send the exact `version` returned by the latest lead detail):

```json
{"stage":"Contacted","owner":"Example owner","followUpUtc":null,"dealValue":null,"dealCurrency":"INR","notes":"Manual review note","version":"REPLACE_WITH_BASE64_ROWVERSION"}
```

Scheduler settings:

```json
{"enabled":true,"intervalMinutes":60,"pagesPerQuery":1,"queriesPerMarket":2}
```

Enabling requires a configured and authorized search key. Counts in run logs are research hits, not qualified projects. Failed/blocked runs may retain partial results. See README for build and setup.
