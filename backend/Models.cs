using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace LeadHunt;

// All timestamps are stored as UTC. Search hits are NOT qualified leads.
public sealed class Candidate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(64)] public string UrlKey { get; set; } = "";
    [MaxLength(2000)] public string SourceUrl { get; set; } = "";
    [MaxLength(500)] public string Title { get; set; } = "";
    [MaxLength(4000)] public string Snippet { get; set; } = "";
    [MaxLength(80)] public string Source { get; set; } = "Manual";
    [MaxLength(80)] public string MarketHint { get; set; } = "";
    public DateTimeOffset FirstSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    [MaxLength(30)] public string Status { get; set; } = "Research";
    [MaxLength(4000)] public string Analysis { get; set; } = "";
    [MaxLength(2000)] public string ReviewNote { get; set; } = "";
}

public sealed class Lead
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CandidateId { get; set; }
    [MaxLength(64)] public string OriginalKey { get; set; } = "";
    [MaxLength(2000)] public string OriginalUrl { get; set; } = "";
    public DateTimeOffset PublishedUtc { get; set; }
    public DateTimeOffset QualifiedUtc { get; set; } = DateTimeOffset.UtcNow;
    [MaxLength(160)] public string Buyer { get; set; } = "";
    [MaxLength(160)] public string Designation { get; set; } = "";
    [MaxLength(160)] public string Company { get; set; } = "";
    [MaxLength(80)] public string Country { get; set; } = "";
    [MaxLength(100)] public string City { get; set; } = "";
    [MaxLength(2000)] public string BuyerProfile { get; set; } = "";
    [MaxLength(2000)] public string CompanyUrl { get; set; } = "";
    [MaxLength(2000)] public string CompanyProfile { get; set; } = "";
    [MaxLength(80)] public string CompanySize { get; set; } = "";
    [MaxLength(80)] public string Category { get; set; } = "";
    [MaxLength(4000)] public string Requirement { get; set; } = "";
    [MaxLength(80)] public string Engagement { get; set; } = "Project";
    [MaxLength(20)] public string Access { get; set; } = "Free";
    [MaxLength(200)] public string StatedBudget { get; set; } = "";
    [MaxLength(254)] public string WorkEmail { get; set; } = "";
    [MaxLength(80)] public string BusinessPhone { get; set; } = "";
    [MaxLength(2000)] public string ContactEvidence { get; set; } = "";
    [MaxLength(4000)] public string VerificationEvidence { get; set; } = "";
    [MaxLength(20)] public string Priority { get; set; } = "Medium";
    [MaxLength(30)] public string Stage { get; set; } = "Qualified";
    [MaxLength(160)] public string Owner { get; set; } = "";
    public DateTimeOffset? FollowUpUtc { get; set; }
    public decimal? DealValue { get; set; }
    [MaxLength(3)] public string DealCurrency { get; set; } = "INR";
    [MaxLength(6000)] public string Draft { get; set; } = "";
    [MaxLength(4000)] public string Notes { get; set; } = "";
    [Timestamp] public byte[] Version { get; set; } = [];
}

public sealed class Activity
{
    public long Id { get; set; }
    public Guid LeadId { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    [MaxLength(30)] public string Kind { get; set; } = "Note";
    [MaxLength(4000)] public string Detail { get; set; } = "";
}

public sealed class Keyword
{
    public int Id { get; set; }
    [MaxLength(160)] public string Phrase { get; set; } = "";
    [MaxLength(20)] public string Group { get; set; } = "IT";
    public bool Enabled { get; set; } = true;
}

public sealed class SearchSettings
{
    public int Id { get; set; } = 1;
    public bool Enabled { get; set; }
    public int IntervalMinutes { get; set; } = 60;
    public int PagesPerQuery { get; set; } = 1;
    public int QueriesPerMarket { get; set; } = 2;
    public int Cursor { get; set; }
    public DateTimeOffset? NextRunUtc { get; set; }
}

public sealed class SearchRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset QueuedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedUtc { get; set; }
    public DateTimeOffset? FinishedUtc { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Queued";
    [MaxLength(30)] public string Trigger { get; set; } = "Manual";
    public int Queries { get; set; }
    public int Hits { get; set; }
    public int NewCandidates { get; set; }
    public int Duplicates { get; set; }
    public int Errors { get; set; }
    [MaxLength(2000)] public string Message { get; set; } = "";
}

public sealed class QueryLog
{
    public long Id { get; set; }
    public Guid RunId { get; set; }
    [MaxLength(500)] public string Query { get; set; } = "";
    [MaxLength(80)] public string Market { get; set; } = "";
    public int Page { get; set; }
    public int Hits { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "OK";
    [MaxLength(1000)] public string Error { get; set; } = "";
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LeadDb(DbContextOptions<LeadDb> options) : DbContext(options)
{
    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<Keyword> Keywords => Set<Keyword>();
    public DbSet<SearchSettings> Settings => Set<SearchSettings>();
    public DbSet<SearchRun> Runs => Set<SearchRun>();
    public DbSet<QueryLog> QueryLogs => Set<QueryLog>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<SearchSettings>().Property(x => x.Id).ValueGeneratedNever();
        b.Entity<Candidate>().HasIndex(x => x.UrlKey).IsUnique();
        b.Entity<Lead>().HasIndex(x => x.OriginalKey).IsUnique();
        b.Entity<Lead>().HasIndex(x => x.CandidateId).IsUnique();
        b.Entity<Lead>().HasOne<Candidate>().WithMany().HasForeignKey(x => x.CandidateId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Lead>().Property(x => x.DealValue).HasPrecision(18, 2);
        b.Entity<Lead>().HasIndex(x => new { x.Stage, x.FollowUpUtc });
        b.Entity<Activity>().HasOne<Lead>().WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<QueryLog>().HasOne<SearchRun>().WithMany().HasForeignKey(x => x.RunId);
        b.Entity<Keyword>().HasIndex(x => x.Phrase).IsUnique();
        b.Entity<SearchRun>().HasIndex(x => new { x.Status, x.QueuedUtc });
    }
}

public record CandidateInput(string SourceUrl, string? Title, string? Snippet, string? MarketHint);
public record ReviewInput(string Note, string Status);
public record QualifyInput(string OriginalUrl, DateTimeOffset PublishedUtc, string Buyer, string Designation,
    string Company, string Country, string? City, string BuyerProfile, string CompanyUrl, string? CompanyProfile,
    string? CompanySize, string Category, string Requirement, string? Engagement, string? Access,
    string? StatedBudget, string? WorkEmail, string? BusinessPhone, string? ContactEvidence,
    string VerificationEvidence, string? Priority, bool OriginalConfirmed, bool OpenProject, bool BuyerVerified,
    bool CompanyVerified, bool AuthorityVerified, bool AgencyEligible);
public record CrmInput(string Stage, string? Owner, DateTimeOffset? FollowUpUtc, decimal? DealValue,
    string? DealCurrency, string? Notes, string Version);
public record NoteInput(string Detail);
public record KeywordInput(string Phrase, string Group, bool Enabled = true);
public record SettingsInput(bool Enabled, int IntervalMinutes, int PagesPerQuery, int QueriesPerMarket);
public record LoginInput(string Password);
