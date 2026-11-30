using Jewelry.Service.Receipt.Gem;

namespace Jewelry.Service.Tests.Receipt;

public class PlanInboundLinkMatcherTests
{
    private static PlanInboundLinkMatcher.PlanRow Row(string item, string code, decimal qty, decimal weight,
        bool active = true, string? outbound = "PIO1")
        => new(item, code, outbound, active, qty, weight);

    private static PlanInboundLinkMatcher.GemInput G(string code, decimal qty, decimal weight) => new(code, qty, weight);

    private static PlanInboundLinkMatcher.MatchItem One(PlanInboundLinkMatcher.GemInput g, params PlanInboundLinkMatcher.PlanRow[] rows)
        => Assert.Single(PlanInboundLinkMatcher.Match(new[] { g }, rows));

    [Fact]
    public void Full_when_qty_and_weight_equal()
    {
        var m = One(G("A", 60, 0.161m), Row("i1", "A", 60, 0.161m));
        Assert.Equal(PlanInboundLinkMatcher.LinkFull, m.Result);
        Assert.Equal("i1", m.ItemNo);
        Assert.Equal(0, m.RemainQty);
    }

    [Fact]
    public void Partial_when_both_less()
    {
        var m = One(G("A", 20, 0.05m), Row("i1", "A", 60, 0.15m));
        Assert.Equal(PlanInboundLinkMatcher.LinkPartial, m.Result);
        Assert.Equal(40, m.RemainQty);
        Assert.Equal(0.10m, m.RemainWeight);
    }

    [Fact]
    public void No_row_when_code_missing()
        => Assert.Equal(PlanInboundLinkMatcher.NoRow, One(G("B", 1, 1), Row("i1", "A", 1, 1)).Result);

    [Fact]
    public void Inactive_or_no_outbound_rows_ignored()
    {
        Assert.Equal(PlanInboundLinkMatcher.NoRow, One(G("A", 1, 1), Row("i1", "A", 1, 1, active: false)).Result);
        Assert.Equal(PlanInboundLinkMatcher.NoRow, One(G("A", 1, 1), Row("i1", "A", 1, 1, outbound: null)).Result);
    }

    [Fact]
    public void Multiple_rows_not_linked()
        => Assert.Equal(PlanInboundLinkMatcher.MultipleRows,
            One(G("A", 1, 1), Row("i1", "A", 1, 1), Row("i2", "A", 1, 1)).Result);

    [Fact]
    public void Over_row_by_qty_or_weight()
    {
        Assert.Equal(PlanInboundLinkMatcher.OverRow, One(G("A", 11, 1), Row("i1", "A", 10, 1)).Result);
        Assert.Equal(PlanInboundLinkMatcher.OverRow, One(G("A", 10, 1.1m), Row("i1", "A", 10, 1)).Result);
    }

    [Fact]
    public void Negative_qty_or_weight_is_over_row()
    {
        Assert.Equal(PlanInboundLinkMatcher.OverRow, One(G("A", -1, 0.5m), Row("i1", "A", 10, 1)).Result);
        Assert.Equal(PlanInboundLinkMatcher.OverRow, One(G("A", 5, -0.5m), Row("i1", "A", 10, 1)).Result);
        Assert.Equal(PlanInboundLinkMatcher.OverRow, One(G("A", -1, 0), Row("i1", "A", 10, 0)).Result);
    }

    [Fact]
    public void Negative_after_aggregation_is_over_row()
    {
        var r = PlanInboundLinkMatcher.Match(new[] { G("A", 3, 0.1m), G("A", -5, -0.2m) }, new[] { Row("i1", "A", 10, 1) });
        Assert.Equal(PlanInboundLinkMatcher.OverRow, Assert.Single(r).Result);
    }

    [Fact]
    public void Pair_mismatch_when_one_full_one_partial()
    {
        Assert.Equal(PlanInboundLinkMatcher.PairMismatch, One(G("A", 10, 0.5m), Row("i1", "A", 10, 1)).Result);
        Assert.Equal(PlanInboundLinkMatcher.PairMismatch, One(G("A", 5, 1), Row("i1", "A", 10, 1)).Result);
    }

    [Fact]
    public void Row_with_zero_weight_ignores_weight_dimension()
    {
        Assert.Equal(PlanInboundLinkMatcher.LinkFull, One(G("A", 10, 0), Row("i1", "A", 10, 0)).Result);
        Assert.Equal(PlanInboundLinkMatcher.LinkPartial, One(G("A", 4, 0), Row("i1", "A", 10, 0)).Result);
    }

    [Fact]
    public void Duplicate_codes_are_summed_before_matching()
    {
        var r = PlanInboundLinkMatcher.Match(new[] { G("A", 30, 0.08m), G("A", 30, 0.081m) }, new[] { Row("i1", "A", 60, 0.161m) });
        var m = Assert.Single(r);
        Assert.Equal(PlanInboundLinkMatcher.LinkFull, m.Result);
        Assert.Equal(60, m.ReceiveQty);
    }

    [Fact]
    public void Weight_within_eps_counts_as_equal()
        => Assert.Equal(PlanInboundLinkMatcher.LinkFull, One(G("A", 10, 0.9996m), Row("i1", "A", 10, 1)).Result);

    [Fact]
    public void Each_code_matched_independently()
    {
        var r = PlanInboundLinkMatcher.Match(new[] { G("A", 1, 1), G("B", 1, 1) }, new[] { Row("i1", "A", 1, 1) });
        Assert.Equal(2, r.Count);
        Assert.Equal(PlanInboundLinkMatcher.LinkFull, r[0].Result);
        Assert.Equal(PlanInboundLinkMatcher.NoRow, r[1].Result);
    }

    [Fact]
    public void Plan_issue_cases()
    {
        var pr = ("6911008", 9);
        Assert.Equal(PlanInboundLinkMatcher.IssueNotReturnType, PlanInboundLinkMatcher.PlanIssue(2, pr, true, 50));
        Assert.Equal(PlanInboundLinkMatcher.IssueNoJobRef, PlanInboundLinkMatcher.PlanIssue(3, null, false, 0));
        Assert.Equal(PlanInboundLinkMatcher.IssueNotFound, PlanInboundLinkMatcher.PlanIssue(3, pr, false, 0));
        Assert.Equal(PlanInboundLinkMatcher.IssueCompleted, PlanInboundLinkMatcher.PlanIssue(3, pr, true, 100));
        Assert.Equal(PlanInboundLinkMatcher.IssueCompleted, PlanInboundLinkMatcher.PlanIssue(3, pr, true, 500));
        Assert.Null(PlanInboundLinkMatcher.PlanIssue(3, pr, true, 50));
    }
}
