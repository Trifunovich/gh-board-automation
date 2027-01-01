using System.Text.RegularExpressions;

// Which of the pushing repo's tickets a commit message starts. Only DECLARED numbers count:
//   (#12) or (#12, #14) anywhere in the subject line   fix: bound the retry (#12) · feat(#12): …
//   #12 or #12 #14 ending the subject line               fix: bound the retry #12
//   Fixes|Closes|Resolves|Refs #12 anywhere             Refs #12, #14
// The pushing repo's own name is allowed in front (this-repo#12, owner/this-repo#12 = #12).
// Every other #N is a citation and moves nothing: another repo's number (other-repo#12 or
// owner/repo#12, with the numbers chained to it: other-repo#12, #14), a group holding anything but
// numbers ((other-repo #12), (#12 phase 2)), ranges and slashes (#12-#14, #12/#13), prose, colours.
// Commit messages are untrusted input: NonBacktracking keeps every match linear in message size,
// and [0-9] (not \d, which takes any Unicode digit) keeps every number parseable as an int.
public static class TicketRefs
{
    const string List = @"#[0-9]{1,9}\b(?:[ \t,]+#[0-9]{1,9}\b)*";
    const RegexOptions Opts = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;

    static readonly Regex Cite = new(@"([\w./-]+)(#[0-9]+(?:[ \t,/&]+#[0-9]+)*)", Opts);
    static readonly Regex Group = new(@"\([ \t]*(" + List + @")[ \t]*\)", Opts);
    static readonly Regex Tail = new(@"(?:^|[ \t])(" + List + ")$", Opts);
    static readonly Regex Keyword = new(@"\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?|refs?):?[ \t]+(" + List + ")",
        Opts | RegexOptions.IgnoreCase);
    static readonly Regex Number = new("[0-9]+", Opts);

    public static IEnumerable<int> Declared(string message, string repoFullName)
    {
        var repoName = repoFullName[(repoFullName.IndexOf('/') + 1)..];
        // Another repo's cite becomes a word, not "": stripping it must not glue a keyword to the
        // number after it (Refs other-repo#5 #6 must not read as Refs #6).
        var text = Cite.Replace(message, m =>
            m.Groups[1].Value.Equals(repoName, StringComparison.OrdinalIgnoreCase)
            || m.Groups[1].Value.Equals(repoFullName, StringComparison.OrdinalIgnoreCase)
                ? m.Groups[2].Value : "cite");
        var subject = text.Split('\n', 2)[0].TrimEnd();
        return Group.Matches(subject).Concat(Tail.Matches(subject)).Concat(Keyword.Matches(text))
            .SelectMany(m => Number.Matches(m.Groups[1].Value))
            .Select(m => int.Parse(m.Value))
            .Distinct();
    }
}
