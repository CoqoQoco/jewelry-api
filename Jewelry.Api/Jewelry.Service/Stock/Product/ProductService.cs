using jewelry.Model.Constant;
using jewelry.Model.Exceptions;
using jewelry.Model.ProductionPlan.ProductionPlanGet;
using jewelry.Model.Stock.Product.Dashboard;
using Jewelry.Data.Context;
using Jewelry.Data.Models.Jewelry;
using Jewelry.Service.Base;
using Jewelry.Service.Helper;
using Jewelry.Service.ProductionPlan;
using Jewelry.Service.Stock;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Client;
using NetTopologySuite.Index.HPRtree;
using NPOI.SS.Formula.Atp;
using NPOI.Util;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Transactions;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory;

namespace Jewelry.Service.Stock.Product
{
    public class ProductService : BaseService, IProductService
    {

        private readonly string _admin = "@ADMIN";

        private readonly JewelryContext _jewelryContext;

        private IHostEnvironment _hostingEnvironment;
        private readonly IRunningNumber _runningNumberService;
        private readonly IProductionPlanService _productionPlanService;
        public ProductService(JewelryContext JewelryContext, IHttpContextAccessor httpContextAccessor,
            IHostEnvironment HostingEnvironment,
            IProductionPlanService ProductionPlanService,
            IRunningNumber runningNumberService) : base(JewelryContext, httpContextAccessor)
        {
            _jewelryContext = JewelryContext;
            _hostingEnvironment = HostingEnvironment;
            _runningNumberService = runningNumberService;
            _productionPlanService = ProductionPlanService;
        }

