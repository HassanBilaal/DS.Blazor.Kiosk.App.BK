using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class MenuService
    {
        private readonly HttpClient _httpClient;
        private readonly LogService _logService;
        private readonly AppParamService _appParamService;
        private JsonObject? oMenu;

        public MenuService(HttpClient pHttpClient, AppParamService appParamService, LogService logService)
        {
            _httpClient = pHttpClient;
            _appParamService = appParamService;
            _logService = logService;
        }

        public async Task DownloadMenuAsync(int pMenuID) //string pMenuID
        {
            try
            {
                string vURL = $"{_appParamService.vServerURL}Data/Read/{pMenuID}";

                _ = _logService.LogPostAsync(3, "DownloadMenuAsync()", "Menu", "REQUEST: Download Menu", new { URL = vURL, Body = new { } }, _appParamService.vBasketID);
                
                string JsonResponse = await _httpClient.GetStringAsync(vURL);
                oMenu = JsonNode.Parse(JsonResponse)!.AsObject();

                _ = _logService.LogPostAsync(3, "DownloadMenuAsync()", "Menu", "RESPONSE: Download Menu", "Menu has been downloaded successfully.", _appParamService.vBasketID);

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(1, "DownloadMenuAsync()", "Menu", "ERROR: Download Menu", ex, _appParamService.vBasketID);
                throw new Exception($"Failed to download menu : {ex.Message}");
            }
        }

        public JsonObject GetMenu()
        {
            return oMenu!;
        }
    }
}
