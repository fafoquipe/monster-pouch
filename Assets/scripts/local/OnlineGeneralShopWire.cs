using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed class OnlineGeneralShopFault : InvalidOperationException
    {
        public string Code { get; }
        public int Status { get; }
        internal bool Definitive { get; }
        internal OnlineGeneralShopFault(string code, int status = 0, bool definitive = false) : base(code)
        { Code = code; Status = status; Definitive = definitive; }
    }

    // Display snapshots are defensive copies. Neither snapshot can authorize a purchase.
    public sealed class OnlineGeneralShopQuote
    {
        readonly string json;
        internal readonly object Binding;
        internal readonly string Pin, OfferSignature, ProfileId;
        internal bool Consumed;
        public string UserId { get; }
        public string OfferId { get; }
        public long Revision { get; }
        public GuestShopStatus Status { get; }
        public GuestShopQuote Snapshot => JsonConvert.DeserializeObject<GuestShopQuote>(json);
        internal OnlineGeneralShopQuote(string user, string offer, long revision, string pin, string native, object binding)
        {
            json = native; UserId = user; OfferId = offer; Revision = revision; Pin = pin; Binding = binding;
            var value = Snapshot; Status = value.Status; ProfileId = value.ProfileId;
            OfferSignature = value.Offer == null ? null : OnlineGeneralShopWire.OfferSignature(value.Offer);
        }
    }

    public sealed class OnlineGeneralShopIntent
    {
        public string UserId { get; }
        public string Origin { get; }
        public string RequestId { get; }
        public string OfferId { get; }
        public long ExpectedRevision { get; }
        public GuestShopPayment Payment { get; }
        internal string ProfileId { get; }
        internal string Pin { get; }
        internal string OfferSignature { get; }
        internal int CatalogueVersion { get; }
        internal string CatalogueSignature { get; }
        internal string CaseRewardSignature { get; }
        internal OnlineGeneralShopIntent(string user, string origin, string request, string offer, long revision,
            GuestShopPayment payment, string profile, string pin, string offerSignature, int version, string signature, string cases)
        {
            UserId=user; Origin=origin; RequestId=request; OfferId=offer; ExpectedRevision=revision; Payment=payment;
            ProfileId=profile; Pin=pin; OfferSignature=offerSignature; CatalogueVersion=version;
            CatalogueSignature=signature; CaseRewardSignature=cases;
        }
        internal string Body => "{\"requestId\":"+OnlineAuthorityJson.Quote(RequestId)+",\"expectedRevision\":"+ExpectedRevision.ToString(CultureInfo.InvariantCulture)+
            ",\"offerId\":"+OnlineAuthorityJson.Quote(OfferId)+",\"payment\":"+((int)Payment).ToString(CultureInfo.InvariantCulture)+
            ",\"catalogueVersion\":"+CatalogueVersion.ToString(CultureInfo.InvariantCulture)+",\"catalogueSignature\":"+OnlineAuthorityJson.Quote(CatalogueSignature)+
            ",\"caseRewardSignature\":"+OnlineAuthorityJson.Quote(CaseRewardSignature)+"}";
    }

    public sealed class OnlineGeneralShopPurchase
    {
        readonly string wallet;
        public string Status { get; }
        public string RequestId { get; }
        public OnlineCanonicalProfile Profile { get; }
        // Historical evidence. The UI replaces the full Profile and never applies these amounts.
        public GuestWalletEvent Receipt => JsonUtility.FromJson<GuestWalletEvent>(wallet);
        internal OnlineGeneralShopPurchase(string status, string request, OnlineCanonicalProfile profile, string receipt)
        { Status=status; RequestId=request; Profile=profile; wallet=receipt; }
    }

    internal static class OnlineGeneralShopWire
    {
        internal static void Require(bool valid) { if (!valid) throw new OnlineGeneralShopFault("invalid-general-shop-response"); }
        internal static bool Id(string v) => v != null && v.Length >= 1 && v.Length <= 64 && v.All(c=>c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9'||c=='_'||c=='-');
        internal static bool Hex(string v, int length=64, bool upper=false) => v != null && v.Length==length && v.All(c=>c>='0'&&c<='9'||(upper?c>='A'&&c<='F':c>='a'&&c<='f'));
        internal static bool NativeProfileId(string v)=>v!=null&&v.Length==32&&v.All(c=>c>='0'&&c<='9'||c>='a'&&c<='f'||c>='A'&&c<='F');
        internal static string Digest(string text)
        { using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant(); }
        internal static string Stable(OnlineAuthorityJson n)
        {
            if(n.Fields!=null)return "{"+string.Join(",",n.Fields.Keys.OrderBy(k=>k,StringComparer.Ordinal).Select(k=>OnlineAuthorityJson.Quote(k)+":"+Stable(n.Fields[k])))+"}";
            if(n.Items!=null)return "["+string.Join(",",n.Items.Select(Stable))+"]";
            return n.Kind=='s'?OnlineAuthorityJson.Quote(n.String()):n.Raw;
        }
        internal static string Pin(OnlineAuthorityJson n, string catalogue)
        {
            n.Keys("id,sourceSha256,characterCatalogueSha256,catalogueVersion,catalogueSignature");
            Require(Id(n.Get("id").String())&&Hex(n.Get("sourceSha256").String())&&n.Get("characterCatalogueSha256").String()==catalogue&&
                Hex(catalogue)&&Hex(n.Get("catalogueSignature").String(),64,true)); n.Get("catalogueVersion").Integer(1,int.MaxValue);
            return Stable(n);
        }
        // Gameplay already grants this assembly internal access. Preserve historical native hashing.
        internal static string OfferSignature(GuestShopOffer offer)=>GuestShopRules.OfferSignature(offer);
        internal static string CaseSignature(GuestPouchRoomConfiguration config,int eronya,int legacy)=>GuestShopCases.Signature(config,eronya,legacy);
        // Field-only native receipts are checked BEFORE JsonUtility can supply missing defaults.
        // Quotes use Json.NET and include read-only presentation properties (e.g. Percentage).
        internal static void Native(OnlineAuthorityJson n, Type type, bool quote=false, int depth=0)
        {
            Require(depth<=16);
            if(type==typeof(string))
            {
                string v=n.NullableString();Require(v==null||v.Length<=4096&&v.All(c=>c>=32&&c!=127));return;
            }
            if(type==typeof(bool)){n.Boolean();return;}
            if(type.IsEnum){long v=n.Integer(int.MinValue,int.MaxValue);Require(Enum.IsDefined(type,(int)v));return;}
            if(type==typeof(int)){n.Integer(int.MinValue,int.MaxValue);return;}
            if(type==typeof(long)){n.Integer(-OnlineCanonicalProfileWire.Max,OnlineCanonicalProfileWire.Max);return;}
            if(type==typeof(decimal))
            {Require(n.Kind=='d'&&decimal.TryParse(n.Raw,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)&&value>=0&&value<=100);return;}
            if(n.Kind=='n')return;
            if(type.IsArray)
            {var rows=n.Array();Require(rows.Count<=256);foreach(var row in rows)Native(row,type.GetElementType(),quote,depth+1);return;}
            Require(type.Namespace!=null&&type.Namespace.StartsWith("MonsterPouch.Gameplay",StringComparison.Ordinal));
            var fields=type.GetFields(BindingFlags.Instance|BindingFlags.Public).Where(f=>!f.IsNotSerialized).ToArray();
            var properties=quote?type.GetProperties(BindingFlags.Instance|BindingFlags.Public).Where(p=>p.GetMethod!=null&&p.GetIndexParameters().Length==0&&!p.CanWrite).ToArray():Array.Empty<PropertyInfo>();
            n.Keys(string.Join(",",fields.Select(f=>f.Name).Concat(properties.Select(p=>p.Name))));
            foreach(var f in fields)Native(n.Get(f.Name),f.FieldType,quote,depth+1);
            foreach(var p in properties)Native(n.Get(p.Name),p.PropertyType,quote,depth+1);
        }
        internal static bool Timestamp(string value) => value!=null&&System.Text.RegularExpressions.Regex.IsMatch(value,@"\A\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z\z")&&
            DateTime.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var time)&&time.Kind==DateTimeKind.Utc;
        internal static bool Neutral(OnlineAuthorityJson n)
        {
            if(n.Kind=='n')return true;if(n.Fields!=null)return n.Fields.Values.All(Neutral);if(n.Items!=null)return n.Items.Count==0;
            if(n.Kind=='s')return n.String()=="";if(n.Kind=='b')return !n.Boolean();return n.Integer(long.MinValue,long.MaxValue)==0;
        }
        internal static void Amounts(OnlineAuthorityJson n,bool signed)
        {
            var rows=n.Array();Require(rows.Count<=3);var seen=new HashSet<long>();
            foreach(var row in rows){row.Keys("Currency,Amount");Require(seen.Add(row.Get("Currency").Integer(0,2)));row.Get("Amount").Integer(signed?-OnlineCanonicalProfileWire.Max:1);}
        }
        internal static void Intent(OnlineGeneralShopIntent value)
        {
            Require(value!=null&&OnlineCanonicalProfileWire.User(value.UserId)&&Id(value.RequestId)&&value.RequestId.Length>=16&&Id(value.OfferId)&&
                value.ExpectedRevision>=0&&value.ExpectedRevision<OnlineCanonicalProfileWire.Max&&Enum.IsDefined(typeof(GuestShopPayment),value.Payment)&&
                NativeProfileId(value.ProfileId)&&Hex(value.OfferSignature,64,true)&&value.CatalogueVersion>0&&Hex(value.CatalogueSignature,64,true)&&
                (value.CaseRewardSignature==null||Hex(value.CaseRewardSignature,64,true)));
            var pin=OnlineAuthorityJson.Parse(value.Pin,2048);Pin(pin,pin.Get("characterCatalogueSha256").String());
            Require(pin.Get("catalogueVersion").Integer()==value.CatalogueVersion&&pin.Get("catalogueSignature").String()==value.CatalogueSignature);
        }
    }
}
