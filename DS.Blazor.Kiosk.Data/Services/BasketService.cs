using DS.Blazor.Kiosk.Data.Utilities;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace DS.Blazor.Kiosk.Data.Services
{

    public class BasketService
    {
        #region Declaration

        private readonly SettingsService _settingsService;
        private readonly HttpClient _httpClient;
        private readonly AppParamService _appParamService;
        private readonly LogService _logService;
        private readonly SemaphoreSlim _basketLock = new SemaphoreSlim(1, 1);
        private JsonObject _oBasket;
        public JsonObject? _oBasketItem;
        public double _CurrentItemPrice;
        public event Action? OnBasketChanged;

        #endregion

        public BasketService(HttpClient pHttpClient, SettingsService pSettingsService, AppParamService appParamService, LogService logService)
        {
            _httpClient = pHttpClient;
            _settingsService = pSettingsService;
            _oBasket = new JsonObject { };
            _appParamService = appParamService;
            _logService = logService;
        }

        #region Basket State

        public JsonObject GetBasket()
        {
            return _oBasket;
        }

        public void SetBasket(JsonObject pBasket)
        {
            _oBasket = pBasket;
            NotifyBasketChanged();
        }

        //public Task UpdateBasketAsync(JsonObject pBasket)
        //{
        //    return RunLockedAsync(async () =>
        //    {
        //        _oBasket = pBasket;
        //        await PersistAsync();
        //    });
        //}

        //public Task SaveBasketAsync()
        //{
        //    return RunLockedAsync(async () =>
        //    {
        //        await PersistAsync(false);
        //    });
        //}

        public Task StartBasket()
        {
            return RunLockedAsync(async () =>
            {
                JsonObject oSettings = _settingsService.GetSettings();
                _appParamService.vBasketID = 0;

                int? vDiningOption = oSettings["App.Order.DiningOption"]?.GetValue<int>();

                _oBasket = new JsonObject
                {
                    ["OrderID"] = 0,
                    ["POSType"] = oSettings["App.Order.POSType"]?.GetValue<int>(),
                    ["AppID"] = _appParamService.vAppID,
                    ["DeviceID"] = _appParamService.vDeviceID,
                    ["ClientID"] = _appParamService.vClientID,
                    ["StoreID"] = _appParamService.vStoreID,
                    ["PackageID"] = _appParamService.vPackageID,
                    ["OrderType"] = (vDiningOption ?? 0) > 0 ? vDiningOption!.Value : 1,
                    ["TableNo"] = 0,
                    ["CustomerName"] = "",
                    ["CustomerPhone"] = "",
                    ["DeliveryAddress"] = "",
                    ["DeliveryBuildingName"] = "",
                    ["DeliveryUnitNo"] = 0,
                    ["DeliveryOption"] = "",
                    ["DeliveryFee"] = 0,
                    ["DeliveryFeeCode"] = 0,
                    ["OverrideDeliveryFee"] = 0,
                    ["OverrideDeliveryFeeCode"] = 0,
                    ["PaymentMethod"] = "",
                    ["Total"] = 0,
                    ["Status"] = 0,
                    ["ErrorOccured"] = 0,
                    ["Error"] = "",
                    ["PaymentResponse"] = "",
                    ["Basket"] = new JsonObject { }
                };

                // No UI notification before the first save: "Basket.Items" does not exist until the server returns the OrderID
                await PersistAsync(false);
            });
        }

        #endregion

        #region Item Operations

        public Task AddItemAsync(JsonObject pItem, int pQuantity, string pKitchenInstructions = "")
        {
            return RunLockedAsync(async () =>
            {
                JsonArray oBasketItems = _oBasket["Basket"]!["Items"]!.AsArray();
                int vItemID = pItem["vID"]!.GetValue<int>();
                bool vHasNoChildren = pItem["vChildren"]?.AsArray().Count == 0;
                bool vHasNoInstructions = string.IsNullOrEmpty(pKitchenInstructions);

                JsonObject? oFoundItem = null;

                if (vHasNoChildren && vHasNoInstructions)
                {
                    oFoundItem = oBasketItems.OfType<JsonObject>().FirstOrDefault(oItem =>
                        oItem["ItemID"]?.GetValue<int>() == vItemID &&
                        oItem["AddOns"]?.AsArray().Count == 0 &&
                        string.IsNullOrEmpty(oItem["KitchenInstructions"]?.GetValue<string>()));
                }

                if (oFoundItem != null)
                {
                    int vFoundItemQuantity = oFoundItem["Quantity"]!.GetValue<int>();
                    await SetItemQuantityAsync(oFoundItem, vFoundItemQuantity + pQuantity);
                }
                else
                {
                    GenerateBasketItemJSON(pItem, pQuantity, pKitchenInstructions);
                    GenerateBasketItemCondimentsJSON(pItem, pQuantity);

                    oBasketItems.Add(_oBasketItem);
                    CalculatBasketTotal();
                    await CommitAsync();
                }
            });
        }

        public Task UpdateItemAsync(string pLocalID, JsonObject pUpdatedItem, int pQuantity, string pKitchenInstructions = "")
        {
            return RunLockedAsync(async () =>
            {
                JsonArray oBasketItems = _oBasket["Basket"]!["Items"]!.AsArray();
                JsonObject? oFoundItem = FindItem(pLocalID);

                if (oFoundItem == null)
                {
                    return;
                }

                int vItemIndex = oBasketItems.IndexOf(oFoundItem);

                GenerateBasketItemJSON(pUpdatedItem, pQuantity, pKitchenInstructions);
                GenerateBasketItemCondimentsJSON(pUpdatedItem, pQuantity);

                // keep the original LocalID so the UI keeps pointing at the same line
                _oBasketItem!["LocalID"] = pLocalID;

                oBasketItems[vItemIndex] = _oBasketItem;
                CalculatBasketTotal();
                await CommitAsync();
            });
        }

        public Task RemoveItemAsync(string pLocalID)
        {
            return RunLockedAsync(() => RemoveItemCoreAsync(pLocalID));
        }

        public Task RemoveAllItemsAsync()
        {
            return RunLockedAsync(async () =>
            {
                if (_oBasket["Basket"]?["Items"] is JsonArray oBasketItems && oBasketItems.Count > 0)
                {
                    oBasketItems.Clear();
                    CalculatBasketTotal();
                    await CommitAsync();
                }
            });
        }

        public Task UpdateItemQuantityAsync(int pQuantity, string pLocalID)
        {
            return RunLockedAsync(async () =>
            {
                JsonObject? oFoundItem = FindItem(pLocalID);

                if (oFoundItem == null)
                {
                    return;
                }

                if (pQuantity > 0)
                {
                    await SetItemQuantityAsync(oFoundItem, pQuantity);
                }
                else
                {
                    await RemoveItemCoreAsync(pLocalID);
                }
            });
        }

        public Task UpdateOrderTypeAsync(int pOrderType)
        {
            return RunLockedAsync(async () =>
            {
                _oBasket["OrderType"] = pOrderType;
                CalculatBasketTotal(); // delivery fee depends on order type
                await CommitAsync();
            });
        }

        public Task UpdateStatusAsync(int pStatus)
        {
            return RunLockedAsync(async () =>
            {
                _oBasket["Status"] = pStatus;
                await CommitAsync();
            });
        }

        public Task UpdateBasketErrorAsync(Exception pBasketError)
        {
            return RunLockedAsync(async () =>
            {
                if (_appParamService.vBasketID > 0)
                {
                    _oBasket["ErrorOccured"] = true;
                    _oBasket["Error"] = $"Message : {pBasketError.Message}, {pBasketError.StackTrace}";

                    try
                    {
                        await PersistAsync();
                    }
                    catch (Exception)
                    {
                        // already logged in SaveBasketToServerAsync; don't rethrow from an error handler
                    }
                }
            });
        }

        #endregion

        #region Private Item Helpers (call only while holding the lock)

        private JsonObject? FindItem(string pLocalID)
        {
            JsonArray? oBasketItems = _oBasket["Basket"]?["Items"] as JsonArray;
            return oBasketItems?.OfType<JsonObject>().FirstOrDefault(oItem => oItem["LocalID"]?.GetValue<string>() == pLocalID);
        }

        private async Task SetItemQuantityAsync(JsonObject pItem, int pQuantity)
        {
            int vOldQuantity = pItem["Quantity"]!.GetValue<int>();

            if (vOldQuantity > 0 && IsAdjustCondimentQuantityEnabled() && pItem["AddOns"] is JsonArray oAddOns)
            {
                foreach (JsonObject oAddOn in oAddOns.OfType<JsonObject>())
                {
                    int vAddOnQuantity = oAddOn["Quantity"]!.GetValue<int>();
                    oAddOn["Quantity"] = vAddOnQuantity / vOldQuantity * pQuantity;   // per-unit quantity × new item quantity
                }
            }

            double vPrice = pItem["Price"]!.GetValue<double>();
            double vTotal = pQuantity * vPrice;

            pItem["Quantity"] = pQuantity;
            pItem["Total"] = vTotal;
            pItem["DecimalTotal"] = vTotal.ToString("F2", CultureInfo.InvariantCulture);

            CalculatBasketTotal();
            await CommitAsync();
        }

        private async Task RemoveItemCoreAsync(string pLocalID)
        {
            if (_oBasket["Basket"]?["Items"] is JsonArray oBasketItems)
            {
                JsonObject? oItemToRemove = FindItem(pLocalID);

                if (oItemToRemove != null)
                {
                    oBasketItems.Remove(oItemToRemove);
                    CalculatBasketTotal();
                    await CommitAsync();
                }
            }
        }

        #endregion

        #region Server Calls

        private async Task RunLockedAsync(Func<Task> pAction)
        {
            await _basketLock.WaitAsync();
            try
            {
                await pAction();
            }
            finally
            {
                _basketLock.Release();
            }
        }

        /// <summary>
        /// Commit after a local change. Local only (notify UI) by default; syncs the whole basket with the server
        /// when Status > 3 or the local basket has an error.
        /// </summary>
        private async Task CommitAsync()
        {
            if (ShouldSyncWithServer())
            {
                await PersistAsync();
            }
            else
            {
                NotifyBasketChanged();
            }
        }

        private bool ShouldSyncWithServer()
        {
            return IsStatusAboveThree() || HasBasketError();
        }

        private bool IsStatusAboveThree()
        {
            return _oBasket["Status"] is JsonValue oStatus && oStatus.TryGetValue<int>(out int vStatus) && vStatus > 3;
        }

        private bool HasBasketError()
        {
            if (_oBasket["ErrorOccured"] is JsonValue oError)
            {
                if (oError.TryGetValue<bool>(out bool vBool)) return vBool;
                if (oError.TryGetValue<int>(out int vInt)) return vInt != 0;
            }
            return false;
        }

        /// <summary>Notifies the UI with the local change, saves to server, then notifies again with the server copy.</summary>
        private async Task PersistAsync(bool pNotifyBeforeSave = true)
        {
            if (pNotifyBeforeSave)
            {
                NotifyBasketChanged();
            }
            await SyncBasketWithServerAsync();
            NotifyBasketChanged();
        }

        public async Task SyncBasketWithServerAsync()
        {
            try
            {
                string vURL = $"{_appParamService.vServerURL}Basket/Save";
                _ = _logService.LogPostAsync(3, "SyncBasketWithServerAsync()", "Basket", "REQUEST: Save Basket", new { URL = vURL, Body = _oBasket }, _appParamService.vBasketID);
                var oRes = await _httpClient.PostAsJsonAsync(vURL, _oBasket);

                if (oRes.IsSuccessStatusCode)
                {
                    _oBasket = await oRes.Content.ReadFromJsonAsync<JsonObject>() ?? throw new Exception("Save basket response parsing failed (null JSON).");
                    if (_appParamService.vBasketID == 0)
                    {
                        _oBasket["Basket"] = new JsonObject
                        {
                            ["MemberID"] = "",
                            ["DiscountAmount"] = 0,
                            ["Total"] = 0,
                            ["PaymentType"] = 0,
                            ["GrandTotal"] = 0,
                            ["PaymentTransactionID"] = $"P_{_oBasket["OrderID"]}-0",
                            ["PaymentReversalID"] = $"R_{_oBasket["OrderID"]}-0",
                            ["IsOrderAhead"] = false,
                            ["OrderAheadTime"] = "",
                            ["MarketingSource"] = "",
                            ["TaxAmount"] = 0,
                            ["ServiceCharges"] = 0,
                            ["DeliveryFee"] = _oBasket["DeliveryFee"]!.GetValue<decimal>(),
                            ["OverrideDeliveryFee"] = _oBasket["OverrideDeliveryFee"]!.GetValue<decimal>(),
                            ["Items"] = new JsonArray(),
                            ["DeletedItems"] = new JsonArray(),
                        };
                        _appParamService.vBasketID = _oBasket["OrderID"]!.GetValue<int>();
                    }
                    _ = _logService.LogPostAsync(3, "SaveBasketToServerAsync()", "Basket", "RESPONSE: Save Basket", _oBasket, _appParamService.vBasketID);
                }
                else
                {
                    var vErrorContent = await oRes.Content.ReadAsStringAsync();
                    throw new HttpRequestException($"Failed to save the basket: {vErrorContent}");
                }
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "SyncBasketWithServerAsync()", "Basket", "ERROR: Save Basket", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task SavePaymentResponseAsync(string pPaymentResponse)
        {
            try
            {
                _appParamService.vPaymentResponse = pPaymentResponse;

                string vURL = $"{_appParamService.vServerURL}Basket/PaymentResponseSave/{_oBasket["OrderID"]}";

                _ = _logService.LogPostAsync(3, "SavePaymentResponseAsync()", "Basket", "REQUEST: Save Payment Response", new { URL = vURL, Body = pPaymentResponse }, _appParamService.vBasketID);

                string vMediaType = pPaymentResponse.TrimStart().StartsWith("<") ? "application/xml" : "application/json";
                var vContent = new StringContent(pPaymentResponse, Encoding.UTF8, vMediaType);
                var oRes = await _httpClient.PostAsync(vURL, vContent);

                if (!oRes.IsSuccessStatusCode)
                {
                    var vErrorContent = await oRes.Content.ReadAsStringAsync();
                    throw new HttpRequestException($"Failed to save Payment Response: {vErrorContent}");
                }

                _ = _logService.LogPostAsync(3, "SavePaymentResponseAsync()", "Basket", "RESPONSE: Save Payment Response", oRes, _appParamService.vBasketID);
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "SavePaymentResponseAsync()", "Basket", "Error: Save Payment Response", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task SaveOrderResponseAsync(string pOrderResponse)
        {
            try
            {
                string vURL = $"{_appParamService.vServerURL}Basket/OrderResponseSave/{_oBasket["OrderID"]}";

                _ = _logService.LogPostAsync(3, "SaveOrderResponseAsync()", "Basket", "REQUEST: Save Order Response", new { URL = vURL, Body = pOrderResponse }, _appParamService.vBasketID);

                string vMediaType = pOrderResponse.TrimStart().StartsWith("<") ? "application/xml" : "application/json";
                var vContent = new StringContent(pOrderResponse, Encoding.UTF8, vMediaType);
                var oRes = await _httpClient.PostAsync(vURL, vContent);

                if (!oRes.IsSuccessStatusCode)
                {
                    var vErrorContent = await oRes.Content.ReadAsStringAsync();
                    throw new HttpRequestException($"Failed to save Order Response: {vErrorContent}");
                }

                _ = _logService.LogPostAsync(3, "SaveOrderResponseAsync()", "Basket", "RESPONSE: Save Order Response", $"Order response saved successfully <br/>Status : {oRes.IsSuccessStatusCode}", _appParamService.vBasketID);
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "SaveOrderResponseAsync()", "Basket", "ERROR: Save Order Response", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task SaveFiscalizationResponseAsync(string pFiscalResponse, int pResponseType)
        {
            try
            {
                string vURL = $"{_appParamService.vServerURL}Fiscalization/ResponseSave?vOrderID={_appParamService.vBasketID}&pResponseType={pResponseType}";

                _ = _logService.LogPostAsync(3, "SaveFiscalizationResponseAsync()", "Basket", "REQUEST: Save Fiscal Response", new { URL = vURL, Body = pFiscalResponse }, _appParamService.vBasketID);

                var vContent = new StringContent(pFiscalResponse, Encoding.UTF8, "application/json");
                var oRes = await _httpClient.PostAsync(vURL, vContent);

                if (!oRes.IsSuccessStatusCode)
                {
                    var vErrorContent = await oRes.Content.ReadAsStringAsync();
                    throw new HttpRequestException($"Failed to save Fiscal Response: {vErrorContent}");
                }

                _ = _logService.LogPostAsync(3, "SaveFiscalizationResponseAsync()", "Basket", "RESPONSE: Save Fiscal Response", oRes, _appParamService.vBasketID);
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "SaveFiscalizationResponseAsync()", "Basket", "Error: Save Fiscal Response", ex, _appParamService.vBasketID);
                throw;
            }
        }

        #endregion

        #region Utilities

        private void NotifyBasketChanged() => OnBasketChanged?.Invoke();

        private void CalculatBasketTotal()
        {
            double vOrderTotal = 0;
            double vDeliveryFee = 0;

            JsonArray oBasketItems = _oBasket["Basket"]!["Items"]!.AsArray();

            foreach (JsonNode? oItem in oBasketItems)
            {
                vOrderTotal += oItem!["Total"]!.GetValue<double>();
            }

            if (_oBasket["OrderType"]!.GetValue<int>() >= 4)
            {
                vDeliveryFee = _oBasket["OverrideDeliveryFee"]!.GetValue<double>() > 0 ? _oBasket["OverrideDeliveryFee"]!.GetValue<double>() : _oBasket["DeliveryFee"]!.GetValue<double>();
            }

            JsonObject oSettings = _settingsService.GetSettings();
            double vVatRate = oSettings["App.Order.VATRate"]!.GetValue<double>();

            _oBasket["Basket"]!["Total"] = vOrderTotal;
            _oBasket["Basket"]!["TaxAmount"] = Math.Round(vOrderTotal / (100 + vVatRate) * vVatRate, 2);
            _oBasket["Basket"]!["ServiceCharges"] = 0;
            _oBasket["Basket"]!["DiscountAmount"] = 0;

            double vOrderAmount = vOrderTotal + vDeliveryFee;

            _oBasket["Total"] = vOrderAmount;
            _oBasket["Basket"]!["GrandTotal"] = vOrderAmount;
        }

        public void GetItemTotalPrice(JsonObject pSelectedItem)
        {
            _CurrentItemPrice = GetItemOrCondimentPrice(pSelectedItem);

            if (pSelectedItem["vChildren"]!.AsArray().Count > 0)
            {
                GetSelectedCondimentsTotalPrice(pSelectedItem["vChildren"]!.AsArray());
            }
        }

        public void GetSelectedCondimentsTotalPrice(JsonArray pChildren)
        {
            foreach (JsonObject? oCondiment in pChildren)
            {
                double vCondimentPrice = GetItemOrCondimentPrice(oCondiment);
                int vNodeType = oCondiment!["vNodeType"]!.GetValue<int>();

                if ((vNodeType == 3 || vNodeType == 12 || vNodeType == 14) && oCondiment["vProps"]!["vSelected"]!.GetValue<bool>())
                {
                    if (oCondiment["vProps"]!["vIsOverridePrice"]!.GetValue<bool>())
                    {
                        _CurrentItemPrice = _CurrentItemPrice * oCondiment["vQuantity"]!.GetValue<int>();
                    }
                    else
                    {
                        _CurrentItemPrice = _CurrentItemPrice + vCondimentPrice * oCondiment["vQuantity"]!.GetValue<int>();
                    }
                }

                if (oCondiment["vChildren"]!.AsArray().Count > 0)
                {
                    GetSelectedCondimentsTotalPrice(oCondiment["vChildren"]!.AsArray());
                }
            }
        }

        public void GenerateBasketItemJSON(JsonObject? pItem, int pQuantity = 1, string pKitchenInstructions = "")
        {
            GetItemTotalPrice(pItem!);
            double vItemPrice = _CurrentItemPrice;
            double vItemTotal = vItemPrice * pQuantity;

            JsonObject oSettings = _settingsService.GetSettings();

            _oBasketItem = new JsonObject
            {
                ["LocalID"] = Utility.GenerateGuid(),
                ["ItemID"] = pItem!["vID"]!.GetValue<int>(),
                ["NodeType"] = pItem["vNodeType"]!.GetValue<int>(),
                ["ParentNodeType"] = pItem["vParentNodeType"]!.GetValue<int>(),
                ["MenuItemKey"] = pItem["vSourceID"]!.GetValue<int>(),
                ["ItemName"] = pItem["vTitle"]!.GetValue<string>(),
                ["ItemDescription"] = pItem["vDescription"]?.GetValue<string>() ?? string.Empty,
                ["Quantity"] = pQuantity,
                ["KitchenInstructions"] = oSettings["App.Order.EnableKitchenInstructions"]!.GetValue<bool>() ? pKitchenInstructions : string.Empty,
                ["BasePrice"] = GetItemOrCondimentPrice(pItem),
                ["Price"] = vItemPrice,
                ["DecimalPrice"] = vItemPrice.ToString("F2", CultureInfo.InvariantCulture),
                ["Total"] = vItemTotal,
                ["DecimalTotal"] = vItemTotal.ToString("F2", CultureInfo.InvariantCulture),
                ["ImageUrl"] = $"{oSettings["App.Image.ItemUrl"]}{pItem["vSourceID"]!.GetValue<int>()}{oSettings["App.Image.Extension"]}",
                ["POSCode"] = pItem["vProps"]!["vPOSCode"]!.GetValue<int>(),
                ["POSKey"] = pItem["vProps"]!["vPOSKey"]!.GetValue<int>(),
                ["MainItemID"] = pItem["vNodeType"]!.GetValue<int>() == 10 ? pItem["vProps"]!["vMainItemID"]!.GetValue<int>() : 0,
                ["AddOns"] = new JsonArray()
            };
        }

        public void GenerateBasketItemCondimentsJSON(JsonObject? pItem, int pItemQuantity = 1)
        {
            if (pItem!["vChildren"]!.AsArray().Count > 0)
            {
                foreach (JsonObject? oNode in pItem["vChildren"]!.AsArray())
                {
                    if (oNode!["vProps"]!["vSelected"]!.GetValue<bool>())
                    {
                        _oBasketItem!["AddOns"]!.AsArray().Add(GenerateBasketItemCondimentJSON(oNode, pItem, pItemQuantity ));
                    }

                    //GenerateBasketItemCondimentsJSON(oNode);
                    GenerateBasketItemCondimentsJSON(oNode, pItemQuantity);
                }
            }
        }

        public JsonObject GenerateBasketItemCondimentJSON(JsonObject pCondiment, JsonObject? pGroup = null, int pItemQuantity = 1)
        {
            double vCondimentPrice = GetItemOrCondimentPrice(pCondiment);

            int vMultiplier = IsAdjustCondimentQuantityEnabled() ? pItemQuantity : 1;

            return new JsonObject
            {
                ["LocalID"] = Utility.GenerateGuid(),
                ["AddonID"] = pCondiment["vID"]!.GetValue<int>(),
                //["Quantity"] = pCondiment["vQuantity"]!.GetValue<int>(),
                ["Quantity"] = pCondiment["vQuantity"]!.GetValue<int>() * vMultiplier,
                ["NodeType"] = pCondiment["vNodeType"]!.GetValue<int>(),
                ["ParentNodeType"] = pCondiment["vParentNodeType"]!.GetValue<int>(),
                ["MenuItemKey"] = pCondiment["vSourceID"]!.GetValue<int>(),
                ["AddonGroupID"] = pCondiment["vParentID"]!.GetValue<int>(),
                ["AddonGroupParentID"] = pCondiment["vGrandParentID"]!.GetValue<int>(),
                ["ItemName"] = pCondiment["vTitle"]!.GetValue<string>(),
                ["ItemDescription"] = pCondiment["vDescription"]?.GetValue<string>() ?? string.Empty,
                ["Price"] = vCondimentPrice,
                ["DecimalPrice"] = vCondimentPrice.ToString("F2", CultureInfo.InvariantCulture),
                ["ImageUrl"] = pCondiment["vProps"]!["vImage"]?.GetValue<string>() ?? string.Empty,
                ["POSCode"] = pCondiment["vProps"]!["vPOSCode"]!.GetValue<int>(),
                ["POSKey"] = pCondiment["vProps"]!["vPOSKey"]!.GetValue<int>(),
                ["ParentItemCode"] = pGroup?["vProps"]?["vPOSCode"]?.GetValue<int>() ?? 0,
                ["ParentPOSItemKey"] = pGroup?["vProps"]?["vPOSKey"]?.GetValue<int>() ?? 0,
                ["ParentMenuItemKey"] = pGroup?["vSourceID"]?.GetValue<int>() ?? 0,
            };
        }

        public double GetItemOrCondimentPrice(JsonObject? pNode)
        {
            JsonObject oSettings = _settingsService.GetSettings();

            if (oSettings["App.Order.PriceLevel"]!.GetValue<bool>())
            {
                string vPriceLevel = Utility.GetPriceLevel(_appParamService.vOrderType, _settingsService);
                return pNode![vPriceLevel]!.GetValue<double>();
            }
            else
            {
                return pNode!["vPrice"]!.GetValue<double>();
            }
        }

        private bool IsAdjustCondimentQuantityEnabled()
        {
            JsonObject oSettings = _settingsService.GetSettings();
            bool vIsMicrosPOS = oSettings["App.Order.POSType"] is JsonValue oPOSType && oPOSType.TryGetValue<int>(out int vPOSType) && vPOSType == 2;
            bool vAdjustAsItem = oSettings["POS.Micros.AdjustCondimentQuantityAsItem"] is JsonValue oValue && oValue.TryGetValue<bool>(out bool vEnabled) && vEnabled;
            return vIsMicrosPOS && vAdjustAsItem;
        }

        #endregion
    }
}




//using DS.Blazor.Kiosk.Data.Utilities;
//using System.Globalization;
//using System.IO.Pipelines;
//using System.Net.Http.Json;
//using System.Net.NetworkInformation;
//using System.Text;
//using System.Text.Json.Nodes;
//using static System.Net.Mime.MediaTypeNames;

//namespace DS.Blazor.Kiosk.Data.Services
//{
//    public class BasketService
//    {
//        #region Declaration

//        private SettingsService? _settingsService;
//        private readonly HttpClient _httpClient;
//        private JsonObject? _oBasket;
//        public JsonObject? _oBasketItem;
//        public double _CurrentItemPrice;
//        private AppParamService? _appParamService;
//        private LogService? _logService;
//        public event Action? OnBasketChanged;

//        #endregion

//        public BasketService(HttpClient pHttpClient, SettingsService pSettingsService, AppParamService appParamService, LogService logService)
//        {
//            _httpClient = pHttpClient;
//            _settingsService = pSettingsService;
//            _oBasket = new JsonObject {};
//            _appParamService = appParamService;
//            _logService = logService;
//        }

//        public JsonObject GetBasket()
//        {
//            return _oBasket!;
//        }

//        public void SetBasket(JsonObject pBasket)
//        {
//            _oBasket = pBasket;
//            //Console.WriteLine(_oBasket);
//            NotifyBasketChanged();
//        }

//        public async Task StartBasket()
//        {
//            try
//            {
//                JsonObject oResponse = await Basket_CreateAsync();
//                _appParamService!.vBasketID = oResponse["OrderID"]!.GetValue<int>();
//                SetBasket(oResponse);
//            }
//            catch (Exception)
//            {
//                throw;
//            }

//            /*JsonObject oSettings = _settingsService.GetSettings();
//            JsonObject oBasket;
//            _appParamService.vBasketID = 0;

//            if (oSettings["App.EnableCallCenterMode"].GetValue<bool>() && _appParamService.vBasketID > 0)
//            {
//               oBasket = new JsonObject
//                {
//                    ["OrderID"] = 0,
//                    ["AppID"] = _appParamService.vAppID,
//                    ["DeviceID"] = _appParamService.vDeviceID,
//                    ["ClientID"] = _appParamService.vClientID,
//                    ["StoreID"] = _appParamService.vStoreID,
//                    ["PackageID"] = _appParamService.vPackageID,
//                    ["OnlyReadBasket"] = 1
//                };
//            }
//            else
//            {
//                _appParamService.vBasketID = 0;
//                oBasket = new JsonObject
//                {
//                    ["OrderID"] = 0,
//                    ["POSType"] = oSettings["App.Order.POSType"]?.GetValue<int>(),
//                    ["AppID"] = _appParamService.vAppID,
//                    ["DeviceID"] = _appParamService.vDeviceID,
//                    ["ClientID"] = _appParamService.vClientID,
//                    ["StoreID"] = _appParamService.vStoreID,
//                    ["PackageID"] = _appParamService.vPackageID,

//                    //["OrderType"] = oSettings["App.Order.DiningOption"]?.GetValue<int>() > 0 ? oSettings["App.Order.DiningOption"]?.GetValue<int>() : 1,
//                    //["TableNo"] = 0,
//                    //["CustomerName"] = "",
//                    //["CustomerPhone"] = "",
//                    //["DeliveryAddress"] = "",
//                    //["DeliveryBuildingName"] = "",
//                    //["DeliveryUnitNo"] = 0,
//                    //["DeliveryOption"] = "",
//                    //["DeliveryFee"] = 0,
//                    //["DeliveryFeeCode"] = 0,
//                    //["OverrideDeliveryFee"] = 0,
//                    //["OverrideDeliveryFeeCode"] = 0,
//                    //["PaymentMethod"] = "",

//                    //["Total"] = 0,
//                    //["Status"] = 0,
//                    //["ErrorOccured"] = 0,
//                    //["Error"] = "",
//                    //["PaymentResponse"] = "",
//                    //["Basket"] = new JsonObject { }

//                };
//            }
//            await UpdateBasketAsync(oBasket);*/

//        }

//        //public async Task UpdateBasketAsync(JsonObject pBasket)
//        //{
//        //    //_oBasket = pBasket;
//        //    SetBasket(pBasket);
//        //    await SaveBasketToServerAsync();
//        //    NotifyBasketChanged();
//        //}

//        public async Task AddItemAsync(JsonObject pItem, int pQuantity,  string pKitchenInstructions = "")
//        {
//            try
//            {
//                JsonArray oBasketItems = _oBasket!["Basket"]!["Items"]!.AsArray();
//                JsonObject? oFoundItem = oBasketItems!.FirstOrDefault(oItem => oItem!["ItemID"]!.GetValue<int>() == pItem["vID"]!.GetValue<int>()) as JsonObject;
//                bool vHasNoAddons = oFoundItem?["AddOns"]?.AsArray().Count == 0;
//                bool vHasNoChildren = pItem?["vChildren"]?.AsArray().Count == 0;
//                bool vHasNoInstructions = string.IsNullOrEmpty(pKitchenInstructions);

//                if (oFoundItem != null && vHasNoAddons && vHasNoChildren && vHasNoInstructions)
//                {
//                    string vLocalItemID = oFoundItem["LocalID"]!.ToString();
//                    int vFoundItemQuantity = oFoundItem["Quantity"]!.GetValue<int>();
//                    await UpdateItemQuantityAsync(vFoundItemQuantity + pQuantity, vLocalItemID);

//                    //await UpdateItemQuantityAsync(vFoundItemQuantity++ , vLocalItemID);
//                }
//                else
//                {
//                    GenerateBasketItemJSON(pItem, pQuantity);
//                    GenerateBasketItemCondimentsJSON(pItem);
//                    JsonObject oResponse = await Basket_AddUpdateItemAsync(_oBasketItem!);
//                    SetBasket(oResponse);

//                    //oBasketItems.Add(pItem);
//                    //CalculatBasketTotal();
//                    //await UpdateBasketAsync(_oBasket);

//                }
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public async Task UpdateItemAsync(string pLocalID, JsonObject pUpdatedItem, int pQuantity, string pKitchenInstructions = "")
//        {
//            try
//            {
//                GenerateBasketItemJSON(pUpdatedItem, pQuantity, pKitchenInstructions);
//                GenerateBasketItemCondimentsJSON(pUpdatedItem);
//                JsonObject oResponse = await Basket_AddUpdateItemAsync(_oBasketItem!, pLocalID);
//                SetBasket(oResponse);

//                //JsonArray oBasketItems = _oBasket["Basket"]["Items"].AsArray();
//                //JsonObject oFoundItem = oBasketItems.FirstOrDefault(oItem => oItem["LocalID"].ToString() == pLocalID) as JsonObject;

//                //if (oFoundItem != null)
//                //{
//                //    int vItemIndex = oBasketItems.IndexOf(oFoundItem);
//                //    oBasketItems[vItemIndex] = pUpdatedItem;
//                //    CalculatBasketTotal();
//                //    await UpdateBasketAsync(_oBasket);
//                //}
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public async Task RemoveItemAsync(string pLocalID)
//        {
//            try
//            {
//                if (_oBasket!["Basket"]!["Items"] is JsonArray oBasketItems && oBasketItems.Count > 0)
//                {
//                    JsonObject oResponse = await Basket_RemoveItemAsync(pLocalID);
//                    SetBasket(oResponse);

//                    //var vItemToRemove = oBasketItems.FirstOrDefault(oItem => oItem["LocalID"].GetValue<string>() == pLocalID);
//                    //if (vItemToRemove != null)
//                    //{
//                    //    oBasketItems.Remove(vItemToRemove);
//                    //    CalculatBasketTotal();
//                    //    await UpdateBasketAsync(_oBasket);
//                    //}
//                }
//            }
//            catch (Exception)
//            {
//                throw;
//            }

//        }

//        public async Task RemoveAllItemsAsync()
//        {
//            try
//            {
//                if (_oBasket!["Basket"]!["Items"] is JsonArray oBasketItems && oBasketItems.Count > 0)
//                {
//                    JsonObject oResponse = await Basket_RemoveAllItemsAsync();
//                    SetBasket(oResponse);

//                    //oBasketItems.Clear();
//                    //CalculatBasketTotal();
//                    //await UpdateBasketAsync(_oBasket);
//                }
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public async Task UpdateItemQuantityAsync( int pQuantity, string pLocalID)
//        {
//            try
//            {
//                JsonArray oBasketItems = _oBasket!["Basket"]!["Items"]!.AsArray();
//                JsonObject? oFoundItem = oBasketItems.OfType<JsonObject>().FirstOrDefault(oItem => oItem["LocalID"]!.GetValue<string>() == pLocalID);
//                JsonObject oResponse;

//                if (oFoundItem != null)
//                {
//                    if(pQuantity > 0)
//                    {
//                        oResponse = await Basket_UpdateItemQuantityAsync(pLocalID, pQuantity);
//                        SetBasket(oResponse);

//                        //oFoundItem["Quantity"] = pQuantity;
//                        //oFoundItem["Total"] = pQuantity * oFoundItem["Price"].GetValue<double>();
//                        //CalculatBasketTotal();
//                        //await UpdateBasketAsync(_oBasket);
//                    }
//                    else
//                    {
//                        await RemoveItemAsync(pLocalID);
//                        //await RemoveItemAsync(pLocalID);
//                    }
//                }
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public async Task UpdateOrderTypeAsync(int pOrderType)
//        {
//            try
//            {
//                JsonObject oResponse = await Basket_UpdateOrderType(pOrderType);
//                SetBasket(oResponse);
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public async Task UpdateStatusAsync(int pStatus)
//        {
//            try
//            {
//                JsonObject oResponse = await Basket_UpdateOrderStatus(pStatus);
//                SetBasket(oResponse);
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public async Task UpdateBasketErrorAsync(Exception pBasketError)
//        {
//            if (_appParamService!.vBasketID > 0)
//            {
//                JsonObject oResponse = await Basket_UpdateOrderError(pBasketError.ToString());
//                SetBasket(oResponse);
//            }
//        }

//        /*private async Task SaveBasketToServerAsync()
//                {
//                    try
//                    {
//                        if (_oBasket == null)
//                        {
//                            throw new Exception("The basket object is null and cannot be saved.");
//                        }

//                        string vURL = $"{_appParamService.vServerURL}Basket/Save";

//                        _ = _logService.LogPostAsync(3, "SaveBasketToServerAsync()", "Basket", "REQUEST: Save Basket", new { URL = vURL, Body = _oBasket }, _appParamService.vBasketID);

//                        var oRes = await _httpClient.PostAsJsonAsync(vURL, _oBasket);

//                        if (oRes.IsSuccessStatusCode)
//                        {
//                            _oBasket = await oRes.Content.ReadFromJsonAsync<JsonObject>();
//                            if (_appParamService.vBasketID == 0)
//                            {
//                                _oBasket["Basket"] = new JsonObject
//                                {
//                                    ["MemberID"] = "",
//                                    ["DiscountAmount"]=0,
//                                    ["Total"]=0,
//                                    ["PaymentType"] = 0,
//                                    ["GrandTotal"]=0,
//                                    ["PaymentTransactionID"] = $"P_{_oBasket["OrderID"]}-0",
//                                    ["PaymentReversalID"] = $"R_{_oBasket["OrderID"]}-0",
//                                    ["IsOrderAhead"] = false,
//                                    ["OrderAheadTime"] = "",
//                                    ["MarketingSource"] = "",
//                                    ["TaxAmount"]=0,
//                                    ["ServiceCharges"]=0,
//                                    ["DeliveryFee"] = _oBasket["DeliveryFee"].GetValue<decimal>(),
//                                    ["OverrideDeliveryFee"] = _oBasket["OverrideDeliveryFee"].GetValue<decimal>(),
//                                    ["Items"] = new JsonArray(),
//                                    ["DeletedItems"] = new JsonArray(),
//                                };
//                                _appParamService.vBasketID = _oBasket["OrderID"].GetValue<int>();
//                            }
//                            _ = _logService.LogPostAsync(3, "SaveBasketToServerAsync()", "Basket", "RESPONSE: Save Basket", _oBasket, _appParamService.vBasketID);
//                        }
//                        else
//                        {
//                            var vErrorContent = await oRes.Content.ReadAsStringAsync();
//                            throw new HttpRequestException($"Failed to save the basket: {vErrorContent}");
//                        }

//                    }
//                    catch (Exception ex)
//                    {
//                        _ = _logService.LogPostAsync(1, "SaveBasketToServerAsync()", "Basket", "ERROR: Save Basket", ex, _appParamService.vBasketID);
//                        throw;
//                    }
//                }

//                public async Task SaveFiscalInvoiceResponseAsync(string pFiscalInvoiceResponse)
//                {
//                    try
//                    {
//                        _appParamService.vPaymentResponse = pFiscalInvoiceResponse;

//                        string vURL = $""; //{_appParamService.vServerURL}Basket/PaymentResponseSave/{_oBasket["OrderID"]}

//                        _ = _logService.LogPostAsync(3, "SavePaymentResponseAsync()", "Basket", "REQUEST: Save Fiscal Invoice Response", new { URL = vURL, Body = pFiscalInvoiceResponse }, _appParamService.vBasketID);

//                        string vMediaType = pFiscalInvoiceResponse.TrimStart().StartsWith("<") ? "application/xml" : "application/json";
//                        var vContent = new StringContent(pFiscalInvoiceResponse, Encoding.UTF8, vMediaType);
//                        var oRes = await _httpClient.PostAsync(vURL, vContent);

//                        if (!oRes.IsSuccessStatusCode)
//                        {
//                            var vErrorContent = await oRes.Content.ReadAsStringAsync();
//                            throw new HttpRequestException($"Failed to save Fiscal Invoice Response: {vErrorContent}");
//                        }

//                        _ = _logService.LogPostAsync(3, "SavePaymentResponseAsync()", "Basket", "RESPONSE: Save Fiscal Invoice Response", oRes, _appParamService.vBasketID);
//                    }
//                    catch (Exception ex)
//                    {
//                        _ = _logService.LogPostAsync(1, "SavePaymentResponseAsync()", "Basket", "Error: Save Fiscal Invoice Response", ex, _appParamService.vBasketID);
//                        throw;
//                    }
//                }*/

//        public async Task SavePaymentResponseAsync(string pPaymentResponse)
//        {
//            try
//            {
//                _appParamService!.vPaymentResponse = pPaymentResponse;

//                string vURL = $"{_appParamService.vServerURL}Basket/PaymentResponseSave/{_oBasket!["OrderID"]}";

//                _ = _logService!.LogPostAsync(3, "SavePaymentResponseAsync()", "Basket", "REQUEST: Save Payment Response", new { URL = vURL, Body = pPaymentResponse }, _appParamService.vBasketID);

//                string vMediaType = pPaymentResponse.TrimStart().StartsWith("<") ? "application/xml": "application/json";
//                var vContent = new StringContent(pPaymentResponse, Encoding.UTF8, vMediaType);
//                var oRes = await _httpClient.PostAsync(vURL, vContent);

//                //var oRes = await _httpClient.PostAsJsonAsync(vURL, pPaymentResponse);

//                if (!oRes.IsSuccessStatusCode)
//                {
//                    var vErrorContent = await oRes.Content.ReadAsStringAsync();
//                    throw new HttpRequestException($"Failed to save Payment Response: {vErrorContent}");
//                }

//                _ = _logService.LogPostAsync(3, "SavePaymentResponseAsync()", "Basket", "RESPONSE: Save Payment Response", oRes, _appParamService.vBasketID);
//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "SavePaymentResponseAsync()", "Basket", "Error: Save Payment Response", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        public async Task SaveOrderResponseAsync(string pOrderResponse)
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket/OrderResponseSave/{_oBasket!["OrderID"]}";

//                _ = _logService!.LogPostAsync(3, "SaveOrderResponseAsync()", "Basket", "REQUEST: Save Order Response", new { URL = vURL, Body = pOrderResponse }, _appParamService.vBasketID);

//                string vMediaType = pOrderResponse.TrimStart().StartsWith("<") ? "application/xml" : "application/json";
//                var vContent = new StringContent(pOrderResponse, Encoding.UTF8, vMediaType);
//                var oRes = await _httpClient.PostAsync(vURL, vContent);

//                //var oRes = await _httpClient.PostAsJsonAsync(vURL, pOrderResponse);

//                if (!oRes.IsSuccessStatusCode)
//                {
//                    var vErrorContent = await oRes.Content.ReadAsStringAsync();
//                    throw new HttpRequestException($"Failed to save Payment Response: {vErrorContent}");
//                }

//                _ = _logService.LogPostAsync(3, "SaveOrderResponseAsync()", "Basket", "RESPONSE: Save Order Response", $"Order response saved successfully <br/>Status : {oRes.IsSuccessStatusCode}", _appParamService.vBasketID);

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "SaveOrderResponseAsync()", "Basket", "ERROR: Save Order Response", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        public async Task SaveFiscalizationResponseAsync(string pFiscalResponse, int pResponseType)
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Fiscalization/ResponseSave?vOrderID={_appParamService.vBasketID}&pResponseType={pResponseType}";

//                _ = _logService!.LogPostAsync(3, "SaveFiscalizationResponseAsync()", "Basket", "REQUEST: Save Fiscal Response", new { URL = vURL, Body = pFiscalResponse }, _appParamService.vBasketID);

//                var vContent = new StringContent(pFiscalResponse, Encoding.UTF8, "application/json");
//                var oRes = await _httpClient.PostAsync(vURL, vContent);

//                //var oRes = await _httpClient.PostAsJsonAsync(vURL, pPaymentResponse);

//                if (!oRes.IsSuccessStatusCode)
//                {
//                    var vErrorContent = await oRes.Content.ReadAsStringAsync();
//                    throw new HttpRequestException($"Failed to save Fiscal Response: {vErrorContent}");
//                }
//                _ = _logService.LogPostAsync(3, "SaveFiscalizationResponseAsync()", "Basket", "RESPONSE: Save Fiscal Response", oRes, _appParamService.vBasketID);

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "SaveFiscalizationResponseAsync()", "Basket", "Error: Save Fiscal Response", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        #region API Calls

//        private async Task<JsonObject> Basket_CreateAsync()
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/Create";
//                JsonObject oSettings = _settingsService!.GetSettings();
//                JsonObject oBody = new JsonObject
//                {
//                    ["OrderID"] = 0,
//                    ["POSType"] = oSettings["App.Order.POSType"]?.GetValue<int>(),
//                    ["AppID"] = _appParamService.vAppID,
//                    ["DeviceID"] = _appParamService.vDeviceID,
//                    ["ClientID"] = _appParamService.vClientID,
//                    ["StoreID"] = _appParamService.vStoreID,
//                    ["PackageID"] = _appParamService.vPackageID
//                };
//                _ = _logService!.LogPostAsync(3, "Basket_CreateAsync()", "Basket", "REQUEST: Create Basket", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_CreateAsync()", "Basket", "RESPONSE: Create Basket", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed create basket: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "Basket_CreateAsync()", "Basket", "ERROR: Create Basket", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        private async Task<JsonObject> Basket_AddUpdateItemAsync(JsonObject pItem, string pLocalID = "")
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/ItemSave?pOrderID={_appParamService.vBasketID}&pLocalID={pLocalID}";
//                JsonObject oBody = pItem;
//                _ = _logService!.LogPostAsync(3, "Basket_AddUpdateItemAsync()", "Basket", "REQUEST: Add/Update Item", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_AddUpdateItemAsync()", "Basket", "RESPONSE: Add/Update Item", vResponse ,_appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to add item: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "Basket_AddUpdateItemAsync()", "Basket", "ERROR: Add/Update Item", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        /*private async Task<JsonObject> Basket_UpdateItemAsync(string pLocalID, JsonObject pUpdatedItem)
//        {
//            try
//            {
//                string vURL = $"{_appParamService.vServerURL}Basket2/ItemSave?pOrderID={_appParamService.vBasketID}&pLocalID=${pLocalID}";
//                JsonObject oBody = pUpdatedItem;

//                _ = _logService.LogPostAsync(3, "Basket_UpdateItemAsync()", "Basket", "REQUEST: Update Item", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_UpdateItemAsync()", "Basket", "RESPONSE: Update Item", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to update item: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService.LogPostAsync(1, "Basket_UpdateItemAsync()", "Basket", "ERROR: Update Item", ex, _appParamService.vBasketID);
//                throw;
//            }
//        }*/

//        private async Task<JsonObject> Basket_RemoveItemAsync(string pLocalID)
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/ItemDelete?pOrderID={_appParamService.vBasketID}&pLocalID={pLocalID}";
//                JsonObject oBody = new JsonObject();

//                _ = _logService!.LogPostAsync(3, "Basket_RemoveItemAsync()", "Basket", "REQUEST: Remove Item", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_RemoveItemAsync()", "Basket", "RESPONSE: Remove Item", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to remove item: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "Basket_RemoveItemAsync()", "Basket", "ERROR: Remove Item", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        private async Task<JsonObject> Basket_RemoveAllItemsAsync()
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/ItemDeleteAll?pOrderID={_appParamService.vBasketID}";
//                JsonObject oBody = new JsonObject();
//                _ = _logService!.LogPostAsync(3, "Basket_RemoveAllItemsAsync()", "Basket", "REQUEST: Remove All Items", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_RemoveAllItemsAsync()", "Basket", "RESPONSE: Remove All Items", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to remove all items: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "Basket_RemoveAllItemsAsync()", "Basket", "ERROR: Remove All Items", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        private async Task<JsonObject> Basket_UpdateItemQuantityAsync(string pLocalID, int pQuantity)
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/ItemQuantityUpdate?pOrderID={_appParamService.vBasketID}&pLocalID={pLocalID}&pQuantity={pQuantity}";
//                JsonObject oBody = new JsonObject();
//                _ = _logService!.LogPostAsync(3, "Basket_UpdateItemQuantityAsync()", "Basket", "REQUEST: Update Item Quantity", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_UpdateItemQuantityAsync()", "Basket", "RESPONSE: Update Item Quantity", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to update item quantity: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "Basket_UpdateItemQuantityAsync()", "Basket", "ERROR: Update Item Quantity", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        private async Task<JsonObject> Basket_UpdateOrderStatus(int pStatus)
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/OrderStatusUpdate?pOrderID={_appParamService.vBasketID}&pStatus={pStatus}";
//                JsonObject oBody = new JsonObject();

//                _ = _logService!.LogPostAsync(3, "Basket_UpdateOrderStatus()", "Basket", "REQUEST: Update Order Staus", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_UpdateOrderStatus()", "Basket", "RESPONSE: Update Order Staus", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to update order status: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "Basket_UpdateOrderStatus()", "Basket", "ERROR: Update Order Staus", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        private async Task<JsonObject> Basket_UpdateOrderType(int pOrderType)
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/OrderTypeUpdate?pOrderID={_appParamService.vBasketID}&pOrderType={pOrderType}";
//                JsonObject oBody = new JsonObject();

//                _ = _logService!.LogPostAsync(3, "Basket_UpdateOrderType()", "Basket", "REQUEST: Update Order Type", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_UpdateOrderType()", "Basket", "RESPONSE: Update Order Type", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to update order type: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService.LogPostAsync(1, "Basket_UpdateOrderType()", "Basket", "ERROR: Update Order Type", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        private async Task<JsonObject> Basket_UpdateOrderError(string pErrorMessage)
//        {
//            try
//            {
//                string vURL = $"{_appParamService!.vServerURL}Basket2/OrderErrorUpdate?pOrderID={_appParamService.vBasketID}";
//                JsonObject oBody = new JsonObject { ["ErrorDescription"] = pErrorMessage };

//                _ = _logService!.LogPostAsync(3, "Basket_UpdateOrderError()", "Basket", "REQUEST: Update Order Error", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

//                var oResponse = await _httpClient.PostAsJsonAsync(vURL, oBody);

//                string vResponse = await oResponse.Content.ReadAsStringAsync();

//                _ = _logService.LogPostAsync(3, "Basket_UpdateOrderError()", "Basket", "RESPONSE: Update Order Error", vResponse, _appParamService.vBasketID);

//                if (!oResponse.IsSuccessStatusCode)
//                {
//                    throw new HttpRequestException($"Failed to add item: {vResponse}");
//                }

//                return JsonNode.Parse(vResponse)?.AsObject() ?? throw new Exception("Response parsing failed (null JSON).");

//            }
//            catch (Exception ex)
//            {
//                _ = _logService!.LogPostAsync(1, "Basket_UpdateOrderError()", "Basket", "ERROR: Update Order Error", ex, _appParamService!.vBasketID);
//                throw;
//            }
//        }

//        #endregion 

//        #region Utilities
//        private void NotifyBasketChanged() => OnBasketChanged?.Invoke();

//        private void CalculatBasketTotal()
//        {
//            try
//            {
//                double vOrderTotal = 0;
//                double vDeliveryFee = 0;

//                JsonArray? oBasketItems = _oBasket!["Basket"]!["Items"]!.AsArray();

//                foreach (JsonNode? oItem in oBasketItems)
//                {
//                    vOrderTotal += oItem!["Total"]!.GetValue<double>();
//                }

//                if (_oBasket["OrderType"]!.GetValue<int>() >= 4)
//                {
//                    vDeliveryFee = _oBasket["OverrideDeliveryFee"]!.GetValue<double>() > 0 ? _oBasket["OverrideDeliveryFee"]!.GetValue<double>() : _oBasket["DeliveryFee"]!.GetValue<double>();
//                }

//                JsonObject oSettings = _settingsService!.GetSettings();
//                _oBasket["Basket"]!["Total"] = vOrderTotal;
//                _oBasket["Total"] = vOrderTotal;
//                double vVatRate = oSettings["App.Order.VATRate"]!.GetValue<double>();
//                _oBasket["Basket"]!["TaxAmount"] = Math.Round(vOrderTotal / (100 + vVatRate) * vVatRate, 2);
//                _oBasket["Basket"]!["ServiceCharges"] = 0;
//                _oBasket["Basket"]!["DiscountAmount"] = 0;

//                double vOrderAmount = vOrderTotal + vDeliveryFee;

//                _oBasket["Total"] = vOrderAmount;
//                _oBasket["Basket"]!["GrandTotal"] = vOrderAmount;

//            }

//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public void GetItemTotalPrice(JsonObject pSelectedItem)
//        {
//            try
//            {

//               _CurrentItemPrice = GetItemOrCondimentPrice(pSelectedItem);

//                if (pSelectedItem["vChildren"]!.AsArray().Count > 0)
//                {
//                    GetSelectedCondimentsTotalPrice(pSelectedItem["vChildren"]!.AsArray());
//                }

//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public void GetSelectedCondimentsTotalPrice(JsonArray pChildren)
//        {
//            try
//            {
//                //double vTotalItemPrice = 0;

//                foreach (JsonObject? oCondiment in pChildren)
//                {
//                    double vCondimentPrice = GetItemOrCondimentPrice(oCondiment);

//                    if ((oCondiment!["vNodeType"]!.GetValue<int>() == 3 || oCondiment["vNodeType"]!.GetValue<int>() == 12 || oCondiment["vNodeType"]!.GetValue<int>() == 14) && oCondiment["vProps"]!["vSelected"]!.GetValue<bool>())
//                    {
//                        if (oCondiment["vProps"]!["vIsOverridePrice"]!.GetValue<bool>())
//                        {
//                            _CurrentItemPrice = _CurrentItemPrice * oCondiment["vQuantity"]!.GetValue<int>();
//                        }
//                        else
//                        {
//                            _CurrentItemPrice = _CurrentItemPrice + vCondimentPrice * oCondiment["vQuantity"]!.GetValue<int>();
//                        }
//                    }

//                    if (oCondiment["vChildren"]!.AsArray().Count > 0)
//                    {
//                        GetSelectedCondimentsTotalPrice(oCondiment["vChildren"]!.AsArray());
//                    }

//                }
//                //return _CurrentItemPrice;
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public void GenerateBasketItemJSON(JsonObject? pItem, int pQuantity = 1, string pKitchenInstructions = "")
//        {
//            try
//            {
//                /*GetItemTotalPrice(pItem);
//                double vItemPrice = _CurrentItemPrice;*/

//                JsonObject oSettings = _settingsService!.GetSettings();

//                _oBasketItem = new JsonObject
//                {
//                    ["ItemID"] = pItem!["vID"]!.GetValue<int>(),
//                    ["Quantity"] = pQuantity,
//                    ["KitchenInstructions"] = oSettings["App.Order.EnableKitchenInstructions"]!.GetValue<bool>() ? pKitchenInstructions : string.Empty,
//                    ["Addons"] = new JsonArray()

//                    /*["LocalID"] = Utility.GenerateGuid(),
//                    ["NodeType"] = pItem["vNodeType"].GetValue<int>(),
//                    ["ParentNodeType"] = pItem["vParentNodeType"].GetValue<int>(),
//                    ["MenuItemKey"] = pItem["vSourceID"].GetValue<int>(),
//                    ["ItemName"] = pItem["vTitle"].GetValue<string>(),
//                    ["ItemDescription"] = pItem["vDescription"].GetValue<string>(),
//                    ["BasePrice"] = GetItemOrCondimentPrice(pItem), //vItemBasePrice,
//                    ["Price"] = vItemPrice,
//                    ["DecimalPrice"] = vItemPrice.ToString("F2"),
//                    ["Total"] = vItemPrice * pQuantity,
//                    ["DecimalTotal"] = vItemPrice.ToString("F2"),
//                    ["ImageUrl"] = $"{oSettings["App.Image.ItemUrl"]}{pItem["vSourceID"].GetValue<int>()}{oSettings["App.Image.Extension"]}",
//                    ["POSCode"] = pItem["vProps"]["vPOSCode"].GetValue<int>(),
//                    ["POSKey"] = pItem["vProps"]["vPOSKey"].GetValue<int>(),
//                    ["MainItemID"] = pItem["vNodeType"].GetValue<int>() == 10 ? pItem["vProps"]["vMainItemID"].GetValue<int>() : 0,*/
//                };

//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public void GenerateBasketItemCondimentsJSON(JsonObject? pItem)
//        {
//            try
//            {
//                if (pItem!["vChildren"]!.AsArray().Count > 0)
//                {
//                    foreach (JsonObject? oNode in pItem["vChildren"]!.AsArray())
//                    {
//                        if (oNode!["vProps"]!["vSelected"]!.GetValue<bool>())
//                        {
//                            _oBasketItem!["Addons"]!.AsArray().Add(GenerateBasketItemCondimentJSON(oNode));/*, pItem*/
//                        }
//                        GenerateBasketItemCondimentsJSON(oNode);

//                        /*if (oNode["vNodeType"].GetValue<int>() == 12 && oNode["vParentNodeType"].GetValue<int>() == 10)
//                        {
//                            if (oNode["vProps"]["vSelected"].GetValue<bool>())
//                            {
//                                if (oNode["vProps"]["vIsItem"].GetValue<bool>())
//                                {
//                                    GenerateBasketItemJSON(oNode);
//                                }
//                                else
//                                {
//                                    _oBasketItem["AddOns"].AsArray().Add(GenerateBasketItemCondimentJSON(oNode, pItem));
//                                }
//                            }
//                            GenerateBasketItemCondimentsJSON(oNode);
//                        }
//                        else
//                        {
//                            foreach (JsonObject oCondiment in oNode["vChildren"].AsArray())
//                            {
//                                if ((oCondiment["vNodeType"].GetValue<int>() == 3 || oCondiment["vNodeType"].GetValue<int>() == 12 || oCondiment["vNodeType"].GetValue<int>() == 14) && oCondiment["vProps"]["vSelected"].GetValue<bool>())
//                                {
//                                    if (oCondiment["vProps"]["vIsItem"].GetValue<bool>())
//                                    {
//                                        GenerateBasketItemJSON(oCondiment);
//                                    }
//                                    else
//                                    {
//                                        _oBasketItem["AddOns"].AsArray().Add(GenerateBasketItemCondimentJSON(oCondiment, pItem));
//                                    }
//                                }
//                                GenerateBasketItemCondimentsJSON(oCondiment);
//                            }
//                        }*/

//                    }
//                }
//            }
//            catch (Exception)
//            {
//                throw;
//            }
//        }

//        public JsonObject GenerateBasketItemCondimentJSON(JsonObject pCondiment)/*, JsonObject pGroup = null*/
//        {
//            //double vCondimentPrice = GetItemOrCondimentPrice(pCondiment);

//            JsonObject CondimentJSON = new JsonObject
//            {
//                ["AddonID"] = pCondiment["vID"]!.GetValue<int>(),
//                ["Quantity"] = pCondiment["vQuantity"]!.GetValue<int>(),
//                ["ParentNodeType"] = pCondiment["vParentNodeType"]!.GetValue<int>(),

//                /*["LocalID"] = Utility.GenerateGuid(),
//                ["NodeType"] = pCondiment["vNodeType"].GetValue<int>(),
//                ["MenuItemKey"] = pCondiment["vSourceID"].GetValue<int>(),
//                ["AddonGroupID"] = pCondiment["vParentID"].GetValue<int>(),
//                ["AddonGroupParentID"] = pCondiment["vGrandParentID"].GetValue<int>(),
//                ["ItemName"] = pCondiment["vTitle"].GetValue<string>(),
//                ["ItemDescription"] = pCondiment["vDescription"].GetValue<string>(),
//                ["Price"] = vCondimentPrice,
//                ["DecimalPrice"] = vCondimentPrice.ToString("F2"),
//                ["ImageUrl"] = pCondiment["vProps"]["vImage"].GetValue<string>(),
//                ["POSCode"] = pCondiment["vProps"]["vPOSCode"].GetValue<int>(),
//                ["POSKey"] = pCondiment["vProps"]["vPOSKey"].GetValue<int>(),
//                ["ParentItemCode"] = pGroup["vProps"]["vPOSCode"].GetValue<int>(),
//                ["ParentPOSItemKey"] = pGroup["vProps"]["vPOSKey"].GetValue<int>(),
//                ["ParentMenuItemKey"] = pGroup["vSourceID"].GetValue<int>(),*/
//            };

//            return CondimentJSON;
//        }

//        public double GetItemOrCondimentPrice(JsonObject? pNode)
//        {
//            JsonObject oSettings = _settingsService!.GetSettings();

//            if (oSettings["App.Order.PriceLevel"]!.GetValue<bool>())
//            {
//                string vPriceLevel = Utility.GetPriceLevel(_appParamService!.vOrderType, _settingsService);
//                return pNode![vPriceLevel]!.GetValue<double>();
//            }
//            else
//            {
//                return pNode!["vPrice"]!.GetValue<double>();
//            }
//        }

//        #endregion

//    }
//}
