using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class PaymentFNBService
    {
        private readonly HttpClient _httpClient;
        private SettingsService _settingsService;
        private LogService _logService;
        private AppParamService _appParamService;
        private RelayService _relayService;

        public PaymentFNBService(HttpClient httpClient, SettingsService settingsService, LogService logService, AppParamService appParamService, RelayService relayService)
        {
            _httpClient = httpClient;
            _settingsService = settingsService;
            _logService = logService;
            _appParamService = appParamService;
            _relayService = relayService;
        }

        public async Task<string> PayFNB(double pAmount, string pReference)
        {
            try
            {
                JsonObject oSettings = _settingsService.GetSettings();

                StringBuilder oBody = new StringBuilder($@"<soapenv:Envelope xmlns:soapenv=""http://schemas.xmlsoap.org/soap/envelope/"" xmlns:v2=""http://v2.services.ms.fnb.co.za"">
                                    <soapenv:Header/>
                                    <soapenv:Body>
                                        <v2:transact>
                                            <sourceId>{oSettings["Payment.FNB.SourceID"]}</sourceId>
                                            <transactionId>{pReference}</transactionId>
                                            <transactionType>{oSettings["Payment.FNB.TransactionType"]}</transactionType>
                                            <amount>{(int)Math.Round(pAmount * 100)}</amount>
                                            <merchantOrderNumber>{oSettings["Payment.FNB.MerchantOrderNumber"]}</merchantOrderNumber>
                                            <merchantId>{oSettings["Payment.FNB.MerchantID"]}</merchantId>
                                            <terminalId>{oSettings["Payment.FNB.TerminalID"]}</terminalId>
                                            <deviceId>
                                                <uniqueId>{oSettings["Payment.FNB.DeviceID"]}</uniqueId>
                                            </deviceId>
                                            <entryMethod>Card</entryMethod>
                                        </v2:transact>
                                    </soapenv:Body>
                                </soapenv:Envelope>");
                string vURL = oSettings["Payment.FNB.BaseUrl"]!.ToString();

                var vXMLContent = new StringContent(oBody.ToString(), Encoding.UTF8, "application/xml");

                _ = _logService.LogPostAsync(3, "PayFNB()", "FNB Payment", "REQUEST: FNB Payment", new { URL = vURL, Body = oBody }, _appParamService.vBasketID);

                string vResponse = await _relayService.PostXmlAsync(vURL, oBody.ToString());
                _ = _logService.LogPostAsync(3, "PayFNB()", "FNB Payment", "REQUEST: FNB Payment", vResponse, _appParamService.vBasketID);

                var oXMLDoc = new XmlDocument();
                oXMLDoc.LoadXml(vResponse);
                var oStatus = oXMLDoc.GetElementsByTagName("status")?[0];
                if (oStatus == null || oStatus.InnerText != "Approved")
                {
                    throw new Exception($"Payment failed ! {oStatus?.InnerText}");
                }

                return vResponse; 

            }
            catch (Exception ex)
            {
                _ = _logService.LogPostAsync(3, "PayFNB()", "FNB Payment", "ERROR: FNB Payment", ex, _appParamService.vBasketID);
                throw;
            }
        }

    }
}
