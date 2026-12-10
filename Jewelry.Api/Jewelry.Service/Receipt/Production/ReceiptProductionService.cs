using jewelry.Model.Constant;
using jewelry.Model.Exceptions;
using jewelry.Model.Receipt.Production.PlanGet;
using Jewelry.Data.Context;
using Jewelry.Data.Models.Jewelry;
using Jewelry.Service.Base;
using Jewelry.Service.Helper;
using Jewelry.Service.Stock;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Index.HPRtree;
using NetTopologySuite.Triangulate.QuadEdge;
using NPOI.OpenXmlFormats.Dml;
using NPOI.Util;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using System.Threading.Tasks;
using System.Transactions;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory;
using static Microsoft.EntityFrameworkCore.DbLoggerCategory.Database;

namespace Jewelry.Service.Receipt.Production
{
    public class ReceiptProductionService : BaseService, IReceiptProductionService
    {
        private readonly JewelryContext _jewelryContext;
        private IHostEnvironment _hostingEnvironment;
        private readonly IRunningNumber _runningNumberService;
        public ReceiptProductionService(JewelryContext JewelryContext, IHttpContextAccessor httpContextAccessor,
            IHostEnvironment HostingEnvironment, IRunningNumber runningNumberService) : base(JewelryContext, httpContextAccessor)
        {
            _jewelryContext = JewelryContext;
            _hostingEnvironment = HostingEnvironment;
            _runningNumberService = runningNumberService;
        }

