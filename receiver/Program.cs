using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var secret = Env("WEBHOOK_SECRET");
var pat = Env("BOARD_PAT");
var projectId = Env("PROJECT_ID", "PVT_kwHOA0AJF84Bea_P");
var statusField = Env("STATUS_FIELD", "PVTSSF_lAHOA0AJF84Bea_PzhY1WAs");
var optTodo = Env("OPT_TODO", "3a18ee1a");
var optInProgress = Env("OPT_INPROGRESS", "9f583197");
var optInReview = Env("OPT_INREVIEW", "7c45310b");
var optDone = Env("OPT_DONE", "55b6e017");
var optDeployed = Env("OPT_DEPLOYED", "b5de8661");
var startField = Env("START_FIELD", "PVTF_lAHOA0AJF84Bea_PzhY1cM0");

var http = new HttpClient { BaseAddress = new Uri("https://api.github.com/") };
http.DefaultRequestHeaders.Authorization = new("Bearer", pat);
http.DefaultRequestHeaders.UserAgent.ParseAdd("board-hook");

var closingRef = new Regex(@"(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?)\s+#(\d+)",
    RegexOptions.Compiled | RegexOptions.IgnoreCase);

var app = WebApplication.CreateBuilder(args).Build();
app.MapGet("/healthz", () => "ok");

app.MapPost("/webhook", async (HttpRequest req) =>
{
    var body = await new StreamReader(req.Body).ReadToEndAsync();
    if (!ValidSignature(req.Headers["X-Hub-Signature-256"], body))
        return Results.Unauthorized();

    var ev = req.Headers["X-GitHub-Event"].ToString();
    using var json = JsonDocument.Parse(body);
    var root = json.RootElement;

    // Board bookkeeping must never fail a delivery. An exception here used to escape as a 500,
    // which GitHub then redelivers — turning one bad reference into repeated failures and, worse,
    // hiding the cause behind a generic error. Log it and acknowledge; the board self-heals on the
    // next push, exactly like the graphify builder does.
    try
    {
    if (ev == "push")
    {
        var repo = root.GetProperty("repository").GetProperty("full_name").GetString()!;
        // Only the numbers a commit declares as its own work (TicketRefs.cs). Counting every #N
        // started cards for other repos' numbers and for pointer commits that merely list tickets.
        var nums = root.GetProperty("commits").EnumerateArray()
            .SelectMany(c => TicketRefs.Declared(c.GetProperty("message").GetString() ?? "", repo))
            .Distinct();
        foreach (var n in nums)
        {
            var item = await GetItem(repo, n);
            // Only promote fresh work; never demote a card already past In Progress, and never
            // touch a CLOSED issue. The closed check matters most on a merge push, which replays
            // every branch commit — so the "(#14)" in a commit that was just merged and closed
            // would otherwise re-open the card's status behind the merge. The status guard alone
            // cannot cover that: a freshly added item reads Status null and would sail through.
            if (item is { } i && !i.Closed && (i.Status is null || i.Status == optTodo))
            {
                await SetStatus(i.Id, optInProgress);
                // start of work: stamp Start once; a pre-planned date is never overwritten
                if (i.Start is null) await SetDate(i.Id, DateTime.UtcNow.ToString("yyyy-MM-dd"));
            }
        }
    }
    else if (ev == "pull_request")
    {
        var action = root.GetProperty("action").GetString();
        var pr = root.GetProperty("pull_request");
        if (action is "opened" or "ready_for_review" && !pr.GetProperty("draft").GetBoolean())
        {
            var repo = root.GetProperty("repository").GetProperty("full_name").GetString()!;
            var text = pr.GetProperty("title").GetString() + " " + pr.GetProperty("body").GetString();
            var nums = closingRef.Matches(text).Select(m => int.Parse(m.Groups[1].Value)).Distinct();
            foreach (var n in nums)
            {
                var item = await GetItem(repo, n);
                if (item is { } i && !i.Closed && i.Status != optDone && i.Status != optDeployed)
                    await SetStatus(i.Id, optInReview);
            }
        }
    }
    }
    catch (Exception ex)
    {
        app!.Logger.LogError(ex, "board update failed for {Event}", ev);
    }
    return Results.Ok();
});

app.Run();

