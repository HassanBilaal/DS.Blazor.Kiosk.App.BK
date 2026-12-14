using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class PaymentNEDService
    {
        private readonly HttpClient _httpClient;
        private SettingsService _settingsService;
        private LogService _logService;
        private AppParamService _appParamService;
        private RelayService _relayService;

        public PaymentNEDService(HttpClient httpClient, SettingsService settingsService, LogService logService, AppParamService appParamService, RelayService relayService)
        {
            _httpClient = httpClient;
            _settingsService = settingsService;
            _logService = logService;
            _appParamService = appParamService;
            _relayService = relayService;
        }

        public async Task<string> PayNED(double pAmount, string pReference)
        {
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();

                var oBody = new
                {
                    Amount = (int)Math.Round(pAmount * 100),
                    Command = "Debit",
                    DeviceSerialNumber = oSettings["Payment.NED.DeviceSerialNumber"],
                    MerchantReference = pReference
                };

                string vURL = $"{oSettings["Payment.NED.BaseUrl"]}transaction/transact";
                _ = _logService.LogPostAsync(3, "PayNED()", "NED Payment", "REQUEST: NED Payment", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

                string vResponse = await _relayService.PostJsonAsync(vURL, oBody);

                _ = _logService.LogPostAsync(3, "PayNED()", "NED Payment", "RESPONSE: NED Payment", vResponse, _appParamService.vBasketID);

                JsonObject oResponse = JsonNode.Parse(vResponse)!.AsObject();
                if (oResponse?["Result"] is JsonObject oResult)
                {
                    if (int.TryParse(oResult["Code"]?.ToString(), out int code) && code != 0)
                    {
                        string description = oResult["Description"]?.ToString() ?? "Unknown error";
                        throw new Exception($"Payment failed ! Code: {code} Message: {description}");
                    }
                }

                return vResponse;

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "PayNED()", "NED Payment", "ERROR: NED Payment", ex, _appParamService.vBasketID);
                throw;
            }
        }

    }
}