        public IQueryable<jewelry.Model.Stock.Product.List.Response> List(jewelry.Model.Stock.Product.List.Search request)
        {
            var pieces = _jewelryContext.TbtStockPiece
                .AsNoTracking()
                .Include(x => x.SkuCodeNavigation)
                .Include(x => x.TbtStockPieceMaterial)
                .AsQueryable();

            if (request.ReceiptType != null && request.ReceiptType.Any())
            {
                var receiptTypeArray = request.ReceiptType.ToArray();
                pieces = pieces.Where(x => receiptTypeArray.Contains(x.SkuCodeNavigation.ProductionType));
            }
            if (!string.IsNullOrEmpty(request.StockNumber))
            {
                var normalized = StockNumberSearch.Normalize(request.StockNumber);
                if (!string.IsNullOrEmpty(normalized))
                {
                    pieces = pieces.Where(x => x.StockNumber.Replace("-", "").Contains(normalized));
                }
            }
            if (!string.IsNullOrEmpty(request.StockNumberOrigin))
            {
                var normalizedOrigin = StockNumberSearch.Normalize(request.StockNumberOrigin);
                if (!string.IsNullOrEmpty(normalizedOrigin))
                {
                    pieces = pieces.Where(x => x.StockNumberOrigin != null && x.StockNumberOrigin.Replace("-", "").ToUpper().Contains(normalizedOrigin));
                }
            }
            if (!string.IsNullOrEmpty(request.Mold))
            {
                var moldUpper = request.Mold.ToUpper();
                pieces = pieces.Where(x => x.SkuCodeNavigation.MoldDesign != null && x.SkuCodeNavigation.MoldDesign.ToUpper().Contains(moldUpper));
            }
            if (!string.IsNullOrWhiteSpace(request.WoText))
            {
                var woKeyword = new string(request.WoText.Where(c => c != '-' && !char.IsWhiteSpace(c)).ToArray()).ToLower();
                if (woKeyword != "" && request.WoTextExact == true)
                {
                    var rawWo = request.WoText.Trim();
                    var dashIdx = rawWo.LastIndexOf('-');
                    string? woLeft = null;
                    int? woNum = null;
                    if (dashIdx > 0 && int.TryParse(rawWo.Substring(dashIdx + 1).Trim(), out var parsedNum))
                    {
                        woLeft = new string(rawWo.Substring(0, dashIdx).Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLower();
                        woNum = parsedNum;
                    }
                    pieces = pieces.Where(x =>
                        (x.Wo ?? "").Replace("-", "").Replace(" ", "").ToLower() == woKeyword
                        || (x.WoNumber != null
                            && ((x.Wo ?? "").Replace("-", "").Replace(" ", "").ToLower() + x.WoNumber.Value.ToString()) == woKeyword)
                        || (woNum != null && x.WoNumber == woNum && (x.Wo ?? "").Trim().ToLower() == woLeft));
                }
                else if (woKeyword != "")
                {
                    pieces = pieces.Where(x => ((x.Wo ?? "") + (x.WoNumber != null ? x.WoNumber.Value.ToString() : "")).ToLower().Contains(woKeyword));
                }
            }
            if (request.ProductType != null && request.ProductType.Any())
            {
                var productTypeArray = request.ProductType.ToArray();
                pieces = pieces.Where(x => productTypeArray.Contains(x.SkuCodeNavigation.ProductType));
            }
            if (request.Gold != null && request.Gold.Any())
            {
                var goldArray = request.Gold.ToArray();
                pieces = pieces.Where(x => goldArray.Contains(x.SkuCodeNavigation.ProductionType));
            }
            if (request.GoldSize != null && request.GoldSize.Any())
            {
                var goldSizeArray = request.GoldSize.ToArray();
                pieces = pieces.Where(x => goldSizeArray.Contains(x.SkuCodeNavigation.ProductionTypeSize));
            }
            if (request.LocationCodes != null && request.LocationCodes.Any())
            {
                var locationArray = request.LocationCodes.ToArray();
                // ล็อตเดียวหลายคลัง: มีชิ้นที่ไม่ SOLD อยู่คลังใดคลังหนึ่งที่เลือก (ล็อตที่ขายหมดแล้วใช้คลังหลักล่าสุด)
                pieces = pieces.Where(x =>
                    (x.Qty <= 0 && locationArray.Contains(x.LocationCode))
                    || _jewelryContext.TbtStockUnit.Any(u =>
                        u.StockNumber == x.StockNumber
                        && u.ProductCode == x.ProductCode
                        && u.Status != "SOLD"
                        && locationArray.Contains(u.LocationCode)));
            }
            if (!string.IsNullOrEmpty(request.ProductNumber))
            {
                var productNumberUpper = request.ProductNumber.ToUpper();
                pieces = pieces.Where(x => x.ProductCode.ToUpper().Contains(productNumberUpper));
            }
            if (request.ProductNumbers != null && request.ProductNumbers.Any())
            {
                var productNumbersArray = request.ProductNumbers.ToArray();
                pieces = pieces.Where(x => x.SkuCodeNavigation.ProductNumber != null
                    && productNumbersArray.Contains(x.SkuCodeNavigation.ProductNumber));
            }
            if (!string.IsNullOrEmpty(request.ProductNameTh))
            {
                pieces = pieces.Where(x => x.SkuCodeNavigation.ProductNameTh.Contains(request.ProductNameTh));
            }
            if (!string.IsNullOrEmpty(request.ProductNameEn))
            {
                pieces = pieces.Where(x => x.SkuCodeNavigation.ProductNameEn.Contains(request.ProductNameEn));
            }
            if (!string.IsNullOrEmpty(request.Size))
            {
                pieces = pieces.Where(x => x.SkuCodeNavigation.Size != null && x.SkuCodeNavigation.Size.Contains(request.Size));
            }
            if (!string.IsNullOrEmpty(request.ReceiptNumber))
            {
                pieces = pieces.Where(x => x.ReceiptNumber != null && x.ReceiptNumber.Contains(request.ReceiptNumber));
            }
            if (!string.IsNullOrEmpty(request.Keyword))
            {
                var keyword = request.Keyword;
                var normalizedKeyword = StockNumberSearch.Normalize(keyword);
                pieces = pieces.Where(x =>
                    (normalizedKeyword != "" && x.StockNumber.Replace("-", "").Contains(normalizedKeyword)) ||
                    x.ProductCode.Contains(keyword) ||
                    (x.SkuCodeNavigation.ProductNumber != null && x.SkuCodeNavigation.ProductNumber.Contains(keyword)) ||
                    x.SkuCodeNavigation.ProductNameEn.Contains(keyword) ||
                    x.SkuCodeNavigation.ProductNameTh.Contains(keyword) ||
                    (x.StockNumberOrigin != null && (x.StockNumberOrigin.Contains(keyword)
                        || (normalizedKeyword != "" && x.StockNumberOrigin.Replace("-", "").ToUpper().Contains(normalizedKeyword)))));
            }
            if (request.HasCostDetail.HasValue)
            {
                if (request.HasCostDetail.Value)
                {
                    pieces = pieces.Where(x => x.ProductCostDetail != null && x.ProductCostDetail != "");
                }
                else
                {
                    pieces = pieces.Where(x => x.ProductCostDetail == null || x.ProductCostDetail == "");
                }
            }
            if (!string.IsNullOrEmpty(request.PieceStatus))
            {
                pieces = pieces.Where(x => x.Status == request.PieceStatus);
            }

            if (request.PriceStatus == "NO_NORMAL")
            {
                pieces = pieces.Where(x => !((x.ProductCostDetail != null && x.ProductCostDetail != "") || x.TbtStockPieceCostVersion.Any()));
            }
            else if (request.PriceStatus == "HAS_QUICK")
            {
                pieces = pieces.Where(x => _jewelryContext.TbtStockPieceQuickPrice.Any(q => q.StockNumber == x.StockNumber && q.IsActive));
            }

            if (request.LastMoveFromLocations != null && request.LastMoveFromLocations.Any())
            {
                var lastMoveFromLocationArray = request.LastMoveFromLocations.ToArray();
                pieces = pieces.Where(x => x.TbtStockMovement.Any(m =>
                    m.RefDocType == "MoveLocation"
                    && m.FromLocation != null
                    && lastMoveFromLocationArray.Contains(m.FromLocation)
                    && m.MovementDate == x.TbtStockMovement
                        .Where(mm => mm.RefDocType == "MoveLocation")
                        .Max(mm => mm.MovementDate)));
            }
            if (!string.IsNullOrEmpty(request.LastMoveBy))
            {
                pieces = pieces.Where(x => x.TbtStockMovement.Any(m =>
                    m.RefDocType == "MoveLocation"
                    && m.CreateBy.Contains(request.LastMoveBy)
                    && m.MovementDate == x.TbtStockMovement
                        .Where(mm => mm.RefDocType == "MoveLocation")
                        .Max(mm => mm.MovementDate)));
            }
            if (request.LastMoveDateFrom.HasValue)
            {
                var lastMoveDateFrom = request.LastMoveDateFrom.Value.StartOfDayUtc();
                pieces = pieces.Where(x => x.TbtStockMovement
                    .Where(m => m.RefDocType == "MoveLocation")
                    .Max(m => (DateTime?)m.MovementDate) >= lastMoveDateFrom);
            }
            if (request.LastMoveDateTo.HasValue)
            {
                var lastMoveDateTo = request.LastMoveDateTo.Value.EndOfDayUtc();
                pieces = pieces.Where(x => x.TbtStockMovement
                    .Where(m => m.RefDocType == "MoveLocation")
                    .Max(m => (DateTime?)m.MovementDate) <= lastMoveDateTo);
            }

            if (request.Materials != null && request.Materials.Any(m => !string.IsNullOrWhiteSpace(m)))
            {
                var selectedMaterials = request.Materials
                    .Where(m => !string.IsNullOrWhiteSpace(m))
                    .Select(m => m.Trim())
                    .Distinct()
                    .ToList();

                var wantDiamond = selectedMaterials.Any(m => string.Equals(m, "DIAMOND", StringComparison.OrdinalIgnoreCase));
                var gemCodes = selectedMaterials
                    .Where(m => !string.Equals(m, "DIAMOND", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var gemMasters = gemCodes.Any()
                    ? _jewelryContext.TbmGem.AsNoTracking().Where(g => gemCodes.Contains(g.Code)).ToList()
                    : new List<TbmGem>();

                var gemTokensByCode = gemCodes.ToDictionary(
                    code => code,
                    code =>
                    {
                        var master = gemMasters.FirstOrDefault(g => g.Code == code);
                        var tokens = new List<string>();
                        if (master != null)
                        {
                            if (!string.IsNullOrEmpty(master.NameEn)) tokens.Add(master.NameEn.Trim().ToUpper());
                            if (!string.IsNullOrEmpty(master.Code)) tokens.Add(master.Code.Trim().ToUpper());
                        }
                        return tokens.Distinct().ToList();
                    });

                if (request.MaterialMatchAll != false)
                {
                    if (wantDiamond)
                    {
                        pieces = pieces.Where(x => x.TbtStockPieceMaterial.Any(m =>
                            m.Type.Trim().ToUpper() == "DIAMOND"
                            || (m.TypeCode != null && (m.TypeCode.Trim().ToUpper() == "DIAMOND" || m.TypeCode.Trim().ToUpper() == "DI"))));
                    }

                    foreach (var code in gemCodes)
                    {
                        var tokens = gemTokensByCode[code];
                        if (tokens.Count == 0)
                        {
                            pieces = pieces.Where(x => false);
                        }
                        else
                        {
                            pieces = pieces.Where(x => x.TbtStockPieceMaterial.Any(m =>
                                m.Type.Trim().ToUpper() == "GEM"
                                && m.TypeCode != null
                                && tokens.Contains(m.TypeCode.Trim().ToUpper())));
                        }
                    }
                }
                else
                {
                    var allTokens = gemCodes.SelectMany(code => gemTokensByCode[code]).Distinct().ToList();

                    if (!wantDiamond && allTokens.Count == 0)
                    {
                        pieces = pieces.Where(x => false);
                    }
                    else
                    {
                        pieces = pieces.Where(x => x.TbtStockPieceMaterial.Any(m =>
                            (wantDiamond && (m.Type.Trim().ToUpper() == "DIAMOND"
                                || (m.TypeCode != null && (m.TypeCode.Trim().ToUpper() == "DIAMOND" || m.TypeCode.Trim().ToUpper() == "DI"))))
                            || (allTokens.Count > 0 && m.Type.Trim().ToUpper() == "GEM" && m.TypeCode != null && allTokens.Contains(m.TypeCode.Trim().ToUpper()))));
                    }
                }
            }

            if (request.PriceMin.HasValue)
            {
                var priceMin = request.PriceMin.Value;
                pieces = pieces.Where(x => ((x.SkuCodeNavigation.DefaultPrice ?? 0) * (x.SkuCodeNavigation.TagPriceMultiplier ?? 1)) >= priceMin);
            }
            if (request.PriceMax.HasValue)
            {
                var priceMax = request.PriceMax.Value;
                pieces = pieces.Where(x => ((x.SkuCodeNavigation.DefaultPrice ?? 0) * (x.SkuCodeNavigation.TagPriceMultiplier ?? 1)) <= priceMax);
            }

            if (request.Pieces != null && request.Pieces.Count > 0)
            {
                if (request.Pieces.Count > 500)
                {
                    throw new HandleException("Pieces must not exceed 500");
                }

                var wanted = request.Pieces
                    .Where(p => !string.IsNullOrWhiteSpace(p.StockNumber) && !string.IsNullOrWhiteSpace(p.ProductCode))
                    .Select(p => (Stock: StockNumberSearch.Normalize(p.StockNumber), Code: p.ProductCode!.Trim()))
                    .ToHashSet();
                var rawStocks = request.Pieces
                    .Where(p => !string.IsNullOrWhiteSpace(p.StockNumber))
                    .Select(p => p.StockNumber!.Trim())
                    .Distinct()
                    .ToList();

                // ทางหลัก: เทียบเลขตามที่ส่งมาตรง ๆ (ใช้ index) — เลขที่ไม่เจอค่อย fallback เทียบแบบตัดขีด
                var candidates = _jewelryContext.TbtStockPiece
                    .AsNoTracking()
                    .Where(x => rawStocks.Contains(x.StockNumber))
                    .Select(x => new { x.StockNumber, x.ProductCode })
                    .ToList();
                var foundStocks = candidates.Select(c => StockNumberSearch.Normalize(c.StockNumber)).ToHashSet();
                var missingStock = wanted.Select(w => w.Stock).Where(n => !foundStocks.Contains(n)).Distinct().ToList();
                if (missingStock.Count > 0)
                {
                    candidates.AddRange(_jewelryContext.TbtStockPiece
                        .AsNoTracking()
                        .Where(x => missingStock.Contains(x.StockNumber.Replace("-", "")))
                        .Select(x => new { x.StockNumber, x.ProductCode })
                        .ToList());
                }

                var pieceKeys = candidates
                    .Where(c => wanted.Contains((StockNumberSearch.Normalize(c.StockNumber), c.ProductCode)))
                    .Select(c => c.StockNumber + "|" + c.ProductCode)
                    .Distinct()
                    .ToList();
                var keyStocks = candidates.Select(c => c.StockNumber).Distinct().ToList();

                pieces = pieces.Where(x => keyStocks.Contains(x.StockNumber));
                pieces = pieces.Where(x => pieceKeys.Contains(x.StockNumber + "|" + x.ProductCode));
            }

            var tagFilter = request.TagStatus?.Trim().ToLowerInvariant();
            if (tagFilter == "bound" || tagFilter == "unbound" || tagFilter == "partial")
            {
                // total = unit IN_STOCK/RESERVED (ล็อตไม่มี unit ใช้ FLOOR(qty)) · bound = unit ที่มีแท็ก active (ล็อตไม่มี unit นับแท็ก active ของล็อต)
                var ctx = _jewelryContext;
                if (tagFilter == "bound")
                {
                    pieces = pieces.Where(x =>
                        (ctx.TbtStockUnit.Any(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode)
                            ? ctx.TbtStockUnit.Count(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode && (u.Status == "IN_STOCK" || u.Status == "RESERVED"))
                            : (int)Math.Floor(x.Qty)) > 0
                        && (ctx.TbtStockUnit.Any(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode)
                            ? ctx.TbtStockUnit.Count(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode && (u.Status == "IN_STOCK" || u.Status == "RESERVED") && ctx.TbtStockPieceRfid.Any(r => r.UnitId == u.Id && r.IsActive))
                            : ctx.TbtStockPieceRfid.Count(r => r.StockNumber == x.StockNumber && r.ProductCode == x.ProductCode && r.IsActive))
                        >= (ctx.TbtStockUnit.Any(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode)
                            ? ctx.TbtStockUnit.Count(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode && (u.Status == "IN_STOCK" || u.Status == "RESERVED"))
                            : (int)Math.Floor(x.Qty)));
                }
                else if (tagFilter == "unbound")
                {
                    pieces = pieces.Where(x =>
                        (ctx.TbtStockUnit.Any(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode)
                            ? ctx.TbtStockUnit.Count(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode && (u.Status == "IN_STOCK" || u.Status == "RESERVED") && ctx.TbtStockPieceRfid.Any(r => r.UnitId == u.Id && r.IsActive))
                            : ctx.TbtStockPieceRfid.Count(r => r.StockNumber == x.StockNumber && r.ProductCode == x.ProductCode && r.IsActive)) == 0);
                }
                else
                {
                    pieces = pieces.Where(x =>
                        (ctx.TbtStockUnit.Any(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode)
                            ? ctx.TbtStockUnit.Count(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode && (u.Status == "IN_STOCK" || u.Status == "RESERVED") && ctx.TbtStockPieceRfid.Any(r => r.UnitId == u.Id && r.IsActive))
                            : ctx.TbtStockPieceRfid.Count(r => r.StockNumber == x.StockNumber && r.ProductCode == x.ProductCode && r.IsActive)) > 0
                        && (ctx.TbtStockUnit.Any(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode)
                            ? ctx.TbtStockUnit.Count(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode && (u.Status == "IN_STOCK" || u.Status == "RESERVED") && ctx.TbtStockPieceRfid.Any(r => r.UnitId == u.Id && r.IsActive))
                            : ctx.TbtStockPieceRfid.Count(r => r.StockNumber == x.StockNumber && r.ProductCode == x.ProductCode && r.IsActive))
                        < (ctx.TbtStockUnit.Any(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode)
                            ? ctx.TbtStockUnit.Count(u => u.StockNumber == x.StockNumber && u.ProductCode == x.ProductCode && (u.Status == "IN_STOCK" || u.Status == "RESERVED"))
                            : (int)Math.Floor(x.Qty)));
                }
            }

            if (request.IncludeLastMovement == true)
            {
                var responseWithMovement = from item in pieces
                               select new jewelry.Model.Stock.Product.List.Response()
                               {
                                   StockNumber = item.StockNumber,
                                   StockNumberOrigin = item.StockNumberOrigin,
                                   Status = item.Status,

                                   ReceiptNumber = item.ReceiptNumber,
                                   ReceiptDate = item.ReceiptDate ?? item.CreateDate,
                                   ReceiptType = item.ReceiptType,

                                   Mold = item.SkuCodeNavigation.MoldDesign ?? item.SkuCodeNavigation.Mold,

                                   Qty = item.Qty,
                                   QtyReserved = item.QtyReserved,
                                   QtyAvailable = item.Qty - item.QtyReserved > 0 ? item.Qty - item.QtyReserved : 0,
                                   ProductPrice = item.SkuCodeNavigation.DefaultPrice ?? 0,

                                   ProductNumber = item.SkuCodeNavigation.ProductNumber,
                                   ProductCode = item.ProductCode,
                                   ProductNameTh = item.SkuCodeNavigation.ProductNameTh,
                                   ProductNameEn = item.SkuCodeNavigation.ProductNameEn,

                                   ProductType = item.SkuCodeNavigation.ProductType,
                                   ProductTypeName = item.SkuCodeNavigation.ProductTypeName,

                                   ImageName = item.SkuCodeNavigation.ImageName,
                                   ImagePath = item.SkuCodeNavigation.ImagePath,

                                   Wo = item.Wo,
                                   WoNumber = item.WoNumber,
                                   WoText = string.IsNullOrEmpty(item.Wo) ? null : $"{item.Wo}{item.WoNumber.ToString()}",

                                   ProductionDate = item.ProductionDate ?? item.CreateDate,
                                   ProductionType = item.SkuCodeNavigation.ProductionType,
                                   ProductionTypeSize = item.SkuCodeNavigation.ProductionTypeSize,

                                   Size = item.SizeActual ?? item.SkuCodeNavigation.Size,
                                   EarringStemSize = item.SkuCodeNavigation.EarringStemSize,
                                   Location = item.LocationCode,
                                   Remark = item.Remark,

                                   CreateBy = item.CreateBy,
                                   CreateDate = item.CreateDate,
                                   UpdateDate = item.UpdateDate,
                                   UpdateBy = item.UpdateBy,

                                   TagPriceMultiplier = item.SkuCodeNavigation.TagPriceMultiplier ?? 1,
                                   HasNormalAppraisal = (item.ProductCostDetail != null && item.ProductCostDetail != "") || item.TbtStockPieceCostVersion.Any(),

                                   Materials = item.TbtStockPieceMaterial.Any()
                                       ? (from material in item.TbtStockPieceMaterial
                                          select new jewelry.Model.Stock.Product.List.Material()
                                          {
                                              Type = material.Type,
                                              TypeName = material.TypeName,
                                              TypeCode = material.TypeCode,
                                              TypeBarcode = material.TypeBarcode,
                                              TypeOrigin = material.TypeOrigin,
                                              Qty = material.Qty,
                                              QtyUnit = material.QtyUnit,
                                              Weight = material.Weight,
                                              WeightUnit = material.WeightUnit,
                                              Size = material.Size,
                                              Region = material.Region,
                                              Price = material.Price,
                                              PriceWeight = material.PriceWeight,
                                              UpdateDate = material.UpdateDate ?? material.CreateDate
                                          }).ToList()
                                       : new List<jewelry.Model.Stock.Product.List.Material>(),

                                   LastMoveFromLocation = item.TbtStockMovement
                                       .Where(m => m.RefDocType == "MoveLocation")
                                       .OrderByDescending(m => m.MovementDate)
                                       .Select(m => m.FromLocation).FirstOrDefault(),
                                   LastMoveFromLocationName = item.TbtStockMovement
                                       .Where(m => m.RefDocType == "MoveLocation")
                                       .OrderByDescending(m => m.MovementDate)
                                       .Select(m => m.FromLocationNavigation != null ? m.FromLocationNavigation.NameTh : null).FirstOrDefault(),
                                   LastMoveDate = item.TbtStockMovement
                                       .Where(m => m.RefDocType == "MoveLocation")
                                       .OrderByDescending(m => m.MovementDate)
                                       .Select(m => (DateTime?)m.MovementDate).FirstOrDefault(),
                                   LastMoveBy = item.TbtStockMovement
                                       .Where(m => m.RefDocType == "MoveLocation")
                                       .OrderByDescending(m => m.MovementDate)
                                       .Select(m => m.CreateBy).FirstOrDefault(),
                               };

                return responseWithMovement;
            }

            var response = from item in pieces
                           select new jewelry.Model.Stock.Product.List.Response()
                           {
                               StockNumber = item.StockNumber,
                               StockNumberOrigin = item.StockNumberOrigin,
                               Status = item.Status,

                               ReceiptNumber = item.ReceiptNumber,
                               ReceiptDate = item.ReceiptDate ?? item.CreateDate,
                               ReceiptType = item.ReceiptType,

                               Mold = item.SkuCodeNavigation.MoldDesign ?? item.SkuCodeNavigation.Mold,

                               Qty = item.Qty,
                               QtyReserved = item.QtyReserved,
                               QtyAvailable = item.Qty - item.QtyReserved > 0 ? item.Qty - item.QtyReserved : 0,
                               ProductPrice = item.SkuCodeNavigation.DefaultPrice ?? 0,

                               ProductNumber = item.SkuCodeNavigation.ProductNumber,
                               ProductCode = item.ProductCode,
                               ProductNameTh = item.SkuCodeNavigation.ProductNameTh,
                               ProductNameEn = item.SkuCodeNavigation.ProductNameEn,

                               ProductType = item.SkuCodeNavigation.ProductType,
                               ProductTypeName = item.SkuCodeNavigation.ProductTypeName,

                               ImageName = item.SkuCodeNavigation.ImageName,
                               ImagePath = item.SkuCodeNavigation.ImagePath,

                               Wo = item.Wo,
                               WoNumber = item.WoNumber,
                               WoText = string.IsNullOrEmpty(item.Wo) ? null : $"{item.Wo}{item.WoNumber.ToString()}",

                               ProductionDate = item.ProductionDate ?? item.CreateDate,
                               ProductionType = item.SkuCodeNavigation.ProductionType,
                               ProductionTypeSize = item.SkuCodeNavigation.ProductionTypeSize,

                               Size = item.SizeActual ?? item.SkuCodeNavigation.Size,
                               EarringStemSize = item.SkuCodeNavigation.EarringStemSize,
                               Location = item.LocationCode,
                               Remark = item.Remark,

                               CreateBy = item.CreateBy,
                               CreateDate = item.CreateDate,
                               UpdateDate = item.UpdateDate,
                               UpdateBy = item.UpdateBy,

                               TagPriceMultiplier = item.SkuCodeNavigation.TagPriceMultiplier ?? 1,
                               HasNormalAppraisal = (item.ProductCostDetail != null && item.ProductCostDetail != "") || item.TbtStockPieceCostVersion.Any(),

                               Materials = item.TbtStockPieceMaterial.Any()
                                   ? (from material in item.TbtStockPieceMaterial
                                      select new jewelry.Model.Stock.Product.List.Material()
                                      {
                                          Type = material.Type,
                                          TypeName = material.TypeName,
                                          TypeCode = material.TypeCode,
                                          TypeBarcode = material.TypeBarcode,
                                          TypeOrigin = material.TypeOrigin,
                                          Qty = material.Qty,
                                          QtyUnit = material.QtyUnit,
                                          Weight = material.Weight,
                                          WeightUnit = material.WeightUnit,
                                          Size = material.Size,
                                          Region = material.Region,
                                          Price = material.Price,
                                          PriceWeight = material.PriceWeight,
                                          UpdateDate = material.UpdateDate ?? material.CreateDate
                                      }).ToList()
                                   : new List<jewelry.Model.Stock.Product.List.Material>(),
                           };

            return response;
        }
        public IQueryable<jewelry.Model.Stock.Product.List.PriceTransection> GetStockCostDetail(string stockNumber)
        {
            stockNumber = _jewelryContext.Resolve(stockNumber) ?? stockNumber;

            var piece = (from item in _jewelryContext.TbtStockPiece
                         where item.StockNumber == stockNumber
                         select item).FirstOrDefault();

            if (piece == null)
            {
                return new List<jewelry.Model.Stock.Product.List.PriceTransection>().AsQueryable();
            }

            if (piece.ProductCostDetail == null || string.IsNullOrEmpty(piece.ProductCostDetail))
            {
                return new List<jewelry.Model.Stock.Product.List.PriceTransection>().AsQueryable();
            }

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            return JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.List.PriceTransection>>(piece.ProductCostDetail, options)!.AsQueryable();
        }

        public async Task<jewelry.Model.Stock.Product.Get.Response> Get(jewelry.Model.Stock.Product.Get.Request request)
        {
            if (string.IsNullOrEmpty(request.StockNumber)
                && string.IsNullOrEmpty(request.ProductNumber)
                && string.IsNullOrEmpty(request.StockNumberOrigin))
            {
                throw new HandleException("StockNumber or ProductNumber or StockNumberOrigin is Required");
            }

            var query = _jewelryContext.TbtStockPiece
                .AsNoTracking()
                .Include(x => x.SkuCodeNavigation)
                .Include(x => x.TbtStockPieceMaterial)
                .AsQueryable();

            if (!string.IsNullOrEmpty(request.StockNumber))
            {
                query = query.Where(x => x.StockNumber == request.StockNumber);
            }

            if (!string.IsNullOrEmpty(request.StockNumberOrigin))
            {
                var originExact = request.StockNumberOrigin;
                var originNormalized = StockNumberSearch.Normalize(originExact);
                query = query.Where(x => x.StockNumberOrigin != null
                    && (x.StockNumberOrigin == originExact
                        || (originNormalized != "" && x.StockNumberOrigin.Replace("-", "").ToUpper() == originNormalized)));
            }

            if (!string.IsNullOrEmpty(request.ProductNumber))
            {
                query = query.Where(x => x.ProductCode == request.ProductNumber);
            }

            var piece = query.FirstOrDefault();

            // fallback: เลขเก่ามีขีด / เลขใหม่ไม่มีขีด พิมพ์แบบไหนก็หาเจอ เทียบแบบตัดขีดออกทั้งสองฝั่ง
            if (piece == null && !string.IsNullOrEmpty(request.StockNumber))
            {
                var normalized = StockNumberSearch.Normalize(request.StockNumber);

                var fallbackQuery = _jewelryContext.TbtStockPiece
                    .AsNoTracking()
                    .Include(x => x.SkuCodeNavigation)
                    .Include(x => x.TbtStockPieceMaterial)
                    .Where(x => x.StockNumber.Replace("-", "") == normalized);

                if (!string.IsNullOrEmpty(request.StockNumberOrigin))
                {
                    var fbOriginExact = request.StockNumberOrigin;
                    var fbOriginNormalized = StockNumberSearch.Normalize(fbOriginExact);
                    fallbackQuery = fallbackQuery.Where(x => x.StockNumberOrigin != null
                        && (x.StockNumberOrigin == fbOriginExact
                            || (fbOriginNormalized != "" && x.StockNumberOrigin.Replace("-", "").ToUpper() == fbOriginNormalized)));
                }

                if (!string.IsNullOrEmpty(request.ProductNumber))
                {
                    fallbackQuery = fallbackQuery.Where(x => x.ProductCode == request.ProductNumber);
                }

                piece = fallbackQuery.FirstOrDefault();
            }

            if (piece == null)
            {
                throw new HandleException(ErrorMessage.NotFound);
            }

            var sku = piece.SkuCodeNavigation;
            var skuPieceCount = await _jewelryContext.TbtStockPiece
                .AsNoTracking()
                .CountAsync(x => x.SkuCode == piece.SkuCode);

            var response = new jewelry.Model.Stock.Product.Get.Response()
            {
                SkuPieceCount = skuPieceCount,
                StockNumber = piece.StockNumber,
                ProductCode = piece.ProductCode,
                StockNumberOrigin = piece.StockNumberOrigin,

                ReceiptNumber = piece.ReceiptNumber,
                ReceiptType = piece.ReceiptType,
                ReceiptDate = piece.ReceiptDate ?? piece.CreateDate,

                ProductNumber = sku.ProductNumber,
                ProductNameTh = sku.ProductNameTh,
                ProductNameEn = sku.ProductNameEn,
                ProductType = sku.ProductType,
                ProductTypeName = sku.ProductTypeName,
                ProductPrice = sku.DefaultPrice ?? 0,
                Wo = piece.Wo,
                WoNumber = piece.WoNumber,
                WoText = $"{piece.Wo}{piece.WoNumber.ToString()}",
                ProductionDate = piece.ProductionDate ?? piece.CreateDate,
                ProductionType = sku.ProductionType,
                ProductionTypeSize = sku.ProductionTypeSize,
                Mold = sku.MoldDesign ?? sku.Mold,
                ImageName = sku.ImageName,
                ImagePath = sku.ImagePath,
                Status = piece.Status,
                Qty = piece.Qty,
                QtyReserved = piece.QtyReserved,
                QtyAvailable = StockPieceQtyHelper.Available(piece),
                Location = piece.LocationCode,
                Size = piece.SizeActual ?? sku.Size,
                EarringStemSize = sku.EarringStemSize,
                Remark = piece.Remark,
                CreateBy = piece.CreateBy,
                CreateDate = piece.CreateDate,
                UpdateBy = piece.UpdateBy,
                UpdateDate = piece.UpdateDate,
                TagPriceMultiplier = sku.TagPriceMultiplier ?? 1,
                Materials = (from material in piece.TbtStockPieceMaterial
                             select new jewelry.Model.Stock.Product.Get.Material()
                             {
                                 Type = material.Type,
                                 TypeName = material.TypeName,
                                 TypeCode = material.TypeCode,
                                 TypeBarcode = material.TypeBarcode,
                                 TypeOrigin = material.TypeOrigin,
                                 Qty = material.Qty,
                                 QtyUnit = material.QtyUnit,
                                 Weight = material.Weight,
                                 WeightUnit = material.WeightUnit,
                                 Size = material.Size,
                                 Region = material.Region,
                                 Price = material.Price,
                                 PriceWeight = material.PriceWeight,
                                 UpdateDate = material.UpdateDate ?? material.CreateDate
                             }).ToList(),
            };

            response.HasNormalAppraisal = !string.IsNullOrEmpty(piece.ProductCostDetail)
                || await _jewelryContext.TbtStockPieceCostVersion.AnyAsync(x => x.StockNumber == piece.StockNumber && x.ProductCode == piece.ProductCode);

            var latestQuickPrice = await _jewelryContext.TbtStockPieceQuickPrice
                .AsNoTracking()
                .Where(q => q.StockNumber == piece.StockNumber && q.IsActive)
                .OrderByDescending(q => q.CreateDate)
                .FirstOrDefaultAsync();
            if (latestQuickPrice != null)
            {
                response.QuickPrice = latestQuickPrice.QuickPrice;
                response.QuickPriceTotal = latestQuickPrice.TotalPrice;
                response.QuickPriceGoldLossPercent = latestQuickPrice.GoldLossPercent;
                response.QuickPriceGoldLossCostTotal = latestQuickPrice.GoldLossCostTotal;
                response.QuickPriceGoldLossTotal = latestQuickPrice.GoldLossTotalPrice;
                response.QuickPriceDate = latestQuickPrice.CreateDate;
                response.QuickPriceGoldPrice = latestQuickPrice.GoldPrice;
                response.QuickPriceSaleGoldPrice = latestQuickPrice.SaleGoldPrice ?? latestQuickPrice.GoldPrice;
                response.QuickPriceMarkup = latestQuickPrice.Markup;
                response.QuickPricePercent = latestQuickPrice.Percent;
                response.QuickPriceRounding = latestQuickPrice.Rounding;
                response.QuickPriceRemark = latestQuickPrice.Remark;
                response.QuickPriceBy = latestQuickPrice.CreateBy;
            }

            response.Reservations = await _jewelryContext.TbtSaleOrderProduct
                .AsNoTracking()
                // placeholder (รายการรอของ) ไม่เคยจองชิ้นนี้จริง — กันเลขที่พนักงานพิมพ์เองพ้องกับเลขสต็อกจริงโดยบังเอิญ
                // แล้วโชว์เป็นรายการจองปลอมบนหน้ารายละเอียดสินค้า
                .Where(x => x.StockNumber == piece.StockNumber && !x.IsPlaceholder)
                .OrderBy(x => x.CreateDate)
                .Select(x => new jewelry.Model.Stock.Product.Get.Reservation()
                {
                    SoNumber = x.SoNumber,
                    Qty = x.Qty,
                    Invoice = x.Invoice,
                    CreateDate = x.CreateDate
                })
                .ToListAsync();

            var lotLocations = await LoadLotLocationsAsync(new List<(string StockNumber, string ProductCode)> { (piece.StockNumber, piece.ProductCode) });
            if (lotLocations.TryGetValue((piece.StockNumber, piece.ProductCode), out var pieceLocations))
            {
                response.Locations = pieceLocations;
            }
            else if (piece.Qty > 0)
            {
                response.Locations = new List<jewelry.Model.Stock.Product.StockLocationQty>
                {
                    new jewelry.Model.Stock.Product.StockLocationQty
                    {
                        Code = piece.LocationCode,
                        Qty = piece.Qty,
                        Reserved = piece.QtyReserved,
                        Available = StockPieceQtyHelper.Available(piece)
                    }
                };
            }
            response.LocationCount = response.Locations.Count;

            TbtProductionPlan plan = null;
            if (!string.IsNullOrEmpty(response.Wo) && response.WoNumber.HasValue)
            {
                plan = (from item in _jewelryContext.TbtProductionPlan
                             .Include(x => x.TbtProductionPlanPrice)
                        where item.Wo == response.Wo
                        && item.WoNumber == response.WoNumber.Value
                        select item).FirstOrDefault();
            }

            if (piece.ProductCostDetail != null)
            {
                var options = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                };
                response.PriceTransactions = JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.Get.PriceTransaction>>(piece.ProductCostDetail, options) ?? new List<jewelry.Model.Stock.Product.Get.PriceTransaction>();
            }

            if (!response.PriceTransactions.Any())
            {
                if (plan != null && plan.TbtProductionPlanPrice != null && plan.TbtProductionPlanPrice.Any())
                {
                    response.PlanQty = plan.ProductQty;

                    var goldItems = plan.TbtProductionPlanPrice.Where(x => x.NameGroup == "Gold").ToList();
                    var nonGoldItems = plan.TbtProductionPlanPrice.Where(x => x.NameGroup != "Gold").ToList();
                    var transactions = new List<jewelry.Model.Stock.Product.Get.PriceTransaction>();

                    var getGoldCalWeight = goldItems.Where(x => x.NameDescription == "น้ำหนักทองรวมหลังหักเพชรพลอย").FirstOrDefault();
                    if (getGoldCalWeight != null)
                    {
                        transactions.Add(new jewelry.Model.Stock.Product.Get.PriceTransaction()
                        {
                            No = getGoldCalWeight.No,
                            Name = getGoldCalWeight.Name,
                            NameDescription = getGoldCalWeight.NameDescription,
                            NameGroup = getGoldCalWeight.NameGroup,
                            Date = getGoldCalWeight.Date,
                            Qty = Math.Round(getGoldCalWeight.Qty / plan.ProductQty, 2),
                            QtyPrice = Math.Round(getGoldCalWeight.QtyPrice, 2),
                            QtyWeight = Math.Round(getGoldCalWeight.QtyWeight / plan.ProductQty, 2),
                            QtyWeightPrice = Math.Round(getGoldCalWeight.QtyWeightPrice, 2),
                        });
                    }

                    transactions.AddRange(nonGoldItems.Select(x => new jewelry.Model.Stock.Product.Get.PriceTransaction()
                    {
                        No = x.No,
                        Name = x.Name,
                        NameDescription = x.NameDescription,
                        NameGroup = x.NameGroup,
                        Date = x.Date,
                        Qty = Math.Round(x.Qty, 2),
                        QtyPrice = Math.Round(x.QtyPrice, 2),
                        QtyWeight = Math.Round(x.QtyWeight, 2),
                        QtyWeightPrice = Math.Round(x.QtyWeightPrice, 2),
                    }));

                    response.PriceTransactions = transactions;
                }
                else
                {
                    var materials = response.Materials.Where(x => x.Type == "Gold" || x.Type == "Gem" || x.Type == "Diamond").ToList();
                    int no = 1;
                    foreach (var mat in materials)
                    {
                        response.PriceTransactions.Add(new jewelry.Model.Stock.Product.Get.PriceTransaction()
                        {
                            No = no,
                            Name = mat.TypeName,
                            NameDescription = mat.TypeCode,
                            NameGroup = GetNameGroupGroup(mat.Type),
                            Date = piece.CreateDate,
                            Qty = mat.Qty,
                            QtyPrice = 0m,
                            QtyWeight = mat.Weight,
                            QtyWeightPrice = mat.Price,
                        });
                        no++;
                    }
                }
            }

            if (plan != null && plan.TbtProductionPlanPrice != null && plan.TbtProductionPlanPrice.Any())
            {
                response.PlanQty = plan.ProductQty;
                response.PlanPriceItems = plan.TbtProductionPlanPrice
                    .OrderBy(x => x.No)
                    .Select(x => new jewelry.Model.Stock.Product.Get.PlanPriceItem
                    {
                        No = x.No,
                        Name = x.Name,
                        NameDescription = x.NameDescription,
                        NameGroup = x.NameGroup,
                        Date = x.Date,
                        Qty = x.Qty,
                        QtyPrice = x.QtyPrice,
                        QtyWeight = x.QtyWeight,
                        QtyWeightPrice = x.QtyWeightPrice,
                        TotalPrice = x.TotalPrice
                    }).ToList();
            }

            var convertItems = await _jewelryContext.TbtStockConvertItem
                .AsNoTracking()
                .Where(x => x.StockNumber == piece.StockNumber)
                .ToListAsync();

            var asConvertResult = convertItems.FirstOrDefault(x => x.Role == "RESULT");
            if (asConvertResult != null)
            {
                var sourceStockNumbers = await _jewelryContext.TbtStockConvertItem
                    .AsNoTracking()
                    .Where(x => x.HeaderRunning == asConvertResult.HeaderRunning && x.Role == "SOURCE")
                    .Select(x => x.StockNumber)
                    .ToListAsync();

                response.ConvertedFrom = new jewelry.Model.Stock.Product.Get.ConvertedFromInfo
                {
                    Running = asConvertResult.HeaderRunning,
                    SourceStockNumbers = sourceStockNumbers
                };
            }

            var asConvertSource = convertItems.FirstOrDefault(x => x.Role == "SOURCE");
            if (asConvertSource != null)
            {
                var resultStockNumber = await _jewelryContext.TbtStockConvertItem
                    .AsNoTracking()
                    .Where(x => x.HeaderRunning == asConvertSource.HeaderRunning && x.Role == "RESULT")
                    .Select(x => x.StockNumber)
                    .FirstOrDefaultAsync();

                if (!string.IsNullOrEmpty(resultStockNumber))
                {
                    response.ConvertedTo = new jewelry.Model.Stock.Product.Get.ConvertedToInfo
                    {
                        Running = asConvertSource.HeaderRunning,
                        ResultStockNumber = resultStockNumber
                    };
                }
            }

            return response;
        }
        public async Task AttachQuickPrice(IEnumerable<jewelry.Model.Stock.Product.List.Response> items)
        {
            var rows = items.ToList();
            if (rows.Count == 0) return;

            var stockNumbers = rows.Select(x => x.StockNumber).Distinct().ToList();
            var quickPrices = await _jewelryContext.TbtStockPieceQuickPrice
                .AsNoTracking()
                .Where(q => stockNumbers.Contains(q.StockNumber) && q.IsActive)
                .OrderByDescending(q => q.CreateDate)
                .ToListAsync();

            var latestByStock = new Dictionary<string, TbtStockPieceQuickPrice>();
            foreach (var q in quickPrices)
            {
                latestByStock.TryAdd(q.StockNumber, q);
            }

            foreach (var row in rows)
            {
                if (!latestByStock.TryGetValue(row.StockNumber, out var q)) continue;
                row.QuickPrice = q.QuickPrice;
                row.QuickPriceTotal = q.TotalPrice;
                row.QuickPriceGoldLossPercent = q.GoldLossPercent;
                row.QuickPriceGoldLossCostTotal = q.GoldLossCostTotal;
                row.QuickPriceGoldLossTotal = q.GoldLossTotalPrice;
                row.QuickPriceDate = q.CreateDate;
                row.QuickPriceGoldPrice = q.GoldPrice;
                row.QuickPriceSaleGoldPrice = q.SaleGoldPrice ?? q.GoldPrice;
                row.QuickPriceMarkup = q.Markup;
                row.QuickPricePercent = q.Percent;
                row.QuickPriceRounding = q.Rounding;
                row.QuickPriceRemark = q.Remark;
                row.QuickPriceBy = q.CreateBy;
            }
        }

        public async Task AttachRfidTagCount(IEnumerable<jewelry.Model.Stock.Product.List.Response> items)
        {
            var rows = items.ToList();
            if (rows.Count == 0) return;

            var stockNumbers = rows.Select(x => x.StockNumber).Distinct().ToList();

            var counts = await _jewelryContext.TbtStockPieceRfid
                .AsNoTracking()
                .Where(r => r.IsActive && stockNumbers.Contains(r.StockNumber))
                .GroupBy(r => new { r.StockNumber, r.ProductCode })
                .Select(g => new { g.Key.StockNumber, g.Key.ProductCode, Count = g.Count() })
                .ToListAsync();

            var byLot = counts.ToDictionary(c => (c.StockNumber, c.ProductCode ?? string.Empty), c => c.Count);

            foreach (var row in rows)
            {
                row.RfidTagCount = byLot.TryGetValue((row.StockNumber, row.ProductCode ?? string.Empty), out var n) ? n : 0;
            }

            var unitCounts = await _jewelryContext.TbtStockUnit
                .AsNoTracking()
                .Where(u => stockNumbers.Contains(u.StockNumber))
                .GroupBy(u => new { u.StockNumber, u.ProductCode })
                .Select(g => new
                {
                    g.Key.StockNumber,
                    g.Key.ProductCode,
                    Total = g.Count(u => u.Status == "IN_STOCK" || u.Status == "RESERVED"),
                    Bound = g.Count(u => (u.Status == "IN_STOCK" || u.Status == "RESERVED")
                        && _jewelryContext.TbtStockPieceRfid.Any(r => r.UnitId == u.Id && r.IsActive)),
                    AnyUnit = g.Count()
                })
                .ToListAsync();
            var unitsByLot = unitCounts.ToDictionary(c => (c.StockNumber, c.ProductCode ?? string.Empty));

            foreach (var row in rows)
            {
                if (unitsByLot.TryGetValue((row.StockNumber, row.ProductCode ?? string.Empty), out var u) && u.AnyUnit > 0)
                {
                    row.TagTotalUnits = u.Total;
                    row.TagBoundUnits = u.Bound;
                }
                else
                {
                    row.TagTotalUnits = (int)Math.Floor(row.Qty);
                    row.TagBoundUnits = row.RfidTagCount;
                }
            }
        }

        public async Task AttachLocations(IEnumerable<jewelry.Model.Stock.Product.List.Response> items)
        {
            var rows = items.ToList();
            if (rows.Count == 0) return;

            var byLot = await LoadLotLocationsAsync(rows.Select(x => (x.StockNumber, x.ProductCode ?? string.Empty)).Distinct().ToList());

            foreach (var row in rows)
            {
                if (byLot.TryGetValue((row.StockNumber, row.ProductCode ?? string.Empty), out var locations) && locations.Count > 0)
                {
                    row.Locations = locations;
                }
                else if (row.Qty > 0 && !string.IsNullOrEmpty(row.Location))
                {
                    row.Locations = new List<jewelry.Model.Stock.Product.StockLocationQty>
                    {
                        new jewelry.Model.Stock.Product.StockLocationQty
                        {
                            Code = row.Location,
                            Qty = row.Qty,
                            Reserved = row.QtyReserved,
                            Available = row.QtyAvailable
                        }
                    };
                }

                row.LocationCount = row.Locations.Count;
            }
        }

        private async Task<Dictionary<(string StockNumber, string ProductCode), List<jewelry.Model.Stock.Product.StockLocationQty>>> LoadLotLocationsAsync(
            List<(string StockNumber, string ProductCode)> lots)
        {
            var result = new Dictionary<(string StockNumber, string ProductCode), List<jewelry.Model.Stock.Product.StockLocationQty>>();
            if (lots.Count == 0) return result;

            var stockNumbers = lots.Select(l => l.StockNumber).Distinct().ToList();

            var groups = await _jewelryContext.TbtStockUnit
                .AsNoTracking()
                .Where(u => stockNumbers.Contains(u.StockNumber) && u.Status != "SOLD")
                .GroupBy(u => new { u.StockNumber, u.ProductCode, u.LocationCode })
                .Select(g => new
                {
                    g.Key.StockNumber,
                    g.Key.ProductCode,
                    g.Key.LocationCode,
                    Qty = g.Count(),
                    Reserved = g.Count(x => x.Status == "RESERVED")
                })
                .ToListAsync();

            var codes = groups.Select(g => g.LocationCode).Distinct().ToList();
            var names = await _jewelryContext.TbmStockLocation
                .AsNoTracking()
                .Where(l => codes.Contains(l.Code))
                .ToDictionaryAsync(l => l.Code, l => l.NameTh);

            foreach (var lot in groups.GroupBy(g => (g.StockNumber, g.ProductCode)))
            {
                result[lot.Key] = lot
                    .OrderByDescending(g => g.Qty)
                    .ThenBy(g => g.LocationCode, StringComparer.Ordinal)
                    .Select(g => new jewelry.Model.Stock.Product.StockLocationQty
                    {
                        Code = g.LocationCode,
                        Name = names.GetValueOrDefault(g.LocationCode),
                        Qty = g.Qty,
                        Reserved = g.Reserved,
                        Available = g.Qty - g.Reserved
                    })
                    .ToList();
            }

            return result;
        }

        public async Task<jewelry.Model.Stock.Product.QuickPrice.Response> QuickPriceCreate(jewelry.Model.Stock.Product.QuickPrice.CreateRequest request)
        {
            CheckPermissionLevel("update_stock");

            if (string.IsNullOrWhiteSpace(request.StockNumber))
            {
                throw new HandleException("กรุณาระบุเลขสต็อก");
            }
            if (request.Markup <= 0) throw new HandleException("Markup ต้องมากกว่า 0");
            if (request.GoldWeight < 0) throw new HandleException("น้ำหนักทองต้องไม่ติดลบ");
            if (request.GoldPrice < 0) throw new HandleException("ราคาทองต้องไม่ติดลบ");
            if (request.SaleGoldPrice < 0) throw new HandleException("ราคาทองวันขายต้องไม่ติดลบ");
            if (request.AlloyFactor < 0) throw new HandleException("ตัวคูณ Alloy ต้องไม่ติดลบ");
            if (request.AlloyWeight < 0) throw new HandleException("น้ำหนัก Alloy ต้องไม่ติดลบ");
            if (request.AlloyPrice < 0) throw new HandleException("ราคา Alloy ต้องไม่ติดลบ");
            if (request.Percent < 0) throw new HandleException("เปอร์เซ็นต์ต้องไม่ติดลบ");
            if (request.GoldLossPercent < 0) throw new HandleException("เปอร์เซ็นต์ Gold loss ต้องไม่ติดลบ");
            if (request.Rounding != 0 && request.Rounding != 10 && request.Rounding != 100 && request.Rounding != 1000)
            {
                throw new HandleException("การปัดเศษต้องเป็น 0, 10, 100 หรือ 1000");
            }
            if (request.Remark != null && request.Remark.Length > 500)
            {
                throw new HandleException("หมายเหตุต้องไม่เกิน 500 ตัวอักษร");
            }

            var piece = await _jewelryContext.TbtStockPiece
                .AsNoTracking()
                .Include(x => x.SkuCodeNavigation)
                .FirstOrDefaultAsync(x => x.StockNumber == request.StockNumber);

            if (piece == null)
            {
                var normalized = StockNumberSearch.Normalize(request.StockNumber);
                piece = await _jewelryContext.TbtStockPiece
                    .AsNoTracking()
                    .Include(x => x.SkuCodeNavigation)
                    .FirstOrDefaultAsync(x => x.StockNumber.Replace("-", "") == normalized);
            }

            if (piece == null)
            {
                throw new HandleException(ErrorMessage.NotFound);
            }

            var salePrice = piece.SkuCodeNavigation?.DefaultPrice ?? 0;
            if (salePrice <= 0)
            {
                throw new HandleException("สินค้านี้ไม่มีราคาขาย ไม่สามารถตีราคาด่วนได้");
            }

            var cost = salePrice / request.Markup;
            var goldCost = request.GoldWeight * request.GoldPrice;
            var alloyCost = request.AlloyWeight * request.AlloyPrice;
            var goldCostTotal = goldCost + alloyCost;
            var costExGold = cost - goldCostTotal;
            var saleGoldPrice = request.SaleGoldPrice ?? request.GoldPrice;
            var saleGoldCostTotal = request.GoldWeight * saleGoldPrice + alloyCost;
            if (costExGold <= 0)
            {
                throw new HandleException("ทุนเพชรพลอย+ค่าแรงติดลบหรือเป็นศูนย์ ตรวจ Markup หรือน้ำหนักทอง/Alloy");
            }

            var raw = costExGold * (1 + request.Percent / 100m);
            var quickPrice = ApplyQuickPriceRounding(raw, request.Rounding);
            var totalPrice = ApplyQuickPriceRounding(raw + saleGoldCostTotal, request.Rounding);
            decimal? goldLossCostTotal = null;
            decimal? goldLossTotalPrice = null;
            if (request.GoldLossPercent.HasValue)
            {
                goldLossCostTotal = request.GoldWeight * (1 + request.GoldLossPercent.Value / 100m) * saleGoldPrice + alloyCost;
                goldLossTotalPrice = ApplyQuickPriceRounding(raw + goldLossCostTotal.Value, request.Rounding);
            }
            var karat = string.IsNullOrWhiteSpace(request.Karat) ? null : request.Karat.Trim();

            var entity = new TbtStockPieceQuickPrice
            {
                StockNumber = piece.StockNumber,
                SalePrice = salePrice,
                Markup = request.Markup,
                GoldWeight = request.GoldWeight,
                GoldPrice = request.GoldPrice,
                Cost = cost,
                CostExGold = costExGold,
                Percent = request.Percent,
                Rounding = request.Rounding,
                QuickPrice = quickPrice,
                Karat = karat,
                AlloyFactor = request.AlloyFactor,
                AlloyWeight = request.AlloyWeight,
                AlloyPrice = request.AlloyPrice,
                GoldCostTotal = goldCostTotal,
                TotalPrice = totalPrice,
                GoldLossPercent = request.GoldLossPercent,
                GoldLossCostTotal = goldLossCostTotal,
                GoldLossTotalPrice = goldLossTotalPrice,
                SaleGoldPrice = saleGoldPrice,
                SaleGoldCostTotal = saleGoldCostTotal,
                Remark = string.IsNullOrWhiteSpace(request.Remark) ? null : request.Remark.Trim(),
                IsActive = true,
                CreateBy = CurrentUsername,
                CreateDate = DateTime.UtcNow
            };

            _jewelryContext.TbtStockPieceQuickPrice.Add(entity);
            await _jewelryContext.SaveChangesAsync();

            return MapQuickPrice(entity);
        }

        public async Task<List<jewelry.Model.Stock.Product.QuickPrice.Response>> QuickPriceList(jewelry.Model.Stock.Product.QuickPrice.ListRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.StockNumber))
            {
                throw new HandleException("กรุณาระบุเลขสต็อก");
            }

            var stockNumber = request.StockNumber;
            if (!await _jewelryContext.TbtStockPiece.AnyAsync(x => x.StockNumber == stockNumber))
            {
                var normalized = StockNumberSearch.Normalize(stockNumber);
                var resolved = await _jewelryContext.TbtStockPiece
                    .AsNoTracking()
                    .Where(x => x.StockNumber.Replace("-", "") == normalized)
                    .Select(x => x.StockNumber)
                    .FirstOrDefaultAsync();
                if (resolved != null) stockNumber = resolved;
            }

            var rows = await _jewelryContext.TbtStockPieceQuickPrice
                .AsNoTracking()
                .Where(q => q.StockNumber == stockNumber && q.IsActive)
                .OrderByDescending(q => q.CreateDate)
                .ToListAsync();

            return rows.Select(MapQuickPrice).ToList();
        }

