
using System.Text.Json.Nodes;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class SettingsService
    {
        private readonly HttpClient _httpClient;
        private AppParamService _appParamService;
        private LogService _logService;
        private JsonObject? oSettings;
        private JsonObject? oTradingHours;

        public SettingsService(HttpClient httpClient, AppParamService appParamService, LogService logService)
        {
            _httpClient = httpClient;
            _appParamService = appParamService;
            _logService = logService;
        }

        public async Task DownloadSettingsAsync(int pPackageID, int pStoreID, int pDeviceID)
        {
            try
            {
                if (string.IsNullOrEmpty(_appParamService.vServerURL))
                {
                    JsonObject oAppInfo = await DownloadAppInfoAsync(_appParamService.vAppType, _appParamService.vAppVersion);
                    if (oAppInfo != null)
                    {
                        _appParamService.vAppID = oAppInfo["vID"]!.GetValue<int>();
                        _appParamService.vServerURL = oAppInfo["vServerURL"]!.ToString();
                        _appParamService.vBaseURL = oAppInfo["vBaseURL"]!.ToString();
                    }
                }

                string vURL = $"{_appParamService.vServerURL}Setting/Package/Device/Read?pPackageID={pPackageID}&pStoreID={pStoreID}&pDeviceID={pDeviceID}";
                string vStringResponse = await _httpClient.GetStringAsync(vURL);
                oSettings = JsonNode.Parse(vStringResponse)!.AsObject();
                _appParamService.vIsLoggingEnabled = oSettings["App.Log"]!.GetValue<bool>();
                _ = _logService.LogPostAsync(3, "DownloadSettingsAsync()", "Settings", $"RESPONSE: Download Settings, PKG:{pPackageID}, STR:{pStoreID}", "Settings have been downloaded successfully.", _appParamService.vBasketID);
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "DownloadSettingsAsync()", $"Settings", "ERROR: Download Settings, PKG:{pPackageID}, STR:{pStoreID}", ex, _appParamService.vBasketID);
                throw new Exception($"Failed to download settings : {ex.Message}");
            }
        }

        public JsonObject GetSettings()
        {
            return oSettings;
        }

        public async Task<JsonObject> DownloadAppInfoAsync(int pAppType, int pAppVersion)
        {
            try
            {
                string vURL = $"https://kloof.mobi/Kiosk.Plus.Server.Base/Base/Info/pAppType={pAppType}&pVersion={pAppVersion}";
                _ = _logService.LogPostAsync(3, "DownloadAppInfoAsync()", "App Info", "REQUEST: Download App Info", new { URL = vURL, Body = new { } }, _appParamService.vBasketID);
                string vStringResponse = await _httpClient.GetStringAsync(vURL);
                _ = _logService.LogPostAsync(3, "DownloadAppInfoAsync()", "App Info", "RESPONSE: Download App Info", vStringResponse, _appParamService.vBasketID);
                return JsonNode.Parse(vStringResponse)!.AsObject();
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "DownloadAppInfoAsync()", "App Info", "ERROR: Download App Info", ex, _appParamService.vBasketID);
                throw new Exception($"Failed to download app info : {ex.Message}");
            }
        }

        public async Task DownloadTradingHoursAsync(int pTradingHourID)
        {
            try
            {
                string vURL = $"{_appParamService.vServerURL}TradingHour/GetDetail?pClientID={_appParamService.vClientID}&pID={pTradingHourID}";
                _ = _logService.LogPostAsync(3, "DownloadAppInfoAsync()", "Trading Hours", "REQUEST: Download Trading Hours", new { URL = vURL, Body = new { } }, _appParamService.vBasketID);
                string vStringResponse = await _httpClient.GetStringAsync(vURL);
                _ = _logService.LogPostAsync(1, "DownloadTradingHoursAsync()", "Trading Hours", "RESPONSE: Download Trading Hours", vStringResponse, _appParamService.vBasketID);
                oTradingHours = JsonNode.Parse(vStringResponse)!.AsObject();
            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "DownloadTradingHoursAsync()", "Trading Hours", "ERROR: Download Trading Hours", ex, _appParamService.vBasketID);
                throw new Exception($"Failed to download trading hours : {ex.Message}");
            }
        }

        public JsonObject? GetTradingHours()
        {
            return oTradingHours;
        }

    }
}
