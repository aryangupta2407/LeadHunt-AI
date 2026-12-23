using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LeadHunt;

public static class Rules
{
    public static readonly string[] Markets = ["India", "United States", "United Kingdom", "Australia", "Singapore", "Malaysia", "United Arab Emirates", "Saudi Arabia", "Qatar", "Kuwait"];
    public static readonly string[] Stages = ["Qualified", "Contacted", "Replied", "Meeting", "Proposal", "Negotiation", "Won", "Lost", "Hold"];
    public static readonly string[] Categories = ["Web development", "Mobile apps", "Custom software", "CRM / ERP", "AI / Automation", "E-commerce", "Healthcare", "Hospitality", "Education / LMS", "Logistics", "Fintech", "HRMS / HRIS", "UI / UX", "API integration", "Digital marketing", "Other"];
    public static string Clean(string? value, int max) { var v = (value ?? "").Trim(); return v.Length > max ? v[..max] : v; }
    public static bool IsUrl(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 2000 && Uri.TryCreate(value, UriKind.Absolute, out var u) && (u.Scheme == "https" || u.Scheme == "http") && !string.IsNullOrEmpty(u.Host) && string.IsNullOrEmpty(u.UserInfo);
    public static string Canonical(string url)
    {
        if (!IsUrl(url)) throw new ArgumentException("A valid HTTP(S) source URL is required.");
        var u = new Uri(url);
        var host = u.IdnHost.ToLowerInvariant();
        if (host == "linkedin.com" || host.EndsWith(".linkedin.com", StringComparison.Ordinal))
        {
            var match = Regex.Match(u.AbsolutePath, @"(?:activity[-:]|urn%3Ali%3Aactivity%3A)(\d+)", RegexOptions.IgnoreCase);
            if (match.Success) return "linkedin:activity:" + match.Groups[1].Value;
        }
        var query = u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !x.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) && !x.StartsWith("trk=", StringComparison.OrdinalIgnoreCase) && !x.StartsWith("fbclid=", StringComparison.OrdinalIgnoreCase) && !x.StartsWith("gclid=", StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x, StringComparer.Ordinal);
        return host + (u.IsDefaultPort ? "" : ":" + u.Port) + u.AbsolutePath.TrimEnd('/') + "?" + string.Join('&', query);
    }
    public static string Key(string url) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(url))));
    public static bool IsFresh(DateTimeOffset published, DateTimeOffset now) => published <= now && published >= now.AddHours(-24);
    public static string? Validate(QualifyInput q, DateTimeOffset now)
    {
        if (!IsUrl(q.OriginalUrl) || !IsUrl(q.BuyerProfile) || !IsUrl(q.CompanyUrl)) return "Original requirement, buyer profile and company website URLs are required.";
        if (!IsFresh(q.PublishedUtc, now)) return "Original publication must be within the rolling 24 hours, not in the future.";
        if (!q.OriginalConfirmed || !q.OpenProject || !q.BuyerVerified || !q.CompanyVerified || !q.AuthorityVerified || !q.AgencyEligible) return "All six mandatory verification gates must pass.";
        if (!Markets.Contains(q.Country) || !Categories.Contains(q.Category)) return "Select a supported market and service category.";
        if (new[] { q.Buyer, q.Designation, q.Company, q.Requirement, q.VerificationEvidence }.Any(string.IsNullOrWhiteSpace)) return "Buyer, role, company, scope and verification evidence are required.";
        if (!string.IsNullOrWhiteSpace(q.CompanyProfile) && !IsUrl(q.CompanyProfile)) return "Company profile must be a valid URL.";
        if ((!string.IsNullOrWhiteSpace(q.WorkEmail) || !string.IsNullOrWhiteSpace(q.BusinessPhone)) && !IsUrl(q.ContactEvidence)) return "Contact evidence URL is required for supplied business contact details.";
        if (!string.IsNullOrWhiteSpace(q.WorkEmail) && !System.Net.Mail.MailAddress.TryCreate(q.WorkEmail, out _)) return "Invalid email format.";
        if (q.Access is not (null or "Free" or "Paid" or "Unknown")) return "Invalid access category.";
        return null;
    }
    // Protect CSV exports from spreadsheet formula injection.
    public static string Csv(string? value)
    {
        var v = value ?? "";
        if (v.TrimStart().StartsWith('=') || v.TrimStart().StartsWith('+') || v.TrimStart().StartsWith('-') || v.TrimStart().StartsWith('@') || v.StartsWith('\t') || v.StartsWith('\r')) v = "'" + v;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }
    public static IEnumerable<Keyword> SeedKeywords()
    {
        string[] tech = ["hospital website", "clinic appointment system", "patient portal", "hotel website", "hotel booking engine", "property management system", "channel manager", "mobile app developer", "website development agency", "software development team", "CRM implementation", "ERP integration", "HRIS platform", "learning management system", "marketplace development", "Shopify development", "logistics platform", "SaaS MVP", "AI agent development", "workflow automation", "chatbot integration", "API integration", "UI UX design", "fintech app", "white label technology partner"];
        string[] marketing = ["SEO agency", "local SEO", "Google Ads expert", "Meta Ads agency", "digital marketing agency", "performance marketing partner", "social media management", "PPC specialist", "media buying agency", "content marketing", "lead generation campaigns", "conversion tracking"];
        string[] intents = ["looking for", "we need", "can anyone recommend", "seeking", "inviting proposals for", "request for quotation for"];
        foreach (var item in new[] { (Group: "IT", Terms: tech), (Group: "Marketing", Terms: marketing) })
            foreach (var phrase in item.Terms)
                foreach (var intent in intents)
                    yield return new Keyword { Group = item.Group, Phrase = $"{intent} {phrase}" };
    }
}
