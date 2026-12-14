
using Scriban;
using Scriban.Runtime;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class PrintService
    {
        #region Declaration
        private readonly HttpClient _httpClient;
        private AppParamService _appParamService;
        #endregion

        public PrintService(HttpClient httpClient, AppParamService appParamService)
        {
            _httpClient = httpClient;
            _appParamService = appParamService;
        }

        public async Task<string> GetOrderReceiptText(JsonObject pSettings, JsonObject pBasket, int pOrderID)
        {
            try
            {
                JsonObject? oPaymentResponse = null;
                DateTime oDateTime = DateTime.Now;

                if (!string.IsNullOrWhiteSpace(_appParamService.vPaymentResponse))
                {
                    if (_appParamService.vPaidThrough == 2)
                    {
                        oPaymentResponse = JsonNode.Parse(ConvertXMLToJSON(_appParamService.vPaymentResponse.ToString()))?.AsObject();
                    }
                    else
                    {
                        oPaymentResponse = JsonNode.Parse(_appParamService.vPaymentResponse)?.AsObject();
                    }
                }

                var oPrintData = new ScriptObject
                {
                    ["oSettings"] = pSettings,
                    ["oBasket"] = pBasket,
                    ["oDateTime"] = new ScriptObject
                    {
                        ["CurrentDate"] = oDateTime.ToString("dd-MM-yyyy"),
                        ["CurrentTime"] = oDateTime.ToString("HH:mm:ss")
                    },
                    ["oPayment"] = new ScriptObject
                    {
                        ["PaidThrough"] = _appParamService.vPaidThrough,
                        ["Response"] = oPaymentResponse,
                    },
                    ["vOrderID"] = pOrderID
                };

                //Console.Write(pBasket["FiscalizationResponse"]["Base64ToImage"]);

                //if (_appParamService.vIsFiscalInvoiceGenerated)
                //{
                //    oPrintData["oFiscalisation"] = new ScriptObject
                //    {
                //        ["QRSource"] = "data:image/png;base64," + pBasket["FiscalizationResponse"]["Base64ToImage"],
                //    };
                //}

                var oContext = new TemplateContext();
                oContext.PushGlobal(oPrintData);

                ScriptObject oScriptObject = new ScriptObject();
                oScriptObject.Import(typeof(HelperFunctions));
                oContext.PushGlobal(oScriptObject);

                string vTemplateID = pSettings["App.Print.OrderReceiptTemplateID"]!.ToString();

                string vTemplate = await GetTemplate(vTemplateID, 0);
                var oParsedTemplate = Template.Parse(vTemplate);

                return ParseTemplateToJsonString(oParsedTemplate.Render(oContext));

            }
            catch (Exception ex)
            {
                throw new Exception("Error While Generating Order Receipt: ", ex);
            }
        }

        public async Task<string> GetPrintProofOfPaymentText(JsonObject pSettings, JsonObject pBasket, int pOrderId)
        {
            try
            {
                string vOrderReceiptJSON = await GetOrderReceiptText(pSettings, pBasket, pOrderId);
                var oPrintData = new ScriptObject
                {
                    ["oSettings"] = pSettings,
                    ["oBasket"] = pBasket
                };

                var oTemplateContext = new TemplateContext();
                oTemplateContext.PushGlobal(oPrintData);

                ScriptObject oScriptObject = new ScriptObject();
                oScriptObject.Import(typeof(HelperFunctions));
                oTemplateContext.PushGlobal(oScriptObject);

                string vTemplateText = await GetTemplate(pSettings["App.Print.PaymentProofReceiptTemplateID"]!.ToString(), 1);
                var oParsedTemplate = Template.Parse(vTemplateText);

                string vProofOfPaymentJSON = ParseTemplateToJsonString(oParsedTemplate.Render(oTemplateContext));

                JsonObject? oProofOfPaymentJsonObject = JsonSerializer.Deserialize<JsonObject>(vProofOfPaymentJSON);
                JsonObject? oOrderReceiptJsonObject = JsonSerializer.Deserialize<JsonObject>(vOrderReceiptJSON);

                JsonArray oProofOfPaymentArray = oProofOfPaymentJsonObject?["List"]?.AsArray() ?? new JsonArray();
                JsonArray oOrderReceiptArray = oOrderReceiptJsonObject?["List"]?.AsArray() ?? new JsonArray();

                foreach (var oItem in oOrderReceiptArray)
                {
                    oProofOfPaymentArray.Add(oItem.Deserialize<JsonNode>());
                }

                return oProofOfPaymentJsonObject!.ToJsonString();


            }
            catch (Exception ex)
            {
                throw new Exception("Error generating Print Proof of Payment: ", ex);
            }
        }

        public async Task<string> GetTemplate(string pTemplateID, int pTemplateType)
        {
            try
            {
                string vTemplateName = pTemplateType == 0 ? "OrderReceipt" : "PaymentProof";
                string vFileURL = $"PrintTemplates/{vTemplateName}/{pTemplateID}.txt";
                return await _httpClient.GetStringAsync(vFileURL);
            }
            catch (HttpRequestException)
            {
                throw new FileNotFoundException($"Template file with TemplateID:{pTemplateID} and TemplateType:{pTemplateType} was not found !");
            }
        }

        private string ConvertXMLToJSON(string pXMLResponse)
        {
            var oParsedData = new Dictionary<string, string>();
            XmlDocument oXMLDoc = new XmlDocument();
            oXMLDoc.LoadXml(pXMLResponse);

            foreach (XmlNode oNode in oXMLDoc.DocumentElement!.ChildNodes)
            {
                oParsedData[oNode.Name] = oNode.InnerText;
            }

            string vJSONString = JsonSerializer.Serialize(oParsedData);

            return vJSONString; 
        }

        public string ParseTemplateToJsonString(string input)
        {
            // Regex to match <img src="..." data-alignment="..." />
            var imgPattern = new Regex("<img\\s+src=\"([^\"]+)\"\\s+data-alignment=\"([^\"]+)\"\\s*/>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

            var parts = new JsonArray();
            int lastIndex = 0;

            foreach (Match match in imgPattern.Matches(input))
            {
                // Add text before the image tag
                if (lastIndex < match.Index)
                {
                    string text = input.Substring(lastIndex, match.Index - lastIndex);
                    parts.Add(new JsonObject
                    {
                        ["Type"] = "Text",
                        ["Data"] = text,
                        ["Alignment"] = "Center",
                        ["Extra"] = ""
                    });
                }

                // Add image object
                string src = match.Groups[1].Value;
                string alignment = match.Groups[2].Value;

                string type = src.StartsWith("data:image", StringComparison.OrdinalIgnoreCase) ? "Base64" : "Image";
                string data = type == "Image" ? _appParamService.vBaseURL + src : src;

                parts.Add(new JsonObject
                {
                    ["Type"] = type,
                    ["Data"] = data,
                    ["Alignment"] = alignment,
                    ["Extra"] = ""
                });

                lastIndex = match.Index + match.Length;
            }

            // Add remaining text after the last image tag
            if (lastIndex < input.Length)
            {
                string remainingText = input.Substring(lastIndex);
                parts.Add(new JsonObject
                {
                    ["Type"] = "Text",
                    ["Data"] = remainingText,
                    ["Alignment"] = "Center",
                    ["Extra"] = ""
                });
            }

            // Wrap in root object
            var root = new JsonObject
            {
                ["List"] = parts
            };

            return root.ToString();
        }

        //public string ParseTemplateToJSONString(string pString)
        //{
        //    var vImgPattern = new Regex("<img\\s+src=\"([^\"]+)\"\\s+data-alignment=\"([^\"]+)\"\\s*/>", RegexOptions.Compiled);
        //    var oParts = new JsonArray();
        //    int vLastIndex = 0;

        //    foreach (Match vMatch in vImgPattern.Matches(pString))
        //    {
        //        // Add text before the current image tag
        //        if (vLastIndex < vMatch.Index)
        //        {
        //            oParts.Add(new JsonObject
        //            {
        //                ["Type"] = "Text",
        //                ["Data"] = pString.Substring(vLastIndex, vMatch.Index - vLastIndex),
        //                ["Alignment"] = "Center",
        //                ["Extra"] = ""
        //            });
        //        }

        //        // Add image tag
        //        string vSrc = vMatch.Groups[1].Value;
        //        string vType = vSrc.StartsWith("data:image", StringComparison.OrdinalIgnoreCase) ? "Base64" : "Image";

        //        oParts.Add(new JsonObject
        //        {
        //            ["Type"] = vType,
        //            ["Data"] = vType == "Image" ? _appParamService.vBaseURL + vSrc : vSrc,
        //            ["Alignment"] = vMatch.Groups[2].Value,
        //            ["Extra"] = ""
        //        });

        //        //oParts.Add(new JsonObject
        //        //{
        //        //    ["Type"] = "Image",
        //        //    ["Data"] = _appParamService.vBaseURL+ vMatch.Groups[1].Value,
        //        //    ["Alignment"] = vMatch.Groups[2].Value,
        //        //    ["Extra"] = ""
        //        //});

        //        vLastIndex = vMatch.Index + vMatch.Length;
        //    }

        //    // Add remaining text after the last image tag
        //    if (vLastIndex < pString.Length)
        //    {
        //        oParts.Add(new JsonObject
        //        {
        //            ["Type"] = "Text",
        //            ["Data"] = pString.Substring(vLastIndex),
        //            ["Alignment"] = "Center",
        //            ["Extra"] = ""
        //        });
        //    }

        //    JsonObject oJSON = new JsonObject { ["List"] = oParts };
        //    return oJSON.ToString();
        //}

    }
}

