using Microsoft.AspNetCore.Components;
using System.Text.Json.Nodes;

namespace DS.Blazor.Kiosk.Data.Services
{
    public class AppParamService
    {
        public int vClientID { get; set; } = 0;
        public int vStoreID { get; set; } = 7 ;/*48*/
        public int vDeviceID { get; set; } = 6; /*26*/
        public int vAppID { get; set; } = 0;
        public int vPackageID { get; set; } = 60; /*55*/
        public int vAppType { get; set; } = 2;
        public int vAppVersion { get; set; } = 1040;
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

                if (int.TryParse(vQueryParams["vClientID"], out int ClientID))
                    vClientID = ClientID;

                if (int.TryParse(vQueryParams["vStoreID"], out int StoreID))
                    vStoreID = StoreID;

                if (int.TryParse(vQueryParams["vDeviceID"], out int DeviceID))
                    vDeviceID = DeviceID;

                if (int.TryParse(vQueryParams["vPackageID"], out int PackageID))
                    vPackageID = PackageID;

                if (int.TryParse(vQueryParams["vAppID"], out int AppID))
                    vAppID = AppID;

                if (bool.TryParse(vQueryParams["vIsEmbeded"], out bool IsEmbeded))
                    vIsEmbeded = IsEmbeded;

                if (int.TryParse(vQueryParams["vBasketID"], out int BasketID))
                    vBasketID = BasketID;

                if (int.TryParse(vQueryParams["vOrderType"], out int OrderType))
                    vOrderType = OrderType;
            } 
            catch (Exception) {
                throw;
            }
        }

    }
}
