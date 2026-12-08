using jewelry.Model.Exceptions;
using Jewelry.Data.Context;
using Jewelry.Data.Models.Jewelry;
using Jewelry.Service.Helper;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Jewelry.Service.Stock.Product
{
    public static class ProductServiceExtension
    {
        public static IQueryable<TbtStockPiece> ApplyListSearch(this IQueryable<TbtStockPiece> pieces, JewelryContext ctx, jewelry.Model.Stock.Product.List.Search request)
        {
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
                    || ctx.TbtStockUnit.Any(u =>
                        u.StockNumber == x.StockNumber
                        && u.ProductCode == x.ProductCode
                        && u.Status != "SOLD"
                        && locationArray.Contains(u.LocationCode)));
            }
            if (!string.IsNullOrEmpty(request.ProductNumber))
            {
                var productNumberUpper = request.ProductNumber.ToUpper();
                pieces = pieces.Where(x => x.ProductCode.ToUpper().Contains(productNumberUpper)
                    || (x.SkuCodeNavigation.ProductNumber != null && x.SkuCodeNavigation.ProductNumber.ToUpper().Contains(productNumberUpper)));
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
                pieces = pieces.Where(x => ctx.TbtStockPieceQuickPrice.Any(q => q.StockNumber == x.StockNumber && q.IsActive));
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
                    ? ctx.TbmGem.AsNoTracking().Where(g => gemCodes.Contains(g.Code)).ToList()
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
                var candidates = ctx.TbtStockPiece
                    .AsNoTracking()
                    .Where(x => rawStocks.Contains(x.StockNumber))
                    .Select(x => new { x.StockNumber, x.ProductCode })
                    .ToList();
                var foundStocks = candidates.Select(c => StockNumberSearch.Normalize(c.StockNumber)).ToHashSet();
                var missingStock = wanted.Select(w => w.Stock).Where(n => !foundStocks.Contains(n)).Distinct().ToList();
                if (missingStock.Count > 0)
                {
                    candidates.AddRange(ctx.TbtStockPiece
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

            return pieces;
        }
    }
}