public static class HelperFunctions
{
    public static string BreakString(string pContent, int pAlign = 0, int pLimit = 48, bool pEndPadding = false)
    {
        if (string.IsNullOrWhiteSpace(pContent))
            return string.Empty;

        pContent = pContent.Trim('\r', '\n');
        var lines = pContent.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None).ToList();

        for (int i = 0; i < lines.Count; i++)
        {
            // Wrap line if it exceeds limit
            while (lines[i].Length > pLimit)
            {
                lines.Insert(i + 1, lines[i].Substring(pLimit));
                lines[i] = lines[i].Substring(0, pLimit);
                i++;
            }

            // Apply alignment/indent for wrapped lines
            if (pAlign > 0 && i > 0)
            {
                string indent = new string(' ', pAlign - 1);
                string rest = lines[i];
                var wrappedParts = new List<string>();
                bool firstWrap = true;

                while (rest.Length > pLimit - indent.Length)
                {
                    string part = rest.Substring(0, pLimit - indent.Length);
                    wrappedParts.Add(firstWrap ? indent + part : part);
                    rest = rest.Substring(pLimit - indent.Length);
                    firstWrap = false;
                }
                wrappedParts.Add(firstWrap ? indent + rest : rest);

                lines[i] = wrappedParts[0];
                if (wrappedParts.Count > 1)
                    lines.InsertRange(i + 1, wrappedParts.Skip(1));
            }

            // End padding
            if (pEndPadding)
                lines[i] = lines[i].PadRight(pLimit);

            // Center last line if align = -1
            if (pAlign == -1 && i == lines.Count - 1)
                lines[i] = lines[i].PadLeft((pLimit + lines[i].Length) / 2);
        }

