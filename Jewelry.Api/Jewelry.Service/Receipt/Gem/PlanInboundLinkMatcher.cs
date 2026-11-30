namespace Jewelry.Service.Receipt.Gem
{
    public static class PlanInboundLinkMatcher
    {
        public const decimal Eps = 0.0005m;

        public const string IssueNotFound = "NOT_FOUND";
        public const string IssueCompleted = "COMPLETED";
        public const string IssueNotReturnType = "NOT_RETURN_TYPE";
        public const string IssueNoJobRef = "NO_JOB_REF";

        public const string LinkFull = "LINK_FULL";
        public const string LinkPartial = "LINK_PARTIAL";
        public const string NoRow = "NO_ROW";
        public const string MultipleRows = "MULTIPLE_ROWS";
        public const string OverRow = "OVER_ROW";
        public const string PairMismatch = "PAIR_MISMATCH";

        public readonly record struct GemInput(string Code, decimal Qty, decimal Weight);

        public readonly record struct PlanRow(
            string ItemNo, string GemCode, string? OutboundRunning, bool IsActive, decimal Qty, decimal Weight);

        public sealed record MatchItem(
            string Code, decimal ReceiveQty, decimal ReceiveWeight, string Result,
            string? ItemNo, string? OutboundRunning, decimal RowQty, decimal RowWeight,
            decimal RemainQty, decimal RemainWeight)
        {
            public bool IsLinkable => Result == LinkFull || Result == LinkPartial;
        }

        public static string? PlanIssue(int type, (string Wo, int WoNumber)? planRef, bool planFound, int planStatus)
        {
            if (type != 3) return IssueNotReturnType;
            if (!planRef.HasValue) return IssueNoJobRef;
            if (!planFound) return IssueNotFound;
            if (planStatus == PlanGemReturnRules.StatusCompleted || planStatus == PlanGemReturnRules.StatusMelted)
            {
                return IssueCompleted;
            }
            return null;
        }

        public static List<GemInput> Aggregate(IEnumerable<GemInput> gems)
        {
            return gems
                .Where(g => !string.IsNullOrEmpty(g.Code))
                .GroupBy(g => g.Code)
                .Select(g => new GemInput(g.Key, g.Sum(x => x.Qty), g.Sum(x => x.Weight)))
                .Where(g => g.Qty != 0 || g.Weight != 0)
                .ToList();
        }

        public static List<MatchItem> Match(IEnumerable<GemInput> gems, IEnumerable<PlanRow> rows)
        {
            var candidates = rows
                .Where(r => r.IsActive && !string.IsNullOrEmpty(r.OutboundRunning))
                .ToList();
            var result = new List<MatchItem>();

            foreach (var g in Aggregate(gems))
            {
                var matches = candidates.Where(r => r.GemCode == g.Code).ToList();
                if (matches.Count == 0)
                {
                    result.Add(new MatchItem(g.Code, g.Qty, g.Weight, NoRow, null, null, 0, 0, 0, 0));
                    continue;
                }
                if (matches.Count > 1)
                {
                    result.Add(new MatchItem(g.Code, g.Qty, g.Weight, MultipleRows, null, null, 0, 0, 0, 0));
                    continue;
                }

                var row = matches[0];
                MatchItem Make(string res, decimal remainQty, decimal remainWeight) =>
                    new MatchItem(g.Code, g.Qty, g.Weight, res, row.ItemNo, row.OutboundRunning,
                        row.Qty, row.Weight, remainQty, remainWeight);

                if (g.Qty < 0 || g.Weight < 0 || g.Qty > row.Qty + Eps || g.Weight > row.Weight + Eps)
                {
                    result.Add(Make(OverRow, row.Qty, row.Weight));
                    continue;
                }

                var remainQty = row.Qty - g.Qty;
                var remainWeight = row.Weight - g.Weight;
                var hasQty = row.Qty > 0;
                var hasWeight = row.Weight > 0;
                var qtyDone = !hasQty || remainQty <= Eps;
                var weightDone = !hasWeight || remainWeight <= Eps;

                if (hasQty && hasWeight && qtyDone != weightDone)
                {
                    result.Add(Make(PairMismatch, remainQty, remainWeight));
                    continue;
                }

                if (qtyDone && weightDone)
                {
                    result.Add(Make(LinkFull, 0, 0));
                }
                else
                {
                    result.Add(Make(LinkPartial, remainQty, remainWeight));
                }
            }
            return result;
        }

        public static bool SameValue(decimal a, decimal b) => Math.Abs(a - b) <= Eps;
    }
}
