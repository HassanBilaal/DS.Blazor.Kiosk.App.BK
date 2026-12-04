using System;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DS.Blazor.Kiosk.Data.Utilities;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class PaymentMIPSService
    {

        private readonly HttpClient _httpClient;
        private SettingsService _settingsService;
        private RelayService _relayService;
        private LogService _logService;
        private AppParamService _appParamService;   

        public PaymentMIPSService(HttpClient httpClient, SettingsService settingsService, RelayService relayService, LogService logService, AppParamService appParamService)
        {
            _httpClient = httpClient;
            _settingsService = settingsService;
            _relayService = relayService;
            _logService = logService;
            _appParamService = appParamService;
        }

        public async Task PayMIPS(int pPaymentMethod)
        {
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();
                string vURL = $"{_appParamService.vServerURL}Mips/SendRequest?vOrderID={_appParamService.vBasketID}&pPaymentMethod={pPaymentMethod}";

                var oBody = new{};

                _ = _logService.LogPostAsync(3, "PayMIPS()", "MIPS Payment", "REQUEST: MIPS Payment", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);
                string vResponse = await _relayService.PostJsonAsync(vURL, oBody);
                _ = _logService.LogPostAsync(3, "PayMIPS()", "MIPS Payment", "RESPONSE: MIPS Payment", vResponse, _appParamService.vBasketID);

                JsonObject? oResponse = JsonNode.Parse(vResponse)?.AsObject();

                if (oResponse == null || oResponse["result"]?.ToString() != "success")
                {
                    throw new Exception("Payment failed! Something went wrong while sending payment request");
                }

                bool vIsCompleted = false;
                int vRequestTimeoutSeconds = oSettings["Payment.RequestTimeOut"]!.GetValue<int>(); 
                DateTime vStartTime = DateTime.UtcNow;

                while (!vIsCompleted)
                {
                    if ((DateTime.UtcNow - vStartTime).TotalSeconds > vRequestTimeoutSeconds)
                    {
                        throw new TimeoutException("Payment failed! Payment status check timed out.");
                    }

                    string statusResponse = await GetMIPSPaymentStatus(_appParamService.vBasketID);
                    JsonObject? statusJson = JsonNode.Parse(statusResponse)?.AsObject();

                    if (statusJson == null)
                    {
                        throw new Exception("Failed to parse payment status response");
                    }

                    int vStatus = statusJson["vStatus"]?.GetValue<int>() ?? 0;
                    bool vErrorOccured = statusJson["vErrorOccured"]?.GetValue<bool>() ?? false;
                    string vErrorMessage = statusJson["vErrorMessage"]?.ToString() ?? "Unknown error";

                    if (vStatus == 3) 
                    {
                        if (vErrorOccured)
                        {
                            throw new Exception($"Payment failed with error: {vErrorMessage}");
                        }

                        vIsCompleted = true;
                    }
                    else
                    {
                        await Task.Delay(5000);
                    }
                }

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "PayMIPS()", "MIPS Payment", "ERROR: MIPS Payment", ex, _appParamService.vBasketID);
                throw;
            }
        }

        private async Task<string> GetMIPSPaymentStatus(int pOrderID)
        {
            string vURL = $"{_appParamService.vServerURL}Mips/RequestStatus?vOrderID={pOrderID}";
            _ = _logService.LogPostAsync(3, "GetMIPSPaymentStatus()", "MIPS Payment Status", "REQUEST: Get MIPS Payment Status", new { URL = vURL, Body = new { } }, _appParamService.vBasketID);
            string vResponse = await _httpClient.GetStringAsync(vURL);
            _ = _logService.LogPostAsync(3, "GetMIPSPaymentStatus()", "MIPS Payment Status", "RESPONSE: Get MIPS Payment Status", vResponse, _appParamService.vBasketID);
            return vResponse;
        }

    }
}