        return string.Join("\r\n", lines);
    }

    public static string PadString(string str, int len)
    {
        return str.Length > len ? str.Substring(0, len - 3) + "..." : str.PadRight(len);
    }

    //public static string BreakString(string pContent, int pAlign = -1, int pLimit = 48, bool pEndPadding = false )
    //{
    //    pContent = pContent.Trim();
    //    string vBrokenString = "";
    //    int vCount = 0;

    //    for (int i = 0; i < pContent.Length; i++)
    //    {
    //        if (vCount >= pLimit)
    //        {
    //            if (pAlign > 0)
    //            {
    //                vBrokenString += '\n' + new string(' ', pAlign - 1);
    //                vCount = pAlign;
    //            }
    //            else if (pAlign == -1)
    //            {
    //                vBrokenString += '\n';
    //                vCount = 0;
    //            }
    //            else
    //            {
    //                vBrokenString += '\n';
    //                vCount = 0;
    //            }
    //        }
    //        vBrokenString += pContent[i];
    //        vCount++;
    //    }

    //    // Center align if align == -1
    //    if (pAlign == -1)
    //    {
    //        var vLines = vBrokenString.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
    //        vLines[vLines.Length - 1] = new string(' ', Math.Max((pLimit - vLines[vLines.Length - 1].Length) / 2, 0)) + vLines[vLines.Length - 1];
    //        vBrokenString = string.Join("\r\n", vLines);
    //    }


    //    return vBrokenString;
    //}

}