        private static jewelry.Model.Stock.Product.QuickPrice.Response MapQuickPrice(TbtStockPieceQuickPrice q)
        {
            return new jewelry.Model.Stock.Product.QuickPrice.Response
            {
                Id = q.Id,
                StockNumber = q.StockNumber,
                SalePrice = q.SalePrice,
                Markup = q.Markup,
                GoldWeight = q.GoldWeight,
                GoldPrice = q.GoldPrice,
                SaleGoldPrice = q.SaleGoldPrice ?? q.GoldPrice,
                SaleGoldCostTotal = q.SaleGoldCostTotal ?? q.GoldCostTotal,
                Cost = q.Cost,
                CostExGold = q.CostExGold,
                Percent = q.Percent,
                Rounding = q.Rounding,
                QuickPrice = q.QuickPrice,
                Karat = q.Karat,
                AlloyFactor = q.AlloyFactor,
                AlloyWeight = q.AlloyWeight,
                AlloyPrice = q.AlloyPrice,
                GoldCostTotal = q.GoldCostTotal,
                TotalPrice = q.TotalPrice,
                GoldLossPercent = q.GoldLossPercent,
                GoldLossCostTotal = q.GoldLossCostTotal,
                GoldLossTotalPrice = q.GoldLossTotalPrice,
                Remark = q.Remark,
                CreateBy = q.CreateBy,
                CreateDate = q.CreateDate
            };
        }

