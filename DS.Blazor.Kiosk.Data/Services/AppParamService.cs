using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class AppParamService
    {
        public int vClientID { get; set; } = 0;
        public int vStoreID { get; set; } = 0 ;
        public int vDeviceID { get; set; } = 0;
        public int vAppID { get; set; } = 0;
        public int vPackageID { get; set; } = 0; 
        public int vAppType { get; set; } = 2;
        public int vAppVersion { get; set; } = 0;
        public int vAndroidVersion { get; set; } = 0;
        public int vBasketID { get; set; } = 0;
        public int vOrderType { get; set; } = 0;
        public bool vIsEmbeded { get; set; } = false;
        public string vServerURL { get; set; } = "";
        public string vBaseURL { get; set; } = "";
        public int vPaidThrough { get; set; } = 0;
        public string vPaymentResponse { get; set; } = "";
        public string vPaymentReference { get; set; } = "";

        public bool vIsFiscalInvoiceGenerated = false;

        //public string vFiscalBillNo { get; set; } = "";
        //public string vFiscalQRCode { get; set; } = "";

        //public string vFiscalizationSTDResponse { get; set; } = "";
        //public string vFiscalizationCRNResponse { get; set; } = "";
        public int vPOSOrderID { get; set; } = 0;
        public bool vIsLoggingEnabled { get; set; } = false;
        public int vLastAddedItemID { get; set; } = 0;

        public void UpdateFromQueryParameters(NavigationManager navigationManager)
        {
            try {
                var vURI = new Uri(navigationManager.Uri);
                var vQueryParams = System.Web.HttpUtility.ParseQueryString(vURI.Query);
                if (int.TryParse(vQueryParams["vClientID"], out int ClientID)) vClientID = ClientID;
                if (int.TryParse(vQueryParams["vStoreID"], out int StoreID)) vStoreID = StoreID;
                if (int.TryParse(vQueryParams["vDeviceID"], out int DeviceID)) vDeviceID = DeviceID;
                if (int.TryParse(vQueryParams["vPackageID"], out int PackageID)) vPackageID = PackageID;
                if (int.TryParse(vQueryParams["vAppID"], out int AppID)) vAppID = AppID;
                if (bool.TryParse(vQueryParams["vIsEmbeded"], out bool IsEmbeded)) vIsEmbeded = IsEmbeded;
                if (int.TryParse(vQueryParams["vBasketID"], out int BasketID)) vBasketID = BasketID;
                if (int.TryParse(vQueryParams["vOrderType"], out int OrderType)) vOrderType = OrderType;
            } 
            catch (Exception) {
                throw;
            }
        }

        // cache
        //private const string vStorageKey = "AppParams";

        //private class StoredParams
        //{
        //    public int ClientID { get; set; }
        //    public int StoreID { get; set; }
        //    public int DeviceID { get; set; }
        //    public int AppID { get; set; }
        //    public int PackageID { get; set; }
        //    public bool IsEmbeded { get; set; }
        //}

        //public async Task RestoreAsync(IJSRuntime pJSRuntime)
        //{
        //    try
        //    {
        //        string? vJson = await pJSRuntime.InvokeAsync<string?>("localStorage.getItem", vStorageKey);
        //        if (string.IsNullOrEmpty(vJson)) return;

        //        StoredParams? oStored = JsonSerializer.Deserialize<StoredParams>(vJson);
        //        if (oStored == null) return;

        //        vClientID = oStored.ClientID;
        //        vStoreID = oStored.StoreID;
        //        vDeviceID = oStored.DeviceID;
        //        vAppID = oStored.AppID;
        //        vPackageID = oStored.PackageID;
        //        vIsEmbeded = oStored.IsEmbeded;
        //    }
        //    catch (Exception) {
            
        //    }
        //}

        //public async Task SaveAsync(IJSRuntime pJSRuntime)
        //{
        //    try
        //    {
        //        var oToStore = new StoredParams
        //        {
        //            ClientID = vClientID,
        //            StoreID = vStoreID,
        //            DeviceID = vDeviceID,
        //            AppID = vAppID,
        //            PackageID = vPackageID,
        //            IsEmbeded = vIsEmbeded
        //        };
        //        await pJSRuntime.InvokeVoidAsync("localStorage.setItem", vStorageKey, JsonSerializer.Serialize(oToStore));
        //    }
        //    catch (Exception) { }
        //}


    }
}