string Env(string name, string? fallback = null) =>
    Environment.GetEnvironmentVariable(name) ?? fallback
    ?? throw new InvalidOperationException($"{name} not set");

bool ValidSignature(string? header, string body)
{
    if (header is null || !header.StartsWith("sha256=")) return false;
    var expected = Convert.ToHexStringLower(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));
    return CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(header[7..]));
}

async Task<JsonElement> GraphQl(string query, object variables, bool tolerateNotFound = false)
{
    var resp = await http.PostAsJsonAsync("graphql", new { query, variables });
    resp.EnsureSuccessStatusCode();
    var doc = await resp.Content.ReadFromJsonAsync<JsonElement>();
    if (doc.TryGetProperty("errors", out var errors))
    {
        // A NOT_FOUND alongside data is GitHub saying "that number isn't an issue" — which is the
        // normal answer for a PR number, and every merge commit carries one ("Merge pull request
        // #19 from ..."). Treating it as fatal made the receiver 500 on EVERY merge, so the cards
        // that merge was supposed to advance never moved. Data still comes back, with nulls.
        var onlyNotFound = errors.EnumerateArray().All(e =>
            e.TryGetProperty("type", out var t) && t.GetString() == "NOT_FOUND");
        if (!(tolerateNotFound && onlyNotFound))
            throw new InvalidOperationException(errors.ToString());
    }
    return doc.GetProperty("data");
}

// Finds the issue's item on our project (adding it if absent). Null if the number is not an issue
// (a PR number, or simply absent) — which is a routine answer, not an error.
async Task<(string Id, string? Status, string? Start, bool Closed)?> GetItem(string repoFullName, int number)
{
    var parts = repoFullName.Split('/');
    var data = await GraphQl(
        """
        query($o:String!,$r:String!,$n:Int!){repository(owner:$o,name:$r){issue(number:$n){
          id closed projectItems(first:20){nodes{id project{id}
            status: fieldValueByName(name:"Status"){... on ProjectV2ItemFieldSingleSelectValue{optionId}}
            start: fieldValueByName(name:"Start"){... on ProjectV2ItemFieldDateValue{date}}}}}}}
        """,
        new { o = parts[0], r = parts[1], n = number }, tolerateNotFound: true);
    if (data.GetProperty("repository").ValueKind == JsonValueKind.Null
        || data.GetProperty("repository").GetProperty("issue").ValueKind == JsonValueKind.Null)
        return null;
    var issue = data.GetProperty("repository").GetProperty("issue");
    var closed = issue.GetProperty("closed").GetBoolean();
    foreach (var node in issue.GetProperty("projectItems").GetProperty("nodes").EnumerateArray())
    {
        if (node.GetProperty("project").GetProperty("id").GetString() != projectId) continue;
        var fv = node.GetProperty("status");
        var status = fv.ValueKind == JsonValueKind.Null ? null : fv.GetProperty("optionId").GetString();
        var sv = node.GetProperty("start");
        var start = sv.ValueKind == JsonValueKind.Null ? null : sv.GetProperty("date").GetString();
        return (node.GetProperty("id").GetString()!, status, start, closed);
    }
    var added = await GraphQl(
        """
        mutation($p:ID!,$c:ID!){addProjectV2ItemById(input:{projectId:$p,contentId:$c}){item{id}}}
        """,
        new { p = projectId, c = issue.GetProperty("id").GetString() });
    return (added.GetProperty("addProjectV2ItemById").GetProperty("item").GetProperty("id").GetString()!,
        null, null, closed);
}

async Task SetStatus(string itemId, string optionId) =>
    await GraphQl(
        """
        mutation($p:ID!,$i:ID!,$f:ID!,$o:String!){updateProjectV2ItemFieldValue(
          input:{projectId:$p,itemId:$i,fieldId:$f,value:{singleSelectOptionId:$o}}){projectV2Item{id}}}
        """,
        new { p = projectId, i = itemId, f = statusField, o = optionId });

async Task SetDate(string itemId, string date) =>
    await GraphQl(
        """
        mutation($p:ID!,$i:ID!,$f:ID!,$d:Date!){updateProjectV2ItemFieldValue(
          input:{projectId:$p,itemId:$i,fieldId:$f,value:{date:$d}}){projectV2Item{id}}}
        """,
        new { p = projectId, i = itemId, f = startField, d = date });
