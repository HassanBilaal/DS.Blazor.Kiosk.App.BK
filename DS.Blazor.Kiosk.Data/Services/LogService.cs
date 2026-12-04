using Microsoft.JSInterop;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class LogService
    {
        private readonly HttpClient _httpClient;
        //private readonly SettingsService _settingsService;
        private readonly AppParamService _appParamService;
        private readonly IJSRuntime _jsRuntime;

        public LogService(HttpClient httpClient, AppParamService appParamService, IJSRuntime jsRuntime /*SettingsService settingsService,*/)
        {
            _httpClient = httpClient;
            //_settingsService = settingsService;
            _appParamService = appParamService;
            _jsRuntime = jsRuntime;
        }

        public async Task LogPostAsync(int pLogType, string pMethod, string pModule, string pMessage, object pDetail, int pOrderID)
        {
            try
            {
                // 1 = Error, 2 = Warning, 3 = Info

                if (_appParamService.vIsLoggingEnabled)
                {

                    string vLogDetail = pDetail switch
                    {
                        Exception ex => $"{ex.Message}\n\t{ex.StackTrace}",
                        string vValue => vValue,
                        _ => JsonSerializer.Serialize(pDetail)
                    };

                    var oLog = new
                    {
                        Source = _appParamService.vIsEmbeded ? "Application" : "Web",
                        LogType = pLogType,
                        Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                        Module = $"{pMethod} in {pModule}",
                        Message = pMessage,
                        Detail = vLogDetail,
                        ClientID = _appParamService.vClientID,
                        StoreID = _appParamService.vStoreID,
                        DeviceID = _appParamService.vDeviceID,
                        AppID = _appParamService.vAppID,
                        PackageID = _appParamService.vPackageID,
                        AppVersion = _appParamService.vAppVersion,
                        OrderID = pOrderID.ToString()
                    };

                    string vURL = $"{_appParamService.vServerURL}Log/PostLogging";

                    var oContent = new StringContent(JsonSerializer.Serialize(oLog), Encoding.UTF8, "application/json");
                    var oResponse = await _httpClient.PostAsync(vURL, oContent);
                    if (!oResponse.IsSuccessStatusCode)
                    {
                        var pError = await oResponse.Content.ReadAsStringAsync();
                        throw new Exception($"Logging Failed: {pError}");
                    }

/*                    if (_appParamService.vIsEmbeded)
                    {
                        var oAndroidLog = new
                        {
                            Url = vURL,
                            OrderID = pOrderID,
                            LogJson = oLog,
                            CallBackMethod = "Log_PostCallBack"
                        };
                        await _jsRuntime.InvokeVoidAsync("Device.AppSaveLog", JsonSerializer.Serialize(oAndroidLog));
                    }
                    else
                    {
                        var oContent = new StringContent(JsonSerializer.Serialize(oLog), Encoding.UTF8, "application/json");
                        var oResponse = await _httpClient.PostAsync(vURL, oContent);
                        if (!oResponse.IsSuccessStatusCode)
                        {
                            var pError = await oResponse.Content.ReadAsStringAsync();
                            throw new Exception($"Logging Failed: {pError}");
                        }
                    }*/

                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
        }
    }
}