        private static decimal ApplyQuickPriceRounding(decimal value, int rounding)
        {
            return rounding == 0
                ? Math.Round(value, 2, MidpointRounding.AwayFromZero)
                : Math.Ceiling(value / rounding) * rounding;
        }

        public async Task<string> Update(jewelry.Model.Stock.Product.Update.Request request)
        {
            CheckPermissionLevel("update_stock");

            var now = DateTime.UtcNow;

            request.StockNumber = await _jewelryContext.ResolveAsync(request.StockNumber) ?? request.StockNumber;

            TbmProductType? productTypeMaster = null;
            if (!string.IsNullOrEmpty(request.ProductType))
            {
                productTypeMaster = await _jewelryContext.TbmProductType
                    .FirstOrDefaultAsync(x => x.Code == request.ProductType && x.IsActive == true);
            }

            var ownsTransaction = _jewelryContext.Database.CurrentTransaction == null;
            var transaction = ownsTransaction
                ? await _jewelryContext.Database.BeginTransactionAsync()
                : null;

            try
            {
                // ลำดับ lock เดียวกับ path อื่น: stock piece -> stock balance
                await _jewelryContext.LockStockPiecesAsync(new[] { request.StockNumber });

                var pieceQuery = _jewelryContext.TbtStockPiece
                    .Include(x => x.TbtStockPieceMaterial)
                    .Where(x => x.StockNumber == request.StockNumber);

                if (!string.IsNullOrEmpty(request.ProductCode))
                {
                    pieceQuery = pieceQuery.Where(x => x.ProductCode == request.ProductCode);
                }

                var matchedPieces = await pieceQuery.ToListAsync();

                if (matchedPieces.Count == 0)
                {
                    throw new HandleException(ErrorMessage.NotFound);
                }

                if (matchedPieces.Count > 1)
                {
                    throw new HandleException($"พบสินค้าเลข {request.StockNumber} มากกว่า 1 รายการ กรุณาระบุรหัสสินค้า (ProductCode)");
                }

                var piece = matchedPieces[0];
                var oldSkuCode = piece.SkuCode;
                var oldLocation = piece.LocationCode;

                await _jewelryContext.LockStockBalancesAsync(new[] { oldSkuCode });

                var sku = await _jewelryContext.TbtSku
                    .FirstOrDefaultAsync(x => x.SkuCode == oldSkuCode);

                if (sku == null)
                {
                    throw new HandleException(ErrorMessage.NotFound);
                }

                var finalLocation = request.Location ?? oldLocation;
                var locationChanged = finalLocation != oldLocation;
                var forked = false;
                var unitInfo = new StockUnitSyncInfo { By = CurrentUsername, Now = now };

                // ล็อตเดียวหลายคลัง: แก้คลังจากหน้านี้ไม่ได้ (ต้องใช้หน้าย้ายคลังที่ระบุชิ้น) — ตรวจก่อนแตะอะไร
                var lotUnits = await StockUnitOps.LoadLotAsync(_jewelryContext, piece, unitInfo);
                var activeByLocation = lotUnits
                    .Where(u => u.Status != StockUnitSync.Sold)
                    .GroupBy(u => u.LocationCode)
                    .ToList();

                if (locationChanged && activeByLocation.Count > 1)
                {
                    throw new HandleException($"สินค้า {piece.StockNumber} มีชิ้นกระจายอยู่ {activeByLocation.Count} คลัง ไม่สามารถแก้คลังจากหน้านี้ได้ กรุณาใช้หน้าย้ายคลังเพื่อเลือกชิ้นที่จะย้าย");
                }

                if (IsSkuLevelChanged(sku, request))
                {
                    var skuToEdit = sku;
                    var piecesOnSku = await _jewelryContext.TbtStockPiece
                        .CountAsync(x => x.SkuCode == oldSkuCode);

                    if (piecesOnSku > 1)
                    {
                        if (piece.QtyReserved > 0)
                        {
                            throw new HandleException($"สินค้า {piece.StockNumber} มีการจองค้างอยู่ {piece.QtyReserved} ชิ้น ไม่สามารถแก้ข้อมูลที่ใช้ร่วมกับสินค้าอื่น (ราคา/ชื่อ/แบบ/รูป/ประเภท) ได้ กรุณายกเลิกการจองก่อน");
                        }

                        // sku ถูกแชร์กับชิ้นอื่น: แยก SKU ใหม่เฉพาะชิ้นนี้ ห้ามแก้ SKU เดิม
                        var forkedSkuCode = $"{oldSkuCode}~{piece.StockNumber}";
                        if (await _jewelryContext.TbtSku.AnyAsync(x => x.SkuCode == forkedSkuCode))
                        {
                            throw new HandleException($"รหัส SKU {forkedSkuCode} มีอยู่แล้ว ไม่สามารถแยกสินค้าได้");
                        }

                        var forkedSku = CloneSku(sku, forkedSkuCode);
                        _jewelryContext.TbtSku.Add(forkedSku);
                        skuToEdit = forkedSku;

                        // ชิ้นที่ไม่มีของคงเหลือ (qty 0) ไม่มี balance ให้ย้าย/สร้าง
                        // ย้ายยอดตามคลังจริงของแต่ละชิ้น (ล็อตเดียวอาจอยู่หลายคลัง) — ถ้าแก้คลังพร้อมกัน (ล็อตคลังเดียว) ยอดไปอยู่คลังใหม่เลย
                        if (piece.Qty > 0)
                        {
                            foreach (var group in activeByLocation)
                            {
                                var groupQty = group.Count();
                                var forkedLocation = locationChanged ? finalLocation : group.Key;

                                var oldBalance = await _jewelryContext.TbtStockBalance
                                    .FirstOrDefaultAsync(x => x.SkuCode == oldSkuCode && x.LocationCode == group.Key);
                                if (oldBalance != null)
                                {
                                    oldBalance.QtyOnHand -= groupQty;
                                    oldBalance.LastMovementAt = now;
                                    oldBalance.UpdateDate = now;
                                    oldBalance.UpdateBy = CurrentUsername;
                                    _jewelryContext.TbtStockBalance.Update(oldBalance);
                                }

                                _jewelryContext.TbtStockBalance.Add(new TbtStockBalance
                                {
                                    SkuCode = forkedSkuCode,
                                    LocationCode = forkedLocation,
                                    QtyOnHand = groupQty,
                                    QtyReserved = 0,
                                    LastMovementAt = now,
                                    CreateBy = CurrentUsername,
                                    CreateDate = now
                                });
                            }
                        }

                        piece.SkuCode = forkedSkuCode;
                        forked = true;
                    }

                    skuToEdit.ProductNameEn = request.ProductNameEn;
                    skuToEdit.ProductNameTh = request.ProductNameTh;
                    skuToEdit.ProductNumber = request.ProductNumber;
                    skuToEdit.MoldDesign = request.Mold;
                    skuToEdit.DefaultPrice = request.ProductPrice;
                    skuToEdit.ImageName = request.ImageName;
                    skuToEdit.ImagePath = request.ImagePath;
                    skuToEdit.EarringStemSize = request.EarringStemSize;
                    if (!string.IsNullOrEmpty(request.ProductType))
                    {
                        skuToEdit.ProductType = request.ProductType;
                        skuToEdit.ProductTypeName = productTypeMaster?.NameTh;
                    }
                    skuToEdit.UpdateDate = now;
                    skuToEdit.UpdateBy = CurrentUsername;

                    if (ReferenceEquals(skuToEdit, sku))
                    {
                        _jewelryContext.TbtSku.Update(sku);
                    }
                }

                if (locationChanged && piece.Qty > 0)
                {
                    // ย้ายทุกชิ้นที่ยังไม่ขาย (ล็อตนี้อยู่คลังเดียว — ตรวจแล้วข้างบน) ชิ้นที่จองย้ายพร้อมการจอง
                    // ถ้าแยก SKU ใหม่ไปพร้อมกัน balance ของ SKU ใหม่ถูกสร้างที่คลังปลายทางแล้ว จึงเขียนเฉพาะ movement
                    var move = await StockUnitOps.MoveAsync(_jewelryContext, piece, null, null, null, finalLocation, unitInfo);

                    await StockBalanceApplier.ApplyAsync(_jewelryContext, move, new StockMovementTemplate
                    {
                        MovementType = "Transfer",
                        RefDocType = "EditProduct",
                        Date = now,
                        By = CurrentUsername
                    }, writeBalance: !forked);
                }

                if (locationChanged && (piece.Qty <= 0 || piece.LocationCode != finalLocation))
                {
                    piece.LocationCode = finalLocation;
                }
                piece.SizeActual = request.Size;
                piece.Remark = request.Remark;
                piece.ProductCost = request.ProductCost ?? piece.ProductCost;
                piece.UpdateDate = now;
                piece.UpdateBy = CurrentUsername;

                var oldMats = piece.TbtStockPieceMaterial.ToList();
                if (oldMats.Any())
                {
                    _jewelryContext.TbtStockPieceMaterial.RemoveRange(oldMats);
                }
                var usedOldMats = new HashSet<long>();

                var newMats = new List<TbtStockPieceMaterial>();
                if (request.Materials.Any())
                {
                    foreach (var item in request.Materials)
                    {
                        var priceWeight = item.PriceWeight == 0 ? null : item.PriceWeight;
                        if (item.PriceWeight == null)
                        {
                            var oldMat = oldMats.FirstOrDefault(o => !usedOldMats.Contains(o.Id) && o.Type == item.Type && o.TypeCode == item.TypeCode);
                            if (oldMat != null)
                            {
                                usedOldMats.Add(oldMat.Id);
                                priceWeight = oldMat.PriceWeight;
                            }
                        }

                        newMats.Add(new TbtStockPieceMaterial
                        {
                            StockNumber = piece.StockNumber,
                            ProductCode = piece.ProductCode,

                            Type = item.Type,
                            TypeName = item.TypeName,
                            TypeCode = item.TypeCode,
                            TypeBarcode = item.TypeBarcode,
                            TypeOrigin = item.TypeOrigin,

                            Qty = item.Qty,
                            QtyUnit = item.QtyUnit,
                            Weight = item.Weight,
                            WeightUnit = item.WeightUnit,

                            Size = item.Size,
                            Region = item.Region,
                            Price = item.Price,
                            PriceWeight = priceWeight,

                            CreateBy = CurrentUsername,
                            CreateDate = now
                        });
                    }
                }

                _jewelryContext.TbtStockPiece.Update(piece);
                if (newMats.Any())
                {
                    _jewelryContext.TbtStockPieceMaterial.AddRange(newMats);
                }

                await _jewelryContext.SaveChangesAsync();

                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
            }
            catch
            {
                if (transaction != null)
                {
                    await transaction.RollbackAsync();
                }
                throw;
            }
            finally
            {
                if (transaction != null)
                {
                    await transaction.DisposeAsync();
                }
            }

            return "success";
        }