        public IQueryable<jewelry.Model.Receipt.Production.PlanList.Response> ListPlan(jewelry.Model.Receipt.Production.PlanList.Search request)
        {
            var query = (from item in _jewelryContext.TbtStockProductReceiptPlan
                         .Include(o => o.TbtStockProductReceiptItem)

                         join plan in _jewelryContext.TbtProductionPlan
                         .Include(o => o.ProductTypeNavigation)
                         .Include(o => o.CustomerTypeNavigation)
                         on item.WoText equals plan.WoText

                         where item.IsComplete == false
                         //&& item.CreateDate >= request.ReceiptDateStart.StartOfDayUtc()
                         //&& item.CreateDate <= request.ReceiptDateEnd.EndOfDayUtc()
                         select new { item, plan });

            //var testtttt = query.ToList();

            if (request.ReceiptDateStart.HasValue)
            {
                query = query.Where(x => x.item.CreateDate >= request.ReceiptDateStart.Value.StartOfDayUtc());
            }

            //var testtt = query.ToList();

            if (request.ReceiptDateEnd.HasValue)
            {
                query = query.Where(x => x.item.CreateDate <= request.ReceiptDateEnd.Value.EndOfDayUtc());
            }

            //var testttt = query.ToList();

            if (!string.IsNullOrEmpty(request.ReceiptNumber))
            {
                query = query.Where(x => x.item.Running.Contains(request.ReceiptNumber.ToUpper()));
            }
            if (!string.IsNullOrEmpty(request.WoText))
            {
                query = query.Where(x => x.item.WoText.Contains(request.WoText.ToUpper()));
            }
            if (!string.IsNullOrEmpty(request.Mold))
            {
                query = query.Where(x => x.plan.Mold.Contains(request.Mold.ToUpper()));
            }

            if (!string.IsNullOrEmpty(request.ProductNumber))
            {
                query = query.Where(x => x.plan.ProductNumber.Contains(request.ProductNumber.ToUpper()));
            }
            if (request.ProductType != null && request.ProductType.Any())
            {
                var productTypeArray = request.ProductType.Select(x => x).ToArray();
                query = query.Where(x => productTypeArray.Contains(x.plan.ProductType));
            }

            if (request.GoldType != null && request.GoldType.Any())
            {
                var goldTypeArray = request.GoldType.Select(x => x).ToArray();
                query = query.Where(x => goldTypeArray.Contains(x.plan.Type));
            }
            if (request.GoldSize != null && request.GoldSize.Any())
            {
                var goldSizeArray = request.GoldSize.Select(x => x).ToArray();
                query = query.Where(x => goldSizeArray.Contains(x.plan.TypeSize));
            }

            var response = (from receip in query
                            select new jewelry.Model.Receipt.Production.PlanList.Response()
                            {
                                Id = receip.plan.Id,
                                Wo = receip.plan.Wo,
                                WoNumber = receip.plan.WoNumber,
                                WoText = receip.plan.WoText,

                                ReceiptNumber = receip.item.Running,
                                ReceiptDate = receip.item.CreateDate,

                                IsCompleted = receip.item.IsComplete,
                                IsRunning = receip.item.IsRunning,
                                QtyRunning = receip.item.QtyRunning,

                                ProductNumber = receip.plan.ProductNumber,
                                ProductTypeName = receip.plan.ProductTypeNavigation.NameTh,
                                ProductType = receip.plan.ProductType,
                                ProductQty = receip.plan.ProductQty,

                                Mold = receip.plan.Mold,
                                Gold = receip.plan.Type,
                                GoldSize = receip.plan.TypeSize,

                                ReceiptStocks = receip.item.TbtStockProductReceiptItem.Select(x => new jewelry.Model.Receipt.Production.PlanList.ReceiptStock()
                                {
                                    StockNumber = x.StockReceiptNumber,
                                    IsReceipt = x.IsReceipt
                                })
                            });


            return response;

        }
        public async Task<jewelry.Model.Receipt.Production.PlanGet.Response> GetPlan(jewelry.Model.Receipt.Production.PlanGet.Request request)
        {
            var query = (from item in _jewelryContext.TbtStockProductReceiptPlan
                        .Include(o => o.TbtStockProductReceiptItem)

                         join plan in _jewelryContext.TbtProductionPlan
                         .Include(o => o.ProductTypeNavigation)
                         .Include(o => o.CustomerTypeNavigation)
                         .Include(o => o.TbtProductionPlanPrice)
                         .Include(o => o.TbtProductionPlanStatusHeader)
                         .ThenInclude(t => t.TbtProductionPlanStatusDetailGem)
                         on item.WoText equals plan.WoText

                         //join _gem in _jewelryContext.TbtProductionPlanStatusDetailGem
                         //on plan.Id equals _gem.ProductionPlanId into joinedGem
                         //from gems in joinedGem.DefaultIfEmpty()

                         where item.Running == request.running
                         select new { item, plan }).AsSplitQuery().FirstOrDefault();

            if (query == null)
            {
                throw new KeyNotFoundException($"{ErrorMessage.NotFound} --> receipt plan");
            }

            var response = new jewelry.Model.Receipt.Production.PlanGet.Response()
            {
                Id = query.plan.Id,
                ReceiptNumber = query.item.Running,

                Wo = query.plan.Wo,
                WoNumber = query.plan.WoNumber,
                WoText = query.plan.WoText,

                ReceiptDate = query.item.CreateDate,
                IsCompleted = query.item.IsComplete,

                IsRunning = query.item.IsRunning,
                QtyRunning = query.item.QtyRunning,

                ProductNumber = query.plan.ProductNumber,
                ProductName = query.plan.ProductName,

                ProductTypeName = query.plan.ProductTypeNavigation.NameTh,
                ProductType = query.plan.ProductType,
                ProductQty = query.plan.ProductQty,

                Mold = query.plan.Mold,
                Gold = query.plan.Type,
                GoldSize = query.plan.TypeSize,

                Stocks = new List<jewelry.Model.Receipt.Production.PlanGet.ReceiptStock>()
            };

            //get gems
            if (query.plan.TbtProductionPlanStatusHeader.Any())
            {
                var header = query.plan.TbtProductionPlanStatusHeader
                    .Where(x => x.Status == ProductionPlanStatus.Gems)
                    .FirstOrDefault();

                if (header != null
                    && header.TbtProductionPlanStatusDetailGem != null
                    && header.TbtProductionPlanStatusDetailGem.Any())
                {
                    response.Gems = header.TbtProductionPlanStatusDetailGem
                                    .Where(g => g.IsActive)
                                    .Select(g => new jewelry.Model.Receipt.Production.PlanGet.Gem
                                    {
                                        GemCode = g.GemCode,
                                        GemName = g.GemName,
                                        GemPrice = g.GemPrice,
                                        GemQty = g.GemQty,
                                        GemWeight = g.GemWeight,
                                    })
                                    .ToList();
                }
            }


            //have draft
            if (!string.IsNullOrEmpty(query.item.JsonDraft) && query.item.JsonDraft != "{}")
            {
                var draft = query.item.GetStocksFromJsonDraft();
                response.Stocks.AddRange(draft);

                var breakdown = query.item.GetStocksFromBreakdownJsonDraft();
                response.BreakDown = breakdown.AsEnumerable();
            }
            else
            {
                // คำนวณราคาต้นทุนและราคาต่อชิ้น
                decimal totalCost = 0;
                decimal pricePerUnit = 0.00m;

                //if (query.plan.TbtProductionPlanPrice != null && query.plan.TbtProductionPlanPrice.Any())
                //{
                //    totalCost = query.plan.TbtProductionPlanPrice.Sum(x => x.TotalPrice);

                //    // ตรวจสอบว่าจำนวนสินค้ามากกว่า 0 ก่อนหารเพื่อป้องกัน DivideByZeroException
                //    if (response.ProductQty > 0 && totalCost > 0)
                //    {
                //        pricePerUnit = decimal.Round(totalCost / response.ProductQty, 2, MidpointRounding.AwayFromZero);
                //    }
                //    else
                //    {
                //        pricePerUnit = 0.00m;
                //    }
                //}

                //new draft
                var receiptStock = (from item in query.item.TbtStockProductReceiptItem
                                    select item).OrderBy(x => x.StockReceiptNumber);

                if (receiptStock.Any() == false)
                {
                    throw new KeyNotFoundException($"{ErrorMessage.NotFound} --> receipt stocks");
                }
                var materials = new List<jewelry.Model.Receipt.Production.PlanGet.Material>();
                if (query.plan != null && query.plan.TbtProductionPlanPrice != null && query.plan.TbtProductionPlanPrice.Any())
                {
                    var masterGoldSize = (from item in _jewelryContext.TbmGoldSize
                                          select item).ToList();

                    var masterGold = (from item in _jewelryContext.TbmGold
                                      select item).ToList();

                    var masterGem = (from item in _jewelryContext.TbmGem
                                     select item).ToList();

                    var transactions = query.plan.TbtProductionPlanPrice;
                    var planQty = query.plan.ProductQty;

                    //gold saction
                    var goldTrueWeight = transactions.Where(x => x.Name == "น้ำหนักทองรวมหลังหักเพชรพลอย").FirstOrDefault();
                    if (goldTrueWeight != null)
                    {
                        var material = new jewelry.Model.Receipt.Production.PlanGet.Material
                        {
                            Type = "Gold",
                            TypeName = goldTrueWeight.Name,
                            TypeNameDescription = goldTrueWeight.NameDescription,
                            TypeBarcode = null,
                            Qty = Math.Round(goldTrueWeight.Qty / planQty, 2),
                            QtyPrice = Math.Round(goldTrueWeight.QtyPrice, 2),
                            QtyWeight = Math.Round(goldTrueWeight.QtyWeight / planQty, 2),
                            QtyWeightPrice = Math.Round(goldTrueWeight.QtyWeightPrice, 2),
                            IsOrigin = true
                        };
                        materials.Add(material);
                    }

                    //gem saction 
                    var gemTrueWeight = transactions.Where(x => x.NameGroup == "Gem");
                    if (gemTrueWeight.Any())
                    {
                        foreach (var gem in gemTrueWeight)
                        {
                            var material = new jewelry.Model.Receipt.Production.PlanGet.Material
                            {
                                Type = gem.NameGroup,
                                TypeName = gem.Name,
                                TypeNameDescription = gem.NameDescription,
                                TypeBarcode = null,

                                Qty = Math.Round(gem.Qty / planQty, 2),
                                QtyPrice = Math.Round(gem.QtyPrice, 2),
                                QtyWeight = Math.Round(gem.QtyWeight / planQty, 2),
                                QtyWeightPrice = Math.Round(gem.QtyWeightPrice, 2),

                                IsOrigin = true
                            };

                            var matchGems = masterGem.FirstOrDefault(x => x.NameEn.Contains(material.TypeName));
                            if (matchGems == null)
                            {
                                matchGems = masterGem.FirstOrDefault(x => material.TypeName.Contains(x.NameEn));
                            }

                            if (matchGems != null)
                            {
                                material.TypeCode = matchGems.Code;
                                material.TypeCodeName = matchGems.NameEn;
                            }
                            materials.Add(material);
                        }
                    }

                    //worker zone
                    var workerPrice = transactions.Where(x => x.NameGroup == "Worker");
                    if (workerPrice.Any())
                    {
                        var _qty = workerPrice.Sum(x => x.Qty);
                        var _qtyPrice = workerPrice.Sum(x => x.QtyPrice);
                        var _qtyWeight = workerPrice.Sum(x => x.QtyWeight);
                        var _qtyWeightPrice = workerPrice.Sum(x => x.QtyWeightPrice);
                        var material = new jewelry.Model.Receipt.Production.PlanGet.Material
                        {
                            Type = "Worker",
                            TypeName = "Worker",
                            TypeNameDescription = "Worker",
                            TypeBarcode = null,

                            Qty = Math.Round(_qty / planQty, 2),
                            QtyPrice = Math.Round(_qtyPrice, 2),
                            QtyWeight = Math.Round(_qtyWeight / planQty, 2),
                            QtyWeightPrice = Math.Round(_qtyWeightPrice, 2),

                            IsOrigin = true
                        };
                        materials.Add(material);
                    }

                    //embbed zone
                    var embedPrice = transactions.Where(x => x.NameGroup == "Embed");
                    if (embedPrice.Any())
                    {
                        var _qty = embedPrice.Sum(x => x.Qty);
                        var _qtyPrice = embedPrice.Sum(x => x.QtyPrice);
                        var _qtyWeight = embedPrice.Sum(x => x.QtyWeight);
                        var _qtyWeightPrice = embedPrice.Sum(x => x.QtyWeightPrice);
                        var material = new jewelry.Model.Receipt.Production.PlanGet.Material
                        {
                            Type = "Setting",
                            TypeName = "Setting",
                            TypeNameDescription = "Setting",
                            TypeBarcode = null,

                            Qty = Math.Round(_qty / planQty, 2),
                            QtyPrice = Math.Round(_qtyPrice, 2),
                            QtyWeight = Math.Round(_qtyWeight / planQty, 2),
                            QtyWeightPrice = Math.Round(_qtyWeightPrice, 2),

                            IsOrigin = true
                        };
                        materials.Add(material);
                    }


                    //embbed zone
                    var EtcPrice = transactions.Where(x => x.NameGroup == "ETC");
                    if (EtcPrice.Any())
                    {
                        foreach (var item in EtcPrice)
                        {
                            var material = new jewelry.Model.Receipt.Production.PlanGet.Material
                            {
                                Type = "ETC",
                                TypeName = item.Name,
                                TypeNameDescription = item.NameDescription,
                                TypeBarcode = null,

                                Qty = Math.Round(item.Qty / planQty, 2),
                                QtyPrice = Math.Round(item.QtyPrice, 2),
                                QtyWeight = Math.Round(item.QtyWeight / planQty, 2),
                                QtyWeightPrice = Math.Round(item.QtyWeightPrice, 2),

                                IsOrigin = true
                            };
                            materials.Add(material);
                        }
                    }

                }

                //add braekdown by materials
                response.BreakDown = materials.AsEnumerable();

                int running = 1;
                foreach (var receipt in receiptStock)
                {
                    response.Stocks.Add(new jewelry.Model.Receipt.Production.PlanGet.ReceiptStock()
                    {
                        StockReceiptNumber = receipt.StockReceiptNumber,
                        StockNumber = null,

                        ProductNumber = MetalClassifier.IsSilver(query.plan.Type) ? response.ProductNumber : $"{response.ProductNumber}-{running.ToString()}",
                        ProductNameTH = query.plan.ProductName,
                        ProductNameEN = query.plan.ProductName,

                        Qty = 1,
                        Price = pricePerUnit, // ใช้ราคาต่อชิ้นที่คำนวณไว้

                        Size = null,
                        StudEarring = null,
                        Location = null,

                        ImageName = null,
                        ImageYear = null,
                        ImagePath = null,

                        Remark = null,
                        IsReceipt = false,

                        MoldDesign = query.plan.Mold,

                        Materials = materials
                    });

                    running++;
                }

                query.item.JsonDraft = response.MapToTbtStockProductReceiptPlanJson();
                query.item.JsonBreakdown = response.MapToTbtStockProductReceiptPlanBreakdownJson();

                query.item.UpdateBy = CurrentUsername;
                query.item.UpdateDate = DateTime.UtcNow;

                _jewelryContext.TbtStockProductReceiptPlan.Update(query.item);
                await _jewelryContext.SaveChangesAsync();
            }

            return response;
        }
        public async Task<jewelry.Model.Receipt.Production.Confirm.Response> Confirm(jewelry.Model.Receipt.Production.Confirm.Request request)
        {
            var response = new jewelry.Model.Receipt.Production.Confirm.Response()
            {
                Stocks = new List<jewelry.Model.Receipt.Production.Confirm.Stock>()
            };

            var query = (from receipt in _jewelryContext.TbtStockProductReceiptPlan
                         .Include(o => o.TbtStockProductReceiptItem)

                         join plan in _jewelryContext.TbtProductionPlan
                         .Include(o => o.ProductTypeNavigation)
                         .Include(o => o.CustomerTypeNavigation)
                         .Include(o => o.TbtProductionPlanPrice)
                         .Include(o => o.TbtProductionPlanStatusHeader)
                         .ThenInclude(t => t.TbtProductionPlanStatusDetailGem)
                         on receipt.WoText equals plan.WoText

                         where receipt.Running == request.ReceiptNumber
                         select new { receipt, plan }).AsSplitQuery().FirstOrDefault();

            if (query == null)
            {
                throw new KeyNotFoundException($"{ErrorMessage.NotFound} --> receipt plan");
            }

            var productType = (from item in _jewelryContext.TbmProductType
                               where item.Code == query.plan.ProductType
                               select item).FirstOrDefault();

            if (productType == null)
            {
                throw new KeyNotFoundException($"{ErrorMessage.NotFound} --> product type");
            }

            var drafts = query.receipt.GetStocksFromJsonDraft();

            if (drafts.Any() == false)
            {
                throw new KeyNotFoundException($"{ErrorMessage.NotFound} --> draft");
            }

            var newStocks = new List<StockProductDto>();
            var newStockPieceMaterials = new List<TbtStockPieceMaterial>();

            var updateReceipt = query.receipt;
            var updateReceiptItem = new List<TbtStockProductReceiptItem>();

            // แผนเงิน: auto-group แถวที่เหมือนกัน (key ดู BuildSilverLotGroupKey) ให้ใช้เลขวิ่งเดียวกัน (1 ล็อต)
            var effectiveType = query.plan.Type;
            var assignPlanType = false;
            if (!string.IsNullOrWhiteSpace(request.ProductionType))
            {
                var requestedType = request.ProductionType.Trim();
                if (!string.IsNullOrWhiteSpace(query.plan.Type))
                {
                    if (!string.Equals(query.plan.Type.Trim(), requestedType, StringComparison.OrdinalIgnoreCase)
                        && MetalClassifier.IsSilver(requestedType) != MetalClassifier.IsSilver(query.plan.Type))
                    {
                        throw new HandleException($"แผนนี้ถูกระบุโลหะเป็น {query.plan.Type} แล้ว กรุณาโหลดหน้าใหม่");
                    }
                }
                else if (query.receipt.QtyRunning == 0)
                {
                    var gold = _jewelryContext.TbmGold
                        .AsNoTracking()
                        .Where(x => x.IsActive)
                        .AsEnumerable()
                        .FirstOrDefault(x => string.Equals(x.NameEn, requestedType, StringComparison.OrdinalIgnoreCase));
                    if (gold == null)
                    {
                        throw new HandleException($"ไม่พบประเภทโลหะ --> {requestedType}");
                    }

                    effectiveType = gold.NameEn;
                    assignPlanType = true;
                }
            }
            var isSilverPlan = MetalClassifier.IsSilver(effectiveType);
            var silverLotRunningByKey = new Dictionary<string, string>();
            var stockNumbersWithMaterialsPersisted = new HashSet<string>();

            // แผนเงิน: ConfirmStock.Qty = จำนวนชิ้นของแถวนั้น — ตรวจให้เป็นจำนวนเต็ม > 0 และรวมแล้วไม่เกินที่เหลือของแผน
            var silverTotalPieces = 0;
            if (isSilverPlan)
            {
                foreach (var s in request.Stocks)
                {
                    if (s.Qty <= 0)
                    {
                        throw new HandleException($"จำนวนต้องมากกว่า 0 --> {s.StockReceiptNumber}");
                    }
                    if (s.Qty != decimal.Truncate(s.Qty))
                    {
                        throw new HandleException($"แผนเงินต้องระบุจำนวนเป็นจำนวนเต็ม --> {s.StockReceiptNumber} (Qty = {s.Qty})");
                    }
                    silverTotalPieces = checked(silverTotalPieces + (int)s.Qty);
                }

                var remainingPieces = updateReceipt.Qty - updateReceipt.QtyRunning;
                if (silverTotalPieces > remainingPieces)
                {
                    throw new HandleException($"จำนวนที่รับ ({silverTotalPieces}) เกินจำนวนคงเหลือของแผน ({remainingPieces} จากทั้งหมด {updateReceipt.Qty}, รับแล้ว {updateReceipt.QtyRunning})");
                }
            }

            // แผนทอง: 1 แถว = 1 ชิ้นเสมอ (การเพิ่มจำนวนทำผ่านการเติมล็อตเดิม ครั้งละ 1)
            var locationCache = new Dictionary<string, string>();
            var topUpRows = new List<TopUpRow>();
            foreach (var s in request.Stocks)
            {
                if (!isSilverPlan && s.Qty != 1)
                {
                    throw new HandleException($"ทอง 1 รหัส = 1 ชิ้น กรุณาเพิ่มรายการใหม่ --> {s.ProductNumber}");
                }

                var rowTopUp = ReceiptTopUpHelper.CleanStockNumber(s.TopUpStockNumber);
                if (rowTopUp != null)
                {
                    topUpRows.Add(new TopUpRow
                    {
                        StockNumber = rowTopUp,
                        IsSilver = isSilverPlan,
                        Location = s.Location,
                        Qty = s.Qty,
                        ReceiptNumber = s.StockReceiptNumber
                    });
                }
            }

            await ReceiptTopUpHelper.LoadAndValidateAsync(_jewelryContext, topUpRows, locationCache, CurrentUsername, track: false);

            decimal? productCostPerUnit = null;
            if (query.plan.TbtProductionPlanPrice != null && query.plan.TbtProductionPlanPrice.Any() && query.plan.ProductQty > 0)
            {
                var totalCost = query.plan.TbtProductionPlanPrice.Sum(x => x.TotalPrice);
                productCostPerUnit = decimal.Round(totalCost / query.plan.ProductQty, 2, MidpointRounding.AwayFromZero);
            }

            foreach (var stock in request.Stocks)
            {
                var match = query.receipt.TbtStockProductReceiptItem.FirstOrDefault(x => x.StockReceiptNumber == stock.StockReceiptNumber);

                if (match == null)
                {
                    throw new KeyNotFoundException($"{ErrorMessage.NotFound} --> {stock.StockReceiptNumber}");
                }
                if (match.IsReceipt)
                {
                    throw new HandleException($"{ErrorMessage.StockAlreadyReceipt} --> {stock.StockReceiptNumber}");
                }

                var topUpNumber = ReceiptTopUpHelper.CleanStockNumber(stock.TopUpStockNumber);
                if (topUpNumber != null)
                {
                    var topUpProduct = match.MapNewStockProduction(query.receipt, query.plan, stock, topUpNumber, CurrentUsername);
                    topUpProduct.ProductionType = effectiveType;
                    var topUpResponse = topUpProduct.MapResponseNewStockProduction();
                    topUpResponse.IsTopUp = true;
                    response.Stocks.Add(topUpResponse);

                    match.IsReceipt = true;
                    match.UpdateBy = CurrentUsername;
                    match.UpdateDate = DateTime.UtcNow;
                    match.ReceiptDate = DateTime.UtcNow;
                    match.StockNumber = topUpNumber;

                    match.Mold = query.plan.Mold;
                    match.MoldDesign = stock.MoldDesign;

                    updateReceiptItem.Add(match);

                    foreach (var draft in drafts.Where(d => d.StockReceiptNumber == match.StockReceiptNumber))
                    {
                        draft.StockNumber = topUpNumber;
                        draft.Qty = stock.Qty;
                        draft.IsReceipt = true;
                    }

                    continue;
                }

                var prefix = isSilverPlan ? productType.SilverCode : productType.ProductCode;

                string _stockRunning;
                if (isSilverPlan)
                {
                    var groupKey = stock.BuildSilverLotGroupKey();
                    if (!silverLotRunningByKey.TryGetValue(groupKey, out _stockRunning))
                    {
                        _stockRunning = await _runningNumberService.GenerateRunningNumberForStockProductHash(prefix);
                        silverLotRunningByKey[groupKey] = _stockRunning;
                    }
                }
                else
                {
                    _stockRunning = await _runningNumberService.GenerateRunningNumberForStockProductHash(prefix);
                }

                var newProduct = match.MapNewStockProduction(query.receipt, query.plan, stock, _stockRunning, CurrentUsername);
                newProduct.ProductionType = effectiveType;
                newProduct.ProductCost = productCostPerUnit;
                var newProductResponse = newProduct.MapResponseNewStockProduction();
                newStocks.Add(newProduct);

                var newProductMaterial = new List<TbtStockPieceMaterial>();
                if (stock.Materials != null && stock.Materials.Any())
                {
                    var pieceProductCode = stock.ProductNumber.ToUpper();
                    newProductMaterial = stock.MapNewStockPieceMaterial(_stockRunning, pieceProductCode, CurrentUsername);
                    newProductResponse.Materials = newProductMaterial.MapResponseNewStockMaterialProduction();

                    // เงิน: material 1 ชุดต่อล็อต — persist เฉพาะครั้งแรกของแต่ละเลข (แถวถัดไปในกลุ่มเดียวกันข้าม)
                    if (stockNumbersWithMaterialsPersisted.Add(_stockRunning))
                    {
                        newStockPieceMaterials.AddRange(newProductMaterial);
                    }
                }

                response.Stocks.Add(newProductResponse);

                match.IsReceipt = true;
                match.UpdateBy = CurrentUsername;
                match.UpdateDate = DateTime.UtcNow;
                match.ReceiptDate = DateTime.UtcNow;
                match.StockNumber = _stockRunning;

                match.Mold = query.plan.Mold;
                match.MoldDesign = stock.MoldDesign;

                updateReceiptItem.Add(match);

                foreach (var draft in drafts)
                {
                    if (draft.StockReceiptNumber == newProduct.ReceiptNumber)
                    {
                        draft.StockNumber = newProduct.StockNumber;

                        draft.ProductNumber = newProduct.ProductNumber;
                        draft.ProductNameTH = newProduct.ProductNameTh;
                        draft.ProductNameEN = newProduct.ProductNameEn;

                        draft.Qty = newProduct.Qty;
                        draft.Price = newProduct.ProductPrice;

                        draft.Size = newProduct.Size;
                        draft.StudEarring = newProduct.StudEarring;
                        draft.Location = newProduct.Location;

                        draft.ImageName = newProduct.ImageName;
                        draft.ImagePath = newProduct.ImagePath;

                        draft.Remark = newProduct.Remark;
                        draft.IsReceipt = true;

                        draft.MoldDesign = newProduct.MoldDesign;
                        draft.Materials = new List<jewelry.Model.Receipt.Production.PlanGet.Material>();

                        if (stock.Materials != null && stock.Materials.Any())
                        {
                            foreach (var _newMat in stock.Materials)
                            {
                                draft.Materials.Add(new jewelry.Model.Receipt.Production.PlanGet.Material
                                {
                                    Type = _newMat.Type,
                                    TypeName = _newMat.TypeName,
                                    TypeCode = _newMat.TypeCode,
                                    TypeBarcode = _newMat.TypeBarcode,

                                    Qty = _newMat.Qty,
                                    QtyUnit = _newMat.QtyUnit,
                                    QtyPrice = _newMat.QtyPrice,

                                    QtyWeight = _newMat.QtyWeight,
                                    QtyWeightUnit = _newMat.QtyWeightUnit,
                                    QtyWeightPrice = _newMat.QtyWeightPrice,

                                    Size = _newMat.Size,
                                    Region = _newMat.Region,
                                });
                            }
                        }
                    }
                }
            }

            updateReceipt.UpdateBy = CurrentUsername;
            updateReceipt.UpdateDate = DateTime.UtcNow;
            updateReceipt.IsRunning = true;
            updateReceipt.QtyRunning += isSilverPlan ? silverTotalPieces : request.Stocks.Count;
            if (updateReceipt.QtyRunning >= updateReceipt.Qty)
            {
                updateReceipt.IsComplete = true;
            }

            var receiptTemp = new jewelry.Model.Receipt.Production.PlanGet.Response()
            {
                Stocks = new List<jewelry.Model.Receipt.Production.PlanGet.ReceiptStock>()
            };
            receiptTemp.Stocks.AddRange(drafts);
            updateReceipt.JsonDraft = receiptTemp.MapToTbtStockProductReceiptPlanJson();

            var newSkus = new List<TbtSku>();
            var newStockPieces = new List<TbtStockPiece>();
            var upsertBalances = new List<TbtStockBalance>();
            var newMovements = new List<TbtStockMovement>();

            var skuCache = new Dictionary<string, bool>();
            var balanceCache = new Dictionary<string, TbtStockBalance>();

            // เคารพ transaction เดิมถ้าถูกเรียกจากภายในอีก transaction ที่เปิดอยู่แล้ว เหมือน InvoiceService.Create / StockMovementService.MoveLocation
            var ownsTransaction = _jewelryContext.Database.CurrentTransaction == null;
            var transaction = ownsTransaction
                ? await _jewelryContext.Database.BeginTransactionAsync()
                : null;

            try
            {

            // ลำดับล็อก: piece ของล็อตที่เติม -> balance (ล็อตใหม่ไม่มีแถว piece ให้ล็อก แต่ balance ของ SKU ชนกับ path อื่นได้)
            await _jewelryContext.LockStockPiecesAsync(topUpRows.Select(x => x.StockNumber));
            var topUpPieces = await ReceiptTopUpHelper.LoadAndValidateAsync(_jewelryContext, topUpRows, locationCache, CurrentUsername, track: true);

            var skuCodesToLock = newStocks.Select(x => x.DeriveSkuCode())
                .Concat(topUpPieces.Values.Select(x => x.SkuCode))
                .Distinct()
                .ToList();
            await _jewelryContext.LockStockBalancesAsync(skuCodesToLock);

            // group ตาม StockNumber: แผนทองแต่ละแถวมีเลขวิ่งไม่ซ้ำอยู่แล้ว (กลุ่มละ 1) แผนเงินที่ auto-group แล้วจะมีหลายแถวใน 1 เลข (lotQty)
            foreach (var stockGroup in newStocks.GroupBy(x => x.StockNumber))
            {
                var stock = stockGroup.First();
                var lotQty = isSilverPlan ? (int)stockGroup.Sum(x => x.Qty) : stockGroup.Count();

                var skuCode = stock.DeriveSkuCode();

                if (!skuCache.ContainsKey(skuCode))
                {
                    var skuExists = await _jewelryContext.TbtSku.AnyAsync(x => x.SkuCode == skuCode);
                    if (!skuExists)
                    {
                        newSkus.Add(stock.MapNewSku(skuCode, CurrentUsername));
                    }
                    else if (!string.IsNullOrWhiteSpace(stock.ImagePath))
                    {
                        var existingSku = await _jewelryContext.TbtSku.FirstOrDefaultAsync(x => x.SkuCode == skuCode);
                        if (existingSku != null && string.IsNullOrWhiteSpace(existingSku.ImagePath))
                        {
                            existingSku.ImageName = stock.ImageName;
                            existingSku.ImagePath = stock.ImagePath;
                            existingSku.UpdateBy = CurrentUsername;
                            existingSku.UpdateDate = DateTime.UtcNow;
                            _jewelryContext.TbtSku.Update(existingSku);
                        }
                    }
                    skuCache[skuCode] = true;
                }

                var locationCode = await ReceiptProductionServiceExtention.ResolveLocationCodeAsync(_jewelryContext, stock.Location, CurrentUsername, locationCache);
                var pieceProductCode = stock.ProductNumber ?? stock.StockNumber;

                newStockPieces.Add(stock.MapNewStockPiece(skuCode, locationCode, CurrentUsername, qty: lotQty));

                var balanceKey = $"{skuCode}|{locationCode}";
                if (balanceCache.ContainsKey(balanceKey))
                {
                    balanceCache[balanceKey].QtyOnHand += lotQty;
                    balanceCache[balanceKey].LastMovementAt = DateTime.UtcNow;
                }
                else
                {
                    var existingBalance = await _jewelryContext.TbtStockBalance
                        .FirstOrDefaultAsync(x => x.SkuCode == skuCode && x.LocationCode == locationCode);

                    if (existingBalance != null)
                    {
                        existingBalance.QtyOnHand += lotQty;
                        existingBalance.LastMovementAt = DateTime.UtcNow;
                        balanceCache[balanceKey] = existingBalance;
                    }
                    else
                    {
                        var newBalance = new TbtStockBalance
                        {
                            SkuCode = skuCode,
                            LocationCode = locationCode,
                            QtyOnHand = lotQty,
                            QtyReserved = 0,
                            LastMovementAt = DateTime.UtcNow,
                            CreateBy = CurrentUsername,
                            CreateDate = DateTime.UtcNow
                        };
                        balanceCache[balanceKey] = newBalance;
                        upsertBalances.Add(newBalance);
                    }
                }

                // 1 movement ต่อ 1 receipt item (ไม่รวมทั้งกลุ่ม) เพื่อให้ประวัติรับสินค้ารวมจำนวนต่อรายการได้
                foreach (var groupItem in stockGroup)
                {
                    var itemQty = isSilverPlan ? groupItem.Qty : 1;
                    newMovements.Add(ReceiptProductionServiceExtention.MapNewReceiptMovement(skuCode, groupItem.StockNumber, pieceProductCode, locationCode, groupItem.ReceiptNumber, CurrentUsername, qty: itemQty));
                }
            }

            await ReceiptTopUpHelper.ApplyAsync(_jewelryContext, topUpRows, topUpPieces, balanceCache, upsertBalances, newMovements, CurrentUsername);

            var updateBalances = balanceCache.Values
                .Where(x => x.Id != 0)
                .ToList();

            if (updateReceiptItem.Any())
            {
                _jewelryContext.TbtStockProductReceiptItem.UpdateRange(updateReceiptItem);
            }
            if (updateReceipt != null)
            {
                _jewelryContext.TbtStockProductReceiptPlan.Update(updateReceipt);
            }

            if (newSkus.Any())
            {
                _jewelryContext.TbtSku.AddRange(newSkus);
            }
            if (newStockPieces.Any())
            {
                _jewelryContext.TbtStockPiece.AddRange(newStockPieces);
                StockUnitSync.AddUnitsForNewPieces(_jewelryContext, newStockPieces, CurrentUsername);
            }
            if (topUpPieces.Any())
            {
                _jewelryContext.TbtStockPiece.UpdateRange(topUpPieces.Values);
            }
            if (newStockPieceMaterials.Any())
            {
                _jewelryContext.TbtStockPieceMaterial.AddRange(newStockPieceMaterials);
            }
            if (upsertBalances.Any())
            {
                _jewelryContext.TbtStockBalance.AddRange(upsertBalances);
            }
            if (updateBalances.Any())
            {
                _jewelryContext.TbtStockBalance.UpdateRange(updateBalances);
            }
            if (newMovements.Any())
            {
                _jewelryContext.TbtStockMovement.AddRange(newMovements);
            }

            if (assignPlanType)
            {
                query.plan.Type = effectiveType;
                query.plan.UpdateBy = CurrentUsername;
                query.plan.UpdateDate = DateTime.UtcNow;
            }

            await _jewelryContext.SaveChangesAsync();

            if (ownsTransaction)
            {
                await transaction!.CommitAsync();
            }

            return response;
            }
            catch
            {
                if (ownsTransaction)
                {
                    await transaction!.RollbackAsync();
                }
                throw;
            }
            finally
            {
                if (ownsTransaction)
                {
                    await transaction!.DisposeAsync();
                }
            }
        }

