using System.Collections.Generic;

namespace jewelry.Model.Receipt.Gem.Inbound
{
    public class PreviewInboundPlanLinkRequest
    {
        public int Type { get; set; }
        public string? JobNoOrPO { get; set; }
        public List<PreviewInboundPlanLinkGem> Gems { get; set; } = new List<PreviewInboundPlanLinkGem>();
    }

    public class PreviewInboundPlanLinkGem
    {
        public string Code { get; set; } = null!;
        public decimal ReceiveQty { get; set; }
        public decimal ReceiveQtyWeight { get; set; }
    }

    public class PreviewInboundPlanLinkResponse
    {
        public PreviewInboundPlanLinkPlan? Plan { get; set; }
        public string? PlanIssue { get; set; }
        public List<PreviewInboundPlanLinkItem> Items { get; set; } = new List<PreviewInboundPlanLinkItem>();
    }

    public class PreviewInboundPlanLinkPlan
    {
        public int ProductionPlanId { get; set; }
        public string Wo { get; set; } = null!;
        public int WoNumber { get; set; }
        public int Status { get; set; }
        public string? StatusName { get; set; }
    }

    public class PreviewInboundPlanLinkItem
    {
        public string Code { get; set; } = null!;
        public decimal ReceiveQty { get; set; }
        public decimal ReceiveWeight { get; set; }
        public string Result { get; set; } = null!;
        public string? ItemNo { get; set; }
        public string? OutboundRunning { get; set; }
        public decimal RowQty { get; set; }
        public decimal RowWeight { get; set; }
        public decimal RemainQty { get; set; }
        public decimal RemainWeight { get; set; }
    }

    public class InboundExpectedLink
    {
        public string ItemNo { get; set; } = null!;
        public string Code { get; set; } = null!;
        public decimal ExpectedQty { get; set; }
        public decimal ExpectedWeight { get; set; }
    }
}
