using System;
using System.Linq;

namespace MonsterPouch.Local
{
    // The explicit caller must retain RequestId before sending, including across
    // cancellation/restart. This DTO never reads or writes a device guest save.
    public sealed class OnlineCanonicalEnrollmentRequest
    {
        public const string PolicyId = "starter:v3-naturalis";
        public string RequestId { get; }
        public string StarterId { get; }
        public OnlineCanonicalEnrollmentRequest(string requestId, string starterId = "cael")
        {
            if (!ValidRequestId(requestId) || starterId != "cael") throw new ArgumentException("explicit-new-player-request-required");
            RequestId = requestId; StarterId = starterId;
        }
        internal static bool ValidRequestId(string value) => value != null && value.Length >= 16 && value.Length <= 100 &&
            value.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-');
    }
    public sealed class OnlineCanonicalEnrollment
    {
        public int Schema => 1;
        public string Source => "server-created";
        public string RequestId { get; }
        public string StarterId { get; }
        public string PolicyId => OnlineCanonicalEnrollmentRequest.PolicyId;
        public string CatalogueSha256 { get; }
        public long CreatedAt { get; }
        internal OnlineCanonicalEnrollment(OnlineAuthorityJson n, OnlineCanonicalCatalogue catalogue)
        {
            n.Keys("schema,source,requestId,starterId,policyId,catalogueSha256,createdAt");
            OnlineCanonicalProfileWire.Require(n.Get("schema").Integer(1, 1) == 1 && n.Get("source").String() == Source);
            RequestId = n.Get("requestId").String(); StarterId = n.Get("starterId").String();
            CatalogueSha256 = n.Get("catalogueSha256").String(); CreatedAt = n.Get("createdAt").Integer();
            OnlineCanonicalProfileWire.Require(OnlineCanonicalEnrollmentRequest.ValidRequestId(RequestId) && StarterId == "cael" &&
                n.Get("policyId").String() == PolicyId && OnlineAuthorityRelease.RecognizedEnrollment(CatalogueSha256, catalogue.Sha256));
            ValidateCatalogue(catalogue);
        }
        internal static void ValidateCatalogue(OnlineCanonicalCatalogue catalogue)
        {
            OnlineCanonicalProfileWire.Require(catalogue.Find("cael")?.IsMonster == true &&
                catalogue.Find("arboreo")?.IsMonster == false && catalogue.Find("guarda-veterano")?.IsMonster == false &&
                new[] { "cael", "arboreo", "guarda-veterano" }.All(id => catalogue.Find(id)?.AbilityIds.Count == 3));
        }
    }
}
