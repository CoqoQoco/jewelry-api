using System.Reflection;
using Jewelry.Api.Controllers;
using Jewelry.Api.Controllers.Sale;
using Jewelry.Api.Extension;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Jewelry.Service.Tests.Security;

// TK202612030003: per-action permission checks on Invoice / ExportShipment / Customer / Worker controllers.
// The table below is the single source of truth; adding or removing an Http action requires updating it.
public class ControllerPermissionTests
{
    private static readonly Type[] Controllers =
    {
        typeof(InvoiceController), typeof(ExportShipmentController),
        typeof(CustomerController), typeof(WorkerController),
    };

    private static string[] P(params string[] p) => p;

    private static readonly string[] SaleView = P("sale:view");
    private static readonly string[] SaleCreate = P("sale:create");
    private static readonly string[] CustView = P("customer:view", "sale:view", "production:view");
    private static readonly string[] CustCreate = P("customer:create", "sale:create");
    private static readonly string[] WorkerView = P("worker:view");
    private static readonly string[] WorkerList = P("worker:view", "production:view", "stock-gem:view", "executive:view");
    private static readonly string[] GoldLossRead = P("worker:view", "production:view", "executive:view");
    private static readonly string[] WorkerEdit = P("worker:edit");
    private static readonly string[] ProdEdit = P("production:edit");

    private static readonly Dictionary<string, string[]> Expected = new()
    {
        ["InvoiceController.Create"] = SaleCreate,
        ["InvoiceController.CreateFromMaterialSale"] = SaleCreate,
        ["InvoiceController.Get"] = SaleView,
        ["InvoiceController.List"] = SaleView,
        ["InvoiceController.MoldSuggest"] = SaleView,
        ["InvoiceController.SaleTeamSuggest"] = SaleView,
        ["InvoiceController.Delete"] = SaleCreate,
        ["InvoiceController.CancelWithSaleOrder"] = SaleCreate,
        ["InvoiceController.CancelAndUnconfirm"] = SaleCreate,
        ["InvoiceController.GenerateInvoiceNumber"] = SaleCreate,
        ["InvoiceController.UpsertVersion"] = SaleCreate,
        ["InvoiceController.GetVersion"] = SaleView,
        ["InvoiceController.ListVersions"] = SaleView,
        ["InvoiceController.CreatePayment"] = SaleCreate,
        ["InvoiceController.GetPaymentList"] = SaleView,
        ["InvoiceController.DeletePayment"] = SaleCreate,
        ["InvoiceController.CreatePrintLog"] = SaleView,
        ["InvoiceController.ListPrintLogs"] = SaleView,

        ["ExportShipmentController.GenerateNumber"] = SaleCreate,
        ["ExportShipmentController.Upsert"] = SaleCreate,
        ["ExportShipmentController.Get"] = SaleView,
        ["ExportShipmentController.List"] = SaleView,
        ["ExportShipmentController.Delete"] = SaleCreate,
        ["ExportShipmentController.AddItems"] = SaleCreate,
        ["ExportShipmentController.RemoveItems"] = SaleCreate,

        ["CustomerController.Search"] = CustView,
        ["CustomerController.SearchCustomer"] = CustView,
        ["CustomerController.NextCode"] = CustCreate,
        ["CustomerController.CreateCustomer"] = CustCreate,
        ["CustomerController.UpdateCustomer"] = P("customer:edit", "sale:create"),

        ["WorkerController.GetWorkerProductionType"] = Array.Empty<string>(),
        ["WorkerController.Search"] = WorkerList,
        ["WorkerController.TrackingWorkerRequest"] = WorkerList,
        ["WorkerController.SearchWorkerActiveStatus"] = WorkerList,
        ["WorkerController.Create"] = P("worker:create"),
        ["WorkerController.Update"] = WorkerEdit,
        ["WorkerController.SearchWorkerWages"] = WorkerView,
        ["WorkerController.Report"] = WorkerView,
        ["WorkerController.ReportByWorker"] = WorkerView,
        ["WorkerController.SummeryReport"] = WorkerView,
        ["WorkerController.WagesByProcess"] = WorkerView,
        ["WorkerController.WagesMonthlyTrend"] = WorkerView,
        ["WorkerController.ListGoldLossSlip"] = GoldLossRead,
        ["WorkerController.GetGoldLossSlip"] = GoldLossRead,
        ["WorkerController.ReportGoldLossSlipByWorker"] = GoldLossRead,
        ["WorkerController.SearchGoldLossTangJobs"] = GoldLossRead,
        ["WorkerController.ListGoldLossTangSlip"] = GoldLossRead,
        ["WorkerController.ReportGoldLossTangByWorker"] = GoldLossRead,
        ["WorkerController.ReportGoldLossTangMonthly"] = GoldLossRead,
        ["WorkerController.GetGoldLossTangSlip"] = GoldLossRead,
        ["WorkerController.GetGoldLossTangLineOptions"] = GoldLossRead,
        ["WorkerController.CreateGoldLossSlip"] = WorkerEdit,
        ["WorkerController.CancelGoldLossSlip"] = WorkerEdit,
        ["WorkerController.CreateGoldLossTangSlip"] = ProdEdit,
        ["WorkerController.UpdateGoldLossTangSlip"] = ProdEdit,
        ["WorkerController.CancelGoldLossTangSlip"] = ProdEdit,
    };

    private static Dictionary<string, MethodInfo> Reflected() =>
        Controllers.SelectMany(t => t
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes(true).OfType<HttpMethodAttribute>().Any())
                .Select(m => (Key: $"{t.Name}.{m.Name}", Method: m)))
            .ToDictionary(x => x.Key, x => x.Method);

    private static HashSet<string> Actual(MethodInfo m) =>
        m.GetCustomAttributes<RequirePermissionAttribute>()
            .SelectMany(a => a.Policy!.Substring(RequirePermissionAttribute.PolicyPrefix.Length).Split('|'))
            .ToHashSet();

    [Fact]
    public void Table_And_ReflectedActions_AreTheSameSet()
    {
        var reflected = Reflected().Keys.ToHashSet();
        var table = Expected.Keys.ToHashSet();
        Assert.True(reflected.SetEquals(table),
            "Missing from table: " + string.Join(", ", reflected.Except(table)) +
            " | Extra in table: " + string.Join(", ", table.Except(reflected)));
    }

    [Fact]
    public void EveryAction_HasExactExpectedPermissionSet()
    {
        var reflected = Reflected();
        var errors = new List<string>();
        foreach (var (key, expected) in Expected)
        {
            if (!reflected.TryGetValue(key, out var m)) continue;
            if (expected.Length == 0) continue;
            var actual = Actual(m);
            if (!actual.SetEquals(expected))
                errors.Add($"{key}: expected [{string.Join(",", expected)}] actual [{string.Join(",", actual)}]");
        }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }

    [Fact]
    public void GetWorkerProductionType_HasNoRequirePermission()
    {
        var m = Reflected()["WorkerController.GetWorkerProductionType"];
        Assert.Empty(m.GetCustomAttributes<RequirePermissionAttribute>());
    }
}
