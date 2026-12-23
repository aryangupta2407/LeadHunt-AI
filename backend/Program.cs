using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using LeadHunt;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var password = builder.Configuration["Admin:Password"];
if (string.IsNullOrWhiteSpace(password) || password.Length < 12) throw new InvalidOperationException("Set Admin__Password to a unique password of at least 12 characters.");
var connection = builder.Configuration.GetConnectionString("LeadDb") ?? throw new InvalidOperationException("Set ConnectionStrings__LeadDb.");
builder.Services.AddDbContext<LeadDb>(o => o.UseSqlServer(connection));
builder.Services.AddHttpClient<ISearchProvider, BraveSearch>(c => c.Timeout = TimeSpan.FromSeconds(35));
builder.Services.AddHttpClient<AiService>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<DiscoveryService>();
builder.Services.AddHostedService<Scheduler>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "LeadHunt.Session";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Configuration.GetValue<bool>("Admin:SecureCookie") ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = false;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddFixedWindowLimiter("login", x => { x.PermitLimit = 8; x.Window = TimeSpan.FromMinutes(1); x.QueueLimit = 0; });
    o.AddFixedWindowLimiter("ai", x => { x.PermitLimit = 12; x.Window = TimeSpan.FromMinutes(1); x.QueueLimit = 0; });
});
builder.Services.AddProblemDetails();
var app = builder.Build();
app.UseExceptionHandler();
app.UseRouting();
// Same-origin browser UI, no CORS. Custom header on mutating requests blocks cross-site forms.
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Cache-Control"] = "no-store";
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && ctx.Request.Headers["X-LeadHunt"] != "1")
    { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsJsonAsync(new { error = "Missing same-origin request header." }); return; }
    await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Local MVP bootstrap. Replace EnsureCreated with reviewed EF migrations for production upgrades.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LeadDb>();
    for (var attempt = 0; ; attempt++)
    {
        try { await db.Database.EnsureCreatedAsync(); break; }
        catch when (attempt < 14) { await Task.Delay(TimeSpan.FromSeconds(5)); }
    }
    if (!await db.Settings.AnyAsync()) db.Settings.Add(new SearchSettings());
    if (!await db.Keywords.AnyAsync()) db.Keywords.AddRange(Rules.SeedKeywords());
    await db.SaveChangesAsync();
}

