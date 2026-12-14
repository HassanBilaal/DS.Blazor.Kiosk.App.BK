using System.Text.Json;
using System.Text;
using DS.Blazor.Kiosk.Data.Utilities;
using System.Text.RegularExpressions;
using System.Text.Encodings.Web;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class RelayService
    {
        private readonly HttpClient _httpClient;
        private readonly AppParamService _appParamService;

        public RelayService(HttpClient httpClient, AppParamService appParamService)
        {
            _httpClient = httpClient;
            _appParamService = appParamService;
        }

        public async Task<string> PostJsonAsync(string pTargetUrl, object? pJsonBody, object[]? pHeaders = null)
        {
            try
            {
                var vRelayRequest = new
                {
                    URL = pTargetUrl,
                    Headers = pHeaders ?? new object[] { },
                    Body = pJsonBody
                };

                string vRequestJson = JsonSerializer.Serialize(vRelayRequest);
                var oContent = new StringContent(vRequestJson, Encoding.UTF8, "application/json");
                var Response = await _httpClient.PostAsync(_appParamService.vServerURL + "Relay/PostJson", oContent);

                if (!Response.IsSuccessStatusCode)
                {
                    string error = await Response.Content.ReadAsStringAsync();
                    throw new Exception($"Error : {error}");
                }

                return await Response.Content.ReadAsStringAsync();

            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<string> PostXmlAsync(string pTargetUrl, string pXmlBody, object[]? pHeaders = null)
        {
            try
            {
                var oRelayRequest = new
                {
                    URL = pTargetUrl,
                    Headers = pHeaders ?? new object[] {},
                    Body = pXmlBody //Regex.Replace(pXmlBody, @"\s+", " ").Replace("> <", "><").Trim()
                };

                string vRequestJson = JsonSerializer.Serialize(oRelayRequest, new JsonSerializerOptions
                {
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });

                var oContent = new StringContent(vRequestJson, Encoding.UTF8, "application/json");

                // Send the request
                var oResponse = await _httpClient.PostAsync(_appParamService.vServerURL + "Relay/PostXml", oContent);

                if (!oResponse.IsSuccessStatusCode)
                {
                    string pError = await oResponse.Content.ReadAsStringAsync();
                    throw new Exception($"Error : {pError}");
                }

                string vContent =  await oResponse.Content.ReadAsStringAsync();

                if (Utility.GetResponseType(vContent) != "XML")
                {
                    if (Utility.GetResponseType(vContent) == "HTML")
                    {
                        throw new Exception(Utility.GetHtmlBodyText(vContent));
                    }
                    else
                    {
                        throw new Exception("Unknown Error !");
                    }
                }

                return vContent;

            }
            catch (Exception)
            {
                throw;
            }
        }

    }
}
