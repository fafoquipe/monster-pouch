using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace MonsterPouch.Gameplay.Profiles
{
    // Adapter contract only. No implementation below can write a wallet or grant Saturnkens.
    public enum ShopPlatformPurchaseState { Pending, Purchased, Canceled, Failed }
    public enum ShopEntitlementState { Unavailable, Pending, Verifying, Granted, Canceled, Failed, Refunded, ReceiptMismatch }
    [Serializable] public sealed class ShopSaturnProduct
    {
        public string ProductId;
        public int Saturnkens;
        // Console authoring reference only. Charge/display the localized Google Play price.
        public string BasePriceUsd;
        // Beta economy design target only; never a charge or a displayed store price.
        public string ReferencePriceBob;
    }
    [Serializable] public sealed class ShopSaturnProductCatalogue
    {
        public ShopSaturnProduct[] Products;
        public void Validate()
        {
            if(Products==null||Products.Length==0||Products.Any(p=>p==null||p.Saturnkens<1||
                p.ProductId!="moe.saturn."+p.Saturnkens.ToString(System.Globalization.CultureInfo.InvariantCulture))||
                Products.Select(p=>p.ProductId).Distinct(StringComparer.Ordinal).Count()!=Products.Length)
                throw new ArgumentException("Invalid Saturnkens platform products.");
        }
    }
    public sealed class ShopLocalizedProduct
    {
        public string ProductId, LocalizedPrice, CurrencyCode;
        public bool Purchasable;
    }
    public sealed class ShopPlatformPurchase
    {
        public string ProductId, PackageName, PurchaseToken;
        public ShopPlatformPurchaseState State;
    }
    public sealed class ShopServerVerification
    {
        public string AccountId, ProductId, PackageName, PurchaseTokenSha256, EntitlementId;
        public ShopEntitlementState State;
    }
    public interface IShopPlatformBilling
    {
        bool Available {get;}
        Task<ShopLocalizedProduct[]> LoadProductsAsync(string[] productIds);
        Task<ShopPlatformPurchase> PurchaseAsync(string productId);
        Task<ShopPlatformPurchase[]> QueryUnconsumedPurchasesAsync();
        // Called only after the server's durable, idempotent entitlement transaction.
        Task CompleteGrantedPurchaseAsync(ShopPlatformPurchase purchase);
    }
    public interface IShopReceiptAuthority
    {
        bool Available {get;}
        Task<ShopServerVerification> VerifyAndGrantAsync(string authenticatedAccountId,ShopPlatformPurchase purchase);
        // Includes consumed history, pending transactions and voided/refunded entitlements.
        Task<ShopServerVerification[]> ReconcileAccountAsync(string authenticatedAccountId);
    }
    public sealed class ShopPaymentCoordinator
    {
        readonly IShopPlatformBilling platform;
        readonly IShopReceiptAuthority authority;
        readonly string accountId,packageName;
        readonly HashSet<string> productIds,processing=new HashSet<string>(StringComparer.Ordinal);
        public bool Available=>platform!=null&&authority!=null&&platform.Available&&authority.Available&&
            !string.IsNullOrWhiteSpace(accountId)&&!string.IsNullOrWhiteSpace(packageName);
        public ShopPaymentCoordinator(IShopPlatformBilling platform,IShopReceiptAuthority authority,string accountId,
            string packageName,IEnumerable<ShopSaturnProduct> products)
        {
            this.platform=platform;this.authority=authority;this.accountId=accountId;this.packageName=packageName;
            productIds=new HashSet<string>((products??Array.Empty<ShopSaturnProduct>()).Where(p=>p!=null&&p.Saturnkens>0).Select(p=>p.ProductId),StringComparer.Ordinal);
        }
        readonly struct PurchaseSnapshot
        {
            internal readonly string ProductId,PackageName,PurchaseToken;
            internal readonly ShopPlatformPurchaseState State;
            internal PurchaseSnapshot(ShopPlatformPurchase purchase)
            {ProductId=purchase.ProductId;PackageName=purchase.PackageName;PurchaseToken=purchase.PurchaseToken;State=purchase.State;}
            internal ShopPlatformPurchase Copy()=>new ShopPlatformPurchase{ProductId=ProductId,PackageName=PackageName,PurchaseToken=PurchaseToken,State=State};
        }
        public async Task<ShopEntitlementState> ProcessAsync(ShopPlatformPurchase purchase)
        {
            if(!Available)return ShopEntitlementState.Unavailable;
            if(purchase==null)return ShopEntitlementState.Failed;
            var snapshot=new PurchaseSnapshot(purchase);
            string token=snapshot.PurchaseToken;
            if(!productIds.Contains(snapshot.ProductId)||snapshot.PackageName!=packageName)return ShopEntitlementState.ReceiptMismatch;
            if(snapshot.State==ShopPlatformPurchaseState.Canceled)return ShopEntitlementState.Canceled;
            if(snapshot.State==ShopPlatformPurchaseState.Failed)return ShopEntitlementState.Failed;
            if(snapshot.State==ShopPlatformPurchaseState.Pending)return ShopEntitlementState.Pending;
            if(snapshot.State!=ShopPlatformPurchaseState.Purchased||string.IsNullOrWhiteSpace(token))return ShopEntitlementState.ReceiptMismatch;
            lock(processing){if(!processing.Add(token))return ShopEntitlementState.Verifying;}
            try
            {
                // Always ask the server on retry. A cached local success cannot conceal a refund.
                var verified=await authority.VerifyAndGrantAsync(accountId,snapshot.Copy());
                if(!Matches(verified,snapshot))return ShopEntitlementState.ReceiptMismatch;
                if(verified.State==ShopEntitlementState.Granted)
                {
                    if(string.IsNullOrWhiteSpace(verified.EntitlementId))return ShopEntitlementState.ReceiptMismatch;
                    await platform.CompleteGrantedPurchaseAsync(snapshot.Copy());
                }
                return verified.State;
            }
            catch(Exception){return ShopEntitlementState.Failed;}
            finally{lock(processing){processing.Remove(token);}}
        }
        public async Task<ShopEntitlementState[]> RestoreAsync()
        {
            if(!Available)return new[]{ShopEntitlementState.Unavailable};
            try
            {
                var pending=await platform.QueryUnconsumedPurchasesAsync();
                var results=new List<ShopEntitlementState>();
                foreach(var purchase in pending??Array.Empty<ShopPlatformPurchase>())results.Add(await ProcessAsync(purchase));
                var history=await authority.ReconcileAccountAsync(accountId);
                foreach(var row in history??Array.Empty<ShopServerVerification>())
                    results.Add(row!=null&&row.AccountId==accountId&&row.PackageName==packageName&&productIds.Contains(row.ProductId)&&
                        !string.IsNullOrWhiteSpace(row.EntitlementId)?row.State:ShopEntitlementState.ReceiptMismatch);
                return results.ToArray();
            }
            catch(Exception){return new[]{ShopEntitlementState.Failed};}
        }
        bool Matches(ShopServerVerification result,PurchaseSnapshot purchase)=>result!=null&&result.AccountId==accountId&&
            result.ProductId==purchase.ProductId&&result.PackageName==packageName&&result.PurchaseTokenSha256==TokenHash(purchase.PurchaseToken);
        public static string TokenHash(string token)
        {using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(token))).Replace("-","");}
    }
}
