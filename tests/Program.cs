using LeadHunt;
int count = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    count++;
    Console.WriteLine("PASS: " + name);
}
var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
Check(Rules.IsFresh(now.AddHours(-24), now), "Inclusive 24h boundary");
Check(!Rules.IsFresh(now.AddHours(-24).AddSeconds(-1), now), "Stale publication excluded");
Check(!Rules.IsFresh(now.AddMinutes(1), now), "Future timestamp excluded");
Check(Rules.Key("https://www.linkedin.com/posts/example-activity-1234567890-xyz?utm_source=x") == Rules.Key("https://www.linkedin.com/feed/update/urn:li:activity:1234567890/"), "LinkedIn activity dedupe");
Check(Rules.Key("https://example.com/project?id=42&utm_source=a") == Rules.Key("https://example.com/project?id=42&utm_source=b"), "Tracking parameter dedupe");
Check(Rules.Key("https://example.com/project?id=42") != Rules.Key("https://example.com/project?id=43"), "Distinct project IDs");
Check(!Rules.IsUrl("javascript:alert(1)"), "Unsafe scheme rejected");
Check(Rules.Csv("=1+1").StartsWith("\"'"), "CSV formula injection protection");
var keywords = Rules.SeedKeywords().Select((k, i) => { k.Id = i + 1; return k; }).ToArray();
Check(keywords.Length == 222, "222 seeded keyword combinations");
var plan = QueryPlanner.Build(keywords, 0, 4);
Check(plan.Count == 40 && plan.Select(x => x.Market).Distinct().Count() == 10, "Ten-market four-query plan");
Check(plan.Count(x => x.Query.StartsWith("site:linkedin.com/posts/")) == 20, "Public LinkedIn and broad search coverage");
Check(QueryPlanner.Build(keywords, 10, 2).First().Query != QueryPlanner.Build(keywords, 0, 2).First().Query, "Keyword rotation");
var qualified = new QualifyInput("https://example.com/project", now.AddHours(-1), "Example Buyer", "Director", "Example Co", "India", "", "https://example.com/team/buyer", "https://example.com", null, "", "Web development", "Website rebuild", "Project", "Free", null, null, null, null, "Reviewer checked original timestamp, buyer role, company and open project; see supplied links.", "Medium", true, true, true, true, true, true);
Check(Rules.Validate(qualified, now) == null, "Fully attested synthetic qualification");
Check(Rules.Validate(qualified with { BuyerVerified = false }, now) != null, "Mandatory buyer gate");
Check(Rules.Validate(qualified with { PublishedUtc = now.AddHours(-25) }, now) != null, "Stale requirement blocked");
Check(Rules.Validate(qualified with { WorkEmail = "buyer@example.com" }, now) != null, "Contact evidence required");
Check(Rules.Validate(qualified with { Country = "France" }, now) != null, "Target geography enforced");
Console.WriteLine($"{count} rule checks passed. These tests are synthetic, not actual leads.");
