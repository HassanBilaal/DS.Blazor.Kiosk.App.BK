using System;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DS.Blazor.Kiosk.Data.Utilities;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class PaymentTJService
    {

        private readonly HttpClient _httpClient;
        private SettingsService _settingsService;
        private RelayService _relayService;
        private LogService _logService;
        private AppParamService _appParamService;   

        public PaymentTJService(HttpClient httpClient, SettingsService settingsService, RelayService relayService, LogService logService, AppParamService appParamService)
        {
            _httpClient = httpClient;
            _settingsService = settingsService;
            _relayService = relayService;
            _logService = logService;
            _appParamService = appParamService;
        }
        public async Task<string> PayTJAtPOS(double pAmount, string pReference)
        {
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();
                string vURL = $"{oSettings["Payment.TJ.JunctionAtPOS.BaseUrl"]}card";
                var oBody = new
                {
                    reference = pReference,
                    chain = oSettings["Payment.TJ.JunctionAtPOS.Chain"],
                    amount = (int)Math.Round(pAmount * 100),
                    store = oSettings["Payment.TJ.JunctionAtPOS.Store"],
                    pos = oSettings["Payment.TJ.JunctionAtPOS.POS"],
                    tran = "PURCHASE"
                };

                _ = _logService.LogPostAsync(3, "PayTJAtPOS()", "Transaction Junction @ POS", "REQUEST: TJ @ POS Payment", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, oBody);
                _ = _logService.LogPostAsync(3, "PayTJAtPOS()", "Transaction Junction @ POS", "RESPONSE: TJ @ POS Payment", vResponse, _appParamService.vBasketID);

                JsonObject? oResponse = JsonNode.Parse(vResponse)!.AsObject();
                if (oResponse["response_code"]!.ToString() != "0)" && oResponse["response_text"]!.ToString() != "Approved")
                {
                    if (oResponse["response_code"]!.ToString() == "81" && oSettings["Payment.TJ.JunctionAtPOS.EnableReversal"]!.GetValue<bool>())
                    {
                        string vRevelsalResponse = await ReversePaymentTJAtPOS(pReference, Utility.GenerateGuid());
                        JsonObject oTJRevelsalResponse = JsonNode.Parse(vRevelsalResponse)!.AsObject();
                        if (oTJRevelsalResponse["response_code"]!.ToString() != "00" && oTJRevelsalResponse["response_text"]!.ToString() != "Approved")
                        {
                            _ = _logService.LogPostAsync(1, "ReversePaymentTJAtPOS()", "Transaction Junction @ POS", "ERROR: TJ @ POS Reverse Payment", oTJRevelsalResponse, _appParamService.vBasketID);
                        }
                    }
                    throw new Exception($"Payment failed  ! Code : {oResponse["response_code"]}, Message : {oResponse["response_text"]}");
                }

                return vResponse;

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "PayTJAtPOS()", "Transaction Junction @ POS", "ERROR: TJ @ POS Payment", ex, _appParamService.vBasketID);
                throw;
            }
        }
        public async Task<string> ReversePaymentTJAtPOS(string pTransactionReference, string pReference)
        {
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();

                string vURL = $"{oSettings["Payment.TJ.JunctionAtPOS.BaseUrl"]}reverse";

                var oBody = new
                {
                    reference = pReference,
                    original_reference = pTransactionReference
                };

                _ = _logService.LogPostAsync(3, "ReversePaymentTJAtPOS()", "Transaction Junction @ POS", "REQUEST: TJ @ POS Reverse Payment", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, oBody);
                _ = _logService.LogPostAsync(3, "ReversePaymentTJAtPOS()", "Transaction Junction @ POS", "RESPONSE: TJ @ POS Reverse Payment", vResponse, _appParamService.vBasketID);
                return vResponse;

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "ReversePaymentTJAtPOS()", "Transaction Junction @ POS", "ERROR: TJ @ POS Reverse Payment", ex, _appParamService.vBasketID);
                throw;
            }
        }

    }
}
