public class TicketRefsTests
{
    static int[] Refs(string message) => TicketRefs.Declared(message, "owner/this-repo").Order().ToArray();

    // The four kinds of false start seen on the board: each starts nothing.

    [Theory]
    [InlineData("chore: bump the worker (other-repo #12)")]
    [InlineData("chore: bump the worker (other-repo#12)")]
    public void Another_repos_number_is_a_citation(string message) => Assert.Empty(Refs(message));

    [Theory]
    [InlineData("chore: bump the worker (other-repo#12, #14)")]
    [InlineData("docs: pointer to other-org/other-repo#12 / #14")]
    [InlineData("chore: bump the worker\n\nRefs other-repo#12, #14")]
    public void Bare_number_after_a_cross_repo_cite_stays_with_it(string message) => Assert.Empty(Refs(message));

    [Fact]
    public void Pin_commit_citing_another_repos_pull_requests() =>
        Assert.Empty(Refs("fix(ci): pin runner to #31 candidate\n\n- #29 superseded: it failed on start (other-repo #30)"));

    [Theory]
    [InlineData("docs: plan chopped into board epics #40-#44; pointer note replaces the plan text")]
    [InlineData("docs: pointer reflects the epic split (#20/#21/#22)")]
    [InlineData("docs: chop research to cards (epic #20 + 6 stories + 1 in #21)")]
    public void Pointer_commit_listing_epics(string message) => Assert.Empty(Refs(message));

    // What keeps working for the pushing repo's own tickets.

    [Theory]
    [InlineData("fix: bound the retry (#12)", new[] { 12 })]
    [InlineData("feat(#12): add the retry", new[] { 12 })]
    [InlineData("fix: bound the retry (#12, #14)", new[] { 12, 14 })]
    [InlineData("fix: bound the retry (#12 #14)", new[] { 12, 14 })]
    [InlineData("fix: bound the retry #12", new[] { 12 })]
    [InlineData("fix: bound the retry #12 #14", new[] { 12, 14 })]
    [InlineData("fix: bound the retry\n\nFixes #12", new[] { 12 })]
    [InlineData("fix: bound the retry\n\nCloses #12, resolves #14", new[] { 12, 14 })]
    [InlineData("fix: bound the retry\n\nRefs: #12, #14", new[] { 12, 14 })]
    [InlineData("fix: bound the retry (#12) (#19)", new[] { 12, 19 })] // a squash merge appends the PR
    [InlineData("fix: bound the retry (This-Repo#12, #14)", new[] { 12, 14 })]
    [InlineData("fix: bound the retry\n\nFixes owner/this-repo#12", new[] { 12 })]
    [InlineData("fix: bound the retry (#12)\r\n\r\nReview of #26 found two gaps.", new[] { 12 })]
    public void Own_ticket_forms(string message, int[] expected) => Assert.Equal(expected, Refs(message));

    // Other citations; the first three started cards before.

    [Theory]
    [InlineData("style: brand colour (#1E90FF) on the button")]
    [InlineData("feat: parse catalogues (#17 phase 5)")]
    [InlineData("chore: bump the worker (retry the search, #14)")]
    [InlineData("Merge pull request #19 from owner/branch")]
    [InlineData("fix: bound the retry\n\nThe old guard came with #26; #27 is next.")]
    [InlineData("fix: encode quotes as &#34; in the export")]
    [InlineData("fix: bound the retry (#99999999999)")]
    [InlineData("fix: bound the retry (#١٢)")] // non-ASCII digits: no int, and no exception
    [InlineData("fix: bound the retry\n\nFixes #١٢")]
    public void Citations_start_nothing(string message) => Assert.Empty(Refs(message));
}