app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));
app.MapPost("/api/login", async Task<IResult> (LoginInput input, HttpContext ctx) =>
{
    if (string.IsNullOrEmpty(input.Password) || input.Password.Length > 1024) return Results.Unauthorized();
    var given = SHA256.HashData(Encoding.UTF8.GetBytes(input.Password));
    var expected = SHA256.HashData(Encoding.UTF8.GetBytes(password));
    if (!CryptographicOperations.FixedTimeEquals(given, expected)) return Results.Unauthorized();
    var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "Admin"), new Claim(ClaimTypes.Role, "Admin") }, CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    return Results.Ok(new { name = "Admin" });
}).RequireRateLimiting("login");
var api = app.MapGroup("/api").RequireAuthorization();
api.MapGet("/session", (HttpContext ctx) => Results.Ok(new { name = ctx.User.Identity?.Name }));
api.MapPost("/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.Ok(); });
api.MapGet("/options", () => Results.Ok(new { markets = Rules.Markets, stages = Rules.Stages, categories = Rules.Categories }));
api.MapGet("/overview", async (LeadDb db, ISearchProvider search, AiService ai, CancellationToken ct) =>
{
    var now = DateTimeOffset.UtcNow;
    var cutoff = now.AddHours(-24);
    var leads = db.Leads.AsNoTracking();
    var active = leads.Where(x => x.Stage != "Hold" && x.Stage != "Lost");
    var recent = active.Where(x => x.PublishedUtc >= cutoff && x.PublishedUtc <= now);
    return Results.Ok(new
    {
        totalLeads = await leads.CountAsync(ct), freshLeads = await recent.CountAsync(ct),
        highPriority = await active.CountAsync(x => x.Priority == "High", ct),
        research = await db.Candidates.CountAsync(x => x.Status == "Research", ct),
        review = await db.Candidates.CountAsync(x => x.Status == "Needs Review", ct),
        paid = await active.CountAsync(x => x.Access == "Paid", ct),
        emailReady = await active.CountAsync(x => x.WorkEmail != "", ct),
        due = await active.CountAsync(x => x.FollowUpUtc <= now && x.FollowUpUtc != null && x.Stage != "Won", ct),
        byStage = await leads.GroupBy(x => x.Stage).Select(x => new { name = x.Key, count = x.Count() }).ToListAsync(ct),
        byCountry = await recent.GroupBy(x => x.Country).Select(x => new { name = x.Key, count = x.Count() }).ToListAsync(ct),
        byService = await recent.GroupBy(x => x.Category).Select(x => new { name = x.Key, count = x.Count() }).ToListAsync(ct),
        settings = await db.Settings.AsNoTracking().SingleAsync(ct),
        lastRun = await db.Runs.AsNoTracking().OrderByDescending(x => x.QueuedUtc).FirstOrDefaultAsync(ct),
        searchConfigured = search.Configured, aiConfigured = ai.Configured, windowStartUtc = cutoff, windowEndUtc = now
    });
});
api.MapGet("/candidates", async (LeadDb db, string? status, string? q, int? page, int? size, CancellationToken ct) =>
{
    var query = db.Candidates.AsNoTracking();
    if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
    if (!string.IsNullOrWhiteSpace(q)) { var term = Rules.Clean(q, 200); query = query.Where(x => x.Title.Contains(term) || x.Snippet.Contains(term) || x.SourceUrl.Contains(term)); }
    var p = Math.Clamp(page ?? 1, 1, 100000); var n = Math.Clamp(size ?? 25, 1, 100);
    return Results.Ok(new { total = await query.CountAsync(ct), items = await query.OrderByDescending(x => x.LastSeenUtc).Skip((p - 1) * n).Take(n).ToListAsync(ct) });
});
api.MapPost("/candidates", async Task<IResult> (CandidateInput input, LeadDb db, CancellationToken ct) =>
{
    if (!Rules.IsUrl(input.SourceUrl)) return Bad("Valid source URL required.");
    var key = Rules.Key(input.SourceUrl);
    var existing = await db.Candidates.FirstOrDefaultAsync(x => x.UrlKey == key, ct);
    if (existing != null) return Results.Conflict(new { error = "Source already exists.", id = existing.Id });
    var candidate = new Candidate { UrlKey = key, SourceUrl = input.SourceUrl, Title = Rules.Clean(input.Title, 500), Snippet = Rules.Clean(input.Snippet, 4000), MarketHint = Rules.Clean(input.MarketHint, 80) };
    db.Candidates.Add(candidate);
    try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Results.Conflict(new { error = "Could not add; source may already exist." }); }
    return Results.Created($"/api/candidates/{candidate.Id}", candidate);
});
api.MapGet("/candidates/{id:guid}", async Task<IResult> (Guid id, LeadDb db, CancellationToken ct) =>
    await db.Candidates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) is Candidate c ? Results.Ok(c) : Results.NotFound());
