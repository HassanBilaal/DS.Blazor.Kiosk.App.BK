using DS.Blazor.Kiosk.Data.Utilities;
using Microsoft.AspNetCore.Components;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class POSMicrosService
    {
        #region Declaration

        private SettingsService _settingsService;
        private BasketService _basketService;
        private RelayService _relayService;
        private AppParamService _appParamService;
        private LogService _logService;
        private JsonObject oSettings;
        private JsonObject oBasket;
        private string vMicrosPriceLevel = "1";

        #endregion 

        public POSMicrosService(SettingsService settingsService, BasketService basketService, RelayService relayService, AppParamService appParamService, LogService logService)
        {
            _settingsService = settingsService;
            _basketService = basketService;
            _relayService = relayService;
            _appParamService = appParamService;
            _logService = logService;
            oSettings = new JsonObject { };
            oBasket = new JsonObject { };
        }

        public async Task<string> PlaceOrder()
        {
            try
            {

                oSettings = _settingsService.GetSettings();
                oBasket = _basketService.GetBasket();

                if (oSettings["App.Order.PriceLevel"]!.GetValue<bool>())
                {
                    string vPriceLevel = Utility.GetPriceLevel(_appParamService.vOrderType, _settingsService);
                    vMicrosPriceLevel = (vPriceLevel == "vPrice2") ? "2" :
                                        (vPriceLevel == "vPrice3") ? "3" :
                                        (vPriceLevel == "vPrice4") ? "4" : "1";
                }

                StringBuilder oCheckInfoLines = new StringBuilder("<PCheckInfoLines>");
                StringBuilder oDeliveryCheckInfoLines = new StringBuilder();
                StringBuilder oPartialPaymentTotal = new StringBuilder();

                int vDeliveryFeeCode = 0;
                int vCheckOrderType = oSettings["POS.Micros.CheckOrderType"]!.GetValue<int>();

                switch (_appParamService.vOrderType)/*oBasket["OrderType"].GetValue<int>()*/
                {
                    case 1:
                        oCheckInfoLines.Append("<string>EAT-IN</string>");
                        break;
                    case 2:
                        oCheckInfoLines.Append("<string>TAKE-OUT</string>");
                        break;
                    case 3: // CurbSide
                        oCheckInfoLines.Append("<string>COLLECTION</string>");
                        vCheckOrderType = 6;
                        break;
                    case 4: // Delivery
                        oCheckInfoLines.Append("<string>DELIVERY</string>");
                        vCheckOrderType = 3;
                        oDeliveryCheckInfoLines.Append(GetDeliveryAddress($"{oBasket["DeliveryUnitNo"]}, {oBasket["DeliveryBuildingName"]}, {oBasket["DeliveryAddress"]}"));
                        oDeliveryCheckInfoLines.Append($"<string>{oBasket["DeliveryOption"]}</string>");
                        oDeliveryCheckInfoLines.Append($"<string>Payment {oBasket["PaymentMethod"]}</string>");

                        vDeliveryFeeCode = oBasket["OverrideDeliveryFeeCode"]!.GetValue<int>() > 0 ? oBasket["OverrideDeliveryFeeCode"]!.GetValue<int>() : oBasket!["DeliveryFeeCode"]!.GetValue<int>();
                        break;
                    case 5: // Own Delivery
                        oCheckInfoLines.Append("<string>OWN-DELIVERY</string>");
                        vCheckOrderType = 3;
                        oDeliveryCheckInfoLines.Append(GetDeliveryAddress(oBasket["DeliveryAddress"]!.ToString()));
                        vDeliveryFeeCode = oBasket["DeliveryFeeCode"]!.GetValue<int>();
                        break;
                }

                if (!string.IsNullOrEmpty(oBasket["CustomerPhone"]!.ToString()))
                {
                    oCheckInfoLines.Append($"<string>{oBasket["CustomerPhone"]}</string>");
                }

                if (!string.IsNullOrEmpty(oBasket["CustomerName"]!.ToString()))
                {
                    oCheckInfoLines.Append($"<string>{oBasket["CustomerName"]}</string>");
                }

                oCheckInfoLines.Append(oDeliveryCheckInfoLines);
                oCheckInfoLines.Append("</PCheckInfoLines>");

                oPartialPaymentTotal.Append("<TmedPartialPayment>");

                if (_appParamService.vOrderType != 3 && _appParamService.vOrderType != 4)
                {
                    oPartialPaymentTotal.Append(oBasket["Basket"]?["GrandTotal"]?.GetValue<double>().ToString("F2").Replace('.', oSettings["POS.Micros.DecimalSeparator"]!.GetValue<char>()));
                }
                else
                {
                    oPartialPaymentTotal.Append("0");
                }

                oPartialPaymentTotal.Append("</TmedPartialPayment>");

                string vURL = $"{oSettings["POS.Micros.BaseUrl"]}PostTransactionEx2";

                StringBuilder oBody = new StringBuilder($@"<soap:Envelope xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xmlns:xsd=""http://www.w3.org/2001/XMLSchema"" xmlns:soap=""http://schemas.xmlsoap.org/soap/envelope/"">
                                                                <soap:Body>
                                                                    <PostTransactionEx2 xmlns=""http://micros-hosting.com/EGateway/"">
                                                                        <pGuestCheck>
                                                                            <CheckDateToFire>{DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss")}</CheckDateToFire>
                                                                            <CheckEmployeeObjectNum>{oSettings["POS.Micros.CheckEmployeeObjectNum"]}</CheckEmployeeObjectNum>
                                                                            <CheckGuestCount>0</CheckGuestCount>
                                                                            <CheckID />
                                                                            <CheckNum>0</CheckNum>
                                                                            <CheckOrderType>{vCheckOrderType}</CheckOrderType>
                                                                            <CheckRevenueCenterID>{oSettings["POS.Micros.CheckRevenueCenterID"]}</CheckRevenueCenterID>
                                                                            <CheckSeq>0</CheckSeq>
                                                                            <CheckStatusBits>0</CheckStatusBits>
                                                                            <CheckTableObjectNum>0</CheckTableObjectNum>
                                                                            {oCheckInfoLines}
                                                                            <EventObjectNum>0</EventObjectNum>
                                                                        </pGuestCheck>
                                                                        {GetOrderItemsXML(oBasket["Basket"]!["Items"]!.AsArray())}
                                                                        <pSvcChargeEx>
                                                                            <SvcChgObjectNum>{vDeliveryFeeCode}</SvcChgObjectNum>
                                                                        </pSvcChargeEx>
                                                                        <pSubTotalDiscountEx />
                                                                        <pTmedDetailEx2>
                                                                            <SimphonyPosApi_TmedDetailItemEx2>
                                                                                <TmedEPayment>
                                                                                    <AccountDataSource>SOURCE_UNDEFINED</AccountDataSource>
                                                                                    <AccountType>ACCOUNT_TYPE_UNDEFINED</AccountType>
                                                                                    <ExpirationDate>0001-01-01T00:00:00</ExpirationDate>
                                                                                    <IssueNumber>0</IssueNumber>
                                                                                    <PaymentCommand>NO_E_PAYMENT</PaymentCommand>
                                                                                    <StartDate>0001-01-01T00:00:00</StartDate>
                                                                                </TmedEPayment>
                                                                                <TmedObjectNum>{oSettings["POS.Micros.TmedObjectNum"]}</TmedObjectNum>
                                                                                {oPartialPaymentTotal}
                                                                                <TmedReference />
                                                                            </SimphonyPosApi_TmedDetailItemEx2>
                                                                        </pTmedDetailEx2>
                                                                        <pTotalsResponseEx />
                                                                        <ppCheckPrintLines><string /></ppCheckPrintLines>
                                                                        <ppVoucherOutput><string /></ppVoucherOutput>
                                                                    </PostTransactionEx2>
                                                                </soap:Body>
                                                            </soap:Envelope>");

                var oHeaders = new[]
                    {
                        new { name = "SOAPAction", value = "http://micros-hosting.com/EGateway/GetConfigurationInfo/PostTransactionEx2" }
                    };

               _ = _logService.LogPostAsync(3, "PlaceOrder()", "Micros POS", "REQUEST: Micros Order Placement", new { URL = vURL, Header = oHeaders, Body = oBody.ToString() }, _appParamService.vBasketID);
               string vResponse = await _relayService.PostXmlAsync(vURL, oBody.ToString(), oHeaders);
               _ = _logService.LogPostAsync(3, "PlaceOrder()", "Micros POS", "RESPONSE: Micros Order Placement", vResponse, _appParamService.vBasketID);
                CheckAndThrowMicrosResponseError(vResponse);
                return vResponse;

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "PlaceOrder()", "Micros POS", "ERROR: Micros Order Placement", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task<string> CalculateTotal()
        {
            try
            {
                oSettings = _settingsService.GetSettings();
                oBasket = _basketService.GetBasket();

                string vURL = $"{oSettings["POS.Micros.BaseUrl"]}PostTransactionEx2";
                var oHeaders = new[]
                    {
                        new { name = "SOAPAction", value = "http://micros-hosting.com/EGateway/CalculateTransactionTotalsEx" }
                    };

                StringBuilder oBody = new StringBuilder($@"<soap:Envelope xmlns:soap=""http://schemas.xmlsoap.org/soap/envelope/"" xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xmlns:xsd=""http://www.w3.org/2001/XMLSchema"">
                                            <soap:Body>
                                                <CalculateTransactionTotalsEx xmlns=""http://micros-hosting.com/EGateway/"">
                                                    <ppMenuItemsEx>
                                                        <SimphonyPosApi_MenuItemEx>
                                                            <MenuItem>
                                                                <ItemDiscount>
                                                                    <SimphonyPosApi_DiscountEx>
                                                                        <DiscObjectNum>0</DiscObjectNum>
                                                                    </SimphonyPosApi_DiscountEx>
                                                                </ItemDiscount>
                                                                <MiObjectNum>10000002</MiObjectNum>
                                                                <MiReference/>
                                                                <MiWeight/>
                                                                <MiOverridePrice/>
                                                                <MiQuantity>1</MiQuantity>
                                                                <MiMenuLevel>1</MiMenuLevel>
                                                                <MiSubLevel>1</MiSubLevel>
                                                                <MiPriceLevel>1</MiPriceLevel>
                                                                <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                                            </MenuItem>
                                                        </SimphonyPosApi_MenuItemEx>
                                                    </ppMenuItemsEx>
                                                    <ppComboMealsEx/>
                                                    <pSvcChargeEx>
                                                        <SvcChgObjectNum>0</SvcChgObjectNum>
                                                    </pSvcChargeEx>
                                                    <pSubTotalDiscountEx/>
                                                    <revenueCenterObjectNum>{oSettings["POS.Micros.CheckRevenueCenterID"]}</revenueCenterObjectNum>
                                                    <orderType>{oSettings["POS.Micros.CheckOrderType"]}</orderType>
                                                    <employeeObjectNum>{oSettings["POS.Micros.CheckEmployeeObjectNum"]}</employeeObjectNum>
                                                    <checkGuestcount>0</checkGuestcount>
                                                </CalculateTransactionTotalsEx>
                                            </soap:Body>
                                        </soap:Envelope>");
                _ = _logService.LogPostAsync(3, "CalculateTotal()", "Micros POS", "REQUEST: Micros Calculate Total", new { URL = vURL, Header = oHeaders, Body = oBody.ToString() }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostXmlAsync(vURL, oBody.ToString(), oHeaders);
                _ = _logService.LogPostAsync(3, "CalculateTotal()", "Micros POS", "RESPONSE: Micros Calculate Total", vResponse, _appParamService.vBasketID);

                CheckAndThrowMicrosResponseError(vResponse);

                return vResponse;

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "CalculateTotal()", "Micros POS", "ERROR: Micros Calculate Total", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task<string> STSGen2CalculateTotal()
        {
            try
            {
                string vURL = $"{_appParamService.vServerURL}Basket/CalculateTotal?pStoreID={_appParamService.vStoreID}&pPackageId={_appParamService.vPackageID}";
                _ = _logService.LogPostAsync(3, "STSGen2CalculateTotal()", "STSGen2 Calculate Total", "REQUEST: STS Gen2 Calculate Total", new { URL = vURL, Body = (string?)null }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, null);
                _ = _logService.LogPostAsync(3, "STSGen2CalculateTotal()", "STSGen2 Place Order", "RESPONSE: STS Gen2 Calculate Total", vResponse, _appParamService.vBasketID);
                JsonObject? oResponse = JsonNode.Parse(vResponse)?.AsObject();
                CheckAndThrowSTSGen2ResponseError(oResponse);
                return vResponse;
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "STSGen2CalculateTotal()", "STSGen2 Place Order", "ERROR: STS Gen2 Calculate Total", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task<string> STSGen2PlaceOrder()
        {
            try
            {
                string vURL = $"{_appParamService.vServerURL}Basket/MicrosOrderPlace?pOrderID={_appParamService.vBasketID}";
                _ = _logService.LogPostAsync(3, "STSGen2PlaceOrder()", "STSGen2 Place Order", "REQUEST: STS Gen2 PlaceOrder", new { URL = vURL, Body = (string?)null }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, null);
                _ = _logService.LogPostAsync(3, "STSGen2PlaceOrder()", "STSGen2 Place Order", "RESPONSE: STS Gen2 PlaceOrder", vResponse, _appParamService.vBasketID);
                JsonObject? oResponse = JsonNode.Parse(vResponse)?.AsObject();
                CheckAndThrowSTSGen2ResponseError(oResponse);
                return vResponse;
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "STSGen2PlaceOrder()", "STSGen2 Place Order", "ERROR: STS Gen2 PlaceOrder", ex, _appParamService.vBasketID);
                throw;
            }
        }

        #region Utilities
        private string GetOrderItemsXML(JsonArray pBasketItems)
        {
            try
            {
                StringBuilder vNormalItemsXml = new StringBuilder("<ppMenuItemsEx>");
                StringBuilder vPlatterItemsXml = new StringBuilder("<ppComboMealsEx>");

                foreach (JsonObject? oItem in pBasketItems)
                {
                    if (oBasket!["OrderType"]!.GetValue<int>() == 1 && _appParamService.vClientID == 1)
                    {
                        vNormalItemsXml.Append(GetTableNoItemXML());
                    }
                    if (oItem!["NodeType"]!.GetValue<int>() == 1)
                    {
                        vNormalItemsXml.Append($@"
                            <SimphonyPosApi_MenuItemEx>
                                {GenerateCondimentsXml(oItem, oItem!["ItemID"]!.GetValue<int>())}
                                <MenuItem> <!--{oItem["ItemName"]}-->
                                    <ItemDiscount>
                                        <SimphonyPosApi_DiscountEx>
                                            <DiscObjectNum>0</DiscObjectNum>
                                        </SimphonyPosApi_DiscountEx>
                                    </ItemDiscount>
                                    <MiObjectNum>{oItem["MenuItemKey"]}</MiObjectNum>
                                    <MiQuantity>{oItem["Quantity"]}</MiQuantity>
                                    <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                    <MiSubLevel>1</MiSubLevel>
                                    <MiPriceLevel>1</MiPriceLevel>
                                    <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                </MenuItem>
                            </SimphonyPosApi_MenuItemEx>");
                    }
                    else if (oItem!["NodeType"]!.GetValue<int>() == 10)
                    {
                            StringBuilder vComboMealMainItem = new StringBuilder();
                            StringBuilder vSideItems = new StringBuilder();

                            foreach (JsonObject? oPlatterItem in oItem["AddOns"] as JsonArray)
                            {
                                if (oPlatterItem!["NodeType"]!.GetValue<int>() == 12)
                                {
                                    if (oPlatterItem!["AddonID"]!.GetValue<int>() == oItem!["MainItemID"]!.GetValue<int>())
                                    {
                                        vComboMealMainItem.Append($@"
                                            <MenuItem>
                                                <ItemDiscount>
                                                    <SimphonyPosApi_DiscountEx>
                                                        <DiscObjectNum>0</DiscObjectNum>
                                                    </SimphonyPosApi_DiscountEx>
                                                </ItemDiscount>
                                                <MiObjectNum>{oPlatterItem["MenuItemKey"]}</MiObjectNum>
                                                <MiQuantity>{oPlatterItem["Quantity"]}</MiQuantity>
                                                <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                                <MiSubLevel>1</MiSubLevel>
                                                <MiPriceLevel>1</MiPriceLevel>
                                                <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                            </MenuItem>
                                            {GenerateCondimentsXml(oItem, oPlatterItem!["AddonID"]!.GetValue<int>())}
                                        ");
                                    }
                                    else
                                    {
                                        vSideItems.Append($@"
                                            <SimphonyPosApi_MenuItemEx>
                                                <MenuItem>
                                                    <ItemDiscount>
                                                        <SimphonyPosApi_DiscountEx>
                                                            <DiscObjectNum>0</DiscObjectNum>
                                                        </SimphonyPosApi_DiscountEx>
                                                    </ItemDiscount>
                                                    <MiObjectNum>{oPlatterItem["MenuItemKey"]}</MiObjectNum>
                                                    <MiQuantity>{oPlatterItem["Quantity"]}</MiQuantity>
                                                    <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                                    <MiSubLevel>1</MiSubLevel>
                                                    <MiPriceLevel>1</MiPriceLevel>
                                                    <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                                </MenuItem>
                                                {GenerateCondimentsXml(oItem, oPlatterItem!["AddonID"]!.GetValue<int>())}
                                            </SimphonyPosApi_MenuItemEx>");
                                    }
                                }
                            }

                            vPlatterItemsXml.Append($@"
                                <SimphonyPosApi_ComboMealEx>
                                    <ComboMealMainItem>{vComboMealMainItem}</ComboMealMainItem>
                                    <ComboMealMenuItem>
                                        <MenuItem>
                                            <ItemDiscount>
                                                <SimphonyPosApi_DiscountEx>
                                                    <DiscObjectNum>0</DiscObjectNum>
                                                </SimphonyPosApi_DiscountEx>
                                            </ItemDiscount>
                                            <MiObjectNum>{oItem["MenuItemKey"]}</MiObjectNum>
                                            <MiQuantity>{oItem["Quantity"]}</MiQuantity>
                                            <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                            <MiSubLevel>1</MiSubLevel>
                                            <MiPriceLevel>1</MiPriceLevel>
                                            <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                        </MenuItem>
                                    </ComboMealMenuItem>
                                    <ComboMealObjectNum>{oItem["MenuItemKey"]}</ComboMealObjectNum>
                                    <SideItems>{vSideItems}</SideItems>
                                </SimphonyPosApi_ComboMealEx>");
                        

                        /*StringBuilder vComboMealMainItem = new StringBuilder();
                        StringBuilder vSideItems = new StringBuilder();

                        JsonArray oAddons = oItem["AddOns"].AsArray();

                        JsonObject? oMainItem = null;
                        JsonObject? vFallbackMainItem = null;
                        int vMainItemID = oItem["MainItemID"].GetValue<int>();

                        for (int i = 0; i < oAddons.Count; i++)
                        {
                            JsonObject addon = oAddons[i].AsObject();
                            if (addon["NodeType"].GetValue<int>() == 12 && addon["AddonID"].GetValue<int>() == vMainItemID)
                            {
                                oMainItem = addon;
                                break;
                            }
                        }

                        if (oMainItem == null && oAddons.Count > 1)
                        {
                            var Fallback = oAddons[1].AsObject();
                            if (Fallback["NodeType"].GetValue<int>() == 12)
                            {
                                vFallbackMainItem = Fallback;
                            }
                        }

                        JsonObject? vSelectedItem = oMainItem ?? vFallbackMainItem;

                        if (vSelectedItem != null)
                        {
                            vComboMealMainItem.Append($@"<MenuItem> <!--{vSelectedItem["ItemName"]}-->
                                                        <ItemDiscount>
                                                            <SimphonyPosApi_DiscountEx>
                                                                <DiscObjectNum>0</DiscObjectNum>
                                                            </SimphonyPosApi_DiscountEx>
                                                        </ItemDiscount>
                                                        <MiObjectNum>{vSelectedItem["MenuItemKey"]}</MiObjectNum>
                                                        <MiQuantity>{vSelectedItem["Quantity"]}</MiQuantity>
                                                        <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                                        <MiSubLevel>1</MiSubLevel>
                                                        <MiPriceLevel>1</MiPriceLevel>
                                                        <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                                    </MenuItem>
                                                    {GenerateCondimentsXml(vSelectedItem)}");
                        }

                        // Add remaining sides (excluding main/fallback)
                        foreach (JsonObject oAddon in oAddons)
                        {
                            if (oAddon["NodeType"].GetValue<int>() == 12 && oAddon["AddonID"].GetValue<int>() != vMainItemID && vSelectedItem?["MenuItemKey"].GetValue<int>() != oAddon["MenuItemKey"].GetValue<int>())
                            {
                                vSideItems.Append($@"<SimphonyPosApi_MenuItemEx> <!--{oAddon["ItemName"]}-->
                                                        <MenuItem> 
                                                            <ItemDiscount>
                                                                <SimphonyPosApi_DiscountEx>
                                                                    <DiscObjectNum>0</DiscObjectNum>
                                                                </SimphonyPosApi_DiscountEx>
                                                            </ItemDiscount>
                                                            <MiObjectNum>{oAddon["MenuItemKey"]}</MiObjectNum>
                                                            <MiQuantity>{oAddon["Quantity"]}</MiQuantity>
                                                            <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                                            <MiSubLevel>1</MiSubLevel>
                                                            <MiPriceLevel>1</MiPriceLevel>
                                                            <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                                        </MenuItem>
                                                        {GenerateCondimentsXml(oAddon)}
                                                    </SimphonyPosApi_MenuItemEx>");
                            }
                        }

                        vPlatterItemsXml.Append($@"<SimphonyPosApi_ComboMealEx>
                                                        <ComboMealMainItem>{vComboMealMainItem}</ComboMealMainItem>
                                                        <ComboMealMenuItem>
                                                            <MenuItem> <!--{oItem["ItemName"]}-->
                                                                <ItemDiscount>
                                                                    <SimphonyPosApi_DiscountEx>
                                                                        <DiscObjectNum>0</DiscObjectNum>
                                                                    </SimphonyPosApi_DiscountEx>
                                                                </ItemDiscount>
                                                                <MiObjectNum>{oItem["MenuItemKey"]}</MiObjectNum>
                                                                <MiQuantity>{oItem["Quantity"]}</MiQuantity>
                                                                <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                                                <MiSubLevel>1</MiSubLevel>
                                                                <MiPriceLevel>1</MiPriceLevel>
                                                                <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                                            </MenuItem>
                                                        </ComboMealMenuItem>
                                                        <ComboMealObjectNum>{oItem["MenuItemKey"]}</ComboMealObjectNum>
                                                        <SideItems>{vSideItems}</SideItems>
                                                    </SimphonyPosApi_ComboMealEx>");*/
                    }
                }

                vNormalItemsXml.Append("</ppMenuItemsEx>");
                vPlatterItemsXml.Append("</ppComboMealsEx>");

                return vNormalItemsXml.ToString() + vPlatterItemsXml.ToString();

            }
            catch (Exception)
            {
                throw;
            }
        }

        private string GenerateCondimentsXml(JsonObject oItem, int pItemID = 0)
        {
            StringBuilder vCondimentsXML = new StringBuilder();
            vCondimentsXML.Append("<Condiments>");
            bool vIsLastPlatterItem = false;

            if (oItem["NodeType"]!.GetValue<int>() == 10)
            {
                JsonArray oPlatterItems = new JsonArray(oItem!["AddOns"]!.AsArray().Where(oI => oI!["NodeType"]!.GetValue<int>() == 12).Select(oI => JsonNode.Parse(oI!.ToJsonString())!).ToArray());
                int vLastItemIndex = oPlatterItems.Count - 1;
                vIsLastPlatterItem = oPlatterItems.IndexOf(oItem) == vLastItemIndex;
            }

            if (oItem["AddOns"] is JsonArray oCondiments && oCondiments.Count > 0)
            {
                foreach (JsonObject? oCondiment in oCondiments)
                {

                    if (oItem["NodeType"]!.GetValue<int>() == 1 || (oCondiment!["NodeType"]!.GetValue<int>() == 14 && oCondiment["AddonGroupParentID"]!.GetValue<int>() == pItemID))
                    {
                        bool vIsEnableAdjustQuantityAsItem = oSettings["POS.Micros.AdjustCondimentQuantityAsItem"]!.GetValue<bool>();
                        int vCondimentQuantity = vIsEnableAdjustQuantityAsItem
                            ? oCondiment!["Quantity"]!.GetValue<int>() * oItem["Quantity"]!.GetValue<int>()
                            : oCondiment!["Quantity"]!.GetValue<int>();

                        vCondimentsXML.Append($@"<!-- {oCondiment["ItemName"]?.GetValue<string>()} -->
                                <SimphonyPosApi_MenuItemDefinitionEx>
                                    <ItemDiscount/>
                                    <MiObjectNum>{oCondiment["MenuItemKey"]!.GetValue<int>()}</MiObjectNum>
                                    <MiOverridePrice/>
                                    <MiReference/>
                                    <MiWeight/>
                                    <MiQuantity>{vCondimentQuantity}</MiQuantity>
                                    <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                                    <MiSubLevel>1</MiSubLevel>
                                    <MiPriceLevel>1</MiPriceLevel>
                                    <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                                </SimphonyPosApi_MenuItemDefinitionEx>");
                    }
                }
            }

            if (oItem["NodeType"]!.GetValue<int>() == 1 || vIsLastPlatterItem)
            {
                vCondimentsXML.Append(GetKitchenInstructionsXML(oItem["KitchenInstructions"]!.ToString()));
            }

            vCondimentsXML.Append("</Condiments>");
            return vCondimentsXML.ToString();
        }

        private string GetKitchenInstructionsXML(string pInstructions)
        {
            if (!string.IsNullOrEmpty(pInstructions))
            {
                return $@"
                <SimphonyPosApi_MenuItemDefinitionEx>
                    <ItemDiscount />
                    <MiObjectNum>43000015</MiObjectNum>
                    <MiOverridePrice />
                    <MiQuantity>1</MiQuantity>
                    <MiReference>{pInstructions}</MiReference>
                    <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                    <MiSubLevel>1</MiSubLevel>
                    <MiPriceLevel>1</MiPriceLevel>
                    <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                </SimphonyPosApi_MenuItemDefinitionEx>";
            }

            return string.Empty;
        }

        private string GetTableNoItemXML()
        {
            return $@"
            <SimphonyPosApi_MenuItemEx>
                <Condiments>
                    <SimphonyPosApi_MenuItemDefinitionEx>
                        <ItemDiscount />
                        <MiObjectNum>43000015</MiObjectNum>
                        <MiQuantity>1</MiQuantity>
                        <MiReference>Table Number</MiReference>
                        <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                        <MiSubLevel>1</MiSubLevel>
                        <MiPriceLevel>1</MiPriceLevel>
                        <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                    </SimphonyPosApi_MenuItemDefinitionEx>
                </Condiments>
                <MenuItem>
                    <ItemDiscount>
                        <SimphonyPosApi_DiscountEx>
                            <DiscObjectNum>0</DiscObjectNum>
                        </SimphonyPosApi_DiscountEx>
                    </ItemDiscount>
                    <MiObjectNum>41000018</MiObjectNum>
                    <MiQuantity>1</MiQuantity>
                    <MiMenuLevel>{vMicrosPriceLevel}</MiMenuLevel>
                    <MiSubLevel>1</MiSubLevel>
                    <MiPriceLevel>1</MiPriceLevel>
                    <MiDefinitionSeqNum>1</MiDefinitionSeqNum>
                </MenuItem>
            </SimphonyPosApi_MenuItemEx>";
        }

        private string GetDeliveryAddress(string pDeliveryAddress)
        {
            string vDeliveryAddress = string.Empty;
            if (pDeliveryAddress.Length > 39)
            {
                for (int i = 0; i < pDeliveryAddress.Length; i += 39)
                {
                    vDeliveryAddress += $"<string>{pDeliveryAddress.Substring(i, Math.Min(39, pDeliveryAddress.Length - i))}</string>";
                }
            }
            else
            {
                vDeliveryAddress = $"<string>{pDeliveryAddress}</string>";
            }
            return vDeliveryAddress;
        }

        private void CheckAndThrowSTSGen2ResponseError(JsonObject? pJson)
        {
            string GetFormattedField(string vKey, string vLabel) => pJson!.ContainsKey(vKey) && !string.IsNullOrWhiteSpace(pJson[vKey]?.ToString()) ? $"{vLabel} : {pJson[vKey]?.ToString()}," : string.Empty;

            string vStatus = GetFormattedField("status", "Status");
            string vTitle = GetFormattedField("title", "Title");
            string vDetail = GetFormattedField("detail", "Detail");
            string vInstance = GetFormattedField("instance", "Instance");

            string vErrorMessage = $"{vStatus} {vTitle} {vDetail} {vInstance}".Trim();

            if (!string.IsNullOrWhiteSpace(vErrorMessage))
            {
                throw new Exception(vErrorMessage);
            }
        }

        private void CheckAndThrowMicrosResponseError(string pXML)
        {
            XmlDocument? oXMLDoc = new();
            oXMLDoc.LoadXml(pXML);

            XmlNode successNode = oXMLDoc.SelectSingleNode("//*[local-name()='OperationalResult']/*[local-name()='Success']")!;
            if (successNode?.InnerText.Trim().ToLower() == "false")
            {
                string code = oXMLDoc.SelectSingleNode("//*[local-name()='OperationalResult']/*[local-name()='ErrorCode']")?.InnerText ?? "UnknownCode";
                string message = oXMLDoc.SelectSingleNode("//*[local-name()='OperationalResult']/*[local-name()='ErrorMessage']")?.InnerText ?? "Unknown error";

                throw new Exception($"Error [{code}]: {message}");
            }
        }

        #endregion 

    }
}