        private static string? NormalizeText(string? value) => string.IsNullOrEmpty(value) ? null : value;

        private static bool IsSkuLevelChanged(TbtSku sku, jewelry.Model.Stock.Product.Update.Request request)
        {
            if (NormalizeText(sku.ProductNameEn) != NormalizeText(request.ProductNameEn)) return true;
            if (NormalizeText(sku.ProductNameTh) != NormalizeText(request.ProductNameTh)) return true;
            if (NormalizeText(sku.ProductNumber) != NormalizeText(request.ProductNumber)) return true;
            if (NormalizeText(sku.MoldDesign) != NormalizeText(request.Mold)) return true;
            if (sku.DefaultPrice != request.ProductPrice) return true;
            if (NormalizeText(sku.ImageName) != NormalizeText(request.ImageName)) return true;
            if (NormalizeText(sku.ImagePath) != NormalizeText(request.ImagePath)) return true;
            if (NormalizeText(sku.EarringStemSize) != NormalizeText(request.EarringStemSize)) return true;
            if (!string.IsNullOrEmpty(request.ProductType) && sku.ProductType != request.ProductType) return true;
            return false;
        }

        private TbtSku CloneSku(TbtSku source, string skuCode)
        {
            return new TbtSku
            {
                SkuCode = skuCode,
                ProductNumber = source.ProductNumber,
                ProductNameTh = source.ProductNameTh,
                ProductNameEn = source.ProductNameEn,
                ProductType = source.ProductType,
                ProductTypeName = source.ProductTypeName,
                Mold = source.Mold,
                MoldDesign = source.MoldDesign,
                StudEarring = source.StudEarring,
                EarringStemSize = source.EarringStemSize,
                Size = source.Size,
                ProductionType = source.ProductionType,
                ProductionTypeSize = source.ProductionTypeSize,
                ImageName = source.ImageName,
                ImagePath = source.ImagePath,
                DefaultPrice = source.DefaultPrice,
                TagPriceMultiplier = source.TagPriceMultiplier,
                IsActive = source.IsActive,
                IsSerialized = source.IsSerialized,
                Remark = source.Remark,
                CreateDate = DateTime.UtcNow,
                CreateBy = CurrentUsername
            };
        }

