using System;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class POSPilotService
    {
        #region Declaration

        private readonly HttpClient _httpClient;
        private SettingsService _settingsService;
        private BasketService _basketService;
        private RelayService _relayService;
        private AppParamService _appParamService;
        private LogService _logService;
        private JsonObject oSettings;
        private JsonObject oBasket;
        private bool vIsOrderStatusChecking = false;

        #endregion 

        public POSPilotService(HttpClient httpClient, SettingsService settingsService, BasketService basketService, RelayService relayService, AppParamService appParamService, LogService logService)
        {
            _httpClient = httpClient;
            _settingsService = settingsService;
            _basketService = basketService;
            _relayService = relayService;
            _appParamService = appParamService;
            _logService = logService;
            oSettings = _settingsService.GetSettings();
            oBasket = _basketService.GetBasket();
        }

        public async Task<string> PlaceOrder(){
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();
                string vURL = $"{oSettings["POS.Pilot.BaseUrl"]}OnlineOrder/Create";
                var oHeaders = new[]
                    {
                        new { name = "ApiKey", value = oSettings !["POS.Pilot.APIKey"] !.ToString() }
                    };

                var oNow = DateTime.Now;
                var vDateTime = oNow.ToString("yyyy-MM-dd HH:mm:ss");
                int vOrderID = oBasket["OrderID"]!.GetValue<int>();
                var vOrderAmount = (int)((oBasket!["Basket"]!["GrandTotal"]!.GetValue<decimal>()) * 100);

                var oBody = new JsonObject
                {
                    ["callbackUrl"] = oSettings["POS.Pilot.CallBackURL"]?.ToString() + vOrderID,
                    ["client"] = new JsonObject
                    {
                        ["name"] = oBasket["CustomerName"]?.ToString() ?? "",
                        ["address"] = "",
                        ["contactNumber"] = "",
                        ["email"] = "",
                        ["id"] = oSettings["POS.Pilot.Client.ID"]?.ToString() ?? ""
                    },
                    ["orderId"] = vOrderID,
                    ["orderAmount"] = vOrderAmount,
                    ["orderReference"] = vOrderID,
                    ["orderedDate"] = vDateTime,
                    ["createdDate"] = vDateTime,
                    ["updatedDate"] = vDateTime,
                    ["loyalty"] = new JsonObject(),
                    ["items"] = new JsonArray(),
                    ["orderStatus"] = new JsonObject
                    {
                        ["description"] = "Accepted",
                        ["statusCode"] = 2,
                        ["timestamp"] = vDateTime
                    },
                    ["payments"] = new JsonObject
                    {
                        ["amount"] = vOrderAmount,
                        ["payment"] = new JsonArray
                            {
                                new JsonObject
                                {
                                    ["amount"] = vOrderAmount,
                                    ["paymentDate"] = vDateTime,
                                    ["paymentMethod"] = "EFT",
                                    ["reference"] = oBasket["Basket"]?["PaymentTransactionID"]?.ToString() ?? ""
                                }
                            },
                        ["status"] = "PAID"
                    },
                    ["siteId"] = oSettings["POS.Pilot.SiteID"]?.ToString() ?? "",
                    ["tip"] = 0,
                    ["vendorId"] = oSettings["POS.Pilot.VendorID"]?.ToString() ?? "",
                    ["tableInfo"] = new JsonObject
                    {
                        ["tableNumber"] = oBasket["TableNo"]?.ToString() ?? "",
                        ["waiterNumber"] = oSettings["POS.Pilot.WaiterNumber"]?.ToString() ?? "",
                        ["transactionId"] = vOrderID,
                        ["proformaRef"] = vOrderID
                    },
                    ["delivery"] = new JsonObject
                    {
                        ["deliveryMethod"] = "Collect"
                    }
                };

                // Items
                if (oBasket["Basket"]?["Items"] is JsonArray oItems)
                {
                    var oItemsArray = (JsonArray)oBody["items"]!;

                    foreach (var oItem in oItems)
                    {
                        var oNewItem = new JsonObject
                        {
                            ["id"] = oItem!["MenuItemKey"]!.GetValue<int>(),
                            ["item"] = oItem["ItemName"]?.ToString(),
                            ["note"] = oItem["KitchenInstructions"]?.ToString(),
                            ["plu"] = oItem["POSItemCode"]?.ToString(),
                            ["price"] = (int)((oItem!["BasePrice"]!.GetValue<decimal>()) * 100),
                            ["quantity"] = oItem["Quantity"]?.GetValue<int>() ?? 1,
                            ["options"] = new JsonArray()
                        };

                        if (oItem["AddOns"] is JsonArray oAddOns)
                        {
                            foreach (var oAddOn in oAddOns)
                            {
                                var oOption = new JsonObject
                                {
                                    ["id"] = oAddOn!["MenuItemKey"]!.GetValue<int>(),
                                    ["item"] = oAddOn["ItemName"]!.ToString(),
                                    ["plu"] = oAddOn["POSCode"]!.ToString(),
                                    ["price"] = (int)((oAddOn["Price"]!.GetValue<decimal>()) * 100)
                                };

                                ((JsonArray)oNewItem["options"]!).Add(oOption);
                            }
                        }

                        oItemsArray!.Add(oNewItem);
                    }
                }

                _ = _logService.LogPostAsync(3, "PlaceOrder()", "Pilot POS", "REQUEST: Pilot Order Placement", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, oBody, oHeaders);
                _ = _logService.LogPostAsync(3, "PlaceOrder()", "Pilot POS", "RESPONSE: Pilot Order Placement", vResponse, _appParamService.vBasketID);

                JsonObject? oResponse = JsonNode.Parse(vResponse)!.AsObject();

                if (!oResponse["Status"]!.GetValue<bool>() && oResponse["Code"]!.GetValue<int>() != 0)
                {
                    throw new Exception($"Error Code: {oResponse["Code"]}, Message : {oResponse["Message"]}");
                }

                return vResponse;

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "PlaceOrder()", "Pilot POS", "ERROR: Pilot Order Placement", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task CheckOrderStatus(string pOrderID)
        {
            try
            {
                while (true)
                {
                    // Delay 6 seconds like JS Sleep(6000)
                    await Task.Delay(6000);

                    if (vIsOrderStatusChecking)
                    {
                        vIsOrderStatusChecking = false;
                        break;
                    }

                    var oRequest = new HttpRequestMessage(HttpMethod.Get, $"{_appParamService.vServerURL}Basket/Status/{pOrderID}?_={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
                    oRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    oRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", oSettings["App.Order.AuthKey"]?.ToString());

                    var oResponse = await _httpClient.SendAsync(oRequest);
                    if (!oResponse.IsSuccessStatusCode)
                        throw new HttpRequestException($"HTTP Error: {oResponse.StatusCode} {oResponse.ReasonPhrase}");

                    var vResponse = await oResponse.Content.ReadAsStringAsync();
                    var vStatus = int.TryParse(vResponse, out var result) ? result : -1;

                    if (vStatus == 8)
                    {
                        oBasket["Status"] = 8;
                        break;
                    }

                }
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "CheckOrderStatus()", "Pilot POS", "ERROR: Pilot Order Status", ex, _appParamService.vBasketID);
                throw;
            }
        }

    }

}