api.MapPost("/candidates/{id:guid}/review", async Task<IResult> (Guid id, ReviewInput input, LeadDb db, CancellationToken ct) =>
{
    var c = await db.Candidates.FindAsync([id], ct);
    if (c == null) return Results.NotFound();
    if (c.Status == "Qualified") return Bad("Use the CRM Hold stage for an already qualified record.");
    if (input.Status is not ("Research" or "Needs Review" or "Rejected") || string.IsNullOrWhiteSpace(input.Note)) return Bad("Review status and reason required.");
    c.Status = input.Status; c.ReviewNote = Rules.Clean(input.Note, 2000); await db.SaveChangesAsync(ct); return Results.Ok(c);
});
api.MapPost("/candidates/{id:guid}/analyze", async Task<IResult> (Guid id, LeadDb db, AiService ai, CancellationToken ct) =>
{
    var c = await db.Candidates.FindAsync([id], ct);
    if (c == null) return Results.NotFound();
    if (!ai.Configured) return Bad("Configure AI__ApiKey and AI__Model first.");
    if (c.Source == "Public search" && !ai.CanAnalyzeSearch) return Bad("Enable AI__AllowSearchAnalysis only when your provider terms permit AI processing of retained search results.");
    try { c.Analysis = Rules.Clean(await ai.AnalyzeAsync(c, ct), 4000); await db.SaveChangesAsync(ct); return Results.Ok(c); }
    catch (HttpRequestException) { return Results.Problem("AI provider request failed; check configuration and quota.", statusCode: 502); }
}).RequireRateLimiting("ai");
api.MapPost("/candidates/{id:guid}/qualify", async Task<IResult> (Guid id, QualifyInput q, LeadDb db, CancellationToken ct) =>
{
    if (Rules.Validate(q, DateTimeOffset.UtcNow) is string error) return Bad(error);
    var candidate = await db.Candidates.FindAsync([id], ct);
    if (candidate == null) return Results.NotFound();
    if (candidate.Status == "Rejected") return Bad("Return rejected record to review with a documented reason first.");
    var key = Rules.Key(q.OriginalUrl);
    if (await db.Leads.AnyAsync(x => x.OriginalKey == key || x.CandidateId == id, ct)) return Results.Conflict(new { error = "This original project or candidate already has a lead." });
    var l = new Lead { CandidateId = id, OriginalKey = key, OriginalUrl = q.OriginalUrl, PublishedUtc = q.PublishedUtc.ToUniversalTime(),
        Buyer = Rules.Clean(q.Buyer, 160), Designation = Rules.Clean(q.Designation, 160), Company = Rules.Clean(q.Company, 160), Country = q.Country,
        City = Rules.Clean(q.City, 100), BuyerProfile = q.BuyerProfile, CompanyUrl = q.CompanyUrl, CompanyProfile = Rules.Clean(q.CompanyProfile, 2000),
        CompanySize = Rules.Clean(q.CompanySize, 80), Category = q.Category, Requirement = Rules.Clean(q.Requirement, 4000),
        Engagement = Rules.Clean(q.Engagement ?? "Project", 80), Access = q.Access ?? "Unknown", StatedBudget = Rules.Clean(q.StatedBudget, 200),
        WorkEmail = Rules.Clean(q.WorkEmail, 254), BusinessPhone = Rules.Clean(q.BusinessPhone, 80), ContactEvidence = Rules.Clean(q.ContactEvidence, 2000),
        VerificationEvidence = Rules.Clean(q.VerificationEvidence, 4000), Priority = q.Priority is "High" or "Low" ? q.Priority : "Medium" };
    candidate.Status = "Qualified";
    db.Leads.Add(l); db.Activities.Add(new Activity { LeadId = l.Id, Kind = "Qualified", Detail = "Admin attested original publication, open project, buyer, company, authority and agency eligibility." });
    try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Results.Conflict(new { error = "Lead could not be saved; check for duplicate source." }); }
    return Results.Created($"/api/leads/{l.Id}", l);
});
api.MapGet("/leads", async (LeadDb db, string? stage, string? country, string? category, string? access, string? q, bool? fresh, bool? due, int? page, int? size, CancellationToken ct) =>
{
    var query = db.Leads.AsNoTracking();
    var now = DateTimeOffset.UtcNow;
    if (fresh == true) query = query.Where(x => x.PublishedUtc >= now.AddHours(-24) && x.PublishedUtc <= now && x.Stage != "Hold" && x.Stage != "Lost");
    if (due == true) query = query.Where(x => x.FollowUpUtc != null && x.FollowUpUtc <= now && x.Stage != "Won" && x.Stage != "Lost" && x.Stage != "Hold");
    if (!string.IsNullOrWhiteSpace(stage)) query = query.Where(x => x.Stage == stage);
    if (!string.IsNullOrWhiteSpace(country)) query = query.Where(x => x.Country == country);
    if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category == category);
    if (!string.IsNullOrWhiteSpace(access)) query = query.Where(x => x.Access == access);
    if (!string.IsNullOrWhiteSpace(q)) { var term = Rules.Clean(q, 200); query = query.Where(x => x.Buyer.Contains(term) || x.Company.Contains(term) || x.Requirement.Contains(term)); }
    var p = Math.Clamp(page ?? 1, 1, 100000); var n = Math.Clamp(size ?? 25, 1, 100);
    return Results.Ok(new { total = await query.CountAsync(ct), items = await query.OrderByDescending(x => x.PublishedUtc).Skip((p - 1) * n).Take(n).ToListAsync(ct) });
});
api.MapGet("/leads/{id:guid}", async Task<IResult> (Guid id, LeadDb db, CancellationToken ct) =>
{
    var l = await db.Leads.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
    return l == null ? Results.NotFound() : Results.Ok(new { lead = l, activities = await db.Activities.AsNoTracking().Where(x => x.LeadId == id).OrderByDescending(x => x.CreatedUtc).Take(200).ToListAsync(ct) });
});
api.MapPut("/leads/{id:guid}/crm", async Task<IResult> (Guid id, CrmInput input, LeadDb db, CancellationToken ct) =>
{
    var l = await db.Leads.FindAsync([id], ct); if (l == null) return Results.NotFound();
    if (!Rules.Stages.Contains(input.Stage)) return Bad("Invalid pipeline stage.");
    if (input.DealValue is < 0 or > 9999999999999999m || (input.DealCurrency != null && !System.Text.RegularExpressions.Regex.IsMatch(input.DealCurrency, "^[A-Z]{3}$"))) return Bad("Invalid deal value or ISO currency.");
    if (Convert.ToBase64String(l.Version) != input.Version) return Results.Conflict(new { error = "Record changed; reopen and retry." });
    var old = l.Stage;
    l.Stage = input.Stage; l.Owner = Rules.Clean(input.Owner, 160); l.FollowUpUtc = input.FollowUpUtc?.ToUniversalTime(); l.DealValue = input.DealValue; l.DealCurrency = input.DealCurrency ?? "INR"; l.Notes = Rules.Clean(input.Notes, 4000);
    db.Activities.Add(new Activity { LeadId = l.Id, Kind = "CRM", Detail = $"Stage: {old} -> {l.Stage}; owner/follow-up/deal/notes saved." });
    try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "Record changed; reopen and retry." }); }
    return Results.Ok(l);
});
api.MapPost("/leads/{id:guid}/notes", async Task<IResult> (Guid id, NoteInput input, LeadDb db, CancellationToken ct) =>
{
    if (!await db.Leads.AnyAsync(x => x.Id == id, ct)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(input.Detail)) return Bad("Note required.");
    var a = new Activity { LeadId = id, Detail = Rules.Clean(input.Detail, 4000) }; db.Activities.Add(a); await db.SaveChangesAsync(ct); return Results.Ok(a);
});
api.MapPost("/leads/{id:guid}/draft", async Task<IResult> (Guid id, LeadDb db, AiService ai, CancellationToken ct) =>
{
    var l = await db.Leads.FindAsync([id], ct); if (l == null) return Results.NotFound();
    if (l.Stage is "Hold" or "Lost") return Bad("Held or lost leads are not eligible for outreach drafts.");
    if (ai.Configured)
    {
        try { l.Draft = Rules.Clean(await ai.DraftAsync(l, ct), 6000); }
        catch (HttpRequestException) { return Results.Problem("AI request failed; no draft saved.", statusCode: 502); }
    }
    else l.Draft = $"Subject: Exploring your {l.Category} requirement | Project discussion\n\nHi {l.Buyer},\n\nI came across your requirement for {l.Category} at {l.Company}. Our team would be happy to discuss your project scope and explore how our development expertise could support your goals.\n\nWould you be available for a brief introductory meeting to discuss your requirements and next steps?\n\nBest regards,\n[Your name / team]";
    await db.SaveChangesAsync(ct); return Results.Ok(new { draft = l.Draft, mode = ai.Configured ? "AI" : "Template" });
}).RequireRateLimiting("ai");
api.MapGet("/companies", async (LeadDb db, CancellationToken ct) => Results.Ok(await db.Leads.AsNoTracking().GroupBy(x => new { x.Company, x.Country, x.CompanyUrl, x.CompanySize }).Select(g => new { g.Key.Company, g.Key.Country, g.Key.CompanyUrl, g.Key.CompanySize, leads = g.Count() }).OrderBy(x => x.Company).Take(1000).ToListAsync(ct)));
api.MapGet("/contacts", async (LeadDb db, CancellationToken ct) => Results.Ok(await db.Leads.AsNoTracking().Select(x => new { x.Buyer, x.Company, x.Designation, x.WorkEmail, x.BusinessPhone, x.BuyerProfile, x.ContactEvidence }).Distinct().OrderBy(x => x.Buyer).Take(1000).ToListAsync(ct)));
api.MapGet("/keywords", async (LeadDb db, CancellationToken ct) => Results.Ok(await db.Keywords.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct)));
api.MapPost("/keywords", async Task<IResult> (KeywordInput input, LeadDb db, CancellationToken ct) =>
{
    var phrase = Rules.Clean(input.Phrase, 160);
    if (phrase.Length < 3 || input.Group is not ("IT" or "Marketing")) return Bad("Enter a keyword and a valid group.");
    if (await db.Keywords.AnyAsync(x => x.Phrase == phrase, ct)) return Results.Conflict(new { error = "Keyword already exists." });
    var k = new Keyword { Phrase = phrase, Group = input.Group, Enabled = input.Enabled }; db.Keywords.Add(k); await db.SaveChangesAsync(ct); return Results.Ok(k);
});
api.MapPut("/keywords/{id:int}", async Task<IResult> (int id, KeywordInput input, LeadDb db, CancellationToken ct) =>
{
    var k = await db.Keywords.FindAsync([id], ct); if (k == null) return Results.NotFound();
    var phrase = Rules.Clean(input.Phrase, 160); if (phrase.Length < 3 || input.Group is not ("IT" or "Marketing")) return Bad("Invalid keyword or group.");
    if (await db.Keywords.AnyAsync(x => x.Phrase == phrase && x.Id != id, ct)) return Results.Conflict(new { error = "Keyword already exists." });
    k.Phrase = phrase; k.Group = input.Group; k.Enabled = input.Enabled; await db.SaveChangesAsync(ct); return Results.Ok(k);
});
api.MapGet("/settings", async (LeadDb db, ISearchProvider search, AiService ai, CancellationToken ct) => Results.Ok(new { settings = await db.Settings.AsNoTracking().SingleAsync(ct), searchConfigured = search.Configured, aiConfigured = ai.Configured }));
api.MapPut("/settings", async Task<IResult> (SettingsInput input, LeadDb db, ISearchProvider search, CancellationToken ct) =>
{
    if (input.IntervalMinutes < 60 || input.IntervalMinutes > 1440 || input.PagesPerQuery is < 1 or > 3 || input.QueriesPerMarket is not (2 or 4)) return Bad("Interval 60-1440 minutes, 1-3 pages, 2 or 4 queries per market.");
    if (input.Enabled && !search.Configured) return Bad("Configure authorized search provider before enabling automatic jobs.");
    var s = await db.Settings.SingleAsync(ct); s.Enabled = input.Enabled; s.IntervalMinutes = input.IntervalMinutes; s.PagesPerQuery = input.PagesPerQuery; s.QueriesPerMarket = input.QueriesPerMarket; s.NextRunUtc = input.Enabled ? DateTimeOffset.UtcNow.AddMinutes(input.IntervalMinutes) : null; await db.SaveChangesAsync(ct); return Results.Ok(s);
});
api.MapPost("/runs", async Task<IResult> (LeadDb db, ISearchProvider search, CancellationToken ct) =>
{
    if (!search.Configured) return Bad("Search provider is not configured.");
    if (await db.Runs.AnyAsync(x => x.Status == "Queued" || x.Status == "Running", ct)) return Results.Conflict(new { error = "Search already queued or running." });
    var run = new SearchRun(); db.Runs.Add(run); await db.SaveChangesAsync(ct); return Results.Accepted($"/api/runs/{run.Id}", run);
});
api.MapGet("/runs", async (LeadDb db, CancellationToken ct) => Results.Ok(await db.Runs.AsNoTracking().OrderByDescending(x => x.QueuedUtc).Take(100).ToListAsync(ct)));
api.MapGet("/runs/{id:guid}", async Task<IResult> (Guid id, LeadDb db, CancellationToken ct) =>
{
    var run = await db.Runs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct); return run == null ? Results.NotFound() : Results.Ok(new { run, queries = await db.QueryLogs.AsNoTracking().Where(x => x.RunId == id).OrderBy(x => x.Id).ToListAsync(ct) });
});
api.MapGet("/export/leads.csv", async (LeadDb db, CancellationToken ct) =>
{
    var rows = await db.Leads.AsNoTracking().OrderByDescending(x => x.PublishedUtc).ToListAsync(ct);
    var csv = new StringBuilder("Lead ID,Original URL,Published UTC,Qualified UTC,Buyer,Role,Company,Country,City,Buyer Profile,Website,Company Profile,Company Size,Category,Requirement,Engagement,Access,Buyer Stated Budget,Work Email,Business Phone,Contact Evidence,Verification Evidence,Priority,CRM Stage,Owner,Follow Up UTC,Deal Value,Deal Currency,Outreach Draft,Notes\r\n");
    foreach (var l in rows) csv.AppendLine(string.Join(',', new string?[] { l.Id.ToString(), l.OriginalUrl, l.PublishedUtc.ToString("O"), l.QualifiedUtc.ToString("O"), l.Buyer, l.Designation, l.Company, l.Country, l.City, l.BuyerProfile, l.CompanyUrl, l.CompanyProfile, l.CompanySize, l.Category, l.Requirement, l.Engagement, l.Access, l.StatedBudget, l.WorkEmail, l.BusinessPhone, l.ContactEvidence, l.VerificationEvidence, l.Priority, l.Stage, l.Owner, l.FollowUpUtc?.ToString("O"), l.DealValue?.ToString(System.Globalization.CultureInfo.InvariantCulture), l.DealCurrency, l.Draft, l.Notes }.Select(Rules.Csv)));
    return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", "leadhunt-leads.csv");
});
app.Run();
static IResult Bad(string error) => Results.BadRequest(new { error });
