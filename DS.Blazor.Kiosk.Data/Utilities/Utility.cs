using DS.Blazor.Kiosk.Data.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using System.Globalization;
using System.Runtime;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DS.Blazor.Kiosk.Data.Utilities
{
    public static class Utility
    {
        public static async Task InitializeAppAsync( IJSRuntime jsRuntime, NavigationManager navigationManager, AppParamService appParamService, SettingsService settingsService, MenuService menuService, InactivityService inactivityService)
        {
            try
            {
                JsonObject oSettings;

                appParamService.vBasketID = 0;

                //await appParamService.RestoreAsync(jsRuntime);                        // 1. restore saved values
                //appParamService.UpdateFromQueryParameters(navigationManager);         // 2. query params override
                //await appParamService.SaveAsync(jsRuntime);                           // 3. save the result

                await jsRuntime.InvokeVoidAsync("SetUITheme", appParamService.vClientID);

                appParamService.UpdateFromQueryParameters(navigationManager);

                if (settingsService.GetSettings() == null)
                {
                    await settingsService.DownloadSettingsAsync(appParamService.vPackageID, appParamService.vStoreID, appParamService.vDeviceID);
                }

                oSettings = settingsService.GetSettings();

                if (menuService.GetMenu() == null)
                {
                    await menuService.DownloadMenuAsync(oSettings!["App.MenuID"]!.GetValue<int>());
                }

                //App Inactivity
                bool vIsResetInactiveOrderEnabled = oSettings!["App.ResetInActiveOrder"]!.GetValue<bool>();
                bool vIsKioskVideoEnabled = oSettings["App.KioskVideo"]!.GetValue<bool>();

                if (vIsResetInactiveOrderEnabled)
                {
                    inactivityService.SetTimeout("ResetInActiveOrderTimeout", oSettings["App.ResetInActiveOrder.TimeInterval"]!.GetValue<int>());
                }

                if (vIsKioskVideoEnabled)
                {
                    inactivityService.SetTimeout("KioskVideoTimeout", oSettings!["App.KioskVideo.Interval"]!.GetValue<int>());
                }

                if(vIsResetInactiveOrderEnabled || vIsKioskVideoEnabled)
                {
                    inactivityService.Start();
                }

                await SetAndroidVersionAsync(jsRuntime, appParamService);

            }
            catch (Exception)
            {
                throw;
            }
        }
        public static bool GetTradingHoursActiveStatus(JsonObject pTradingHours)
        {
            var oNow = DateTime.Now;
            string vToday = oNow.DayOfWeek switch
            {
                DayOfWeek.Sunday => "SU",
                DayOfWeek.Monday => "MO",
                DayOfWeek.Tuesday => "TU",
                DayOfWeek.Wednesday => "WE",
                DayOfWeek.Thursday => "TH",
                DayOfWeek.Friday => "FR",
                DayOfWeek.Saturday => "SA",
                _ => ""
            };

            int vCurrentTime = oNow.Hour * 60 + oNow.Minute;

            if (pTradingHours["TradingHourTime"] is JsonArray vHourArray)
            {
                foreach (var vHour in vHourArray)
                {
                    string vRule = vHour?["vRule"]?.ToString() ?? "";
                    string vStart = vHour?["vStartTime"]?.ToString() ?? "00:00";
                    string vEnd = vHour?["vEndTime"]?.ToString() ?? "00:00";

                    var vAllowedDays = vRule.Split(',');
                    var vStartParts = vStart.Split(':');
                    var vEndParts = vEnd.Split(':');

                    int vStartTime = int.Parse(vStartParts[0]) * 60 + int.Parse(vStartParts[1]);
                    int vEndTime = int.Parse(vEndParts[0]) * 60 + int.Parse(vEndParts[1]);

                    if (vAllowedDays.Contains(vToday) && vCurrentTime >= vStartTime && vCurrentTime < vEndTime)
                        return true;
                }
            }
            return false;
        }
        public static string GetPriceLevel(int pOrderType, SettingsService SettingsService)
        {
            JsonObject oSettings = SettingsService.GetSettings();
            return pOrderType switch
            {
                1 => oSettings!["App.Order.PriceLevel.Eat-In"]!.ToString(),
                2 => oSettings!["App.Order.PriceLevel.Take-Out"]!.ToString(),
                3 => oSettings!["App.Order.PriceLevel.Collection"]!.ToString(),
                _ => oSettings!["App.Order.PriceLevel.Delivery"]!.ToString(),
            };
        }
        public static string GetOrderTypeText(int pOrderType)
        {
            return pOrderType switch
            {
                1 => "Eat-In",
                2 => "Take-Out",
                3 => "Collection",
                4 => "Delivery",
                _ => "Own-Delivery",
            };
        }
        public static string GetClientHomeURL(int pClientID)
        {
            //string vRoute = pClientID switch
            //{
            //    1 => "Pedros",
            //    2 => "Panarottis",
            //    4 => "BK",
            //    _ => "./"
            //};
            string vRoute = "BK";
            return vRoute;
        }
        public static string GenerateGuid()
        {
            return Guid.NewGuid().ToString();
        }
        public static string GetPaymentTransactionID(string pPaymentTransactionID)
        {
            var vPaymentTransactionArray = pPaymentTransactionID.ToString().Split('-');
            int vIncrement = int.Parse(vPaymentTransactionArray[1]);
            vIncrement++;
            return $"{vPaymentTransactionArray[0]}-{vIncrement}";
        }
        public static string GetResponseType(string pContent)
        {
            if (string.IsNullOrWhiteSpace(pContent))
                return "Other";

            pContent = pContent.Trim();

            if (pContent.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
                (pContent.StartsWith("<") && !pContent.StartsWith("<html", StringComparison.OrdinalIgnoreCase)))
            {
                return "XML";
            }
            else if (pContent.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                     pContent.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase))
            {
                return "HTML";
            }

            return "Other";
        }
        public static string GetHtmlBodyText(string htmlContent)
        {
            var bodyStartTag = "<body>";
            var bodyEndTag = "</body>";

            var bodyStartIndex = htmlContent.IndexOf(bodyStartTag, StringComparison.OrdinalIgnoreCase);
            var bodyEndIndex = htmlContent.IndexOf(bodyEndTag, bodyStartIndex, StringComparison.OrdinalIgnoreCase);

            if (bodyStartIndex != -1 && bodyEndIndex != -1)
            {
                // Extract the content inside <body></body> tags
                var bodyContent = htmlContent.Substring(bodyStartIndex + bodyStartTag.Length, bodyEndIndex - (bodyStartIndex + bodyStartTag.Length));

                // Remove all HTML tags to get the inner text only
                var innerText = Regex.Replace(bodyContent, "<.*?>", string.Empty);
                return innerText.Trim(); // Clean up any leading/trailing whitespace
            }

            return string.Empty; // Return empty if no <body> tag found
        }
        public static async Task SetAndroidVersionAsync(IJSRuntime jsRuntime, AppParamService appParamService)
        {
            if (appParamService.vIsEmbeded)
            {
                appParamService.vAndroidVersion = await jsRuntime.InvokeAsync<int>("Device.getApkVersion");
            }
        }
        public static void AutoBackToHome(JsonObject oSettings, int pClientID, NavigationManager navigationManager)
        {
            if (oSettings!["App.AutoBackToHome"]!.GetValue<bool>())
            {
                int vInterval = oSettings!["App.AutoBackToHome.TimeInterval"]!.GetValue<int>();
                _ = Task.Run(async () =>
                {
                    await Task.Delay(vInterval * 1000);
                    navigationManager.NavigateTo(GetClientHomeURL(pClientID));
                });
            }
        }
        public static string? GetQueryStringValue(string pURL, string pKey)
        {
            if (string.IsNullOrWhiteSpace(pURL) || string.IsNullOrWhiteSpace(pKey))
                return null;

            var uri = new Uri(pURL);
            var query = uri.Query.TrimStart('?');

            var param = query.Split('&', StringSplitOptions.RemoveEmptyEntries)
                             .Select(p => p.Split('='))
                             .FirstOrDefault(p => p.Length == 2 && p[0] == pKey);

            return param != null ? Uri.UnescapeDataString(param[1]) : null;
        }
        public static string? GetStartOrderNavigationUrl(JsonObject pSettings, JsonObject pBasket, string pCurrentRoute, int pClientID)
        {
            if (string.IsNullOrWhiteSpace(pCurrentRoute))
                return null;

            int queryIndex = pCurrentRoute.IndexOf('?');
            if (queryIndex >= 0)
                pCurrentRoute = pCurrentRoute.Substring(0, queryIndex);

            pCurrentRoute = "/" + pCurrentRoute.Trim('/').ToLowerInvariant();

            string vCurrentClientHomeRoute = GetClientHomeURL(pClientID);
            if (!vCurrentClientHomeRoute.StartsWith("/"))
                vCurrentClientHomeRoute = "/" + vCurrentClientHomeRoute;
            vCurrentClientHomeRoute = vCurrentClientHomeRoute.ToLowerInvariant();

            int vDiningOption = pSettings["App.Order.DiningOption"]!.GetValue<int>();
            bool vIsEnabledUserName = pSettings["App.Order.EnableUserName"]!.GetValue<bool>();
            bool vIsEnabledTableNo = pSettings["App.Order.EnableTableNo"]!.GetValue<bool>();

            if (pCurrentRoute == vCurrentClientHomeRoute)
            {
                if (vIsEnabledUserName)
                    return "CustomerName";
                if (vDiningOption == 0)
                    return "OrderType";
                if (vDiningOption == 1 && vIsEnabledTableNo)
                    return "TableNo";
                if (vDiningOption == 5)
                    return "OwnDeliveryAddress";

                return "Categories/0";
            }

            switch (pCurrentRoute)
            {
                case "/customername":
                    if (vDiningOption == 0)
                        return "OrderType";
                    if (vDiningOption == 1 && vIsEnabledTableNo)
                        return "TableNo";
                    if (vDiningOption == 5)
                        return "OwnDeliveryAddress";
                    return "Categories/0";

                case "/ordertype":
                    vDiningOption = pBasket["OrderType"]!.GetValue<int>();
                    if (vDiningOption == 1 && vIsEnabledTableNo)
                        return "TableNo";
                    if (vDiningOption == 5)
                        return "OwnDeliveryAddress";
                    return "Categories/0";

                default:
                    return null;
            }
        }
        public static async Task GetCheckoutOrderNavigationUrl( JsonObject pSettings, BasketService basketService, NavigationManager navigationManager, AppParamService appParamService)
        {
            //Console.WriteLine(pSettings.ToString());
            if (pSettings["Payment"]!.GetValue<bool>())
            {
                var vAllPayments = new List<(string Key, int PaymentId)> {("Payment.NED", 1),("Payment.FNB", 2),("Payment.TJ.JunctionAtPOS", 3)};
                int vEnabledPaymentsCount = vAllPayments.Count(p => pSettings.ContainsKey(p.Key) && pSettings[p.Key]!.GetValue<bool>());
                await basketService.UpdateStatusAsync(3); // CheckedOut

                if (vEnabledPaymentsCount > 1)
                {
                    navigationManager.NavigateTo("PaymentOptions");
                    return;
                }

                foreach (var (Key, ID) in vAllPayments)
                {
                    if (pSettings.ContainsKey(Key) && pSettings[Key]!.GetValue<bool>())
                    {
                        navigationManager.NavigateTo($"Payment/{ID}");
                        return;
                    }
                }
            }
            else
            {
                bool vIsEnabledPlacement = pSettings["App.Order.EnablePlacement"]!.GetValue<bool>();
                bool vIsEnabledPrint = pSettings["App.Print"]!.GetValue<bool>();
                bool vIsAutoPrint = pSettings["App.Order.Success.AutoPrintReciept"]!.GetValue<bool>();

                if (vIsEnabledPlacement)
                {
                    navigationManager.NavigateTo($"PlaceOrder/{pSettings["App.Order.POSType"]!.GetValue<int>()}");
                }
                else if (appParamService.vIsEmbeded && vIsEnabledPrint && vIsAutoPrint)
                {
                    navigationManager.NavigateTo("PrintReceipt");
                }
                else
                {
                    Console.WriteLine("Order Placement = false, vIsEmbeded = false, Print = false");
                }
            }
        }
        public static JsonObject?  GetMenuNodeByID(JsonArray pChildren, int pID)
        {
            try
            {
                foreach (JsonObject? oGroup in pChildren)
                {
                    if (oGroup!["vID"]!.GetValue<int>() == pID)
                    {
                        return oGroup;
                    }
                    if (oGroup["vChildren"] is JsonArray childArray)
                    {
                        var oFoundNode = GetMenuNodeByID(childArray, pID);
                        if (oFoundNode != null)
                        {
                            return oFoundNode;
                        }
                    }
                }
                return null;
            }
            catch (Exception)
            {
                throw;
            }
        }
        public static int GetSelectedItemCondimentCount(JsonObject? oGroup)
        {
            try
            {
                return oGroup!["vChildren"]!
                    .AsArray()
                    .OfType<JsonObject>()
                    .Where(pCondiment => pCondiment!["vProps"]!["vSelected"]!.GetValue<bool>())
                    .Sum(pCondiment => pCondiment["vQuantity"]!.GetValue<int>());
            }
            catch (Exception)
            {
                throw;
            }
        }
        public static string GetCategoryAndItemImageURL(string pBaseURL, JsonObject oNode, string pImageExtension)
        {
            try
            {
                if (oNode is null) return string.Empty;

                string vImageName = "";

                int vSourceID = oNode["vSourceID"]!.GetValue<int>();
                if (vSourceID > 0)
                {
                    vImageName = vSourceID.ToString();
                }
                else
                {
                    vImageName = oNode["vImageID"]!.ToString();
                }
                return $"{pBaseURL}{vImageName}{pImageExtension}";

            }
            catch (Exception)
            {
                throw;
            }
        }
        public static string GetCondimentImageURL(string pBaseURL, JsonObject oNode, string pImageExtension)
        {
            try
            {
                if (oNode is null) return string.Empty;

                string vImageName = "";

                int vSourceID = oNode["vSourceID"]!.GetValue<int>();
                if (vSourceID > 0)
                {
                    vImageName = vSourceID.ToString();
                }
                else
                {
                    vImageName = oNode["vProps"]?["vImageID"]?.ToString() ?? string.Empty;
                }
                return $"{pBaseURL}{vImageName}{pImageExtension}";

            }
            catch (Exception)
            {
                throw;
            }
        }

    }
}
