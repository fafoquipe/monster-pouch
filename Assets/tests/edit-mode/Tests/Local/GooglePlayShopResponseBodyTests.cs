using System;
using System.Reflection;
using System.Text;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Local.Tests
{
    // Only synthetic byte chunks: no HTTP, store, account, purchase or local save.
    public sealed class GooglePlayShopResponseBodyTests
    {
        const string Owner = "SYNTHETIC_RECEIPT";
        const string Receipt = "{\"status\":\"CREDITED\",\"fulfillment\":\"CONSUMED\",\"purchaseId\":\"synthetic-receipt-id\",\"authority\":\"canonical-saturnkens-v1\",\"userId\":\"ugs:SYNTHETIC_RECEIPT\",\"creditedSaturnkens\":40,\"paidSaturnkens\":40,\"earnedSaturnkens\":40}";
        static readonly Type ReceiptType = typeof(GooglePlayShopService).GetNestedType("Verification", BindingFlags.NonPublic);
        static readonly MethodInfo Receive = typeof(OnlineResponseBody).GetMethod("ReceiveData", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo Decode = typeof(GooglePlayShopService).GetMethod("DecodeResponse", BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(ReceiptType);

        static bool Feed(OnlineResponseBody body, byte[] bytes) => (bool)Receive.Invoke(body, new object[] { bytes, bytes.Length });
        static object Read(OnlineResponseBody body, bool succeeded = true, bool accountCurrent = true)
        {
            try { return Decode.Invoke(null, new object[] { body, succeeded, accountCurrent }); }
            catch (TargetInvocationException error) { throw error.InnerException; }
        }
        static T Field<T>(object value, string name) => (T)ReceiptType.GetField(name).GetValue(value);
        static bool Canonical(object value) => GooglePlayShopService.IsCanonicalSnapshot(
            Field<string>(value, "authority"), Field<string>(value, "userId"),
            Field<long>(value, "paidSaturnkens"), Field<long>(value, "earnedSaturnkens"), Owner);

        [Test]
        public void NominalReceiptRetainsCanonicalServerCreditAndConsumptionFields()
        {
            using (var body = new OnlineResponseBody(GooglePlayShopService.MaxCommerceResponseBytes)) {
                var bytes = Encoding.UTF8.GetBytes(Receipt);
                // The production Verification DTO is decoded from the same bounded handler.
                int middle = bytes.Length / 2;
                var first = new byte[middle]; var last = new byte[bytes.Length - middle];
                Array.Copy(bytes, 0, first, 0, first.Length); Array.Copy(bytes, middle, last, 0, last.Length);
                Assert.IsTrue(Feed(body, first)); Assert.IsTrue(Feed(body, last));
                var result = Read(body);
                Assert.IsTrue(Canonical(result));
                Assert.AreEqual("CREDITED", Field<string>(result, "status"));
                Assert.AreEqual("CONSUMED", Field<string>(result, "fulfillment"));
                Assert.AreEqual("synthetic-receipt-id", Field<string>(result, "purchaseId"));
                Assert.AreEqual(40L, Field<long>(result, "creditedSaturnkens"));
            }
        }

        [Test]
        public void ExactExistingByteBudgetRemainsAccepted()
        {
            Assert.AreEqual(32768, GooglePlayShopService.MaxCommerceResponseBytes);
            using (var body = new OnlineResponseBody(GooglePlayShopService.MaxCommerceResponseBytes)) {
                var bytes = Encoding.UTF8.GetBytes(Receipt.PadRight(32768, ' '));
                Assert.AreEqual(32768, bytes.Length); Assert.IsTrue(Feed(body, bytes));
                Assert.IsFalse(body.Exceeded); Assert.IsTrue(Canonical(Read(body)));
            }
        }

        [Test]
        public void OversizedValidReceiptPrefixCannotBeDecodedEvenWithSuccessStatus()
        {
            using (var body = new OnlineResponseBody(GooglePlayShopService.MaxCommerceResponseBytes)) {
                Assert.IsTrue(Feed(body, Encoding.UTF8.GetBytes(Receipt.PadRight(32768, ' '))));
                Assert.IsFalse(Feed(body, new byte[] { 32 })); Assert.IsTrue(body.Exceeded);
                Assert.Throws<InvalidOperationException>(() => Read(body));
                // Failure stays closed if another callback offers an otherwise valid receipt.
                Assert.Throws<InvalidOperationException>(() => Read(body));
            }
        }

        [Test]
        public void SingleOversizedChunkIsRejectedBeforeJsonParsing()
        {
            using (var body = new OnlineResponseBody(GooglePlayShopService.MaxCommerceResponseBytes)) {
                Assert.IsFalse(Feed(body, Encoding.UTF8.GetBytes(Receipt.PadRight(32769, ' '))));
                Assert.IsTrue(body.Exceeded); Assert.Throws<InvalidOperationException>(() => Read(body));
            }
        }

        [TestCase(false, true)] [TestCase(true, false)] [TestCase(false, false)]
        public void FailedRequestOrChangedAccountCannotExposeValidReceipt(bool succeeded, bool accountCurrent)
        {
            using (var body = new OnlineResponseBody(GooglePlayShopService.MaxCommerceResponseBytes)) {
                Assert.IsTrue(Feed(body, Encoding.UTF8.GetBytes(Receipt)));
                Assert.Throws<InvalidOperationException>(() => Read(body, succeeded, accountCurrent));
            }
        }

        [TestCase("null")] [TestCase("not-json")]
        public void NullOrMalformedResponseCannotReachReceiptProcessing(string json)
        {
            using (var body = new OnlineResponseBody(GooglePlayShopService.MaxCommerceResponseBytes)) {
                Assert.IsTrue(Feed(body, Encoding.UTF8.GetBytes(json)));
                Assert.Catch<Exception>(() => Read(body));
            }
        }

        [TestCase("canonical-saturnkens-v1", "client-wallet")]
        [TestCase("ugs:SYNTHETIC_RECEIPT", "ugs:OTHER_SYNTHETIC")]
        [TestCase("\"paidSaturnkens\":40", "\"paidSaturnkens\":80")]
        public void BoundedJsonCannotBypassExistingCanonicalAccountAndBalanceGuard(string before, string after)
        {
            using (var body = new OnlineResponseBody(GooglePlayShopService.MaxCommerceResponseBytes)) {
                Assert.IsTrue(Feed(body, Encoding.UTF8.GetBytes(Receipt.Replace(before, after))));
                Assert.IsFalse(Canonical(Read(body)));
            }
        }
    }
}