        public async Task<jewelry.Model.Stock.Product.UpdatePriceBulk.Response> UpdatePriceBulk(jewelry.Model.Stock.Product.UpdatePriceBulk.Request request)
        {
            const int maxItems = 1000;

            if (request.Items == null || !request.Items.Any())
            {
                throw new HandleException("Items is required");
            }

            if (request.Items.Count > maxItems)
            {
                throw new HandleException($"Items exceeds the maximum allowed ({maxItems}) per request.");
            }

            var response = new jewelry.Model.Stock.Product.UpdatePriceBulk.Response();
            var now = DateTime.UtcNow;

            var skuCodes = request.Items
                .Where(x => !string.IsNullOrWhiteSpace(x.SkuCode))
                .Select(x => x.SkuCode)
                .Distinct()
                .ToList();

            using (TransactionScope scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
            {
                var skus = await _jewelryContext.TbtSku
                    .Where(x => skuCodes.Contains(x.SkuCode))
                    .ToListAsync();

                var skuDict = skus.ToDictionary(x => x.SkuCode, x => x);
                var toUpdate = new List<TbtSku>();

                foreach (var item in request.Items)
                {
                    if (string.IsNullOrWhiteSpace(item.SkuCode) || !skuDict.TryGetValue(item.SkuCode, out var sku))
                    {
                        response.NotFound.Add(item.SkuCode);
                        continue;
                    }

                    if (sku.DefaultPrice == item.Price)
                    {
                        response.Unchanged++;
                        continue;
                    }

                    sku.DefaultPrice = item.Price;
                    sku.UpdateDate = now;
                    sku.UpdateBy = CurrentUsername;

                    toUpdate.Add(sku);
                    response.Updated++;
                }

                if (toUpdate.Any())
                {
                    _jewelryContext.TbtSku.UpdateRange(toUpdate);
                    await _jewelryContext.SaveChangesAsync();
                }

                scope.Complete();
            }

            return response;
        }

        public async Task<string> CreateProductCostDeatialPlan(jewelry.Model.Stock.Product.PlanPeoductCost.Request request)
        {
            request.StockNumber = await _jewelryContext.ResolveAsync(request.StockNumber) ?? request.StockNumber;

            var _running = await _runningNumberService.GenerateRunningNumber("CP");

            var piece = (from item in _jewelryContext.TbtStockPiece
                         where item.Status == "IN_STOCK" && item.StockNumber == request.StockNumber
                         select item).FirstOrDefault();

            if (piece == null)
            {
                throw new HandleException(ErrorMessage.NotFound);
            }

            var newPlan = new TbtStockPieceCostPlan()
            {
                Running = _running,
                StockNumber = request.StockNumber,
                ProductCode = piece.ProductCode,
                StockNumberOrigin = piece.StockNumberOrigin,

                Remark = request.Remark,

                StatusId = JobStatus.Pending,
                StatusName = JobStatus.GetStatusNameEn(JobStatus.Pending),

                CreateBy = CurrentUsername,
                CreateDate = DateTime.UtcNow,
            };

            var myJob = new TbtMyJob()
            {
                JobTypeId = MyJobType.PlanStockCost,
                JobTypeName = MyJobType.GetTypeNameEn(MyJobType.PlanStockCost),
                JobRunning = _running,

                StatusId = JobStatus.Pending,
                StatusName = JobStatus.GetStatusNameEn(JobStatus.Pending),

                CreateBy = CurrentUsername,
                CreateDate = DateTime.UtcNow,
            };

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            };
            myJob.DataJob = JsonSerializer.Serialize(newPlan, options);

            _jewelryContext.TbtStockPieceCostPlan.Add(newPlan);
            _jewelryContext.TbtMyJob.Add(myJob);

            await _jewelryContext.SaveChangesAsync();
            return _running;
        }
        public async Task<string> AddProductCostDeatialVersion(jewelry.Model.Stock.Product.AddProductCost.Request request)
        {
            request.StockNumber = await _jewelryContext.ResolveAsync(request.StockNumber) ?? request.StockNumber;

            var piece = (from item in _jewelryContext.TbtStockPiece
                         where item.StockNumber == request.StockNumber
                         select item).FirstOrDefault();

            if (piece == null)
            {
                throw new HandleException(ErrorMessage.NotFound);
            }

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            };

            var priceTransactionList = new TbtStockPieceCostVersion()
            {
                Running = await _runningNumberService.GenerateRunningNumber("CV"),
                JobRunning = request.PlanRunning,

                StockNumber = request.StockNumber,
                ProductCode = piece.ProductCode,
                CreateBy = CurrentUsername,
                CreateDate = DateTime.UtcNow,

                CustomerCode = request.CustomerCode,
                CustomerName = request.CustomerName,
                CustomerAddress = request.CustomerAddress,
                CustomerTel = request.CustomerTel,
                CustomerEmail = request.CustomerEmail,
                Remark = request.Remark,
                TagPriceMultiplier = request.TagPriceMultiplier,
                CurrencyUnit = request.CurrencyUnit,
                CurrencyRate = request.CurrencyRate,

                ProductCostDetail = JsonSerializer.Serialize(request.Prictransection, options),
                CustomStockInfo = request.CustomStockInfo != null && request.CustomStockInfo.Any()
                    ? JsonSerializer.Serialize(request.CustomStockInfo, options)
                    : null,
            };

            _jewelryContext.TbtStockPieceCostVersion.Add(priceTransactionList);

            if (request.IsOriginCost)
            {
                piece.ProductCostDetail = priceTransactionList.ProductCostDetail;
                piece.ProductCost = request.Prictransection.Sum(x => x.TotalPrice);

                piece.UpdateBy = CurrentUsername;
                piece.UpdateDate = DateTime.UtcNow;
                _jewelryContext.TbtStockPiece.Update(piece);
            }

            if (!string.IsNullOrEmpty(request.PlanRunning))
            {
                var costPlan = (from item in _jewelryContext.TbtStockPieceCostPlan
                                where item.Running == request.PlanRunning
                                select item).FirstOrDefault();

                if (costPlan != null)
                {
                    costPlan.VersionRunning = priceTransactionList.Running;
                    costPlan.UpdateBy = CurrentUsername;
                    costPlan.UpdateDate = DateTime.UtcNow;

                    costPlan.StatusId = JobStatus.Completed;
                    costPlan.StatusName = JobStatus.GetStatusNameEn(JobStatus.Completed);

                    _jewelryContext.TbtStockPieceCostPlan.Update(costPlan);
                }

                var myJob = (from job in _jewelryContext.TbtMyJob
                             where job.JobRunning == request.PlanRunning
                             select job).FirstOrDefault();
                if (myJob != null)
                {
                    myJob.StatusId = JobStatus.Completed;
                    myJob.StatusName = JobStatus.GetStatusNameEn(JobStatus.Completed);
                    myJob.UpdateBy = CurrentUsername;
                    myJob.UpdateDate = DateTime.UtcNow;

                    _jewelryContext.TbtMyJob.Update(myJob);
                }
            }

            await _jewelryContext.SaveChangesAsync();
            return "success";
        }
        public IQueryable<jewelry.Model.Stock.Product.ListProductCost.Response> GetProductCostDetailVersion(string stockNumber)
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            stockNumber = _jewelryContext.Resolve(stockNumber) ?? stockNumber;

            var response = (from item in _jewelryContext.TbtStockPieceCostVersion
                            where item.StockNumber == stockNumber
                            select new jewelry.Model.Stock.Product.ListProductCost.Response()
                            {
                                Running = item.Running,
                                StockNumber = item.StockNumber,
                                CustomerCode = item.CustomerCode,
                                CustomerName = item.CustomerName,
                                CustomerAddress = item.CustomerAddress,
                                CustomerTel = item.CustomerTel,
                                CustomerEmail = item.CustomerEmail,
                                Remark = item.Remark,
                                TagPriceMultiplier = item.TagPriceMultiplier ?? 1,
                                CurrencyUnit = item.CurrencyUnit,
                                CurrencyRate = item.CurrencyRate,
                                CreateBy = item.CreateBy,
                                CreateDate = item.CreateDate,
                                UpdateBy = item.UpdateBy,
                                UpdateDate = item.UpdateDate,
                                Prictransection = JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.ListProductCost.ResponseItem>>(item.ProductCostDetail, options),
                                CustomStockInfo = !string.IsNullOrEmpty(item.CustomStockInfo)
                                    ? JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.ListProductCost.CustomStockInfoItem>>(item.CustomStockInfo, options)
                                    : null
                            });