        public async Task<string> Darft(jewelry.Model.Receipt.Production.Draft.Create.Request request)
        {

            var receiptPlan = (from item in _jewelryContext.TbtStockProductReceiptPlan
                               where item.Running == request.ReceiptNumber
                               select item).FirstOrDefault();

            if (receiptPlan == null)
            {
                throw new KeyNotFoundException($"{ErrorMessage.NotFound} --> receipt no: {request.ReceiptNumber}");
            }

            receiptPlan.JsonDraft = request.MapToTbtStockProductReceiptPlanJson();
            if (request.BreakDown != null)
            {
                receiptPlan.JsonBreakdown = request.MapToTbtStockProductReceiptPlanBreakdownJson();
            }
            receiptPlan.UpdateBy = CurrentUsername;
            receiptPlan.UpdateDate = DateTime.UtcNow;

            _jewelryContext.TbtStockProductReceiptPlan.Update(receiptPlan);
            await _jewelryContext.SaveChangesAsync();

            return "success";
        }
        public IQueryable<jewelry.Model.Receipt.Production.History.List.Response> ListHistory(jewelry.Model.Receipt.Production.History.List.Search request)
        {
            var receipt = (from item in _jewelryContext.TbtStockProductReceiptItem
                           where item.IsReceipt == true && item.Type == "production"
                           //&& item.ReceiptDate >= request.ReceiptDateStart.StartOfDayUtc()
                           //&& item.ReceiptDate <= request.ReceiptDateEnd.EndOfDayUtc()
                           select item);

            if (request.ReceiptDateStart.HasValue)
            {
                receipt = receipt.Where(x => x.ReceiptDate >= request.ReceiptDateStart.Value.StartOfDayUtc());
            }
            if (request.ReceiptDateEnd.HasValue)
            {
                receipt = receipt.Where(x => x.ReceiptDate <= request.ReceiptDateEnd.Value.EndOfDayUtc());
            }

            if (request.ReceiptType != null && request.ReceiptType.Any())
            {
                var receiptTypeArray = request.ReceiptType.Select(x => x).ToArray();
                receipt = receipt.Where(x => receiptTypeArray.Contains(x.Type));
            }
            if (!string.IsNullOrEmpty(request.StockNumber))
            {
                var normalized = StockNumberSearch.Normalize(request.StockNumber);
                if (!string.IsNullOrEmpty(normalized))
                {
                    receipt = receipt.Where(x => x.StockNumber != null && x.StockNumber.Replace("-", "").Contains(normalized));
                }
            }
            if (!string.IsNullOrEmpty(request.Mold))
            {
                receipt = receipt.Where(x => x.Mold.Contains(request.Mold));
            }
            if (!string.IsNullOrEmpty(request.WoText))
            {
                receipt = receipt.Where(x => x.WoText.Contains(request.WoText));
            }
            if (request.ProductType != null && request.ProductType.Any())
            {
                var productTypeArray = request.ProductType.Select(x => x).ToArray();
                receipt = receipt.Where(x => productTypeArray.Contains(x.ProductType));
            }

            if (receipt.Any() == false)
            {
                return Enumerable.Empty<jewelry.Model.Receipt.Production.History.List.Response>().AsQueryable();
            }

            var query = (from item in receipt

                         join piece in _jewelryContext.TbtStockPiece
                         on item.StockNumber equals piece.StockNumber

                         join sku in _jewelryContext.TbtSku
                         on piece.SkuCode equals sku.SkuCode

                         let receivedQty = _jewelryContext.TbtStockMovement
                             .Where(m => m.RefDocType == "RECEIPT" && m.RefDocNo == item.StockReceiptNumber && m.StockNumber == item.StockNumber)
                             .Sum(m => (decimal?)m.Qty)

                         select new jewelry.Model.Receipt.Production.History.List.Response()
                         {
                             StockNumber = piece.StockNumber,
                             Status = piece.Status,

                             ReceiptNumber = item.StockReceiptNumber,
                             ReceiptDate = item.ReceiptDate.GetValueOrDefault(),
                             ReceiptType = item.Type,

                             Mold = item.MoldDesign ?? item.Mold,
                             MoldDesign = item.MoldDesign,

                             Qty = receivedQty ?? 1,
                             ProductPrice = sku.DefaultPrice ?? 0,

                             ProductNumber = sku.ProductNumber,
                             ProductNameTh = sku.ProductNameTh,
                             ProductNameEn = sku.ProductNameEn,

                             ProductType = sku.ProductType,
                             ProductTypeName = item.ProductTypeName,

                             ImageName = sku.ImageName,
                             ImagePath = sku.ImagePath,

                             Wo = item.Wo,
                             WoNumber = item.WoNumber,
                             WoText = $"{item.Wo}{item.WoNumber.ToString()}",

                             ProductionDate = item.CreateDate,
                             ProductionType = item.ProductionType,
                             ProductionTypeSize = item.ProductionTypeSize,

                             Size = sku.Size,
                             Location = piece.LocationCode,
                             Remark = piece.Remark,

                             StudEarring = sku.StudEarring,

                             CreateBy = item.CreateBy,
                             CreateDate = item.CreateDate,
                         });

            if (!string.IsNullOrEmpty(request.ProductNumber))
            {
                query = query.Where(x => x.ProductNumber.Contains(request.ProductNumber));
            }
            if (!string.IsNullOrEmpty(request.ProductNameTh))
            {
                query = query.Where(x => x.ProductNameTh.Contains(request.ProductNameTh));
            }
            if (!string.IsNullOrEmpty(request.ProductNameEn))
            {
                query = query.Where(x => x.ProductNameEn.Contains(request.ProductNameEn));
            }
            if (!string.IsNullOrEmpty(request.Size))
            {
                query = query.Where(x => x.Size.Contains(request.Size));
            }

            return query;

        }

        public void FillHistoryMaterials(IEnumerable<jewelry.Model.Receipt.Production.History.List.Response> rows, bool includeMaterials = false)
        {
            ReceiptHistoryMaterialHelper.Enrich(_jewelryContext, rows, x => x.StockNumber, includeMaterials);
        }

        public jewelry.Model.Receipt.ReceiptHistorySummary GetHistorySummary(jewelry.Model.Receipt.Production.History.List.Search request)
        {
            var query = ListHistory(request);
            return ReceiptHistoryMaterialHelper.Summarize(_jewelryContext, query.Select(x => x.StockNumber), query.Select(x => x.Qty), query.Select(x => x.ProductPrice * x.Qty));
        }

    }
}
