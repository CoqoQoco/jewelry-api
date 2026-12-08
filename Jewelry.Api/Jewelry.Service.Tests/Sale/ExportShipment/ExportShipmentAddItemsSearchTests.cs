using Jewelry.Data.Context;
using Jewelry.Data.Models.Jewelry;
using Jewelry.Service.Sale.ExportShipment;
using Jewelry.Service.Tests.Stock.Rfid;
using Microsoft.EntityFrameworkCore;
using ListModel = jewelry.Model.Stock.Product.List;

namespace Jewelry.Service.Tests.Sale.ExportShipment;

public class ExportShipmentAddItemsSearchTests
{
    private static JewelryContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<JewelryContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var context = new JewelryContext(options);

        context.TbtSku.AddRange(
            new TbtSku { SkuCode = "SKU1", ProductNameTh = "แหวนทอง", ProductNameEn = "Gold Ring", ProductNumber = "R-100", CreateBy = "t" },
            new TbtSku { SkuCode = "SKU2", ProductNameTh = "สร้อยคอ", ProductNameEn = "Necklace", ProductNumber = "N-200", CreateBy = "t" });
        context.TbtStockPiece.AddRange(
            Piece("DK20H001", "P-OLD-1", "SKU1", "ORG-1", "IN_STOCK"),
            Piece("DK20H002", "P-OLD-2", "SKU2", "ORG-2", "IN_STOCK"),
            Piece("DK20H003", "P-OLD-1", "SKU1", "ORG-3", "SOLD"));
        context.TbtExportShipment.Add(new TbtExportShipment
        {
            Running = "ES1", DocumentNumber = "D1", DocumentDate = DateTime.UtcNow, IsActive = true,
            CreateBy = "t", CreateDate = DateTime.UtcNow
        });
        context.SaveChanges();
        return context;
    }

    private static TbtStockPiece Piece(string stock, string code, string sku, string origin, string status) => new()
    {
        StockNumber = stock, ProductCode = code, SkuCode = sku, LocationCode = "L1", Status = status,
        StockNumberOrigin = origin, Qty = 1, CreateBy = "t"
    };

    private static ExportShipmentService CreateService(JewelryContext context) =>
        new(context, new StubHttpContextAccessor
        {
            HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext
            {
                User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                    new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, "tester") }, "test", System.Security.Claims.ClaimTypes.Name, null))
            }
        }, null!);

    private static async Task<List<string>> Add(ListModel.Search search)
    {
        using var context = CreateContext();
        await CreateService(context).AddItems(new jewelry.Model.Sale.ExportShipment.AddItems.Request { Running = "ES1", Search = search });
        return context.TbtExportShipmentItem.Select(x => x.StockNumber).OrderBy(x => x).ToList();
    }

    [Fact]
    public async Task Search_ByStockNumberOrigin()
    {
        Assert.Equal(new[] { "DK20H002" }, await Add(new ListModel.Search { StockNumberOrigin = "org-2" }));
    }

    [Fact]
    public async Task Search_ByProductNumber_MatchesSkuProductNumber()
    {
        Assert.Equal(new[] { "DK20H001" }, await Add(new ListModel.Search { ProductNumber = "r-100" }));
    }

    [Fact]
    public async Task Search_ByProductNameTh()
    {
        Assert.Equal(new[] { "DK20H002" }, await Add(new ListModel.Search { ProductNameTh = "สร้อย" }));
    }

    [Fact]
    public async Task Search_NeverAddsNonInStock_EvenIfPieceStatusSold()
    {
        var result = await Add(new ListModel.Search { PieceStatus = "SOLD" });
        Assert.Equal(new[] { "DK20H001", "DK20H002" }, result);
    }
}