            return response;
        }

        public jewelry.Model.Stock.Product.GetCostVersion.Response GetCostVersion(jewelry.Model.Stock.Product.GetCostVersion.Request request)
        {
            if (string.IsNullOrEmpty(request.PlanRunning))
            {
                throw new HandleException("PlanRunning is Required");
            }

            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var costVersion = (from item in _jewelryContext.TbtStockPieceCostVersion
                               where item.JobRunning == request.PlanRunning
                               select item).FirstOrDefault();

            if (costVersion == null)
            {
                throw new HandleException(ErrorMessage.NotFound);
            }

            var response = new jewelry.Model.Stock.Product.GetCostVersion.Response()
            {
                Running = costVersion.Running,
                JobRunning = costVersion.JobRunning,
                StockNumber = costVersion.StockNumber,
                CustomerCode = costVersion.CustomerCode,
                CustomerName = costVersion.CustomerName,
                CustomerAddress = costVersion.CustomerAddress,
                CustomerTel = costVersion.CustomerTel,
                CustomerEmail = costVersion.CustomerEmail,
                Remark = costVersion.Remark,
                TagPriceMultiplier = costVersion.TagPriceMultiplier ?? 1,
                CurrencyUnit = costVersion.CurrencyUnit,
                CurrencyRate = costVersion.CurrencyRate,
                CreateBy = costVersion.CreateBy,
                CreateDate = costVersion.CreateDate,
                UpdateBy = costVersion.UpdateBy,
                UpdateDate = costVersion.UpdateDate,
                Prictransection = JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.GetCostVersion.ResponseItem>>(costVersion.ProductCostDetail, options) ?? new List<jewelry.Model.Stock.Product.GetCostVersion.ResponseItem>(),
                CustomStockInfo = !string.IsNullOrEmpty(costVersion.CustomStockInfo)
                    ? JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.GetCostVersion.CustomStockInfoItem>>(costVersion.CustomStockInfo, options)
                    : null
            };

            return response;
        }

        public IQueryable<jewelry.Model.Stock.Product.ListStockCostPlan.Response> ListStockCostPlan(jewelry.Model.Stock.Product.ListStockCostPlan.Search request)
        {
            var query = (from item in _jewelryContext.TbtStockPieceCostPlan
                         select item);

            // Apply filters
            if (!string.IsNullOrEmpty(request.StockNumber))
            {
                var normalized = StockNumberSearch.Normalize(request.StockNumber);
                if (!string.IsNullOrEmpty(normalized))
                {
                    query = query.Where(x => x.StockNumber.Replace("-", "").Contains(normalized));
                }
            }

            if (!string.IsNullOrEmpty(request.Running))
            {
                query = query.Where(x => x.Running.Contains(request.Running));
            }

            if (request.StatusId.HasValue)
            {
                query = query.Where(x => x.StatusId == request.StatusId.Value);
            }

            if (!string.IsNullOrEmpty(request.StatusName))
            {
                query = query.Where(x => x.StatusName.Contains(request.StatusName));
            }

            if (!string.IsNullOrEmpty(request.CreateBy))
            {
                query = query.Where(x => x.CreateBy.Contains(request.CreateBy));
            }

            if (request.CreateDateFrom.HasValue)
            {
                query = query.Where(x => x.CreateDate >= request.CreateDateFrom.Value);
            }

            if (request.CreateDateTo.HasValue)
            {
                var endDate = request.CreateDateTo.Value.AddDays(1);
                query = query.Where(x => x.CreateDate < endDate);
            }

            if (request.IsActive.HasValue)
            {
                query = query.Where(x => x.IsActive == request.IsActive.Value);
            }

            var response = from item in query
                           select new jewelry.Model.Stock.Product.ListStockCostPlan.Response()
                           {
                               Running = item.Running,
                               StockNumber = item.StockNumber,
                               Remark = item.Remark,
                               StatusId = item.StatusId,
                               StatusName = item.StatusName,
                               VersionRunning = item.VersionRunning,
                               IsMobileActive = item.IsMobileActive,
                               IsActive = item.IsActive,
                               CreateBy = item.CreateBy,
                               CreateDate = item.CreateDate,
                               UpdateBy = item.UpdateBy,
                               UpdateDate = item.UpdateDate
                           };

            return response;
        }
        public IQueryable<jewelry.Model.Stock.Product.ListCostVersion.Response> ListCostVersion(jewelry.Model.Stock.Product.ListCostVersion.Search request)
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var query = (from item in _jewelryContext.TbtStockPieceCostVersion
                         select item);

            if (!string.IsNullOrEmpty(request.StockNumber))
            {
                var normalized = StockNumberSearch.Normalize(request.StockNumber);
                if (!string.IsNullOrEmpty(normalized))
                {
                    query = query.Where(x => x.StockNumber.Replace("-", "").Contains(normalized));
                }
            }

            if (!string.IsNullOrEmpty(request.Running))
            {
                query = query.Where(x => x.Running.Contains(request.Running));
            }

            if (!string.IsNullOrEmpty(request.CreateBy))
            {
                query = query.Where(x => x.CreateBy.Contains(request.CreateBy));
            }

            if (request.CreateDateFrom.HasValue)
            {
                query = query.Where(x => x.CreateDate >= request.CreateDateFrom.Value);
            }

            if (request.CreateDateTo.HasValue)
            {
                var endDate = request.CreateDateTo.Value.AddDays(1);
                query = query.Where(x => x.CreateDate < endDate);
            }

            var response = from item in query
                           select new jewelry.Model.Stock.Product.ListCostVersion.Response()
                           {
                               Running = item.Running,
                               StockNumber = item.StockNumber,
                               CustomerCode = item.CustomerCode,
                               CustomerName = item.CustomerName,
                               CustomerAddress = item.CustomerAddress,
                               CustomerTel = item.CustomerTel,
                               CustomerEmail = item.CustomerEmail,
                               Remark = item.Remark,
                               TagPriceMultiplier = item.TagPriceMultiplier ?? 1,
                               CurrencyUnit = item.CurrencyUnit,
                               CurrencyRate = item.CurrencyRate,
                               CreateBy = item.CreateBy,
                               CreateDate = item.CreateDate,
                               UpdateBy = item.UpdateBy,
                               UpdateDate = item.UpdateDate,
                               Prictransection = JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.ListCostVersion.ResponseItem>>(item.ProductCostDetail, options),
                               CustomStockInfo = !string.IsNullOrEmpty(item.CustomStockInfo)
                                   ? JsonSerializer.Deserialize<List<jewelry.Model.Stock.Product.ListCostVersion.CustomStockInfoItem>>(item.CustomStockInfo, options)
                                   : null
                           };

            return response;
        }

        public IQueryable<jewelry.Model.Stock.Product.ListName.Response> ListName(jewelry.Model.Stock.Product.ListName.Request request)
        {
            if (request.Mode == "TH")
            {
                var response = (
                    from item in _jewelryContext.TbtSku
                    where item.ProductNameTh.Contains(request.Text)
                    select new jewelry.Model.Stock.Product.ListName.Response()
                    {
                        Text = item.ProductNameTh
                    }).Distinct();

                return response;
            }

            if (request.Mode == "EN")
            {
                var response = (
                    from item in _jewelryContext.TbtSku
                    where item.ProductNameEn.Contains(request.Text)
                    select new jewelry.Model.Stock.Product.ListName.Response()
                    {
                        Text = item.ProductNameEn
                    }).Distinct();

                return response;
            }

            throw new HandleException("Mode is Required");
        }



        #region Dashboard APIs

        public async Task<DashboardResponse> GetProductDashboard(DashboardRequest request)
        {
            var response = new DashboardResponse
            {
                DataAtDate = DateTimeOffset.UtcNow.DateTime
            };

            // Get stock summary
            response.Summary = await GetStockSummary(request);

            // Get category breakdown (grouped by ProductTypeName, ProductionType, ProductionTypeSize)
            response.Categories = await GetCategoryBreakdown(request);

            // Get last activities (recent 10 products)
            response.LastActivities = await GetLastActivities(request);

            return response;
        }

        public async Task<TodayReportResponse> GetTodayReport(DashboardRequest request)
        {
            var today = DateTime.UtcNow.Date;
            var tomorrow = today.AddDays(1);

            var response = new TodayReportResponse
            {
                ReportDate = today
            };

            // Today's summary
            response.Summary = await GetTodaySummary(today, tomorrow, request);

            // Today's transactions (products created today)
            response.Transactions = await GetTodayTransactions(today, tomorrow, request);

            return response;
        }

        public async Task<WeeklyReportResponse> GetWeeklyReport(DashboardRequest request)
        {
            var now = DateTimeOffset.UtcNow;
            var startOfWeek = new DateTimeOffset(now.Date.AddDays(-(int)now.DayOfWeek), now.Offset);
            var endOfWeek = startOfWeek.AddDays(7);

            var response = new WeeklyReportResponse
            {
                WeekStartDate = startOfWeek.UtcDateTime,
                WeekEndDate = endOfWeek.DateTime,
                WeekNumber = $"Week {GetWeekOfYear(now.DateTime)}"
            };

            // Weekly summary
            response.Summary = await GetWeeklySummary(startOfWeek, endOfWeek, request);

            // Daily movements
            response.DailyMovements = await GetDailyMovements(startOfWeek, endOfWeek, request);

            return response;
        }

        public async Task<MonthlyReportResponse> GetMonthlyReport(DashboardRequest request)
        {
            var now = DateTimeOffset.UtcNow;
            var startOfMonth = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, now.Offset);
            var endOfMonth = startOfMonth.AddMonths(1);

            var response = new MonthlyReportResponse
            {
                Year = now.Year,
                Month = now.Month,
                MonthName = now.ToString("MMMM"),
                MonthStartDate = startOfMonth.DateTime,
                MonthEndDate = endOfMonth.AddDays(-1).DateTime
            };

            // Monthly summary
            response.Summary = await GetMonthlySummary(startOfMonth, endOfMonth, request);

            // Weekly comparisons
            response.WeeklyComparisons = await GetWeeklyComparisons(startOfMonth, endOfMonth, request);

            return response;
        }

        #endregion

        #region Private Helper Methods

        private IQueryable<StockDashboardItem> BuildStockQuery(DashboardRequest request)
        {
            var query = from piece in _jewelryContext.TbtStockPiece.AsNoTracking()
                        join sku in _jewelryContext.TbtSku.AsNoTracking() on piece.SkuCode equals sku.SkuCode
                        where piece.Status == "IN_STOCK" || piece.Status == "RESERVED"
                        select new StockDashboardItem
                        {
                            StockNumber = piece.StockNumber,
                            ProductNumber = sku.ProductNumber,
                            ProductNameTh = sku.ProductNameTh,
                            ProductNameEn = sku.ProductNameEn,
                            ProductType = sku.ProductType,
                            ProductTypeName = sku.ProductTypeName,
                            ProductionType = sku.ProductionType,
                            ProductionTypeSize = sku.ProductionTypeSize,
                            Status = piece.Status,
                            Qty = piece.Qty,
                            ProductPrice = sku.DefaultPrice ?? 0m,
                            Mold = sku.Mold,
                            MoldDesign = sku.MoldDesign,
                            Wo = piece.Wo,
                            WoNumber = piece.WoNumber,
                            CreateDate = piece.CreateDate,
                            CreateBy = piece.CreateBy
                        };

            if (request.ProductType != null && request.ProductType.Any())
            {
                query = query.Where(x => request.ProductType.Contains(x.ProductType));
            }

            if (request.ProductionType != null && request.ProductionType.Any())
            {
                query = query.Where(x => request.ProductionType.Contains(x.ProductionType));
            }

            if (request.ProductionTypeSize != null && request.ProductionTypeSize.Any())
            {
                query = query.Where(x => request.ProductionTypeSize.Contains(x.ProductionTypeSize));
            }

            if (!string.IsNullOrEmpty(request.Status))
            {
                query = query.Where(x => x.Status == request.Status);
            }

            return query;
        }

        private async Task<StockSummary> GetStockSummary(DashboardRequest request)
        {
            var query = BuildStockQuery(request);

            var summary = await query
                .GroupBy(x => 1)
                .Select(g => new StockSummary
                {
                    // จำนวนสินค้า = จำนวนชิ้นจริง (ล็อตเงินนับตาม qty ไม่ใช่จำนวนแถว piece)
                    TotalProducts = (int)g.Sum(x => x.Qty),
                    TotalQuantity = g.Sum(x => x.Qty),
                    TotalValue = g.Sum(x => x.ProductPrice * x.Qty),
                    AvailableQuantity = g.Where(x => x.Status == "Available").Sum(x => x.Qty),
                    OnProcessQuantity = g.Where(x => x.Status != "Available").Sum(x => x.Qty),
                    AvailableCount = g.Count(x => x.Status == "Available"),
                    OnProcessCount = g.Count(x => x.Status != "Available")
                })
                .FirstOrDefaultAsync();

            return summary ?? new StockSummary();
        }

        private async Task<List<ProductCategoryBreakdown>> GetCategoryBreakdown(DashboardRequest request)
        {
            var query = BuildStockQuery(request);

            var categories = await query
                .GroupBy(x => new
                {
                    x.ProductTypeName,
                    x.ProductionType,
                    x.ProductionTypeSize
                })
                .Select(g => new ProductCategoryBreakdown
                {
                    ProductTypeName = g.Key.ProductTypeName ?? "Unknown",
                    ProductionType = g.Key.ProductionType ?? "Unknown",
                    ProductionTypeSize = g.Key.ProductionTypeSize ?? "Unknown",
                    // จำนวนสินค้า = จำนวนชิ้นจริง (เหมือน TotalQuantity ด้านล่าง — คงไว้ 2 ชื่อ field เพื่อ backward-compat กับผู้เรียกเดิม)
                    Count = (int)g.Sum(x => x.Qty),
                    TotalQuantity = g.Sum(x => x.Qty),
                    TotalOnProcessQuantity = g.Where(x => x.Status != "Available").Sum(x => x.Qty),
                    TotalValue = g.Sum(x => x.ProductPrice * x.Qty),
                    AveragePrice = g.Average(x => x.ProductPrice)
                })
                .OrderByDescending(x => x.TotalValue)
                .ToListAsync();

            return categories;
        }

        private async Task<List<LastActivity>> GetLastActivities(DashboardRequest request)
        {
            var query = BuildStockQuery(request);

            var activities = await query
                .OrderByDescending(x => x.CreateDate)
                .Take(10)
                .Select(x => new LastActivity
                {
                    StockNumber = x.StockNumber,
                    ProductNumber = x.ProductNumber,
                    ProductNameTh = x.ProductNameTh,
                    ProductNameEn = x.ProductNameEn,
                    ProductTypeName = x.ProductTypeName,
                    ProductionType = x.ProductionType,
                    ProductionTypeSize = x.ProductionTypeSize,
                    Status = x.Status,
                    Qty = x.Qty,
                    ProductPrice = x.ProductPrice,
                    Mold = x.MoldDesign ?? x.Mold,
                    WoText = x.Wo + x.WoNumber.ToString(),
                    CreateDate = x.CreateDate,
                    CreateBy = x.CreateBy
                })
                .ToListAsync();

            return activities;
        }

        private async Task<TodaySummary> GetTodaySummary(DateTimeOffset today, DateTimeOffset tomorrow, DashboardRequest request)
        {
            var query = BuildStockQuery(request)
                .Where(x => x.CreateDate >= today.StartOfDayUtc() && x.CreateDate < tomorrow.EndOfDayUtc());

            var summary = await query
                .GroupBy(x => 1)
                .Select(g => new TodaySummary
                {
                    TotalTransactions = g.Count(),
                    NewStockItems = (int)g.Sum(x => x.Qty),
                    TotalValue = g.Sum(x => x.ProductPrice * x.Qty),
                    PriceChanges = 0, // TODO: Implement price change tracking if needed
                    LowStockAlerts = 0 // TODO: Implement low stock logic if needed
                })
                .FirstOrDefaultAsync();

            return summary ?? new TodaySummary();
        }

        private async Task<List<LastActivity>> GetTodayTransactions(DateTimeOffset today, DateTimeOffset tomorrow, DashboardRequest request)
        {
            var query = BuildStockQuery(request)
                .Where(x => x.CreateDate >= today.StartOfDayUtc() && x.CreateDate < tomorrow.EndOfDayUtc());

            var transactions = await query
                .OrderByDescending(x => x.CreateDate)
                .Select(x => new LastActivity
                {
                    StockNumber = x.StockNumber,
                    ProductNumber = x.ProductNumber,
                    ProductNameTh = x.ProductNameTh,
                    ProductNameEn = x.ProductNameEn,
                    ProductTypeName = x.ProductTypeName,
                    ProductionType = x.ProductionType,
                    ProductionTypeSize = x.ProductionTypeSize,
                    Status = x.Status,
                    Qty = x.Qty,
                    ProductPrice = x.ProductPrice,
                    Mold = x.MoldDesign ?? x.Mold,
                    WoText = x.Wo + x.WoNumber.ToString(),
                    CreateDate = x.CreateDate,
                    CreateBy = x.CreateBy
                })
                .ToListAsync();

            return transactions;
        }

        private async Task<WeeklySummary> GetWeeklySummary(DateTimeOffset startOfWeek, DateTimeOffset endOfWeek, DashboardRequest request)
        {
            var query = BuildStockQuery(request)
                .Where(x => x.CreateDate >= startOfWeek.StartOfDayUtc() && x.CreateDate < endOfWeek.EndOfDayUtc());

            var summary = await query
                .GroupBy(x => 1)
                .Select(g => new WeeklySummary
                {
                    TotalTransactions = g.Count(),
                    NewStockItems = (int)g.Sum(x => x.Qty),
                    TotalValue = g.Sum(x => x.ProductPrice * x.Qty),
                    PriceChanges = 0,
                    LowStockAlerts = 0
                })
                .FirstOrDefaultAsync();

            return summary ?? new WeeklySummary();
        }

        private async Task<List<DailyMovement>> GetDailyMovements(DateTimeOffset startOfWeek, DateTimeOffset endOfWeek, DashboardRequest request)
        {
            var query = BuildStockQuery(request)
                .Where(x => x.CreateDate >= startOfWeek.StartOfDayUtc() && x.CreateDate < endOfWeek.EndOfDayUtc());

            var movements = await query
                .GroupBy(x => x.CreateDate.Date)
                .Select(g => new DailyMovement
                {
                    Date = g.Key,
                    TransactionCount = g.Count(),
                    NewStockCount = (int)g.Sum(x => x.Qty),
                    TotalValue = g.Sum(x => x.ProductPrice * x.Qty)
                })
                .OrderBy(x => x.Date)
                .ToListAsync();

            return movements;
        }

        private async Task<MonthlySummary> GetMonthlySummary(DateTimeOffset startOfMonth, DateTimeOffset endOfMonth, DashboardRequest request)
        {
            var query = BuildStockQuery(request)
                .Where(x => x.CreateDate >= startOfMonth.StartOfDayUtc() && x.CreateDate < endOfMonth.EndOfDayUtc());

            var summary = await query
                .GroupBy(x => 1)
                .Select(g => new MonthlySummary
                {
                    TotalTransactions = g.Count(),
                    NewStockItems = (int)g.Sum(x => x.Qty),
                    TotalValue = g.Sum(x => x.ProductPrice * x.Qty),
                    PriceChanges = 0,
                    TotalAvailableProducts = g.Count(x => x.Status == "Available")
                })
                .FirstOrDefaultAsync();

            return summary ?? new MonthlySummary();
        }

        private async Task<List<WeeklyComparison>> GetWeeklyComparisons(DateTimeOffset startOfMonth, DateTimeOffset endOfMonth, DashboardRequest request)
        {
            var query = BuildStockQuery(request)
                .Where(x => x.CreateDate >= startOfMonth.StartOfDayUtc() && x.CreateDate < endOfMonth.EndOfDayUtc());

            var data = await query.ToListAsync();

            var weeklyComparisons = data
                .GroupBy(x => GetWeekOfYear(x.CreateDate))
                .Select(g => new WeeklyComparison
                {
                    WeekNumber = g.Key,
                    WeekStartDate = g.Min(x => x.CreateDate.Date),
                    WeekEndDate = g.Max(x => x.CreateDate.Date).AddDays(6),
                    TransactionCount = g.Count(),
                    NewStockCount = (int)g.Sum(x => x.Qty),
                    TotalValue = g.Sum(x => x.ProductPrice * x.Qty)
                })
                .OrderBy(x => x.WeekNumber)
                .ToList();

            return weeklyComparisons;
        }

        private static int GetWeekOfYear(DateTime date)
        {
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            var calendar = culture.Calendar;
            var dateTimeFormatInfo = culture.DateTimeFormat;
            return calendar.GetWeekOfYear(date, dateTimeFormatInfo.CalendarWeekRule, dateTimeFormatInfo.FirstDayOfWeek);
        }

        #endregion

        private string GetNameGroupGroup(string type)
        {
            switch (type)
            {
                case "Gold":
                    return "Gold";
                case "Gem":
                case "Diamond":
                    return "Gem";
                default:
                    return "Other";

            }
        }

        public async Task<jewelry.Model.Stock.Product.MaterialValuationSummary.Response> GetMaterialValuationSummary(jewelry.Model.Stock.Product.MaterialValuationSummary.Request request)
        {
            var query = _jewelryContext.TbtStockPieceMaterial.AsNoTracking().AsQueryable();

            if (!string.IsNullOrEmpty(request.Region))
            {
                query = query.Where(x => x.Region == request.Region);
            }

            if (!string.IsNullOrEmpty(request.ProductType))
            {
                query = query.Where(x => x.StockPieceNavigation.SkuCodeNavigation.ProductType == request.ProductType);
            }

            var summary = await query
                .GroupBy(x => 1)
                .Select(g => new jewelry.Model.Stock.Product.MaterialValuationSummary.SummaryItem
                {
                    TotalCount = g.Count(),
                    // ล็อตเงิน 1 piece มีได้หลายชิ้น (qty) — material เป็น BOM ต่อ 1 ชิ้น ต้องคูณ qty ของ piece ถึงจะได้น้ำหนัก/มูลค่ารวมจริง
                    TotalWeight = g.Sum(x => (x.Weight ?? 0) * x.StockPieceNavigation.Qty),
                    TotalValue = g.Sum(x => (x.Price ?? 0) * x.StockPieceNavigation.Qty)
                })
                .FirstOrDefaultAsync() ?? new jewelry.Model.Stock.Product.MaterialValuationSummary.SummaryItem();

            var byType = await query
                .GroupBy(x => x.Type.Trim().ToUpper())
                .Select(g => new jewelry.Model.Stock.Product.MaterialValuationSummary.ByTypeItem
                {
                    Type = g.Key,
                    Count = g.Count(),
                    TotalWeight = g.Sum(x => (x.Weight ?? 0) * x.StockPieceNavigation.Qty),
                    TotalValue = g.Sum(x => (x.Price ?? 0) * x.StockPieceNavigation.Qty)
                })
                .ToListAsync();

            foreach (var item in byType)
            {
                item.Type = ToDisplayMaterialType(item.Type);
            }

            return new jewelry.Model.Stock.Product.MaterialValuationSummary.Response
            {
                Summary = summary,
                ByType = byType.OrderByDescending(x => x.TotalValue).ToList()
            };
        }

        public async Task<List<jewelry.Model.Stock.Product.Availability.Response>> GetAvailability(jewelry.Model.Stock.Product.Availability.Request request)
        {
            var stockNumbers = (request.StockNumbers ?? new List<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct()
                .ToList();

            if (!stockNumbers.Any())
            {
                throw new HandleException("Stock Numbers is required.");
            }

            if (stockNumbers.Count > 500)
            {
                throw new HandleException("Stock Numbers must not exceed 500 items.");
            }

            var resolvedNumbers = await _jewelryContext.ResolveAsync(stockNumbers);
            stockNumbers = resolvedNumbers.Values.Distinct().ToList();

            var pieces = await _jewelryContext.TbtStockPiece
                .AsNoTracking()
                .Where(p => stockNumbers.Contains(p.StockNumber))
                .ToListAsync();

            // PK คือ (stock_number, product_code) — เลขสต็อกเดียวอาจมีได้มากกว่า 1 แถว จึง group แล้วเอาแถวแรก ห้าม ToDictionary ตรงๆ
            return pieces
                .GroupBy(p => p.StockNumber)
                .Select(g => g.First())
                .Select(p => new jewelry.Model.Stock.Product.Availability.Response
                {
                    StockNumber = p.StockNumber,
                    StockNumberOrigin = p.StockNumberOrigin,
                    ProductCode = p.ProductCode,
                    LocationCode = p.LocationCode,
                    Qty = p.Qty,
                    QtyReserved = p.QtyReserved,
                    QtyAvailable = StockPieceQtyHelper.Available(p),
                    Status = p.Status
                })
                .ToList();
        }

        private static string ToDisplayMaterialType(string normalizedType)
        {
            if (string.IsNullOrEmpty(normalizedType))
                return normalizedType;

            return char.ToUpper(normalizedType[0]) + normalizedType.Substring(1).ToLower();
        }
    }

    internal class StockDashboardItem
    {
        public string StockNumber { get; set; } = null!;
        public string? ProductNumber { get; set; }
        public string ProductNameTh { get; set; } = null!;
        public string ProductNameEn { get; set; } = null!;
        public string? ProductType { get; set; }
        public string? ProductTypeName { get; set; }
        public string? ProductionType { get; set; }
        public string? ProductionTypeSize { get; set; }
        public string? Status { get; set; }
        public decimal Qty { get; set; }
        public decimal ProductPrice { get; set; }
        public string? Mold { get; set; }
        public string? MoldDesign { get; set; }
        public string? Wo { get; set; }
        public int? WoNumber { get; set; }
        public DateTime CreateDate { get; set; }
        public string CreateBy { get; set; } = null!;
    }
}
