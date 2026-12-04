using DS.Blazor.Kiosk.Data.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class FiscalizeMRAService
    {
        #region Declaration

        private SettingsService _settingsService;
        private BasketService _basketService;
        private RelayService _relayService;
        private AppParamService _appParamService;
        private LogService _logService;
        private JsonObject oSettings;
        private JsonObject oBasket;

        #endregion 

        public FiscalizeMRAService(SettingsService settingsService, BasketService basketService, RelayService relayService, AppParamService appParamService, LogService logService)
        {
            _settingsService = settingsService;
            _basketService = basketService;
            _relayService = relayService;
            _appParamService = appParamService;
            _logService = logService;
            oSettings = new JsonObject { };
            oBasket = new JsonObject { };
        }

        public async Task<string> StandardInvoice()
        {
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();
                string vURL = oSettings["Fiscalization.BaseURL"].ToString();
                var oHeaders = new[]
                    {
                        new { name = "Authorization", value = oSettings["Fiscalization.AuthorizationToken"].ToString() }
                    };

                string vType = "STD";

                var oBody = GenerateFiscalizeRequestBody(vType);

                _ = _logService.LogPostAsync(3, "FiscalizeStandardInvoice()", "Fiscalize Standard Invoice", "REQUEST: Standard Invoice", new { URL = vURL, Header = oHeaders, Body = oBody }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, oBody, oHeaders);
                _ = _logService.LogPostAsync(3, "FiscalizeStandardInvoice()", "Fiscalize Standard Invoice", "RESPONSE: Standard Invoice", vResponse, _appParamService.vBasketID);

                JsonObject oResponse = JsonNode.Parse(vResponse).AsObject();
                ValidateFiscalResponse(oResponse, vType);

                return vResponse;
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "FiscalizeStandardInvoice()", "Fiscalize Standard Invoice", "ERROR: Standard Invoice", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task<string> CreditNoteRefund()
        {
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();
                string vURL = oSettings["Fiscalization.BaseURL"].ToString();
                var oHeaders = new[]
                    {
                        new { name = "Authorization", value = oSettings["Fiscalization.AuthorizationToken"].ToString() }
                    };
                string vType = "CRN";

                var oBody = GenerateFiscalizeRequestBody(vType /*, _appParamService.vFiscalBillNo*/);

                _ = _logService.LogPostAsync(3, "FiscalizeStandardInvoice()", "Fiscalize Credit Note", "REQUEST: Credit Note", new { URL = vURL, Header = oHeaders, Body = oBody }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, oBody, oHeaders);
                _ = _logService.LogPostAsync(3, "FiscalizeStandardInvoice()", "Fiscalize Credit Note", "RESPONSE: Credit Note", vResponse, _appParamService.vBasketID);

                JsonObject oResponse = JsonNode.Parse(vResponse).AsObject();
                ValidateFiscalResponse(oResponse, vType);

                return vResponse;

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "FiscalizeStandardInvoice()", "Fiscalize Credit Note", "ERROR: Credit Note", ex, _appParamService.vBasketID);
                throw;
            }
        }

        public async Task Fiscalize(int pFolioType)
        {
            string vRequestType = pFolioType == 0 ? "Standard Invoice" : "Credit Note";
            try
            {
                string vURL = $"{_appParamService.vServerURL}Fiscalization/SendRequest?vOrderID={_appParamService.vBasketID}&pFolioType={pFolioType}";
                _ = _logService.LogPostAsync(3, "Fiscalize()", $"Fiscalize {vRequestType}", $"REQUEST: Fiscalize {vRequestType}", new { URL = vURL, Body = (string?)null }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, new { });
                _ = _logService.LogPostAsync(3, "Fiscalize()", $"Fiscalize {vRequestType}", $"RESPONSE: Fiscalize {vRequestType}", vResponse, _appParamService.vBasketID);
                JsonObject? oResponse = JsonNode.Parse(vResponse)?.AsObject();
                _basketService.SetBasket(oResponse);
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "Fiscalize()", $"Fiscalize {vRequestType}", $"ERROR: Fiscalize {vRequestType}", ex, _appParamService.vBasketID);
                throw;
            }
        }

        #region Utilities

        private JsonObject GenerateFiscalizeRequestBody(string pFolioType, string pAssociatedBillFiscalBillNo = "")
        {
            oBasket = _basketService.GetBasket();
            oSettings = _settingsService.GetSettings();

            double vVATRate = Convert.ToDouble(oSettings["App.Order.VATRate"].GetValue<int>());
            double vGrandTotal = oBasket["Basket"]["Total"].GetValue<double>();

            var oBody = new JsonObject
            {
                ["DocumentInfo"] = new JsonObject
                {
                    ["FolioType"] = pFolioType,
                    ["FiscalFolioId"] = "",
                    ["Application"] = "POS",
                    ["PropertyTaxNumber"] = oSettings["Fiscalization.PropertyTaxNumber"].ToString()
                },
                ["FolioInfo"] = new JsonObject
                {
                    ["FolioHeaderInfo"] = new JsonObject
                    {
                        ["FolioType"] = pFolioType,
                        ["AssociatedBillFiscalBillNo"] = pAssociatedBillFiscalBillNo,
                        ["InvoiceCurrencyCode"] = oSettings["Fiscalization.InvoiceCurrencyCode"].ToString(),
                        ["InvoiceCurrencyRate"] = oSettings["Fiscalization.InvoiceCurrencyRate"].GetValue<double>(),
                        ["CashierNumber"] = oSettings["Fiscalization.CashierNumber"].ToString()
                    },
                    ["Postings"] = new JsonArray(),
                    ["TrxInfo"] = new JsonArray()
                },
                ["SellerInfo"] = new JsonObject
                {
                    ["SellerName"] = oSettings["Fiscalization.SellerInfo.Name"].ToString(),
                    ["Address"] = new JsonObject
                    {
                        ["Address"] = oSettings["Fiscalization.SellerInfo.Address.Line1"].ToString(),
                        ["City"] = oSettings["Fiscalization.SellerInfo.Address.City"].ToString(),
                        ["Country"] = oSettings["Fiscalization.SellerInfo.Address.Country"].ToString(),
                        ["PostalCode"] = oSettings["Fiscalization.SellerInfo.Address.PostalCode"].GetValue<int>(),
                        ["State"] = oSettings["Fiscalization.SellerInfo.Address.State"].ToString()
                    },
                    ["SellerContactDetails"] = new JsonObject
                    {
                        ["Number"] = oSettings["Fiscalization.SellerInfo.ContactDetails"].ToString()
                    },
                    ["SellerBRN"] = oSettings["Fiscalization.SellerInfo.BRN"].ToString()
                },
                ["PaymentInfo"] = new JsonObject
                {
                    ["PaymentType"] = pFolioType == "STS" ? "Card" : "Credit",
                    ["TotalWoVat"] = Math.Round(vGrandTotal / ((100 + vVATRate) / 100.0), 2),
                    ["Total"] = vGrandTotal
                }
            };

            if (oBasket["Basket"]["Items"] is JsonArray oItems)
            {
                JsonArray oFolioInfoPostingsArray = (JsonArray)oBody["FolioInfo"]["Postings"];
                JsonArray oFolioInfoTrxInfoArray = (JsonArray)oBody["FolioInfo"]["TrxInfo"];

                int vTRXNo = 1;
                foreach (JsonObject oItem in oItems)
                {
                    double vAmount = Math.Round(oItem["Total"].GetValue<double>() / ((100 + vVATRate) / 100.0), 2);
                    string vItemSourceID = oItem["MenuItemKey"].ToString();

                    JsonObject oNewPostingNode = new JsonObject
                    {
                        ["TrxNo"] = vTRXNo++,
                        ["TrxCode"] = vItemSourceID,
                        ["Quantity"] = oItem["Quantity"].GetValue<int>(),
                        ["UnitPrice"] = vAmount,
                        ["NetAmount"] = vAmount,
                        ["GrossAmount"] = oItem["Total"].GetValue<double>(),
                        ["Product"] = oItem["ItemName"].ToString(),
                        ["Remark"] = pFolioType == "CRN" ? "Credit" :""
                    };

                    JsonObject oNewTrxInfoNode = new JsonObject
                    {
                        ["Code"] = vItemSourceID,
                        ["TrxType"] = "C",
                        ["Description"] = oItem["ItemDescription"].ToString(),
                        ["FiscalTrxCodeType"] = "A"
                    };

                    oFolioInfoPostingsArray.Add(oNewPostingNode);
                    oFolioInfoTrxInfoArray.Add(oNewTrxInfoNode);
                }
            }

            return oBody;
        }

        private void ValidateFiscalResponse(JsonObject pResponse, string pType)
        {
            if (pResponse is null)
            {
                throw new ArgumentNullException(nameof(pResponse), "Fiscal response is null.");
            }

            string vType = pType == "STD" ? "Standard Invoice" : "Credit Note (Refund)";

            // 1. Check error messages first
            if (pResponse["statusMessages"]?["messages"] is JsonArray messagesArray && messagesArray.Count > 0)
            {
                JsonObject oMessage = messagesArray[0].AsObject();
                string vMessageType = oMessage["type"]?.ToString();

                string vMessage = oMessage["message"]?.ToString()
                                  ?? oMessage["description"]?.ToString()
                                  ?? "Unknown error";

                if (string.Equals(vMessageType, "Error", StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception($"Fiscalize {vType} failed ! Message: {vMessage}");
                }
            }

            // 2. Check fiscal status
            var vFiscalOutputs = pResponse["fiscalOutputs"]?["output"]?.AsArray();
            if (vFiscalOutputs != null)
            {
                var oStatus = vFiscalOutputs
                    .Select(oNode => oNode as JsonObject)
                    .FirstOrDefault(oNode => oNode?["name"]?.ToString() == "$PartnerFiscalStatus$");

                string vStatus = oStatus?["value"]?.ToString();

                if (!string.Equals(vStatus, "COMPLETED", StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception($"Fiscalize {vType} not completed ! Partner status: {vStatus ?? "UNKNOWN"}");
                }
            }
        }


        #endregion

    }
}
